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
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using MorganStanley.ComposeUI.Fdc3.DesktopAgent.Shared;
using MorganStanley.ComposeUI.Messaging;
using MorganStanley.ComposeUI.Messaging.Abstractions;
using MorganStanley.ComposeUI.Messaging.Client.WebSocket;
using MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;
using MorganStanley.ComposeUI.ModuleLoader;

namespace MorganStanley.ComposeUI.Shell.Messaging;

/// <summary>
/// Sets up the message router the way the shell does: the server enforces the reserved names, the shell's own
/// in-process client connects as the host, and the modules connect over WebSocket with their own tokens.
/// </summary>
public class ReservedMessageRouterNamesEndToEndTests : IAsyncLifetime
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
                    services.AddMessageRouterServer(
                        mr => mr
                            .UseWebSockets(
                                opt =>
                                {
                                    opt.RootPath = _webSocketUri.AbsolutePath;
                                    opt.Port = _webSocketUri.Port;
                                })
                            .UseModuleAccessTokens()
                            .UseRequestAuthorizer(new ReservedNameAuthorizer(ReservedMessageRouterNames.Rules)));
                    services.AddMessageRouter(mr => mr.UseServer());
                })
            .Build();

        await _host.StartAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var client in _moduleClients)
        {
            await client.DisposeAsync();
        }

        await _host.StopAsync();
        _host.Dispose();
    }

    [Fact]
    public async Task The_shell_can_register_the_services_of_the_desktop_agent_and_the_resolver_ui()
    {
        var shell = _host.Services.GetRequiredService<IMessageRouter>();

        await shell.RegisterServiceAsync(Fdc3Topic.ResolverUI, (name, payload, context) => default);
        await shell.RegisterServiceAsync("ComposeUI/fdc3/v2.0/raiseIntent", (name, payload, context) => default);
    }

    [Fact]
    public async Task A_module_cannot_register_a_service_of_the_shell()
    {
        var module = CreateModuleClient();

        foreach (var name in new[] {Fdc3Topic.ResolverUI, "ComposeUI/fdc3/v2.0/raiseIntent"})
        {
            var register = async () => await module.RegisterServiceAsync(name, (_, _, _) => default);

            (await register.Should().ThrowAsync<MessageRouterException>(name))
                .Which.Name.Should().Be(MessageRouterErrors.AuthorizationFailed);
        }
    }

    [Fact]
    public async Task A_module_can_register_the_channel_selector_services_of_its_fdc3_client()
    {
        var module = CreateModuleClient();

        await module.RegisterServiceAsync(
            Fdc3Topic.NotifyUserChannelChanged("instance-1"),
            (name, payload, context) => default);
        await module.RegisterServiceAsync(
            Fdc3Topic.NotifyUserChannelChangedViaUserInteraction("instance-1"),
            (name, payload, context) => default);
    }

    [Fact]
    public async Task A_module_cannot_forge_the_resolution_of_a_raised_intent()
    {
        var module = CreateModuleClient();

        var forge = async () => await module.PublishAsync(
            "ComposeUI/fdc3/v2.0/raiseIntent/intent-1/instance-1",
            MessageBuffer.Create("forged"));

        (await forge.Should().ThrowAsync<MessageRouterException>())
            .Which.Name.Should().Be(MessageRouterErrors.AuthorizationFailed);
    }

    private readonly Uri _webSocketUri = new("ws://localhost:7100/ws");
    private IHost _host = null!;
    private readonly List<IMessageRouter> _moduleClients = new();

    private IMessageRouter CreateModuleClient()
    {
        var services = new ServiceCollection()
            .AddMessageRouter(
                mr => mr
                    .UseWebSocket(new MessageRouterWebSocketOptions {Uri = _webSocketUri})
                    .UseAccessToken(_host.Services.GetRequiredService<IModuleTokenStore>().Issue(Guid.NewGuid(), "test-module")))
            .BuildServiceProvider();

        var client = services.GetRequiredService<IMessageRouter>();
        _moduleClients.Add(client);

        return client;
    }
}
