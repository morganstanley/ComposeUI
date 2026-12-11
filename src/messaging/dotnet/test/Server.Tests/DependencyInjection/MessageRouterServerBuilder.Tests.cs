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

using Microsoft.Extensions.DependencyInjection;
using MorganStanley.ComposeUI.Messaging.Server;

namespace MorganStanley.ComposeUI.Messaging.DependencyInjection;

public class MessageRouterServerBuilderTests
{
    [Fact]
    public void UseClientAuthenticator_registers_the_authenticator_instance()
    {
        var authenticator = new Mock<IClientAuthenticator>().Object;
        var services = new ServiceCollection();
        var builder = new MessageRouterServerBuilder(services);

        var result = builder.UseClientAuthenticator(authenticator);

        result.Should().BeSameAs(builder);
        using var serviceProvider = services.BuildServiceProvider();
        serviceProvider.GetRequiredService<IClientAuthenticator>().Should().BeSameAs(authenticator);
    }

    [Fact]
    public void UseClientAuthenticator_registers_the_authenticator_factory()
    {
        var authenticator = new Mock<IClientAuthenticator>().Object;
        var services = new ServiceCollection();
        var builder = new MessageRouterServerBuilder(services);

        var result = builder.UseClientAuthenticator(_ => authenticator);

        result.Should().BeSameAs(builder);
        using var serviceProvider = services.BuildServiceProvider();
        serviceProvider.GetRequiredService<IClientAuthenticator>().Should().BeSameAs(authenticator);
    }

    [Fact]
    public void UseRequestAuthorizer_registers_the_authorizer_instance()
    {
        var authorizer = new Mock<IRequestAuthorizer>().Object;
        var services = new ServiceCollection();
        var builder = new MessageRouterServerBuilder(services);

        var result = builder.UseRequestAuthorizer(authorizer);

        result.Should().BeSameAs(builder);
        using var serviceProvider = services.BuildServiceProvider();
        serviceProvider.GetRequiredService<IRequestAuthorizer>().Should().BeSameAs(authorizer);
    }

    [Fact]
    public void UseRequestAuthorizer_registers_the_authorizer_factory()
    {
        var authorizer = new Mock<IRequestAuthorizer>().Object;
        var services = new ServiceCollection();
        var builder = new MessageRouterServerBuilder(services);

        var result = builder.UseRequestAuthorizer(_ => authorizer);

        result.Should().BeSameAs(builder);
        using var serviceProvider = services.BuildServiceProvider();
        serviceProvider.GetRequiredService<IRequestAuthorizer>().Should().BeSameAs(authorizer);
    }

    [Fact]
    public void UseRequestAuthorizer_rejects_a_missing_authorizer_or_factory()
    {
        var builder = new MessageRouterServerBuilder(new ServiceCollection());

        var withInstance = () => builder.UseRequestAuthorizer((IRequestAuthorizer) null!);
        var withFactory = () => builder.UseRequestAuthorizer((Func<IServiceProvider, IRequestAuthorizer>) null!);

        withInstance.Should().Throw<ArgumentNullException>();
        withFactory.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void The_last_registered_authorizer_wins()
    {
        var first = new Mock<IRequestAuthorizer>().Object;
        var last = new Mock<IRequestAuthorizer>().Object;
        var services = new ServiceCollection();
        services.AddMessageRouterServer(mr => mr.UseRequestAuthorizer(first).UseRequestAuthorizer(last));

        using var serviceProvider = services.BuildServiceProvider();

        serviceProvider.GetRequiredService<MessageRouterServerDependencies>().RequestAuthorizer
            .Should().BeSameAs(last);
    }

    [Fact]
    public void The_server_picks_up_the_registered_authorizer()
    {
        var authorizer = new Mock<IRequestAuthorizer>().Object;
        var services = new ServiceCollection();
        services.AddMessageRouterServer(mr => mr.UseRequestAuthorizer(authorizer));

        using var serviceProvider = services.BuildServiceProvider();

        serviceProvider.GetRequiredService<MessageRouterServerDependencies>().RequestAuthorizer
            .Should().BeSameAs(authorizer);
    }

    [Fact]
    public void The_server_has_no_authorizer_unless_one_is_registered()
    {
        var services = new ServiceCollection();
        services.AddMessageRouterServer(mr => { });

        using var serviceProvider = services.BuildServiceProvider();

        serviceProvider.GetRequiredService<MessageRouterServerDependencies>().RequestAuthorizer.Should().BeNull();
    }
}
