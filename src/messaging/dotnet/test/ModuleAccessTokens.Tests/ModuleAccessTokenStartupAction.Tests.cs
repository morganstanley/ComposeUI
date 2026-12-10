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

using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MorganStanley.ComposeUI.Messaging.Server.WebSocket;
using MorganStanley.ComposeUI.ModuleLoader;

namespace MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;

public class ModuleAccessTokenStartupActionTests
{
    private readonly IModuleTokenStore _store;
    private readonly IHostAccessTokenProvider _hostTokenProvider;
    private readonly Mock<IMessageRouterWebSocketServer> _webSocketServer = new();
    private readonly IStartupAction _action;

    public ModuleAccessTokenStartupActionTests()
    {
        _webSocketServer.SetupGet(_ => _.WebSocketUrl).Returns(new Uri("ws://localhost:1234/"));

        var services = new ServiceCollection();
        services.AddMessageRouterServer(mr => mr.UseModuleAccessTokens());
        services.AddSingleton(_webSocketServer.Object);
        var serviceProvider = services.BuildServiceProvider();
        _store = serviceProvider.GetRequiredService<IModuleTokenStore>();
        _hostTokenProvider = serviceProvider.GetRequiredService<IHostAccessTokenProvider>();
        _action = serviceProvider.GetServices<IStartupAction>().Single();
    }

    [Fact]
    public async Task A_web_module_receives_the_token_issued_to_its_instance()
    {
        var instanceId = Guid.NewGuid();
        var context = CreateContext(instanceId, "module-a", ModuleType.Web);

        await _action.InvokeAsync(context, () => Task.CompletedTask);

        var script = await GetWebScript(context);
        _store.TryValidate(ExtractWebToken(script), out var identity).Should().BeTrue();
        identity.Should().Be(new ModuleIdentity(instanceId, "module-a"));
        script.Should().Contain("ws://localhost:1234/");
    }

    [Fact]
    public async Task The_WebSocket_url_is_escaped_in_the_script()
    {
        // Uri.ToString() would turn %22 back into a quote and break out of the JavaScript string
        _webSocketServer.SetupGet(_ => _.WebSocketUrl).Returns(new Uri("ws://localhost:1234/a%22b"));
        var context = CreateContext(Guid.NewGuid(), "module-a", ModuleType.Web);

        await _action.InvokeAsync(context, () => Task.CompletedTask);

        (await GetWebScript(context)).Should().Contain("url: \"ws://localhost:1234/a%22b\"");
    }

    [Fact]
    public async Task Web_modules_receive_different_tokens_and_never_the_host_token()
    {
        var contextA = CreateContext(Guid.NewGuid(), "module-a", ModuleType.Web);
        var contextB = CreateContext(Guid.NewGuid(), "module-b", ModuleType.Web);

        await _action.InvokeAsync(contextA, () => Task.CompletedTask);
        await _action.InvokeAsync(contextB, () => Task.CompletedTask);

        var scriptA = await GetWebScript(contextA);
        ExtractWebToken(scriptA).Should().NotBe(ExtractWebToken(await GetWebScript(contextB)));
        scriptA.Should().NotContain(_hostTokenProvider.HostAccessToken);
    }

    [Fact]
    public async Task A_native_module_receives_the_token_issued_to_its_instance()
    {
        var instanceId = Guid.NewGuid();
        var context = CreateContext(instanceId, "module-a", ModuleType.Native);

        await _action.InvokeAsync(context, () => Task.CompletedTask);

        var variables = GetNativeVariables(context);
        _store.TryValidate(variables[EnvironmentVariableNames.AccessToken], out var identity).Should().BeTrue();
        identity.Should().Be(new ModuleIdentity(instanceId, "module-a"));
        variables[Client.WebSocket.WebSocketEnvironmentVariableNames.Uri].Should().Be("ws://localhost:1234/");
    }

    [Fact]
    public async Task Native_modules_receive_different_tokens_and_never_the_host_token()
    {
        var contextA = CreateContext(Guid.NewGuid(), "module-a", ModuleType.Native);
        var contextB = CreateContext(Guid.NewGuid(), "module-b", ModuleType.Native);

        await _action.InvokeAsync(contextA, () => Task.CompletedTask);
        await _action.InvokeAsync(contextB, () => Task.CompletedTask);

        var tokenA = GetNativeVariables(contextA)[EnvironmentVariableNames.AccessToken];
        tokenA.Should().NotBe(GetNativeVariables(contextB)[EnvironmentVariableNames.AccessToken]);
        tokenA.Should().NotBe(_hostTokenProvider.HostAccessToken);
    }

    [Fact]
    public async Task Other_module_types_are_left_alone()
    {
        var context = CreateContext(Guid.NewGuid(), "module-a", "other");

        await _action.InvokeAsync(context, () => Task.CompletedTask);

        context.GetProperties<WebStartupProperties>().Should().BeEmpty();
        context.GetProperties<EnvironmentVariables>().Should().BeEmpty();
    }

    [Fact]
    public async Task Nothing_is_issued_when_the_server_has_no_WebSocket_endpoint()
    {
        var services = new ServiceCollection();
        services.AddMessageRouterServer(mr => mr.UseModuleAccessTokens());
        var action = services.BuildServiceProvider().GetServices<IStartupAction>().Single();
        var webContext = CreateContext(Guid.NewGuid(), "web-module", ModuleType.Web);
        var nativeContext = CreateContext(Guid.NewGuid(), "native-module", ModuleType.Native);

        await action.InvokeAsync(webContext, () => Task.CompletedTask);
        await action.InvokeAsync(nativeContext, () => Task.CompletedTask);

        webContext.GetProperties<WebStartupProperties>().Should().BeEmpty();
        nativeContext.GetProperties<EnvironmentVariables>().Should().BeEmpty();
    }

    [Fact]
    public async Task The_next_action_is_always_invoked()
    {
        var nextInvoked = false;

        await _action.InvokeAsync(
            CreateContext(Guid.NewGuid(), "module-a", ModuleType.Web),
            () =>
            {
                nextInvoked = true;
                return Task.CompletedTask;
            });

        nextInvoked.Should().BeTrue();
    }

    private static StartupContext CreateContext(Guid instanceId, string moduleId, string moduleType)
    {
        var manifest = new Mock<IModuleManifest>();
        manifest.SetupGet(_ => _.Id).Returns(moduleId);
        manifest.SetupGet(_ => _.ModuleType).Returns(moduleType);

        var instance = new Mock<IModuleInstance>();
        instance.SetupGet(_ => _.InstanceId).Returns(instanceId);
        instance.SetupGet(_ => _.Manifest).Returns(manifest.Object);

        return new StartupContext(new StartRequest(moduleId), instance.Object);
    }

    private static async Task<string> GetWebScript(StartupContext context)
    {
        var provider = context.GetProperties<WebStartupProperties>().Single().ScriptProviders.Single();

        return await provider(context.ModuleInstance);
    }

    private static string ExtractWebToken(string script)
    {
        var match = Regex.Match(script, "accessToken: \"([^\"]+)\"");
        match.Success.Should().BeTrue();

        return match.Groups[1].Value;
    }

    private static Dictionary<string, string> GetNativeVariables(StartupContext context)
    {
        return context.GetProperties<EnvironmentVariables>().Single().Variables.ToDictionary(v => v.Key, v => v.Value);
    }
}
