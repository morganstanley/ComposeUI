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

using MorganStanley.ComposeUI.ModuleLoader;

namespace MorganStanley.ComposeUI.Fdc3.AppDirectory;

/// <summary>
/// Provides constant values for the FDC3 App Directory module.
/// </summary>
public static class Consts
{
    /// <summary>
    /// Name of the environment variable that specifies the root path for the ComposeUI module repository, where modules are located or stored in subdirectories.
    /// </summary>
    public const string COMPOSEUI_MODULE_REPOSITORY_ENVIRONMENT_VARIABLE_NAME = NativeModuleLaunchOptions.RepositoryRootEnvironmentVariableName;

    /// <summary>
    /// Default root path for the ComposeUI module repository if the environment variable is not set:
    /// the <c>modules</c> directory next to the executable.
    /// </summary>
    public static readonly string COMPOSEUI_MODULE_REPOSITORY_DEFAULT_ROOT = NativeModuleLaunchOptions.DefaultRoot;
}
