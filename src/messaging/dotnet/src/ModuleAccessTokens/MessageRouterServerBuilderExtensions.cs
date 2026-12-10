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

using Microsoft.Extensions.DependencyInjection.Extensions;
using MorganStanley.ComposeUI.Messaging.Server;
using MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;
using MorganStanley.ComposeUI.ModuleLoader;

namespace Microsoft.Extensions.DependencyInjection;

public static class MessageRouterServerBuilderExtensions
{
    /// <summary>
    /// Gives each module instance its own message router access token, and tells the message router server
    /// which module instance a connecting client is. This registers:
    /// <list type="bullet">
    /// <item>an <see cref="IModuleTokenStore"/> that issues, validates and revokes the tokens,</item>
    /// <item>an <see cref="IClientAuthenticator"/> that turns a token into the identity of a client,</item>
    /// <item>a hosted service that revokes the token of a module instance when the module stops,</item>
    /// <item>a startup action that issues a token to each module instance and passes it to the module together with
    /// the URL of the message router's WebSocket server (see <c>UseWebSockets</c>),</item>
    /// <item>an <see cref="IHostAccessTokenProvider"/> that lets the host's own in-process message router client
    /// (see <c>UseServer</c>) connect without any further configuration.</item>
    /// </list>
    /// An <see cref="ModuleLoader.IModuleLoader"/> must be registered for the revocation to work.
    /// </summary>
    /// <param name="builder">The message router server builder.</param>
    /// <returns>The builder.</returns>
    public static MessageRouterServerBuilder UseModuleAccessTokens(this MessageRouterServerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.ServiceCollection;

        services.TryAddSingleton<ModuleTokenStore>();
        services.TryAddSingleton<IModuleTokenStore>(provider => provider.GetRequiredService<ModuleTokenStore>());
        services.TryAddSingleton<IHostAccessTokenProvider>(provider => provider.GetRequiredService<ModuleTokenStore>());
        services.AddHostedService<ModuleTokenRevocationService>();
        services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupAction, ModuleAccessTokenStartupAction>());

        return builder.UseClientAuthenticator(
            provider => new ModuleTokenClientAuthenticator(provider.GetRequiredService<ModuleTokenStore>()));
    }
}
