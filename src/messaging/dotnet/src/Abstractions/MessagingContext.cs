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
/// Describes who sent a message that is handed to a service handler.
/// </summary>
public sealed class MessagingContext
{
    public MessagingContext(string sourceId, string? sourceModuleId = null, string? sourceModuleInstanceId = null)
    {
        SourceId = sourceId;
        SourceModuleId = sourceModuleId;
        SourceModuleInstanceId = sourceModuleInstanceId;
    }

    /// <summary>
    /// The identifier of the messaging client that sent the message.
    /// </summary>
    public string SourceId { get; }

    /// <summary>
    /// The identifier of the module (from its manifest) that the sender belongs to. It is set by the message router
    /// from the authenticated identity of the sender, and is null when the sender has no module identity,
    /// for example when the message router does not authenticate its clients.
    /// </summary>
    public string? SourceModuleId { get; }

    /// <summary>
    /// The unique identifier of the module instance that the sender belongs to. It is set by the message router
    /// from the authenticated identity of the sender, and is null when the sender has no module identity,
    /// for example when the message router does not authenticate its clients.
    /// </summary>
    public string? SourceModuleInstanceId { get; }
}