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

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MorganStanley.ComposeUI.Messaging.Abstractions;
using MorganStanley.ComposeUI.Messaging.Client.WebSocket;

namespace MorganStanley.ComposeUI.Messaging;

/// <summary>
/// Runs a real server and connects two clients over WebSocket, each through the messaging adapter, to check that
/// the service handler of one client sees which client called it.
/// </summary>
public class MessageContextEndToEndTests : IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        _host = new HostBuilder()
            .ConfigureServices(
                services => services.AddMessageRouterServer(
                    server => server.UseWebSockets(
                        opt =>
                        {
                            opt.RootPath = _webSocketUri.AbsolutePath;
                            opt.Port = _webSocketUri.Port;
                        })))
            .Build();

        await _host.StartAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var services in _clientServices)
        {
            await services.DisposeAsync();
        }

        await _host.StopAsync();
        _host.Dispose();
    }

    [Fact]
    public async Task A_service_handler_receives_the_client_id_of_the_caller()
    {
        var service = CreateClient();
        var caller = CreateClient();
        MessagingContext? receivedContext = null;
        await service.GetRequiredService<IMessagingWithContext>().RegisterServiceAsync(
            "test-service",
            (request, context) =>
            {
                receivedContext = context;

                return new ValueTask<string?>($"echo:{request}");
            });

        var callerMessaging = caller.GetRequiredService<IMessaging>();
        var response = await callerMessaging.InvokeServiceAsync("test-service", "payload");

        response.Should().Be("echo:payload");
        receivedContext.Should().NotBeNull();
        receivedContext!.SourceId.Should().Be(caller.GetRequiredService<IMessageRouter>().ClientId).And.NotBeNullOrEmpty();
        receivedContext.SourceId.Should().NotBe(service.GetRequiredService<IMessageRouter>().ClientId);
    }

    [Fact]
    public async Task A_typed_json_service_handler_receives_the_client_id_of_the_caller()
    {
        var service = CreateClient();
        var caller = CreateClient();
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        await service.GetRequiredService<IMessagingWithContext>().RegisterJsonServiceAsync<TestRequest, TestResponse>(
            "test-json-service",
            (request, context) => new ValueTask<TestResponse?>(new TestResponse(request!.Value, context.SourceId)),
            jsonOptions);

        var callerMessaging = caller.GetRequiredService<IMessaging>();
        var response = await callerMessaging.InvokeJsonServiceAsync<TestRequest, TestResponse>(
            "test-json-service",
            new TestRequest(42),
            jsonOptions);

        response.Should().Be(new TestResponse(42, caller.GetRequiredService<IMessageRouter>().ClientId!));
    }

    [Fact]
    public async Task The_adapter_registers_the_same_instance_for_both_messaging_interfaces()
    {
        var client = CreateClient();

        client.GetRequiredService<IMessagingWithContext>().Should().BeSameAs(client.GetRequiredService<IMessaging>());
    }

    private readonly Uri _webSocketUri = new("ws://localhost:7101/ws");
    private IHost _host = null!;
    private readonly List<ServiceProvider> _clientServices = new();

    private ServiceProvider CreateClient()
    {
        var services = new ServiceCollection()
            .AddMessageRouter(mr => mr.UseWebSocket(new MessageRouterWebSocketOptions {Uri = _webSocketUri}))
            .AddMessageRouterMessagingAdapter()
            .BuildServiceProvider();
        _clientServices.Add(services);

        return services;
    }

    private record TestRequest(int Value);

    private record TestResponse(int Value, string SourceId);
}
