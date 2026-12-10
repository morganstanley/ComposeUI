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
using MorganStanley.ComposeUI.Messaging.Client.WebSocket;
using MorganStanley.ComposeUI.Messaging.Server.WebSocket;
using MorganStanley.ComposeUI.ModuleLoader;

namespace MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;

/// <summary>
/// Issues a message router access token to the module instance that is being started,
/// and passes it to the module together with the URL of the message router's WebSocket server.
/// </summary>
/// <remarks>
/// Native modules receive them as environment variables, web modules as <c>window.composeui.messageRouterConfig</c>.
/// Nothing is issued if the message router server doesn't listen on WebSockets, because the module has no way to connect.
/// </remarks>
internal sealed class ModuleAccessTokenStartupAction : IStartupAction
{
    public ModuleAccessTokenStartupAction(
        IModuleTokenStore tokenStore,
        IMessageRouterWebSocketServer? webSocketServer = null)
    {
        _tokenStore = tokenStore;
        _webSocketServer = webSocketServer;
    }

    public Task InvokeAsync(StartupContext startupContext, Func<Task> next)
    {
        var manifest = startupContext.ModuleInstance.Manifest;

        if (manifest.ModuleType is ModuleType.Web or ModuleType.Native)
        {
            if (_webSocketServer != null)
            {
                if (manifest.ModuleType == ModuleType.Web)
                {
                    ConfigureWebModule(startupContext, _webSocketServer);
                }
                else
                {
                    ConfigureNativeModule(startupContext, _webSocketServer);
                }
            }
        }

        return next();
    }

    private string IssueToken(StartupContext startupContext)
    {
        return _tokenStore.Issue(
            startupContext.ModuleInstance.InstanceId,
            startupContext.ModuleInstance.Manifest.Id);
    }

    private void ConfigureWebModule(StartupContext startupContext, IMessageRouterWebSocketServer webSocketServer)
    {
        var accessToken = IssueToken(startupContext);

        startupContext.GetOrAddProperty<WebStartupProperties>().ScriptProviders.Add(
            _ => new ValueTask<string>(
                $$"""
                window.composeui = {
                    ...window.composeui,
                    messageRouterConfig: {
                        accessToken: "{{JsonEncodedText.Encode(accessToken)}}",
                        webSocket: {
                            url: "{{JsonEncodedText.Encode(webSocketServer.WebSocketUrl.AbsoluteUri)}}"
                        }
                    }
                };
                """));
    }

    private void ConfigureNativeModule(StartupContext startupContext, IMessageRouterWebSocketServer webSocketServer)
    {
        startupContext.AddProperty(
            new EnvironmentVariables(
                [
                    new KeyValuePair<string, string>(
                        WebSocketEnvironmentVariableNames.Uri,
                        webSocketServer.WebSocketUrl.AbsoluteUri),
                    new KeyValuePair<string, string>(
                        EnvironmentVariableNames.AccessToken,
                        IssueToken(startupContext))
                ]));
    }

    private readonly IModuleTokenStore _tokenStore;
    private readonly IMessageRouterWebSocketServer? _webSocketServer;
}
