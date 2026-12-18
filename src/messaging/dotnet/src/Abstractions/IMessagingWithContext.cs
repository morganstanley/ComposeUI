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

namespace MorganStanley.ComposeUI.Messaging.Abstractions;

/// <summary>
/// An <see cref="IMessaging"/> whose service handlers can see who is calling them.
/// </summary>
public interface IMessagingWithContext : IMessaging
{
    /// <summary>
    /// Registers a service by providing a name and a handler that also receives information about the caller.
    /// </summary>
    /// <param name="serviceName">The name the service can be invoked by. Must be unique across all messaging instances</param>
    /// <param name="serviceHandler">The delegate that handles incoming service invocations</param>
    /// <param name="cancellationToken"></param>
    /// <returns>An object that can be disposed to close the service</returns>
    public ValueTask<IAsyncDisposable> RegisterServiceAsync(string serviceName, ServiceHandlerWithContext serviceHandler, CancellationToken cancellationToken = default);
}