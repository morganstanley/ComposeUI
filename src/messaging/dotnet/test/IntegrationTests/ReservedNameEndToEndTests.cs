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

using System.Reactive.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MorganStanley.ComposeUI.Messaging.Abstractions;
using MorganStanley.ComposeUI.Messaging.Client.WebSocket;
using MorganStanley.ComposeUI.Messaging.Server;
using MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;
using MorganStanley.ComposeUI.ModuleLoader;

namespace MorganStanley.ComposeUI.Messaging;

/// <summary>
/// Runs a real server with module access tokens and reserved names, and connects real clients to it over WebSocket.
/// </summary>
public class ReservedNameEndToEndTests : IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        var moduleLoader = new Mock<IModuleLoader>();
        moduleLoader.SetupGet(_ => _.LifetimeEvents).Returns(Observable.Never<LifetimeEvent>());

        _host = new HostBuilder()
            .ConfigureServices(
                services =>
                {
                    services.AddSingleton(moduleLoader.Object);
                    services.AddMessageRouter(mr => mr.UseServer());
                    services.AddMessageRouterServer(
                        server => server
                            .UseWebSockets(
                                opt =>
                                {
                                    opt.RootPath = _webSocketUri.AbsolutePath;
                                    opt.Port = _webSocketUri.Port;
                                })
                            .UseModuleAccessTokens()
                            .UseRequestAuthorizer(
                                new ReservedNameAuthorizer(
                                    new[]
                                    {
                                        ReservedNameRule.Allow(RequestOperation.RegisterService, "Reserved/instance/"),
                                        ReservedNameRule.Reserve(RequestOperation.RegisterService, "Reserved/"),
                                        ReservedNameRule.Reserve(RequestOperation.Publish, "Reserved/events/"),
                                    })));
                })
            .Build();

        await _host.StartAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var client in _clients)
        {
            await client.DisposeAsync();
        }

        await _host.StopAsync();
        _host.Dispose();
    }

    [Fact]
    public async Task A_module_cannot_register_a_reserved_service()
    {
        var module = CreateModuleClient();

        var register = async () => await module.RegisterServiceAsync("Reserved/service", (name, payload, context) => default);

        (await register.Should().ThrowAsync<MessageRouterException>())
            .Which.Name.Should().Be(MessageRouterErrors.AuthorizationFailed);
    }

    [Fact]
    public async Task The_host_can_register_the_service_that_a_module_could_not()
    {
        var module = CreateModuleClient();
        var host = CreateHostClient();

        var denied = async () => await module.RegisterServiceAsync("Reserved/service", (name, payload, context) => default);
        await denied.Should().ThrowAsync<MessageRouterException>();

        await host.RegisterServiceAsync("Reserved/service", (name, payload, context) => default);
    }

    [Fact]
    public async Task A_module_can_register_a_service_that_is_exempted_or_not_reserved()
    {
        var module = CreateModuleClient();

        await module.RegisterServiceAsync("Reserved/instance/module-1", (name, payload, context) => default);
        await module.RegisterServiceAsync("Unreserved/service", (name, payload, context) => default);
    }

    [Fact]
    public async Task A_module_can_invoke_a_service_that_the_host_registered_in_the_reserved_namespace()
    {
        var host = CreateHostClient();
        var module = CreateModuleClient();
        await host.RegisterServiceAsync(
            "Reserved/service",
            (name, payload, context) => new ValueTask<IMessageBuffer?>(MessageBuffer.Create("response")));

        var response = await module.InvokeAsync("Reserved/service", MessageBuffer.Create("request"));

        response!.GetString().Should().Be("response");
    }

    [Fact]
    public async Task A_module_cannot_publish_to_a_reserved_topic_but_the_host_can()
    {
        var host = CreateHostClient();
        var subscriber = CreateModuleClient();
        var module = CreateModuleClient();
        var received = new List<string?>();
        await subscriber.SubscribeAsync(
            "Reserved/events/changed",
            message =>
            {
                received.Add(message.GetString());

                return default;
            });

        var forge = async () => await module.PublishAsync("Reserved/events/changed", MessageBuffer.Create("forged"));
        (await forge.Should().ThrowAsync<MessageRouterException>())
            .Which.Name.Should().Be(MessageRouterErrors.AuthorizationFailed);

        await host.PublishAsync("Reserved/events/changed", MessageBuffer.Create("genuine"));
        await WaitUntilAsync(() => received.Count > 0);

        received.Should().Equal("genuine");
    }

    private readonly Uri _webSocketUri = new("ws://localhost:7099/ws");
    private IHost _host = null!;
    private readonly List<IMessageRouter> _clients = new();

    private IMessageRouter CreateModuleClient() =>
        CreateClient(_host.Services.GetRequiredService<IModuleTokenStore>().Issue(Guid.NewGuid(), "test-module"));

    private IMessageRouter CreateHostClient() => _host.Services.GetRequiredService<IMessageRouter>();

    private IMessageRouter CreateClient(string token)
    {
        var services = new ServiceCollection()
            .AddMessageRouter(
                mr => mr
                    .UseWebSocket(new MessageRouterWebSocketOptions {Uri = _webSocketUri})
                    .UseAccessToken(token))
            .BuildServiceProvider();

        var client = services.GetRequiredService<IMessageRouter>();
        _clients.Add(client);

        return client;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);

        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Timed out waiting for the condition.");
            }

            await Task.Delay(20);
        }
    }
}
