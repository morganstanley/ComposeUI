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

using MorganStanley.ComposeUI.Messaging.Server;

// ReSharper disable once CheckNamespace
namespace Microsoft.Extensions.DependencyInjection;

public sealed class MessageRouterServerBuilder
{
    public MessageRouterServerBuilder(IServiceCollection serviceCollection)
    {
        ServiceCollection = serviceCollection;
    }

    public MessageRouterServerBuilder UseAccessTokenValidator(IAccessTokenValidator validator)
    {
        ServiceCollection.AddSingleton(validator);

        return this;
    }

    public MessageRouterServerBuilder UseAccessTokenValidator(Func<IServiceProvider, IAccessTokenValidator> factory)
    {
        ServiceCollection.AddSingleton(factory);

        return this;
    }

    public MessageRouterServerBuilder UseAccessTokenValidator(AccessTokenValidatorCallback validatorCallback)
    {
        ServiceCollection.AddSingleton<IAccessTokenValidator>(
            new AccessTokenValidator(
                (id, token) =>
                {
                    validatorCallback(id, token);

                    return default;
                }));

        return this;
    }

    public MessageRouterServerBuilder UseAccessTokenValidator(AsyncAccessTokenValidatorCallback validatorCallback)
    {
        ServiceCollection.AddSingleton<IAccessTokenValidator>(new AccessTokenValidator(validatorCallback));

        return this;
    }

    public MessageRouterServerBuilder UseAccessTokenValidator(Func<string, string?, Task> validatorCallback)
    {
        ServiceCollection.AddSingleton<IAccessTokenValidator>(
            new AccessTokenValidator(
                (id, token) => new ValueTask(validatorCallback(id, token))));

        return this;
    }

    /// <summary>
    /// Registers an <see cref="IClientAuthenticator"/> that establishes the identity of connecting clients.
    /// </summary>
    public MessageRouterServerBuilder UseClientAuthenticator(IClientAuthenticator authenticator)
    {
        ServiceCollection.AddSingleton(authenticator);

        return this;
    }

    /// <summary>
    /// Registers an <see cref="IClientAuthenticator"/> that establishes the identity of connecting clients.
    /// </summary>
    public MessageRouterServerBuilder UseClientAuthenticator(Func<IServiceProvider, IClientAuthenticator> factory)
    {
        ServiceCollection.AddSingleton(factory);

        return this;
    }

    /// <summary>
    /// Registers an <see cref="IRequestAuthorizer"/> that decides which clients may use which services and topics.
    /// Without one, every connected client may use any name. The authorizer decides by the identity of the client,
    /// so register an <see cref="IClientAuthenticator"/> as well. If this is called more than once, the last registration wins.
    /// </summary>
    public MessageRouterServerBuilder UseRequestAuthorizer(IRequestAuthorizer authorizer)
    {
        ArgumentNullException.ThrowIfNull(authorizer);

        ServiceCollection.AddSingleton(authorizer);

        return this;
    }

    /// <summary>
    /// Registers an <see cref="IRequestAuthorizer"/> that decides which clients may use which services and topics.
    /// Without one, every connected client may use any name. The authorizer decides by the identity of the client,
    /// so register an <see cref="IClientAuthenticator"/> as well. If this is called more than once, the last registration wins.
    /// </summary>
    public MessageRouterServerBuilder UseRequestAuthorizer(Func<IServiceProvider, IRequestAuthorizer> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        ServiceCollection.AddSingleton(factory);

        return this;
    }

    public IServiceCollection ServiceCollection { get; }
}
