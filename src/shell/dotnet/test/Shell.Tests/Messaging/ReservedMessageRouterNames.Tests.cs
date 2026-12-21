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
using FluentAssertions;
using MorganStanley.ComposeUI.Fdc3.DesktopAgent.Shared;
using MorganStanley.ComposeUI.Messaging.Server;
using MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;

namespace MorganStanley.ComposeUI.Shell.Messaging;

public class ReservedMessageRouterNamesTests
{
    // The services that the FDC3 desktop agent and the resolver UI register in the shell.
    [Theory]
    [InlineData("ComposeUI/fdc3/v2.0/findChannel")]
    [InlineData("ComposeUI/fdc3/v2.0/findIntent")]
    [InlineData("ComposeUI/fdc3/v2.0/findIntentsByContext")]
    [InlineData("ComposeUI/fdc3/v2.0/raiseIntent")]
    [InlineData("ComposeUI/fdc3/v2.0/raiseIntentForContext")]
    [InlineData("ComposeUI/fdc3/v2.0/getIntentResult")]
    [InlineData("ComposeUI/fdc3/v2.0/sendIntentResult")]
    [InlineData("ComposeUI/fdc3/v2.0/addIntentListener")]
    [InlineData("ComposeUI/fdc3/v2.0/createPrivateChannel")]
    [InlineData("ComposeUI/fdc3/v2.0/createAppChannel")]
    [InlineData("ComposeUI/fdc3/v2.0/getUserChannels")]
    [InlineData("ComposeUI/fdc3/v2.0/joinUserChannel")]
    [InlineData("ComposeUI/fdc3/v2.0/joinPrivateChannel")]
    [InlineData("ComposeUI/fdc3/v2.0/getInfo")]
    [InlineData("ComposeUI/fdc3/v2.0/findInstances")]
    [InlineData("ComposeUI/fdc3/v2.0/getAppMetadata")]
    [InlineData("ComposeUI/fdc3/v2.0/addContextListener")]
    [InlineData("ComposeUI/fdc3/v2.0/removeContextListener")]
    [InlineData("ComposeUI/fdc3/v2.0/open")]
    [InlineData("ComposeUI/fdc3/v2.0/getOpenedAppContext")]
    [InlineData("ComposeUI/fdc3/v2.0/userChannels/channel-1/getCurrentContext")]
    [InlineData("ComposeUI/fdc3/v2.0/appChannels/channel-1/getCurrentContext")]
    [InlineData("ComposeUI/fdc3/v2.0/privateChannels/channel-1/getCurrentContext")]
    public async Task A_module_cannot_register_a_service_of_the_shell(string name)
    {
        (await IsAllowed(Module(), RequestOperation.RegisterService, name)).Should().BeFalse();
        (await IsAllowed(Host(), RequestOperation.RegisterService, name)).Should().BeTrue();
    }

    [Fact]
    public async Task A_module_cannot_register_the_resolver_ui_services()
    {
        foreach (var name in new[] {Fdc3Topic.ResolverUI, Fdc3Topic.LegacyResolverUI, Fdc3Topic.ResolverUIIntent})
        {
            (await IsAllowed(Module(), RequestOperation.RegisterService, name)).Should().BeFalse(name);
            (await IsAllowed(Host(), RequestOperation.RegisterService, name)).Should().BeTrue(name);
        }
    }

    // The FDC3 clients that run inside the modules register these services.
    [Theory]
    [InlineData("ComposeUI/fdc3/v2.0/channelSelector/UI/instance-1")]
    [InlineData("ComposeUI/fdc3/v2.0/channelSelector/API/instance-1")]
    [InlineData("ComposeUI/fdc3/v2.0/privateChannels/channel-1/creator/getContextHandlers")]
    [InlineData("ComposeUI/fdc3/v2.0/privateChannels/channel-1/listener/getContextHandlers")]
    [InlineData("MyApp/service")]
    [InlineData("composeui/service")]
    [InlineData("Diagnostics")]
    public async Task A_module_can_register_the_services_that_it_owns(string name)
    {
        (await IsAllowed(Module(), RequestOperation.RegisterService, name)).Should().BeTrue();
    }

    // Only the desktop agent tells an intent listener that its intent was raised.
    [Fact]
    public async Task A_module_cannot_publish_the_resolution_of_a_raised_intent()
    {
        const string name = "ComposeUI/fdc3/v2.0/raiseIntent/intent-1/instance-1";

        (await IsAllowed(Module(), RequestOperation.Publish, name)).Should().BeFalse();
        (await IsAllowed(Host(), RequestOperation.Publish, name)).Should().BeTrue();
    }

    [Theory]
    [InlineData(RequestOperation.Invoke, "ComposeUI/fdc3/v2.0/raiseIntent")]
    [InlineData(RequestOperation.Invoke, "ComposeUI/fdc3/v2.0/getInfo")]
    [InlineData(RequestOperation.Publish, "ComposeUI/fdc3/v2.0/userChannels/channel-1/broadcast")]
    [InlineData(RequestOperation.Subscribe, "ComposeUI/fdc3/v2.0/userChannels/channel-1/broadcast")]
    [InlineData(RequestOperation.Subscribe, "ComposeUI/fdc3/v2.0/raiseIntent/intent-1/instance-1")]
    [InlineData(RequestOperation.Publish, "ComposeUI/fdc3/v2.0/privateChannels/channel-1/events")]
    public async Task A_module_can_still_invoke_publish_and_subscribe_on_the_names_that_the_fdc3_clients_use(
        RequestOperation operation,
        string name)
    {
        (await IsAllowed(Module(), operation, name)).Should().BeTrue();
    }

    private static ValueTask<bool> IsAllowed(ClaimsPrincipal principal, RequestOperation operation, string name) =>
        new ReservedNameAuthorizer(ReservedMessageRouterNames.Rules).IsAllowed(principal, operation, name);

    private static ClaimsPrincipal Host() => Principal(MessageRouterClaimTypes.IdentityTypes.Host);

    private static ClaimsPrincipal Module() => Principal(MessageRouterClaimTypes.IdentityTypes.Module);

    private static ClaimsPrincipal Principal(string identityType) =>
        new(
            new ClaimsIdentity(
                new[] {new Claim(MessageRouterClaimTypes.IdentityType, identityType)},
                MessageRouterClaimTypes.AuthenticationType));
}
