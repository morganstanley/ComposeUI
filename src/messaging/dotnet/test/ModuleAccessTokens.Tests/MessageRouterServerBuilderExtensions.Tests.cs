/*
* Morgan Stanley makes this available to you under the Apache License,
* Version 2.0 (the "License"). You may obtain a copy of the License at
*
*      http://www.apache.org/licenses/LICENSE-2.0.
*
* See the NOTICE file distributed with this work for additional information
* regarding copyright ownership. Unless required by applicable law or agreed
* to in writing, software distributed under the License is distributed on an
* "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express
* or implied. See the License for the specific language governing permissions
* and limitations under the License.
*/

using System.Reactive.Subjects;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using MorganStanley.ComposeUI.Messaging.Abstractions;
using MorganStanley.ComposeUI.ModuleLoader;

namespace MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;

public class MessageRouterServerBuilderExtensionsTests
{
    [Fact]
    public void UseModuleAccessTokens_returns_the_builder()
    {
        var builder = new MessageRouterServerBuilder(new ServiceCollection());

        builder.UseModuleAccessTokens().Should().BeSameAs(builder);
    }

    [Fact]
    public async Task UseModuleAccessTokens_registers_an_authenticator_that_accepts_the_tokens_of_the_store()
    {
        await using var serviceProvider = CreateServices().BuildServiceProvider();

        var tokenStore = serviceProvider.GetRequiredService<IModuleTokenStore>();
        var authenticator = serviceProvider.GetRequiredService<IClientAuthenticator>();
        var principal = await authenticator.Authenticate("client-1", tokenStore.Issue(Guid.NewGuid(), "module-a"));

        principal.Identity!.Name.Should().Be("module-a");
    }

    [Fact]
    public async Task UseModuleAccessTokens_registers_the_host_token_of_the_store()
    {
        await using var serviceProvider = CreateServices().BuildServiceProvider();

        var hostToken = serviceProvider.GetRequiredService<IHostAccessTokenProvider>().HostAccessToken;
        var authenticator = serviceProvider.GetRequiredService<IClientAuthenticator>();
        var principal = await authenticator.Authenticate("client-1", hostToken);

        principal.Identity!.Name.Should().Be(MessageRouterClaimTypes.HostName);
    }

    [Fact]
    public async Task UseModuleAccessTokens_uses_the_same_store_everywhere()
    {
        await using var serviceProvider = CreateServices().BuildServiceProvider();

        var tokenStore = serviceProvider.GetRequiredService<IModuleTokenStore>();
        var token = tokenStore.Issue(Guid.NewGuid(), "module-a");

        serviceProvider.GetRequiredService<IModuleTokenStore>().Should().BeSameAs(tokenStore);
        var authenticator = serviceProvider.GetRequiredService<IClientAuthenticator>();
        (await authenticator.Authenticate("client-1", token)).Identity!.Name.Should().Be("module-a");
    }

    [Fact]
    public async Task UseModuleAccessTokens_registers_the_revocation_service()
    {
        var services = CreateServices();
        var lifetimeEvents = new Subject<LifetimeEvent>();
        var moduleLoader = new Mock<IModuleLoader>();
        moduleLoader.SetupGet(_ => _.LifetimeEvents).Returns(lifetimeEvents);
        services.AddSingleton(moduleLoader.Object);
        await using var serviceProvider = services.BuildServiceProvider();
        var tokenStore = serviceProvider.GetRequiredService<IModuleTokenStore>();

        // Resolving the hosted services is what the host does before it starts them.
        var hostedServices = serviceProvider.GetServices<IHostedService>().ToList();

        hostedServices.Should().ContainSingle();
        var instanceId = Guid.NewGuid();
        var token = tokenStore.Issue(instanceId, "module-a");
        lifetimeEvents.OnNext(new LifetimeEvent.Stopped(CreateInstance(instanceId)));
        tokenStore.TryValidate(token, out _).Should().BeFalse();
    }

    [Fact]
    public async Task UseModuleAccessTokens_registers_the_startup_action()
    {
        await using var serviceProvider = CreateServices().BuildServiceProvider();

        serviceProvider.GetServices<IStartupAction>().Should().ContainSingle();
    }

    [Fact]
    public async Task Calling_UseModuleAccessTokens_twice_does_not_register_anything_twice()
    {
        var services = new ServiceCollection();
        var builder = new MessageRouterServerBuilder(services);

        builder.UseModuleAccessTokens().UseModuleAccessTokens();

        await using var serviceProvider = services.BuildServiceProvider();
        serviceProvider.GetServices<IStartupAction>().Should().ContainSingle();
        serviceProvider.GetRequiredService<IModuleTokenStore>()
            .Should().BeSameAs(serviceProvider.GetRequiredService<IModuleTokenStore>());
    }

    [Fact]
    public async Task The_in_process_client_connects_as_the_host_without_any_token_configuration()
    {
        var services = new ServiceCollection();
        services.AddMessageRouterServer(mr => mr.UseModuleAccessTokens());
        services.AddMessageRouter(mr => mr.UseServer());
        await using var serviceProvider = services.BuildServiceProvider();
        var messageRouter = serviceProvider.GetRequiredService<IMessageRouter>();

        var connect = async () => await messageRouter.ConnectAsync();

        await connect.Should().NotThrowAsync();
        await messageRouter.DisposeAsync();
    }

    [Fact]
    public async Task An_in_process_client_with_an_explicit_invalid_token_is_rejected()
    {
        var services = new ServiceCollection();
        services.AddMessageRouterServer(mr => mr.UseModuleAccessTokens());
        services.AddMessageRouter(mr => mr.UseServer().UseAccessToken("not-a-valid-token"));
        await using var serviceProvider = services.BuildServiceProvider();
        var messageRouter = serviceProvider.GetRequiredService<IMessageRouter>();

        var connect = async () => await messageRouter.ConnectAsync();

        await connect.Should().ThrowAsync<Exception>();
    }

    private static ServiceCollection CreateServices()
    {
        var services = new ServiceCollection();
        services.AddMessageRouterServer(mr => mr.UseModuleAccessTokens());

        return services;
    }

    private static IModuleInstance CreateInstance(Guid instanceId)
    {
        var instance = new Mock<IModuleInstance>();
        instance.SetupGet(_ => _.InstanceId).Returns(instanceId);
        return instance.Object;
    }
}
