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

using System.Security.Claims;
using FluentAssertions;

namespace MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens;

public class ReservedNameAuthorizerTests
{
    [Fact]
    public async Task The_host_may_use_a_reserved_name()
    {
        var authorizer = Authorizer(ReservedNameRule.Reserve(RequestOperation.RegisterService, "reserved/"));

        (await authorizer.IsAllowed(Host(), RequestOperation.RegisterService, "reserved/service")).Should().BeTrue();
    }

    [Fact]
    public async Task A_module_may_not_use_a_reserved_name()
    {
        var authorizer = Authorizer(ReservedNameRule.Reserve(RequestOperation.RegisterService, "reserved/"));

        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "reserved/service")).Should().BeFalse();
    }

    [Fact]
    public async Task A_client_without_an_identity_may_not_use_a_reserved_name()
    {
        var authorizer = Authorizer(ReservedNameRule.Reserve(RequestOperation.RegisterService, "reserved/"));

        (await authorizer.IsAllowed(new ClaimsPrincipal(new ClaimsIdentity()), RequestOperation.RegisterService, "reserved/service"))
            .Should().BeFalse();
    }

    [Fact]
    public async Task A_module_may_use_a_name_that_is_not_reserved()
    {
        var authorizer = Authorizer(ReservedNameRule.Reserve(RequestOperation.RegisterService, "reserved/"));

        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "open/service")).Should().BeTrue();
    }

    [Fact]
    public async Task Without_rules_everything_is_allowed()
    {
        var authorizer = Authorizer();

        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "reserved/service")).Should().BeTrue();
    }

    [Fact]
    public async Task A_rule_applies_only_to_its_operations()
    {
        var authorizer = Authorizer(ReservedNameRule.Reserve(RequestOperation.Publish, "reserved/"));

        (await authorizer.IsAllowed(Module(), RequestOperation.Publish, "reserved/topic")).Should().BeFalse();
        (await authorizer.IsAllowed(Module(), RequestOperation.Subscribe, "reserved/topic")).Should().BeTrue();
        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "reserved/topic")).Should().BeTrue();
        (await authorizer.IsAllowed(Module(), RequestOperation.Invoke, "reserved/topic")).Should().BeTrue();
    }

    [Fact]
    public async Task A_rule_can_apply_to_several_operations()
    {
        var authorizer = Authorizer(
            ReservedNameRule.Reserve(RequestOperation.RegisterService | RequestOperation.Publish, "reserved/"));

        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "reserved/x")).Should().BeFalse();
        (await authorizer.IsAllowed(Module(), RequestOperation.Publish, "reserved/x")).Should().BeFalse();
        (await authorizer.IsAllowed(Module(), RequestOperation.Subscribe, "reserved/x")).Should().BeTrue();
    }

    [Fact]
    public async Task An_exemption_before_a_reservation_lets_the_modules_use_the_exempted_names()
    {
        var authorizer = Authorizer(
            ReservedNameRule.Allow(RequestOperation.RegisterService, "reserved/open/"),
            ReservedNameRule.Reserve(RequestOperation.RegisterService, "reserved/"));

        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "reserved/open/service")).Should().BeTrue();
        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "reserved/other")).Should().BeFalse();
    }

    [Fact]
    public async Task The_first_matching_rule_decides()
    {
        var authorizer = Authorizer(
            ReservedNameRule.Reserve(RequestOperation.RegisterService, "reserved/"),
            ReservedNameRule.Allow(RequestOperation.RegisterService, "reserved/open/"));

        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "reserved/open/service")).Should().BeFalse();
    }

    [Fact]
    public async Task A_prefix_ending_with_a_slash_matches_the_names_below_it_and_the_prefix_itself_but_not_the_path_without_the_slash()
    {
        var authorizer = Authorizer(ReservedNameRule.Reserve(RequestOperation.Publish, "root/raiseIntent/"));

        (await authorizer.IsAllowed(Module(), RequestOperation.Publish, "root/raiseIntent/intent/instance")).Should().BeFalse();
        (await authorizer.IsAllowed(Module(), RequestOperation.Publish, "root/raiseIntent")).Should().BeTrue();
        (await authorizer.IsAllowed(Module(), RequestOperation.Publish, "root/raiseIntent/")).Should().BeFalse();
        (await authorizer.IsAllowed(Module(), RequestOperation.Publish, "root/raiseIntentForContext")).Should().BeTrue();
    }

    [Fact]
    public async Task A_suffix_must_match_the_end_of_the_name()
    {
        var authorizer = Authorizer(
            ReservedNameRule.Reserve(RequestOperation.RegisterService, "root/channels/", "/handlers"));

        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "root/channels/a/handlers")).Should().BeFalse();
        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "root/channels/a/events")).Should().BeTrue();
        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "root/channels/a/handlers/more")).Should().BeTrue();
    }

    [Fact]
    public async Task The_prefix_and_the_suffix_must_not_overlap()
    {
        var authorizer = Authorizer(
            ReservedNameRule.Reserve(RequestOperation.RegisterService, "root/channels/", "/handlers"));

        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "root/channels/handlers")).Should().BeTrue();
    }

    [Fact]
    public async Task Names_are_compared_case_sensitively()
    {
        var authorizer = Authorizer(ReservedNameRule.Reserve(RequestOperation.RegisterService, "Reserved/"));

        (await authorizer.IsAllowed(Module(), RequestOperation.RegisterService, "reserved/service")).Should().BeTrue();
    }

    [Fact]
    public void A_rule_must_apply_to_an_operation()
    {
        var create = () => ReservedNameRule.Reserve(RequestOperation.None, "reserved/");

        create.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_rule_must_have_a_prefix(string? prefix)
    {
        var create = () => ReservedNameRule.Reserve(RequestOperation.All, prefix!);

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_rule_must_not_have_an_empty_suffix()
    {
        var create = () => ReservedNameRule.Reserve(RequestOperation.All, "reserved/", "");

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void The_rules_are_required()
    {
        var create = () => new ReservedNameAuthorizer(null!);

        create.Should().Throw<ArgumentNullException>();
    }

    private static ReservedNameAuthorizer Authorizer(params ReservedNameRule[] rules) => new(rules);

    private static ClaimsPrincipal Host() => Principal(MessageRouterClaimTypes.IdentityTypes.Host);

    private static ClaimsPrincipal Module() => Principal(MessageRouterClaimTypes.IdentityTypes.Module);

    private static ClaimsPrincipal Principal(string identityType) =>
        new(
            new ClaimsIdentity(
                new[] {new Claim(MessageRouterClaimTypes.IdentityType, identityType)},
                MessageRouterClaimTypes.AuthenticationType));
}
