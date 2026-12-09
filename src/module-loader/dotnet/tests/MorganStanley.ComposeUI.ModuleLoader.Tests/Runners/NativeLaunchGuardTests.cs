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

using System.Diagnostics;
using FluentAssertions;
using MorganStanley.ComposeUI.ModuleLoader.Runners;

namespace MorganStanley.ComposeUI.ModuleLoader.Tests.Runners;

public class NativeLaunchGuardTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "composeui-guard-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly string _outside;
    private readonly List<string> _links = new();

    public NativeLaunchGuardTests()
    {
        _root = Path.Combine(_base, "modules");
        _outside = Path.Combine(_base, "outside");
        Directory.CreateDirectory(Path.Combine(_root, "sub"));
        Directory.CreateDirectory(_outside);
        File.WriteAllText(Path.Combine(_root, "app.exe"), "");
        File.WriteAllText(Path.Combine(_root, "sub", "other.exe"), "");
        File.WriteAllText(Path.Combine(_outside, "evil.exe"), "");
    }

    public void Dispose()
    {
        // A link can point to a directory behind an earlier link, so the links are removed in reverse order.
        foreach (var link in Enumerable.Reverse(_links).Where(Directory.Exists))
        {
            Directory.Delete(link, recursive: false);
        }

        Directory.Delete(_base, recursive: true);
    }

    [Fact]
    public void Validate_returns_the_full_path_of_a_module_under_an_allowed_root()
    {
        var path = NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "sub", "other.exe")), Options());

        path.Should().Be(Path.Combine(_root, "sub", "other.exe"));
    }

    [Fact]
    public void Validate_resolves_a_relative_path_against_the_allowed_root()
    {
        var details = new NativeManifestDetails { Path = new Uri(Path.Combine("sub", "other.exe"), UriKind.Relative) };

        var path = NativeLaunchGuard.Validate("app", details, Options());

        path.Should().Be(Path.Combine(_root, "sub", "other.exe"));
    }

    [Fact]
    public void Validate_accepts_a_module_under_any_of_the_allowed_roots()
    {
        var options = Options();
        options.AllowedRoots.Insert(0, Path.Combine(_base, "unused"));

        var path = NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "app.exe")), options);

        path.Should().Be(Path.Combine(_root, "app.exe"));
    }

    [Fact]
    public void Validate_rejects_a_module_outside_the_allowed_roots_and_names_the_module()
    {
        var action = () => NativeLaunchGuard.Validate("evilApp", Details(Path.Combine(_outside, "evil.exe")), Options());

        action.Should().Throw<ModuleLoaderException>().WithMessage("*evilApp*");
    }

    [Fact]
    public void Validate_uses_the_default_root_when_no_root_is_configured()
    {
        var previous = Environment.GetEnvironmentVariable(NativeModuleLaunchOptions.RepositoryRootEnvironmentVariableName);
        Environment.SetEnvironmentVariable(NativeModuleLaunchOptions.RepositoryRootEnvironmentVariableName, _root);

        try
        {
            var path = NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "app.exe")), new NativeModuleLaunchOptions());

            path.Should().Be(Path.Combine(_root, "app.exe"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(NativeModuleLaunchOptions.RepositoryRootEnvironmentVariableName, previous);
        }
    }

    [Fact]
    public void Validate_rejects_a_path_through_a_directory_link_that_points_outside_the_root()
    {
        CreateDirectoryLink(Path.Combine(_root, "link"), _outside);

        var action = () => NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "link", "evil.exe")), Options());

        action.Should().Throw<ModuleLoaderException>().WithMessage("*app*");
    }

    [Fact]
    public void Validate_accepts_a_path_through_a_directory_link_that_points_inside_the_root()
    {
        CreateDirectoryLink(Path.Combine(_root, "link"), Path.Combine(_root, "sub"));

        var path = NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "link", "other.exe")), Options());

        path.Should().Be(Path.Combine(_root, "sub", "other.exe"));
    }

    [Fact]
    public void Validate_rejects_a_link_whose_target_runs_through_another_link_that_points_outside_the_root()
    {
        Directory.CreateDirectory(Path.Combine(_outside, "x"));
        File.WriteAllText(Path.Combine(_outside, "x", "app.exe"), "");
        CreateDirectoryLink(Path.Combine(_root, "hop"), _outside);
        CreateDirectoryLink(Path.Combine(_root, "entry"), Path.Combine(_root, "hop", "x"));

        var action = () => NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "entry", "app.exe")), Options());

        action.Should().Throw<ModuleLoaderException>().WithMessage("*app*");
    }

    [SymlinkFact]
    public void Validate_rejects_a_file_symbolic_link_that_points_outside_the_root()
    {
        var link = Path.Combine(_root, "evil-link.exe");
        File.CreateSymbolicLink(link, Path.Combine(_outside, "evil.exe"));

        var action = () => NativeLaunchGuard.Validate("app", Details(link), Options());

        action.Should().Throw<ModuleLoaderException>();
    }

    [SymlinkFact]
    public void Validate_names_the_module_when_the_links_of_the_path_cannot_be_resolved()
    {
        var first = Path.Combine(_root, "loop-a.exe");
        var second = Path.Combine(_root, "loop-b.exe");
        File.CreateSymbolicLink(first, second);
        File.CreateSymbolicLink(second, first);

        var action = () => NativeLaunchGuard.Validate("app", Details(first), Options());

        action.Should().Throw<ModuleLoaderException>().WithMessage("*app*");
    }

    [Fact]
    public void Validate_accepts_any_executable_when_no_executable_list_is_configured()
    {
        var action = () => NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "sub", "other.exe")), Options());

        action.Should().NotThrow();
    }

    [Fact]
    public void Validate_accepts_an_executable_that_is_on_the_executable_list_by_file_name()
    {
        var options = Options();
        options.AllowedExecutables.Add("OTHER.exe");

        var action = () => NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "sub", "other.exe")), options);

        action.Should().NotThrow();
    }

    [Fact]
    public void Validate_accepts_an_executable_that_is_on_the_executable_list_by_full_path()
    {
        var options = Options();
        options.AllowedExecutables.Add(Path.Combine(_root, "app.exe"));

        var action = () => NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "app.exe")), options);

        action.Should().NotThrow();
    }

    [Fact]
    public void Validate_rejects_an_executable_that_is_not_on_the_executable_list()
    {
        var options = Options();
        options.AllowedExecutables.Add("app.exe");

        var action = () => NativeLaunchGuard.Validate("app", Details(Path.Combine(_root, "sub", "other.exe")), options);

        action.Should().Throw<ModuleLoaderException>();
    }

    [Fact]
    public void Validate_accepts_arguments_within_the_limits()
    {
        var options = Options();
        options.MaxArgumentCount = 2;
        options.MaxArgumentLength = 5;
        var details = Details(Path.Combine(_root, "app.exe"), arguments: ["12345", "abc"]);

        var action = () => NativeLaunchGuard.Validate("app", details, options);

        action.Should().NotThrow();
    }

    [Fact]
    public void Validate_rejects_too_many_arguments()
    {
        var options = Options();
        options.MaxArgumentCount = 2;
        var details = Details(Path.Combine(_root, "app.exe"), arguments: ["a", "b", "c"]);

        var action = () => NativeLaunchGuard.Validate("app", details, options);

        action.Should().Throw<ModuleLoaderException>();
    }

    [Fact]
    public void Validate_rejects_an_argument_that_is_too_long()
    {
        var options = Options();
        options.MaxArgumentLength = 5;
        var details = Details(Path.Combine(_root, "app.exe"), arguments: ["123456"]);

        var action = () => NativeLaunchGuard.Validate("app", details, options);

        action.Should().Throw<ModuleLoaderException>();
    }

    [Fact]
    public void Validate_rejects_an_argument_with_a_nul_character()
    {
        var details = Details(Path.Combine(_root, "app.exe"), arguments: ["a\0b"]);

        var action = () => NativeLaunchGuard.Validate("app", details, Options());

        action.Should().Throw<ModuleLoaderException>();
    }

    [Theory]
    [InlineData("PATH")]
    [InlineData("path")]
    [InlineData("PATHEXT")]
    [InlineData("COMSPEC")]
    [InlineData("DOTNET_STARTUP_HOOKS")]
    [InlineData("dotnet_gcheapcount")]
    [InlineData("COR_PROFILER")]
    [InlineData("CORECLR_ENABLE_PROFILING")]
    [InlineData("LD_PRELOAD")]
    [InlineData("LD_LIBRARY_PATH")]
    [InlineData("LD_AUDIT")]
    [InlineData("DYLD_INSERT_LIBRARIES")]
    [InlineData("COMPlus_EnableDiagnostics")]
    [InlineData("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES")]
    [InlineData("NODE_OPTIONS")]
    [InlineData("NODE_PATH")]
    [InlineData("JAVA_TOOL_OPTIONS")]
    [InlineData("_JAVA_OPTIONS")]
    [InlineData("JDK_JAVA_OPTIONS")]
    [InlineData("PYTHONPATH")]
    [InlineData("PYTHONSTARTUP")]
    [InlineData("PERL5OPT")]
    [InlineData("RUBYOPT")]
    [InlineData("BASH_ENV")]
    [InlineData("PSModulePath")]
    [InlineData("SystemRoot")]
    [InlineData("windir")]
    [InlineData("CLASSPATH")]
    [InlineData("SSL_CERT_FILE")]
    [InlineData("MY_VARIABLE")]
    public void Validate_rejects_an_environment_variable_that_is_not_allowed_by_default(string name)
    {
        var details = Details(Path.Combine(_root, "app.exe"), variables: new() { [name] = "value" });

        var action = () => NativeLaunchGuard.Validate("app", details, Options());

        action.Should().Throw<ModuleLoaderException>().WithMessage($"*{name}*");
    }

    [Theory]
    [InlineData("MY_VARIABLE")]
    [InlineData("my_variable")]
    [InlineData("COMPOSEUI_TEST")]
    public void Validate_accepts_an_allowed_environment_variable(string name)
    {
        var options = Options();
        options.AllowedEnvironmentVariables.Add("MY_VARIABLE");
        options.AllowedEnvironmentVariables.Add("COMPOSEUI_TEST");
        var details = Details(Path.Combine(_root, "app.exe"), variables: new() { [name] = "value" });

        var action = () => NativeLaunchGuard.Validate("app", details, options);

        action.Should().NotThrow();
    }

    [Fact]
    public void Validate_accepts_an_allowed_environment_variable_without_a_value()
    {
        var options = Options();
        options.AllowedEnvironmentVariables.Add("MY_VARIABLE");
        var details = Details(Path.Combine(_root, "app.exe"), variables: new() { ["MY_VARIABLE"] = null! });

        var action = () => NativeLaunchGuard.Validate("app", details, options);

        action.Should().NotThrow();
    }

    [Fact]
    public void Validate_keeps_a_relative_path_with_percent_sequences_under_the_root()
    {
        var details = new NativeManifestDetails { Path = new Uri("%2e%2e/%2e%2e/outside/evil.exe", UriKind.Relative) };

        var result = NativeLaunchGuard.Validate("app", details, Options());

        result.Should().Be(Path.Combine(_root, "%2e%2e", "%2e%2e", "outside", "evil.exe"));
    }

    [Fact]
    public void Validate_returns_the_path_of_a_module_that_does_not_exist()
    {
        var path = Path.Combine(_root, "not-there", "app.exe");

        var result = NativeLaunchGuard.Validate("app", Details(path), Options());

        result.Should().Be(path);
    }

    [Theory]
    [InlineData("A=B")]
    [InlineData("A\0B")]
    [InlineData("")]
    public void Validate_rejects_an_invalid_environment_variable_name(string name)
    {
        var details = Details(Path.Combine(_root, "app.exe"), variables: new() { [name] = "value" });

        var action = () => NativeLaunchGuard.Validate("app", details, Options());

        action.Should().Throw<ModuleLoaderException>();
    }

    [Theory]
    [InlineData("x\0COR_ENABLE_PROFILING=1")]
    [InlineData("\0")]
    public void Validate_rejects_an_environment_variable_value_with_a_nul_character(string value)
    {
        var details = Details(Path.Combine(_root, "app.exe"), variables: new() { ["MY_VARIABLE"] = value });

        var action = () => NativeLaunchGuard.Validate("app", details, Options());

        action.Should().Throw<ModuleLoaderException>().WithMessage("*app*MY_VARIABLE*NUL*");
    }

    [Fact]
    public void Validate_uses_the_configured_list_of_allowed_environment_variables()
    {
        var options = Options();
        options.AllowedEnvironmentVariables.Add("APP_*");

        var allowed = Details(Path.Combine(_root, "app.exe"), variables: new() { ["app_key"] = "x" });
        var notAllowed = Details(Path.Combine(_root, "app.exe"), variables: new() { ["PATH"] = "x" });
        var otherPrefix = Details(Path.Combine(_root, "app.exe"), variables: new() { ["MY_APP_KEY"] = "x" });

        ((Action) (() => NativeLaunchGuard.Validate("app", allowed, options))).Should().NotThrow();
        ((Action) (() => NativeLaunchGuard.Validate("app", notAllowed, options))).Should().Throw<ModuleLoaderException>();
        ((Action) (() => NativeLaunchGuard.Validate("app", otherPrefix, options))).Should().Throw<ModuleLoaderException>();
    }

    [Theory]
    [InlineData("PATH", "value")]
    [InlineData("DOTNET_STARTUP_HOOKS", "evil.dll")]
    [InlineData("HOST_VARIABLE", null)]
    public void ValidateEnvironmentVariables_accepts_any_well_formed_variable(string name, string? value)
    {
        var action = () => NativeLaunchGuard.ValidateEnvironmentVariables("app", [new KeyValuePair<string, string>(name, value!)]);

        action.Should().NotThrow();
    }

    [Theory]
    [InlineData("A=B", "value")]
    [InlineData("A\0B", "value")]
    [InlineData("", "value")]
    [InlineData("AppId", "app\0INJECTED=1")]
    public void ValidateEnvironmentVariables_rejects_a_malformed_variable(string name, string value)
    {
        var action = () => NativeLaunchGuard.ValidateEnvironmentVariables("app", [new KeyValuePair<string, string>(name, value)]);

        action.Should().Throw<ModuleLoaderException>().WithMessage("*app*");
    }

    private NativeModuleLaunchOptions Options()
    {
        var options = new NativeModuleLaunchOptions();
        options.AllowedRoots.Add(_root);
        return options;
    }

    private static NativeManifestDetails Details(
        string path,
        string[]? arguments = null,
        Dictionary<string, string>? variables = null) =>
        new()
        {
            Path = new Uri(path, UriKind.Absolute),
            Arguments = arguments ?? [],
            EnvironmentVariables = variables ?? new()
        };

    /// <summary>
    /// Creates a junction on Windows, which does not need a privilege, and a symbolic link elsewhere.
    /// </summary>
    private void CreateDirectoryLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            _links.Add(link);
            return;
        }

        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true
        })!;
        process.WaitForExit();

        process.ExitCode.Should().Be(0, "creating a junction must work in the test environment");
        _links.Add(link);
    }
}
