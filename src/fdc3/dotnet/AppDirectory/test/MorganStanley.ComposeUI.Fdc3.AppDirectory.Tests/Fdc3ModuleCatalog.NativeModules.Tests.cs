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

using Finos.Fdc3.AppDirectory;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MorganStanley.ComposeUI.ModuleLoader;
using Newtonsoft.Json;

namespace MorganStanley.ComposeUI.Fdc3.AppDirectory;

public class Fdc3ModuleCatalogNativeModulesTests
{
    [Theory]
    [InlineData("app.exe")]
    [InlineData("sub/app.exe")]
    [InlineData("C:/apps/app.exe")]
    public async Task GetManifest_returns_the_path_of_the_app_directory_as_it_is(string path)
    {
        var catalog = CreateCatalog(path);

        var manifest = await catalog.GetManifest("nativeApp");

        GetDetails(manifest).Path.Should().Be(new Uri(path, UriKind.RelativeOrAbsolute));
    }

    [Theory]
    [InlineData(@"\\?\C:\apps\app.exe")]
    [InlineData(@"\\.\C:\apps\app.exe")]
    public async Task GetManifest_throws_with_the_name_of_the_app_when_the_path_is_not_a_valid_uri(string path)
    {
        var catalog = CreateCatalog(path);

        var action = () => catalog.GetManifest("nativeApp");

        await action.Should().ThrowAsync<NotSupportedException>().WithMessage("*nativeApp*");
    }

    [Fact]
    public async Task GetManifest_throws_with_the_name_of_the_app_when_the_host_manifest_mapper_cannot_build_a_uri()
    {
        var mapper = new Mock<IHostManifestMapper>();
        mapper.Setup(_ => _.MapModuleDetails(It.IsAny<Fdc3App>())).Throws(new UriFormatException("Invalid URI"));
        var catalog = CreateCatalog("app.exe", mapper.Object);

        var action = () => catalog.GetManifest("nativeApp");

        await action.Should().ThrowAsync<NotSupportedException>().WithMessage("*nativeApp*");
    }

    [Fact]
    public async Task GetManifest_returns_the_details_of_the_host_manifest_mapper_when_the_arguments_are_allowed()
    {
        var mapper = CreateMapper(new NativeManifestDetails
        {
            Path = new Uri(Path.Combine("sub", "app.exe"), UriKind.Relative),
            Arguments = ["--flag"]
        });
        var catalog = CreateCatalog("app.exe", mapper, new AppDirectoryOptions { AllowNativeArguments = true });

        var manifest = await catalog.GetManifest("nativeApp");

        var details = GetDetails(manifest);
        details.Path.Should().Be(new Uri(Path.Combine("sub", "app.exe"), UriKind.Relative));
        details.Arguments.Should().Equal("--flag");
    }

    [Fact]
    public async Task GetManifest_throws_when_the_app_directory_gives_arguments_and_they_are_not_allowed()
    {
        var mapper = CreateMapper(new NativeManifestDetails { Path = new Uri("app.exe", UriKind.Relative), Arguments = ["--flag"] });
        var catalog = CreateCatalog("app.exe", mapper);

        var action = () => catalog.GetManifest("nativeApp");

        await action.Should().ThrowAsync<NotSupportedException>().WithMessage("*nativeApp*arguments*");
    }

    [Fact]
    public async Task GetManifest_returns_the_environment_variables_of_the_app_directory_for_the_module_loader_to_check()
    {
        var mapper = CreateMapper(new NativeManifestDetails
        {
            Path = new Uri("app.exe", UriKind.Relative),
            EnvironmentVariables = new Dictionary<string, string> { { "MY_VARIABLE", "value" } }
        });
        var catalog = CreateCatalog("app.exe", mapper);

        var manifest = await catalog.GetManifest("nativeApp");

        GetDetails(manifest).EnvironmentVariables.Should().Equal(new Dictionary<string, string> { { "MY_VARIABLE", "value" } });
    }

    [Fact]
    public async Task GetAllManifests_skips_the_native_apps_that_cannot_be_started_and_returns_the_other_apps()
    {
        var catalog = CreateCatalogFromApps(
            $$"""
            [
              { "appId": "webApp", "name": "Web App", "type": "web", "details": { "url": "https://example.com/web" } },
              { "appId": "goodApp", "name": "Good", "type": "native", "details": { "path": "good.exe" } },
              { "appId": "deviceApp", "name": "Device", "type": "native", "details": { "path": {{JsonConvert.ToString(@"\\?\C:\apps\app.exe")}} } }
            ]
            """);

        var manifests = await catalog.GetAllManifests();

        manifests.Select(m => m.Id).Should().Equal("webApp", "goodApp");
    }

    [Fact]
    public async Task GetAllManifests_skips_the_native_app_with_arguments_when_the_arguments_are_not_allowed()
    {
        var mapper = new Mock<IHostManifestMapper>();
        mapper.Setup(_ => _.MapModuleDetails(It.Is<Fdc3App>(app => app.AppId == "argumentsApp")))
            .Returns(new NativeManifestDetails { Path = new Uri("app.exe", UriKind.Relative), Arguments = ["--flag"] });
        mapper.Setup(_ => _.MapModuleDetails(It.Is<Fdc3App>(app => app.AppId == "goodApp")))
            .Returns(new NativeManifestDetails { Path = new Uri("good.exe", UriKind.Relative) });
        var catalog = CreateCatalogFromApps(
            """
            [
              { "appId": "argumentsApp", "name": "Arguments", "type": "native", "details": { "path": "app.exe" } },
              { "appId": "goodApp", "name": "Good", "type": "native", "details": { "path": "good.exe" } }
            ]
            """,
            mapper.Object);

        var manifests = await catalog.GetAllManifests();

        manifests.Select(m => m.Id).Should().Equal("goodApp");
    }

    [Fact]
    public async Task GetAllManifests_logs_a_warning_for_a_native_app_that_is_skipped()
    {
        var logger = new ListLogger<Fdc3ModuleCatalog>();
        var catalog = CreateCatalogFromApps(
            $$"""
            [
              { "appId": "deviceApp", "name": "Device", "type": "native", "details": { "path": {{JsonConvert.ToString(@"\\?\C:\apps\app.exe")}} } }
            ]
            """,
            logger: logger);

        var manifests = await catalog.GetAllManifests();

        manifests.Should().BeEmpty();
        logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Warning && e.Message.Contains("deviceApp"));
    }

    [Fact]
    public async Task GetManifest_returns_the_icon_of_a_native_app_when_there_is_no_host_manifest_mapper()
    {
        var catalog = CreateCatalogFromApps(
            """
            [
              {
                "appId": "nativeApp",
                "name": "Native App",
                "type": "native",
                "details": { "path": "app.exe" },
                "icons": [ { "src": "https://example.com/icon.png" } ]
              }
            ]
            """);

        var manifest = await catalog.GetManifest("nativeApp");

        GetDetails(manifest).Icon.Should().Be(new Uri("https://example.com/icon.png"));
    }

    [Fact]
    public void The_constants_of_the_module_root_are_the_ones_of_the_launch_options()
    {
        Consts.COMPOSEUI_MODULE_REPOSITORY_ENVIRONMENT_VARIABLE_NAME.Should().Be(NativeModuleLaunchOptions.RepositoryRootEnvironmentVariableName);
        Consts.COMPOSEUI_MODULE_REPOSITORY_DEFAULT_ROOT.Should().Be(NativeModuleLaunchOptions.DefaultRoot);
        NativeModuleLaunchOptions.DefaultRoot.Should().Be(Path.Combine(AppContext.BaseDirectory, "modules"));
    }

    private static NativeManifestDetails GetDetails(IModuleManifest manifest) =>
        ((IModuleManifest<NativeManifestDetails>) manifest).Details;

    private static IHostManifestMapper CreateMapper(NativeManifestDetails details)
    {
        var mapper = new Mock<IHostManifestMapper>();
        mapper.Setup(_ => _.MapModuleDetails(It.IsAny<Fdc3App>())).Returns(details);
        return mapper.Object;
    }

    private static IModuleCatalog CreateCatalog(
        string appPath,
        IHostManifestMapper? mapper = null,
        AppDirectoryOptions? options = null) =>
        CreateCatalogFromApps(
            $$"""
            [
              {
                "appId": "nativeApp",
                "name": "Native App",
                "type": "native",
                "details": { "path": {{JsonConvert.ToString(appPath)}} }
              }
            ]
            """,
            mapper,
            options);

    private static IModuleCatalog CreateCatalogFromApps(
        string appsJson,
        IHostManifestMapper? mapper = null,
        AppDirectoryOptions? options = null,
        ILogger<Fdc3ModuleCatalog>? logger = null)
    {
        var fileSystem = TestUtils.SetUpFileSystemWithSingleFile(path: "/apps.json", contents: appsJson);

        var appDirectory = new AppDirectory(
            new AppDirectoryOptions { Source = new Uri("file:///apps.json") },
            fileSystem: fileSystem);

        return new Fdc3ModuleCatalog(appDirectory, mapper, logger, options == null ? null : Options.Create(options));
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
