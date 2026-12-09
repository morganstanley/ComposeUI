# MorganStanley.ComposeUI.Fdc3.AppDirectory

`MorganStanley.ComposeUI.Fdc3.AppDirectory` is a .NET Standard 2.0 library that implements the [FDC3 App Directory](https://fdc3.finos.org/docs/app-directory/overview) standard. It enables .NET applications to discover and retrieve FDC3-compliant app metadata from files or HTTP endpoints, with built-in caching and extensibility.

## Features

- Retrieve FDC3 app metadata from file or HTTP sources
- Pluggable caching with configurable expiration
- Extensible host manifest mapping
- File system change detection for live reloads
- Easy integration with ASP.NET Core and dependency injection

## Installation

Install the NuGet package:

```shell
dotnet add package MorganStanley.ComposeUI.Fdc3.AppDirectory
```

Or via the NuGet Package Manager:

``` shell
PM> Install-Package MorganStanley.ComposeUI.Fdc3.AppDirectory
```

## Usage

### 1. Register the AppDirectory service

In your application's startup, register the service with dependency injection:

```csharp
void ConfigureFdc3()
{
    var fdc3ConfigurationSection = context.Configuration.GetSection("FDC3");
    var fdc3Options = fdc3ConfigurationSection.Get<Fdc3Options>(); // Your defined options class containing the `AppDirectoryOptions`

    if (fdc3Options is { EnableFdc3: true })
    {
        services.AddFdc3AppDirectory();
        services.Configure<Fdc3Options>(fdc3ConfigurationSection);
        services.Configure<AppDirectoryOptions>(fdc3ConfigurationSection.GetSection(nameof(fdc3Options.AppDirectory)));
        ... // Other configuration
    }
}
```

Alternatively, use the provided extension method:

```csharp
services.AddFdc3AppDirectory(options =>
{
    options.Source = new Uri("file:///path/to/apps.json");
});
```

### 2. Retrieve FDC3 Apps

Inject `IAppDirectory` where needed:

```csharp
public class MyService
{
    private readonly IAppDirectory _appDirectory;

    public MyService(IAppDirectory appDirectory)
    {
        _appDirectory = appDirectory;
    }

    public async Task ListAppsAsync()
    {
        var apps = await _appDirectory.GetApps();
        foreach (var app in apps)
        {
            Console.WriteLine(app.Name);
        }
    }
}
```

### 3. Configuration Options

- `Source`: (Optional) URI pointing to the app directory JSON file or HTTP endpoint. If not set, an empty app array will be returned and cached to retrieve data from.
- `CacheExpirationInSeconds`: (Optional) Duration (in seconds) to cache app metadata. Defaults to 1 hour.
- `HttpClientName`: (Optional) Name of the HTTP client for custom configuration. If specified, an `IHttpClientFactory` must be provided to the `AppDirectory` constructor with a matching client. If an HTTP endpoint is set as the source and no `HttpClientName` is provided, a new `HttpClient` instance will be used to fetch data.


### Native apps

The module loader checks every native launch against its `NativeModuleLaunchOptions` right before it starts the process, whichever catalog the module comes from:
- A native app can only be started from a path under the module root directory. Relative paths are resolved against that root, not against the working directory.
  The root is the `modules` directory next to the executable; set the `COMPOSEUI_MODULE_REPOSITORY_ROOT` environment variable to use another directory, or `AllowedRoots` of `NativeModuleLaunchOptions` (see `AddModuleLoader`), which replaces the default root.
  Paths that leave the root (for example with `..`) and paths that are not files are rejected with an error that names the app.
- `AllowedExecutables` optionally limits which executables can be started, and the limits of the arguments apply.
- A manifest can only set the environment variables on the `AllowedEnvironmentVariables` list, which is empty by default. Names are compared without regard to case, and a trailing `*` matches any ending.
  The variables that startup actions add are not restricted by that list, but their names and values are checked.

The arguments that the host manifest mapper takes from the app directory are rejected by default, because the directory can come from a remote source: the app is skipped, with a warning in the log, when all the apps of the directory are listed, and asking for that app by its id fails with an error that names it.
Set `AllowNativeArguments` in the `AppDirectoryOptions` to allow them.

### 4. Supported Sources

- **File**: `file:///path/to/apps.json`
- **HTTP/HTTPS**: `https://directory.fdc3.finos.org/v2/apps/`

## Example

See [examples/fdc3-appdirectory/README.md](../../../../../examples/fdc3-appdirectory/apps.json) for a sample JSON app directory. For usage you can configure the shell to get the data.

## License

This project is licensed under the [Apache License 2.0](http://www.apache.org/licenses/LICENSE-2.0).

&copy; Morgan Stanley. See NOTICE file for additional information.