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

using MorganStanley.ComposeUI.Messaging.Client.Abstractions;
using MorganStanley.ComposeUI.Messaging.Server;

namespace MorganStanley.ComposeUI.Messaging.Client.Internal;

internal sealed class InProcessConnectionFactory : IConnectionFactory
{
    private readonly IMessageRouterServer _server;
    private readonly IHostAccessTokenProvider? _hostAccessTokenProvider;

    public InProcessConnectionFactory(
        IMessageRouterServer server,
        IHostAccessTokenProvider? hostAccessTokenProvider = null)
    {
        _server = server;
        _hostAccessTokenProvider = hostAccessTokenProvider;
    }

    public IConnection CreateConnection()
    {
        return new InProcessConnection(_server, _hostAccessTokenProvider);
    }
}