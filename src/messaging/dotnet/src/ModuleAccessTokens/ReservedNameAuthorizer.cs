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

namespace MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;

/// <summary>
/// Keeps some service and topic names for the host: clients that are not the host cannot register, invoke,
/// publish or subscribe on the names that a <see cref="ReservedNameRule"/> reserves.
/// </summary>
/// <remarks>
/// The rules are checked in order and the first rule that matches decides. A request that no rule matches is allowed,
/// so the Message Router stays a public pub/sub bus for every name that is not reserved.
/// The host is the client that <see cref="MessageRouterClaimTypes.IdentityType"/> identifies as
/// <see cref="MessageRouterClaimTypes.IdentityTypes.Host"/>.
/// </remarks>
public sealed class ReservedNameAuthorizer : IRequestAuthorizer
{
    /// <summary>
    /// Creates a new instance of <see cref="ReservedNameAuthorizer"/>.
    /// </summary>
    /// <param name="rules">The rules, in the order in which they are checked.</param>
    public ReservedNameAuthorizer(IEnumerable<ReservedNameRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        _rules = rules.ToArray();
    }

    /// <inheritdoc/>
    public ValueTask<bool> IsAllowed(ClaimsPrincipal principal, RequestOperation operation, string name)
    {
        foreach (var rule in _rules)
        {
            if (rule.Matches(operation, name))
            {
                return new ValueTask<bool>(!rule.IsReserved || IsHost(principal));
            }
        }

        return new ValueTask<bool>(true);
    }

    private readonly ReservedNameRule[] _rules;

    private static bool IsHost(ClaimsPrincipal principal) =>
        principal.FindFirst(MessageRouterClaimTypes.IdentityType)?.Value == MessageRouterClaimTypes.IdentityTypes.Host;
}
