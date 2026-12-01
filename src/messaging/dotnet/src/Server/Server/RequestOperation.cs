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

namespace MorganStanley.ComposeUI.Messaging.Server;

/// <summary>
/// The requests of a client that an <see cref="IRequestAuthorizer"/> can allow or deny.
/// </summary>
[Flags]
public enum RequestOperation
{
    None = 0,

    /// <summary>
    /// Registering a service endpoint.
    /// </summary>
    RegisterService = 1,

    /// <summary>
    /// Invoking a service endpoint.
    /// </summary>
    Invoke = 2,

    /// <summary>
    /// Publishing a message to a topic.
    /// </summary>
    Publish = 4,

    /// <summary>
    /// Subscribing to a topic.
    /// </summary>
    Subscribe = 8,

    All = RegisterService | Invoke | Publish | Subscribe
}
