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

using System.Security.Claims;
using Microsoft.Extensions.Logging;
using MorganStanley.ComposeUI.Messaging.Instrumentation;
using MorganStanley.ComposeUI.Messaging.Protocol;
using MorganStanley.ComposeUI.Messaging.Protocol.Messages;
using MorganStanley.ComposeUI.Messaging.TestUtils;

namespace MorganStanley.ComposeUI.Messaging.Server;

public class MessageRouterServerAuthorizationTests : IDisposable
{
    public MessageRouterServerAuthorizationTests()
    {
        Initialize(_authorizer);
    }

    public void Dispose()
    {
        _observer.Dispose();
    }

    [Fact]
    public async Task A_denied_service_registration_fails_and_leaves_the_endpoint_free()
    {
        var module = await ConnectAsync("module");
        var host = await ConnectAsync("host");

        await module.SendToServer(Request(new RegisterServiceRequest {RequestId = "1", Endpoint = ReservedName}));
        await WaitForCompletionAsync();

        module.Received.OfType<RegisterServiceResponse>().Single().Error!.Name
            .Should().Be(MessageRouterErrors.AuthorizationFailed);

        await host.SendToServer(Request(new RegisterServiceRequest {RequestId = "2", Endpoint = ReservedName}));
        await WaitForCompletionAsync();

        host.Received.OfType<RegisterServiceResponse>().Single().Error.Should().BeNull();
    }

    [Fact]
    public async Task An_allowed_service_registration_succeeds()
    {
        var module = await ConnectAsync("module");

        await module.SendToServer(Request(new RegisterServiceRequest {RequestId = "1", Endpoint = OpenName}));
        await WaitForCompletionAsync();

        module.Received.OfType<RegisterServiceResponse>().Single().Error.Should().BeNull();
    }

    [Fact]
    public async Task A_denied_invocation_fails_and_does_not_reach_the_service()
    {
        var host = await ConnectAsync("host");
        host.Handle((InvokeRequest req) => new InvokeResponse {RequestId = req.RequestId});
        var module = await ConnectAsync("module");

        await host.SendToServer(Request(new RegisterServiceRequest {RequestId = "1", Endpoint = ReservedName}));
        await WaitForCompletionAsync();

        await module.SendToServer(Request(new InvokeRequest {RequestId = "2", Endpoint = ReservedName}));
        await WaitForCompletionAsync();

        module.Received.OfType<InvokeResponse>().Single().Error!.Name
            .Should().Be(MessageRouterErrors.AuthorizationFailed);
        host.Expect<InvokeRequest>(_ => true, Times.Never());
    }

    [Fact]
    public async Task An_allowed_invocation_reaches_the_service()
    {
        var host = await ConnectAsync("host");
        host.Handle((InvokeRequest req) => new InvokeResponse {RequestId = req.RequestId});
        var module = await ConnectAsync("module");

        await host.SendToServer(Request(new RegisterServiceRequest {RequestId = "1", Endpoint = OpenName}));
        await WaitForCompletionAsync();

        await module.SendToServer(Request(new InvokeRequest {RequestId = "2", Endpoint = OpenName}));
        await WaitForCompletionAsync();

        host.Expect<InvokeRequest>(msg => msg.Endpoint == OpenName, Times.Once());
        module.Received.OfType<InvokeResponse>().Single().Error.Should().BeNull();
    }

    [Fact]
    public async Task A_denied_publish_fails_and_is_not_delivered_to_the_subscribers()
    {
        var host = await ConnectAsync("host");
        var module = await ConnectAsync("module");

        await host.SendToServer(Request(new SubscribeMessage {RequestId = "1", Topic = ReservedName}));
        await WaitForCompletionAsync();

        await module.SendToServer(
            Request(new PublishMessage {RequestId = "2", Topic = ReservedName, Payload = MessageBuffer.Create("forged")}));
        await WaitForCompletionAsync();

        module.Received.OfType<PublishResponse>().Single().Error!.Name
            .Should().Be(MessageRouterErrors.AuthorizationFailed);
        host.Received.OfType<Protocol.Messages.TopicMessage>().Should().BeEmpty();
    }

    [Fact]
    public async Task An_allowed_publish_is_delivered_to_the_subscribers()
    {
        var host = await ConnectAsync("host");
        var module = await ConnectAsync("module");

        await host.SendToServer(Request(new SubscribeMessage {RequestId = "1", Topic = ReservedName}));
        await WaitForCompletionAsync();

        await host.SendToServer(
            Request(new PublishMessage {RequestId = "2", Topic = ReservedName, Payload = MessageBuffer.Create("genuine")}));
        await WaitForCompletionAsync();

        host.Received.OfType<Protocol.Messages.TopicMessage>().Single().Payload!.GetString().Should().Be("genuine");
        module.Received.OfType<PublishResponse>().Should().BeEmpty();
    }

    [Fact]
    public async Task A_denied_subscription_fails_and_the_client_receives_nothing_from_the_topic()
    {
        var host = await ConnectAsync("host");
        var module = await ConnectAsync("module");

        await module.SendToServer(Request(new SubscribeMessage {RequestId = "1", Topic = DeniedSubscriptionTopic}));
        await WaitForCompletionAsync();

        module.Received.OfType<SubscribeResponse>().Single().Error!.Name
            .Should().Be(MessageRouterErrors.AuthorizationFailed);

        await host.SendToServer(
            Request(new PublishMessage {RequestId = "2", Topic = DeniedSubscriptionTopic, Payload = MessageBuffer.Create("secret")}));
        await WaitForCompletionAsync();

        module.Received.OfType<Protocol.Messages.TopicMessage>().Should().BeEmpty();
    }

    [Fact]
    public async Task The_authorizer_receives_the_principal_of_the_client_the_operation_and_the_name()
    {
        var module = await ConnectAsync("module");

        await module.SendToServer(Request(new RegisterServiceRequest {RequestId = "1", Endpoint = OpenName}));
        await module.SendToServer(Request(new InvokeRequest {RequestId = "2", Endpoint = "open/unregistered"}));
        await module.SendToServer(Request(new PublishMessage {RequestId = "3", Topic = "open/topic", Payload = MessageBuffer.Create("test")}));
        await module.SendToServer(Request(new SubscribeMessage {RequestId = "4", Topic = "open/topic"}));
        await WaitForCompletionAsync();

        _authorizer.Calls.Should().BeEquivalentTo(
            new[]
            {
                ("module", RequestOperation.RegisterService, OpenName),
                ("module", RequestOperation.Invoke, "open/unregistered"),
                ("module", RequestOperation.Publish, "open/topic"),
                ("module", RequestOperation.Subscribe, "open/topic"),
            });
    }

    [Fact]
    public async Task A_request_fails_if_the_authorizer_throws()
    {
        Initialize(new ThrowingAuthorizer());
        var module = await ConnectAsync("module");

        await module.SendToServer(Request(new RegisterServiceRequest {RequestId = "1", Endpoint = OpenName}));
        await WaitForCompletionAsync();

        module.Received.OfType<RegisterServiceResponse>().Single().Error.Should().NotBeNull();
    }

    [Fact]
    public async Task A_denied_publish_is_logged_as_a_warning_and_the_client_stays_connected()
    {
        var module = await ConnectAsync("module");

        await module.SendToServer(
            Request(new PublishMessage {RequestId = "1", Topic = ReservedName, Payload = MessageBuffer.Create("forged")}));
        await WaitForCompletionAsync();

        await module.SendToServer(
            Request(new PublishMessage {RequestId = "2", Topic = OpenName, Payload = MessageBuffer.Create("fine")}));
        await WaitForCompletionAsync();

        module.Received.OfType<PublishResponse>().Select(response => response.Error?.Name)
            .Should().Equal(MessageRouterErrors.AuthorizationFailed, null);
        LogCount(_logger, LogLevel.Warning).Should().Be(1);
        LogCount(_logger, LogLevel.Error).Should().Be(0);
    }

    [Fact]
    public void A_warning_is_logged_if_an_authorizer_is_registered_without_a_client_authenticator()
    {
        var logger = CreateLogger();

        _ = new MessageRouterServer(
            new MessageRouterServerDependencies(requestAuthorizer: _authorizer),
            logger.Object);

        LogCount(logger, LogLevel.Warning).Should().Be(1);
    }

    [Fact]
    public void No_warning_is_logged_if_the_authorizer_has_a_client_authenticator()
    {
        var logger = CreateLogger();

        _ = new MessageRouterServer(
            new MessageRouterServerDependencies(clientAuthenticator: new RoleAuthenticator(), requestAuthorizer: _authorizer),
            logger.Object);

        LogCount(logger, LogLevel.Warning).Should().Be(0);
    }

    private const string ReservedName = "reserved/name";
    private const string OpenName = "open/name";
    private const string DeniedSubscriptionTopic = "reserved/secret";

    private readonly RecordingAuthorizer _authorizer = new();
    private readonly Mock<ILogger<MessageRouterServer>> _logger = CreateLogger();
    private MessageRouterServer _server = null!;
    private MessageRouterDiagnosticObserver _observer = null!;

    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(2);

    private static int LogCount(Mock<ILogger<MessageRouterServer>> logger, LogLevel level) =>
        logger.Invocations.Count(invocation => invocation.Method.Name == "Log" && invocation.Arguments[0] is LogLevel logged && logged == level);

    private static Mock<ILogger<MessageRouterServer>> CreateLogger()
    {
        var logger = new Mock<ILogger<MessageRouterServer>>();
        logger.Setup(_ => _.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        return logger;
    }

    private void Initialize(IRequestAuthorizer authorizer)
    {
        _observer?.Dispose();

        _server = new MessageRouterServer(
            new MessageRouterServerDependencies(
                clientAuthenticator: new RoleAuthenticator(),
                requestAuthorizer: authorizer),
            _logger.Object);
        _observer = new MessageRouterDiagnosticObserver(_server);
    }

    /// <summary>
    /// Connects a client whose access token is its role: "host" or "module".
    /// </summary>
    private async Task<MockClientConnection> ConnectAsync(string role)
    {
        var client = new MockClientConnection();
        var connectResponseReceived = new TaskCompletionSource<ConnectResponse>();
        client.Handle<ConnectResponse>(connectResponseReceived.SetResult);

        await _server.ClientConnected(client.Object);
        await client.SendToServer(Request(new ConnectRequest {AccessToken = role}));
        await connectResponseReceived.Task;
        await WaitForCompletionAsync();

        return client;
    }

    private TMessage Request<TMessage>(TMessage message) where TMessage : Message =>
        _observer.RegisterRequest(message);

    private Task WaitForCompletionAsync() => _observer.WaitForCompletionAsync(TestTimeout);

    private sealed class RoleAuthenticator : IClientAuthenticator
    {
        public ValueTask<ClaimsPrincipal> Authenticate(string clientId, string? accessToken) =>
            new(new ClaimsPrincipal(new ClaimsIdentity(new[] {new Claim(ClaimTypes.Role, accessToken!)}, "test")));
    }

    /// <summary>
    /// Denies the modules every operation on the names under "reserved/".
    /// </summary>
    private sealed class RecordingAuthorizer : IRequestAuthorizer
    {
        public List<(string Role, RequestOperation Operation, string Name)> Calls { get; } = new();

        public ValueTask<bool> IsAllowed(ClaimsPrincipal principal, RequestOperation operation, string name)
        {
            var role = principal.FindFirst(ClaimTypes.Role)!.Value;
            Calls.Add((role, operation, name));

            var denied = role == "module" && name.StartsWith("reserved/", StringComparison.Ordinal);

            return new ValueTask<bool>(!denied);
        }
    }

    private sealed class ThrowingAuthorizer : IRequestAuthorizer
    {
        public ValueTask<bool> IsAllowed(ClaimsPrincipal principal, RequestOperation operation, string name) =>
            throw new InvalidOperationException("The authorizer failed");
    }
}
