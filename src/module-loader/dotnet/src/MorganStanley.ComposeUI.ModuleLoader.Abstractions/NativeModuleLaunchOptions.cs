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

namespace MorganStanley.ComposeUI.ModuleLoader;

/// <summary>
/// Defines which native modules, with which arguments and environment variables, the module loader may start.
/// </summary>
/// <remarks>
/// The defaults are restrictive: only executables under the module root directory can be started,
/// and a manifest cannot set any environment variable that is not on the <see cref="AllowedEnvironmentVariables"/> list.
/// </remarks>
public sealed class NativeModuleLaunchOptions
{
    /// <summary>
    /// The name of the environment variable that overrides the default module root directory.
    /// </summary>
    public const string RepositoryRootEnvironmentVariableName = "COMPOSEUI_MODULE_REPOSITORY_ROOT";

    /// <summary>
    /// The default module root directory: the <c>modules</c> directory next to the executable.
    /// </summary>
    public static string DefaultRoot => Path.Combine(AppContext.BaseDirectory, "modules");

    /// <summary>
    /// The directories that native modules can be started from.
    /// When the list is empty, the directory in the <see cref="RepositoryRootEnvironmentVariableName"/> environment variable is used,
    /// or the <see cref="DefaultRoot"/> if the variable is not set.
    /// </summary>
    public IList<string> AllowedRoots { get; } = new List<string>();

    /// <summary>
    /// Optional list of the executables that can be started, as file names or full paths.
    /// A file name matches an executable with that name in any directory under the allowed roots.
    /// When the list is empty, any executable under the allowed roots can be started.
    /// </summary>
    public IList<string> AllowedExecutables { get; } = new List<string>();

    /// <summary>
    /// The maximum number of arguments a native module can be started with.
    /// </summary>
    public int MaxArgumentCount { get; set; } = 64;

    /// <summary>
    /// The maximum length of an argument of a native module.
    /// </summary>
    public int MaxArgumentLength { get; set; } = 8192;

    /// <summary>
    /// The names of the environment variables that a manifest can set, compared without regard to case.
    /// A trailing <c>*</c> matches any ending.
    /// </summary>
    /// <remarks>
    /// The list is empty by default, so a manifest cannot set any environment variable.
    /// The variables that startup actions add are not checked against this list, because they come from the host application.
    /// </remarks>
    public IList<string> AllowedEnvironmentVariables { get; } = new List<string>();

    /// <summary>
    /// Turns the checks of the module loader off: the allowed roots, the allowed executables, the limits of the arguments
    /// and the checks of the environment variables, including the <see cref="AllowedEnvironmentVariables"/> list.
    /// A relative path is then resolved against the working directory. A warning is logged each time a native module is started this way.
    /// </summary>
    /// <remarks>
    /// The checks that a module catalog does on its own still apply, for example the arguments option of the FDC3 app directory.
    /// </remarks>
    public bool DisableLaunchGuard { get; set; }

    /// <summary>
    /// Gets the directories that native modules can be started from:
    /// <see cref="AllowedRoots"/>, or the default root if the list is empty.
    /// </summary>
    public IReadOnlyList<string> GetEffectiveRoots()
    {
        if (AllowedRoots.Count > 0)
        {
            return AllowedRoots.ToArray();
        }

        var root = Environment.GetEnvironmentVariable(RepositoryRootEnvironmentVariableName);

        return new[] { string.IsNullOrEmpty(root) ? DefaultRoot : root };
    }
}
