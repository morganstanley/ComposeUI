/* 
 *  Morgan Stanley makes this available to you under the Apache License,
 *  Version 2.0 (the "License"). You may obtain a copy of the License at
 *       http://www.apache.org/licenses/LICENSE-2.0.
 *  See the NOTICE file distributed with this work for additional information
 *  regarding copyright ownership. Unless required by applicable law or agreed
 *  to in writing, software distributed under the License is distributed on an
 *  "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express
 *  or implied. See the License for the specific language governing permissions
 *  and limitations under the License.
 *  
 */

/**
 * Describes who sent a message that is delivered to a topic subscriber or a service handler.
 */
export interface MessageContext {
    /** Identifier of the router client that sent the message. */
    sourceId: string;

    /** Module id of the sender, from its manifest. Undefined when the sender has no module identity. */
    sourceModuleId?: string;

    /** Module instance id of the sender. Undefined when the sender has no module identity. */
    sourceModuleInstanceId?: string;
}