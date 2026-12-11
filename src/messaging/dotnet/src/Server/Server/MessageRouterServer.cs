// Morgan Stanley makes this available to you under the Apache License,
// Version 2.0 (the "License"). You may obtain a copy of the License at
// 
//      http://www.apache.org/licenses/LICENSE-2.0.
// 
// See the NOTICE file distributed with this work for additional information
// regarding copyright ownership. Unless required by applicable law or agreed
// to in writing, software distributed under the License is distributed on an
// "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express
// or implied. See the License for the specific language governing permissions
// and limitations under the License.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Security.Claims;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MorganStanley.ComposeUI.Messaging.Exceptions;
using MorganStanley.ComposeUI.Messaging.Instrumentation;
using MorganStanley.ComposeUI.Messaging.Protocol;
using MorganStanley.ComposeUI.Messaging.Protocol.Messages;
using MorganStanley.ComposeUI.Messaging.Server.Abstractions;

namespace MorganStanley.ComposeUI.Messaging.Server;

internal class MessageRouterServer : IMessageRouterServer
{
    public MessageRouterServer(
        MessageRouterServerDependencies dependencies,
        ILogger<MessageRouterServer>? logger = null)
    {
        _accessTokenValidator = dependencies.AccessTokenValidator;
        _connectTimeout = dependencies.ConnectTimeout;
        _clientAuthenticator = dependencies.ClientAuthenticator;
        _requestAuthorizer = dependencies.RequestAuthorizer;
        _logger = logger ?? NullLogger<MessageRouterServer>.Instance;

        if (_requestAuthorizer != null && _clientAuthenticator == null)
        {
            // Without an authenticator every client has an empty identity, so an authorizer that relies on the identity
            // (e.g. one that reserves names for the host) denies every client, including the host.
            _logger.LogWarning(
                "A request authorizer is registered but there is no client authenticator, so every client has an empty identity.");
        }
    }

    /// <summary>
    /// Gets the identity of a connected client.
    /// Clients that were not authenticated by an <see cref="IClientAuthenticator"/> have an unauthenticated principal.
    /// </summary>
    /// <returns>The principal, or <c>null</c> if there is no connected client with the specified ID.</returns>
    internal ClaimsPrincipal? GetClientPrincipal(string clientId)
    {
        return _clients.TryGetValue(clientId, out var client) ? client.Principal : null;
    }

    public async ValueTask DisposeAsync()
    {
        _stopTokenSource.Cancel();

        await Task.WhenAll(_clients.Values.Select(client => client.Connection.CloseAsync().AsTask()));
        await Task.WhenAll(_tasks);
    }

    public ValueTask ClientConnected(IClientConnection connection)
    {
        var client = new Client(connection);
        _connectionToClient[connection] = client;

        _logger.LogInformation("Client '{ClientId}' connected", client.ClientId);

        _tasks.Add(
            Task.Factory.StartNew(
                () => ProcessMessages(client, _stopTokenSource.Token),
                TaskCreationOptions.RunContinuationsAsynchronously));

        return default;
    }

    public ValueTask ClientDisconnected(IClientConnection connection)
    {
        if (!_connectionToClient.TryRemove(connection, out var client)
            || !_clients.TryRemove(client.ClientId, out _))
        {
            return default;
        }

        _logger.LogInformation("Client '{ClientId}' disconnected", client.ClientId);

        client.StopTokenSource.Cancel();

        // TODO: Clean up leftover junk like topic subscriptions
        return new ValueTask(client.StopTaskSource.Task);
    }

    private readonly ConcurrentDictionary<string, Client> _clients = new();
    private readonly ILogger<MessageRouterServer> _logger;
    private readonly ConcurrentDictionary<string, ServiceInvocation> _serviceInvocations = new();
    private readonly ConcurrentDictionary<string, string> _serviceRegistrations = new();
    private readonly CancellationTokenSource _stopTokenSource = new();
    private readonly HashSet<Task> _tasks = new(); // Tasks that must be awaited on DisposeAsync
    private readonly ConcurrentDictionary<string, Topic> _topics = new();
    private readonly ConcurrentDictionary<IClientConnection, Client> _connectionToClient = new();
    private readonly IAccessTokenValidator? _accessTokenValidator;
    private readonly TimeSpan _connectTimeout;
    private readonly IClientAuthenticator? _clientAuthenticator;
    private readonly IRequestAuthorizer? _requestAuthorizer;

    /// <summary>
    /// Fails the request if the registered <see cref="IRequestAuthorizer"/> does not allow it.
    /// </summary>
    private async ValueTask Authorize(Client client, RequestOperation operation, string name)
    {
        if (_requestAuthorizer == null)
        {
            return;
        }

        if (!await _requestAuthorizer.IsAllowed(client.Principal, operation, name))
        {
            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning(
                    "Client '{ClientId}' was denied '{Operation}' on '{Name}'",
                    client.ClientId,
                    operation,
                    name);
            }

            throw ThrowHelper.AuthorizationFailed($"The client is not allowed to perform '{operation}' on '{name}'");
        }
    }

    private async Task HandleConnectRequest(
        Client client,
        ConnectRequest message,
        CancellationToken cancellationToken)
    {
        OnRequestStart(message);

        try
        {
            if (_accessTokenValidator != null)
            {
                await _accessTokenValidator.Validate(client.ClientId, message.AccessToken);
            }

            if (_clientAuthenticator != null)
            {
                client.Principal = await _clientAuthenticator.Authenticate(client.ClientId, message.AccessToken)
                    ?? throw ThrowHelper.AuthenticationFailed("The client authenticator did not return an identity");
            }

            await client.Connection.SendAsync(
                new ConnectResponse
                {
                    ClientId = client.ClientId
                },
                CancellationToken.None);

            _clients.TryAdd(client.ClientId, client);
            client.IsAuthenticated = true;
            OnRequestStop(message);
        }
        catch (Exception e)
        {
            try
            {
                await client.Connection.SendAsync(
                    new ConnectResponse
                    {
                        Error = new Error(e),
                    },
                    CancellationToken.None);
            }
            finally
            {
                OnRequestStop(message, e);
            }
        }
    }

    private async Task HandleInvokeRequest(
        Client client,
        InvokeRequest message,
        CancellationToken cancellationToken)
    {
        OnRequestStart(message);

        try
        {
            await Authorize(client, RequestOperation.Invoke, message.Endpoint);

            Client? serviceClient = null;

            if (!_serviceRegistrations.TryGetValue(message.Endpoint, out var serviceClientId)
                || !_clients.TryGetValue(serviceClientId, out serviceClient))
            {
                throw ThrowHelper.UnknownEndpoint(message.Endpoint);
            }

            var invocation = new ServiceInvocation(
                message,
                Guid.NewGuid().ToString(),
                client.ClientId,
                serviceClient.ClientId);

            if (!_serviceInvocations.TryAdd(invocation.ServiceRequestId, invocation))
                throw ThrowHelper.DuplicateRequestId();

            await serviceClient.Connection.SendAsync(
                new InvokeRequest
                {
                    RequestId = invocation.ServiceRequestId,
                    Endpoint = message.Endpoint,
                    Payload = message.Payload,
                    CorrelationId = message.CorrelationId,
                },
                cancellationToken);
        }
        catch (Exception e)
        {
            _logger.LogError(
                e,
                "An exception of type {ExceptionClassName} was thrown while processing an invocation for service '{Endpoint}'.",
                e.GetType().FullName,
                message.Endpoint);

            try
            {
                await client.Connection.SendAsync(
                    new InvokeResponse
                    {
                        RequestId = message.RequestId,
                        Error = new Error(e),
                    },
                    CancellationToken.None);
            }
            finally
            {
                OnRequestStop(message, e);
            }
        }
    }

    private async Task HandleInvokeResponse(
        Client client,
        InvokeResponse message,
        CancellationToken cancellationToken)
    {
        if (!_serviceInvocations.TryRemove(message.RequestId, out var invocation))
        {
            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("ServiceInvocation could not be retrieved. RequestId: {0}", message.RequestId);
            }
            
            return;
        }

        try
        {
            if (!_clients.TryGetValue(invocation.CallerClientId, out var caller))
            {
                if (_logger.IsEnabled(LogLevel.Warning))
                {
                    _logger.LogWarning("Client: {0}, could nt be retrieved when handling invoke response. Invocation: {1}, RequestId: {2}", invocation.CallerClientId, invocation, message.RequestId);
                }
                
                return;
            }

            var response = new InvokeResponse
            {
                RequestId = invocation.Request.RequestId,
                Payload = message.Payload,
                Error = message.Error,
            };

            await caller.Connection.SendAsync(response, CancellationToken.None);
            OnRequestStop(invocation.Request);
        }
        catch (Exception e)
        {
            OnRequestStop(invocation.Request, e);

            throw;
        }
    }

    private async Task HandlePublishMessage(
        Client client,
        PublishMessage message,
        CancellationToken cancellationToken)
    {
        OnRequestStart(message);

        try
        {
            if (string.IsNullOrWhiteSpace(message.Topic))
                return;

            await Authorize(client, RequestOperation.Publish, message.Topic);

            var topic = _topics.GetOrAdd(message.Topic, topicName => new Topic(topicName, ImmutableHashSet<string>.Empty));

            var outgoingMessage = new Protocol.Messages.TopicMessage
            {
                Topic = message.Topic,
                Payload = message.Payload,
                SourceId = client.ClientId,
                CorrelationId = message.CorrelationId,
            };

            await Task.WhenAll(
                topic.Subscribers.Select(
                    async subscriberId =>
                    {
                        if (_clients.TryGetValue(subscriberId, out var subscriber))
                            await subscriber.Connection.SendAsync(outgoingMessage, cancellationToken);
                    }));

            await client.Connection.SendAsync(
                new PublishResponse
                {
                    RequestId = message.RequestId
                },
                CancellationToken.None);

            OnRequestStop(message);
        }
        catch (Exception exception)
        {
            try
            {
                await client.Connection.SendAsync(
                    new PublishResponse
                    {
                        RequestId = message.RequestId,
                        Error = new Error(exception)
                    },
                    CancellationToken.None);
            }
            finally
            {
                OnRequestStop(message, exception);
            }

            // A denied request is an expected outcome that is already logged and answered, like in the other handlers.
            if (exception is MessageRouterException {Name: MessageRouterErrors.AuthorizationFailed})
            {
                return;
            }

            throw;
        }
    }

    private async Task HandleRegisterServiceRequest(
        Client client,
        RegisterServiceRequest message,
        CancellationToken cancellationToken)
    {
        OnRequestStart(message);

        try
        {
            Endpoint.Validate(message.Endpoint);

            await Authorize(client, RequestOperation.RegisterService, message.Endpoint);

            if (!_serviceRegistrations.TryAdd(message.Endpoint, client.ClientId))
                throw ThrowHelper.DuplicateEndpoint(message.Endpoint);

            await client.Connection.SendAsync(
                new RegisterServiceResponse
                {
                    RequestId = message.RequestId,
                },
                CancellationToken.None);

            OnRequestStop(message);
        }
        catch (Exception e)
        {
            try
            {
                await client.Connection.SendAsync(
                    new RegisterServiceResponse
                    {
                        RequestId = message.RequestId,
                        Error = new Error(e),
                    },
                    CancellationToken.None);
            }
            finally
            {
                OnRequestStop(message, e);
            }
        }
    }

    private async Task HandleSubscribeMessage(
        Client client,
        SubscribeMessage message,
        CancellationToken cancellationToken)
    {
        OnRequestStart(message);

        try
        {
            Protocol.Topic.Validate(message.Topic);

            await Authorize(client, RequestOperation.Subscribe, message.Topic);

            var topic = _topics.AddOrUpdate(
                message.Topic,
                // ReSharper disable once VariableHidesOuterVariable
                static (topicName, client) => new Topic(topicName, ImmutableHashSet<string>.Empty.Add(client.ClientId)),
                // ReSharper disable once VariableHidesOuterVariable
                static (topicName, topic, client) =>
                {
                    topic.Subscribers = topic.Subscribers.Add(client.ClientId);

                    return topic;
                },
                client);

            await client.Connection.SendAsync(
                new SubscribeResponse
                {
                    RequestId = message.RequestId
                },
                CancellationToken.None);

            OnRequestStop(message);
        }
        catch (Exception exception)
        {
            if (_logger.IsEnabled(LogLevel.Error))
            {
                _logger.LogError(exception, $"Exception thrown while handling subscription message: {0}.");
            }
            
            try
            {
                await client.Connection.SendAsync(
                    new SubscribeResponse
                    {
                        RequestId = message.RequestId,
                        Error = new Error(exception)
                    },
                    CancellationToken.None);
            }
            finally
            {
                OnRequestStop(message, exception);
            }
        }
    }

    private async Task HandleUnregisterServiceRequest(
        Client client,
        UnregisterServiceRequest request,
        CancellationToken cancellationToken)
    {
        OnRequestStart(request);
        
        _serviceRegistrations.TryRemove(new KeyValuePair<string, string>(request.Endpoint, client.ClientId));

        try
        {
            await client.Connection.SendAsync(
                new UnregisterServiceResponse
                {
                    RequestId = request.RequestId,
                },
                CancellationToken.None);
        }
        finally
        {
            OnRequestStop(request);
        }
    }

    private async Task HandleUnsubscribeMessage(
        Client client,
        UnsubscribeMessage message,
        CancellationToken cancellationToken)
    {
        OnRequestStart(message);

        try
        {
            if (string.IsNullOrWhiteSpace(message.Topic))
                return;

            var topic = _topics.AddOrUpdate(
                message.Topic,
                // ReSharper disable once VariableHidesOuterVariable
                static (topicName, client) => new Topic(topicName, ImmutableHashSet<string>.Empty),
                // ReSharper disable once VariableHidesOuterVariable
                static (topicName, topic, client) =>
                {
                    topic.Subscribers = topic.Subscribers.Remove(client.ClientId);

                    return topic;
                },
                client);
            
            await client.Connection.SendAsync(
                new UnsubscribeResponse
                {
                    RequestId = message.RequestId
                }, 
                CancellationToken.None);
            
            OnRequestStop(message);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Exception thrown while handling unsubscribe message...");

            try
            {
                await client.Connection.SendAsync(
                    new UnsubscribeResponse
                    {
                        RequestId= message.RequestId,
                        Error = new Error(exception)
                    }, CancellationToken.None);
            }
            finally
            {
                OnRequestStop(message, exception);
            }
        }
    }

    private async Task ProcessMessages(Client client, CancellationToken cancellationToken)
    {
        try
        {
            while (!client.StopTokenSource.IsCancellationRequested)
            {
                var message = await ReceiveAsync(client, cancellationToken);
                if (message == null)
                {
                    break;
                }

                OnMessageReceived(message);

                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug(
                        "Message '{MessageType}' received from client '{ClientId}'",
                        message.Type,
                        client.ClientId);
                }

                var violation = GetProtocolViolation(client, message);
                if (violation != null)
                {
                    await CloseConnectionAsync(client, violation);

                    break;
                }

                try
                {
                    switch (message.Type)
                    {
                        case MessageType.Connect:
                            await HandleConnectRequest(client, (ConnectRequest) message, cancellationToken);

                            if (!client.IsAuthenticated)
                            {
                                // The error response is already queued, the connection sends it before it closes.
                                // Closing stops the loop, so the messages behind the Connect are not processed.
                                await CloseConnectionAsync(client, "The connection request was rejected");
                            }

                            break;

                        case MessageType.Subscribe:
                            await HandleSubscribeMessage(client, (SubscribeMessage) message, cancellationToken);

                            break;

                        case MessageType.Unsubscribe:
                            await HandleUnsubscribeMessage(client, (UnsubscribeMessage) message, cancellationToken);

                            break;

                        case MessageType.Publish:
                            await HandlePublishMessage(client, (PublishMessage) message, cancellationToken);

                            break;

                        case MessageType.Invoke:
                            await HandleInvokeRequest(client, (InvokeRequest) message, cancellationToken);

                            break;

                        case MessageType.InvokeResponse:
                            await HandleInvokeResponse(client, (InvokeResponse) message, cancellationToken);

                            break;

                        case MessageType.RegisterService:
                            await HandleRegisterServiceRequest(
                                client,
                                (RegisterServiceRequest) message,
                                cancellationToken);

                            break;

                        case MessageType.UnregisterService:
                            await HandleUnregisterServiceRequest(
                                client,
                                (UnregisterServiceRequest) message,
                                cancellationToken);

                            break;

                        default:
                            throw new ArgumentOutOfRangeException();
                    }
                }
                catch (Exception e)
                {
                    _logger.LogError(
                        e,
                        "Exception thrown while processing a message from client '{ClientId}': {ExceptionMessage}",
                        client.ClientId,
                        e.Message);
                }
            }
        }
        catch (MessageRouterException e) when (e.Name is MessageRouterErrors.ConnectionClosed
                                                   or MessageRouterErrors.ConnectionAborted)
        {
            client.StopTokenSource.Cancel();
        }
        catch (Exception e)
        {
            _logger.LogError(
                e,
                "Unhandled exception while processing messages from client '{ClientId}': {ExceptionMessage}",
                client.ClientId,
                e.Message);

            client.StopTokenSource.Cancel();
        }

        client.StopTaskSource.TrySetResult();
    }

    /// <summary>
    /// Receives the next message. A client that has not connected yet must send its Connect request within the
    /// connect timeout, otherwise the connection is closed and the method returns null.
    /// </summary>
    private async Task<Message?> ReceiveAsync(Client client, CancellationToken cancellationToken)
    {
        if (client.IsAuthenticated)
        {
            return await client.Connection.ReceiveAsync(cancellationToken);
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(_connectTimeout);

        try
        {
            return await client.Connection.ReceiveAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested
                                                 && !cancellationToken.IsCancellationRequested)
        {
            await CloseConnectionAsync(client, "No connection request was received in time");

            return null;
        }
    }

    /// <summary>
    /// Returns the reason why the message is not allowed from this client, or null if it is.
    /// Until the Connect request succeeded, only Connect is accepted. After that, Connect is not accepted again,
    /// and neither are the message types that only the server sends.
    /// </summary>
    private static string? GetProtocolViolation(Client client, Message message)
    {
        switch (message.Type)
        {
            case MessageType.ConnectResponse:
            case MessageType.SubscribeResponse:
            case MessageType.UnsubscribeResponse:
            case MessageType.PublishResponse:
            case MessageType.RegisterServiceResponse:
            case MessageType.UnregisterServiceResponse:
            case MessageType.Topic:
                return "Message type sent by a client that only the server may send";

            case MessageType.Connect:
                return client.IsAuthenticated ? "Connect request received on a connected client" : null;

            default:
                return client.IsAuthenticated ? null : "Message received before the connection request";
        }
    }

    private async Task CloseConnectionAsync(Client client, string reason)
    {
        // The access token is never logged
        _logger.LogWarning("Closing the connection of client '{ClientId}': {Reason}", client.ClientId, reason);

        client.StopTokenSource.Cancel();

        try
        {
            if (client.Connection is ICloseWithPolicyViolation connection)
            {
                await connection.CloseWithPolicyViolationAsync(reason);
            }
            else
            {
                await client.Connection.CloseAsync();
            }
        }
        catch (Exception e)
        {
            _logger.LogError(
                e,
                "Exception thrown while closing the connection of client '{ClientId}': {ExceptionMessage}",
                client.ClientId,
                e.Message);
        }
    }

    private void OnMessageReceived(Message message)
    {
        if (MessageRouterDiagnosticSource.Log.IsEnabled(MessageRouterEventTypes.MessageReceived))
        {
            MessageRouterDiagnosticSource.Log.Write(
                MessageRouterEventTypes.MessageReceived,
                new MessageRouterEvent(this, MessageRouterEventTypes.MessageReceived, message));
        }
    }

    private void OnMessageSent(Message message)
    {
        if (MessageRouterDiagnosticSource.Log.IsEnabled(MessageRouterEventTypes.MessageSent))
        {
            MessageRouterDiagnosticSource.Log.Write(
                MessageRouterEventTypes.MessageSent,
                new MessageRouterEvent(this, MessageRouterEventTypes.MessageSent, message));
        }
    }

    private void OnRequestStart(Message message)
    {
        if (MessageRouterDiagnosticSource.Log.IsEnabled(MessageRouterEventTypes.RequestStart))
        {
            MessageRouterDiagnosticSource.Log.Write(
                MessageRouterEventTypes.RequestStart,
                new MessageRouterEvent(this, MessageRouterEventTypes.RequestStart, message));
        }
    }

    private void OnRequestStop(Message message, Exception? exception = null)
    {
        if (MessageRouterDiagnosticSource.Log.IsEnabled(MessageRouterEventTypes.RequestStop))
        {
            MessageRouterDiagnosticSource.Log.Write(
                MessageRouterEventTypes.RequestStop,
                new MessageRouterEvent(this, MessageRouterEventTypes.RequestStop, message));
        }
    }

    private class Client
    {
        public Client(IClientConnection connection)
        {
            Connection = connection;
        }

        public IClientConnection Connection { get; }
        public CancellationTokenSource StopTokenSource { get; } = new();
        public TaskCompletionSource StopTaskSource { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string ClientId { get; } = Guid.NewGuid().ToString("N");

        /// <summary>
        /// True once the Connect request of the client succeeded.
        /// </summary>
        public bool IsAuthenticated { get; set; }
        
        public ClaimsPrincipal Principal { get; set; } = new(new ClaimsIdentity());
    }

    private class Topic
    {
        public Topic(string name, ImmutableHashSet<string> subscribers)
        {
            Name = name;
            Subscribers = subscribers;
        }

        public string Name { get; }

        public ImmutableHashSet<string> Subscribers { get; set; }
    }

    private class ServiceInvocation
    {
        public ServiceInvocation(
            InvokeRequest request,
            string serviceRequestId,
            string callerClientId,
            string serviceClientId)
        {
            Request = request;
            CallerClientId = callerClientId;
            ServiceClientId = serviceClientId;
            ServiceRequestId = serviceRequestId;
        }

        public InvokeRequest Request { get; }
        public string ServiceRequestId { get; }
        public string CallerClientId { get; }
        public string ServiceClientId { get; }
    }
}