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
    public MessagingContext(string sourceId, string? correlationId = null)
    {
        SourceId = sourceId;
        CorrelationId = correlationId;
    }

    /// <summary>
    /// The identifier of the messaging client that sent the message.
    /// </summary>
    public string SourceId { get; }

    /// <summary>
    /// The correlation identifier of the message, if there is one.
    /// </summary>
    public string? CorrelationId { get; }
}