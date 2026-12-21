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

using MorganStanley.ComposeUI.Messaging.Abstractions;

namespace MorganStanley.ComposeUI.Messaging;

public delegate ValueTask MessageHandler(IMessageBuffer message);

/// <summary>
/// The delegate type that gets called when a topic subscription receives a message. It also receives information about the sender.
/// </summary>
public delegate ValueTask MessageHandlerWithContext(IMessageBuffer message, MessageContext context);

/// <summary>
/// The delegate type that gets called when an endpoint is invoked.
/// </summary>
public delegate ValueTask<IMessageBuffer?> ServiceHandler(string endpoint, IMessageBuffer? payload, MessageContext context);