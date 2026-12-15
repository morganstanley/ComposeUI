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

namespace MorganStanley.ComposeUI.Messaging.Server;

/// <summary>
/// Decides whether a connected client may register a service, invoke a service, publish to a topic
/// or subscribe to a topic.
/// </summary>
/// <remarks>
/// The Message Router is a public pub/sub bus: without an authorizer every connected client may use any
/// service or topic name. Register an authorizer to keep some names for the host.
/// The authorizer decides by the identity that the <see cref="IClientAuthenticator"/> gave the client; without an
/// authenticator every client has an empty identity.
/// A denied request fails with <see cref="MessageRouterErrors.AuthorizationFailed"/>.
/// An exception thrown by the authorizer also fails the request, so a faulty authorizer denies access.
/// </remarks>
public interface IRequestAuthorizer
{
    /// <summary>
    /// Checks whether a client may perform a request.
    /// </summary>
    /// <param name="principal">
    /// The identity of the client, as established by the <see cref="IClientAuthenticator"/>.
    /// </param>
    /// <param name="operation">The requested operation. This is always a single operation, never a combination.</param>
    /// <param name="name">The service endpoint (register, invoke) or the topic (publish, subscribe).</param>
    /// <returns><c>true</c> if the request is allowed.</returns>
    ValueTask<bool> IsAllowed(ClaimsPrincipal principal, RequestOperation operation, string name);
}
