# MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens

`MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens` lets a ComposeUI host give every module instance its own Message Router access token, and lets the Message Router server tell who is connecting.

Instead of one shared token that every module knows, each running module instance gets a token of its own. When a client connects, the server maps its token to the identity of the module instance it was issued to. When the module stops, its token is revoked.

## Features

- One random 256-bit access token per module instance (64 hex characters)
- A separate host token for the shell's own in-process Message Router client, which is never given to modules
- An `IClientAuthenticator` implementation that turns a token into a `ClaimsPrincipal` (the client's identity)
- Automatic revocation when a module stops, including when it fails to start
- Fixed-time token comparison

## Concepts

| Type | Role |
| --- | --- |
| `UseModuleAccessTokens()` | The single entry point: an extension of the Message Router server builder, next to `UseWebSockets()`. |
| `IModuleTokenStore` | Issues, validates and revokes the tokens of module instances. |
| `ModuleIdentity` | The module instance a token was issued to: its instance ID and its module ID (from the manifest). |
| `MessageRouterClaimTypes` | The claim types and values set on the authenticated client's principal. |

`UseModuleAccessTokens()` registers five things, which are implementation details of this library:

- an in-memory token store that implements `IModuleTokenStore`,
- an authenticator that implements the server's `IClientAuthenticator` using that store,
- a hosted service that revokes the token of a module instance when the module stops,
- a startup action that issues a token to each module instance and passes it to the module,
- a provider (`IHostAccessTokenProvider`, defined in the Message Router server library) that lets the host's own in-process client connect without a token being configured.

The `IClientAuthenticator` abstraction lives in the Message Router server library, not here. The Message Router server picks up a registered `IClientAuthenticator` automatically, so a host can plug in a different authenticator without taking a dependency on module tokens.

## Usage

### 1. Register the server with module access tokens

```csharp
services.AddMessageRouterServer(mr => mr
    .UseWebSockets()
    .UseModuleAccessTokens());

// The host's own in-process client needs no token: it connects as the host automatically.
services.AddMessageRouter(mr => mr.UseServer());
```

The host's in-process client is the one that runs in the same process as the server, for example the one the services of the host are built on. When it is not given an access token explicitly (`UseAccessToken`), `UseServer()` makes it connect with the host token. The host token is never exposed on `IModuleTokenStore` and must not be handed to modules.

An `IModuleLoader` must also be registered. The revocation service subscribes to the module loader's lifetime events and revokes the token of an instance on `LifetimeEvent.Stopped`. This also covers modules that fail to start, because the module loader publishes `Stopped` in that case.

### 2. Modules receive their token when they start

Nothing else needs to be wired up: the startup action registered by `UseModuleAccessTokens()` takes part in the module loader's startup pipeline. It issues the token per module instance (calling `IModuleTokenStore.Issue` again for the same instance returns the same token) and hands it to the module together with the URL of the Message Router's WebSocket server. How the token reaches the module depends on the module type:

- **Native modules:** the token is added to the module's environment variables (`MorganStanley.ComposeUI.Messaging.EnvironmentVariableNames.AccessToken`), together with the WebSocket URI.
- **Web modules:** the token is written into the page as `window.composeui.messageRouterConfig.accessToken`, together with the WebSocket URL.

The startup action does nothing if the Message Router server doesn't listen on WebSockets (`UseWebSockets()`), because the module couldn't connect anyway. It logs a warning in this case, because it is most likely a configuration mistake. Modules of other types are left alone.

## Client identity

After a client connects, the server stores the `ClaimsPrincipal` returned by the authenticator for the lifetime of the connection.

| Claim | Host client | Module client |
| --- | --- | --- |
| `ClaimTypes.Name` | `MessageRouterClaimTypes.HostName` | The module ID |
| `MessageRouterClaimTypes.IdentityType` | `host` | `module` |
| `MessageRouterClaimTypes.ModuleInstanceId` | not set | The module instance ID |
| `MessageRouterClaimTypes.ModuleId` | not set | The module ID |

The authentication type of the identity is `MessageRouterClaimTypes.AuthenticationType`.

A connection is rejected if its token is missing, unknown or has been revoked.

The identity tells the server which module a client is. It does not say what the module may read: the Message Router stays a public pub/sub bus, and the only access rule in this library is the set of reserved names below.

## Reserved names

`ReservedNameAuthorizer` is an `IRequestAuthorizer` that keeps service and topic names for the host. A module cannot perform the operations of a rule on the names that the rule reserves, and the host can. The request of a module fails with the `AuthorizationFailed` error.

```csharp
var authorizer = new ReservedNameAuthorizer(
    new[]
    {
        // Modules register their own services below this path.
        ReservedNameRule.Allow(RequestOperation.RegisterService, "MyHost/instances/"),

        // The other services under MyHost/ belong to the host.
        ReservedNameRule.Reserve(RequestOperation.RegisterService, "MyHost/"),

        // Only the host publishes to these topics, anyone can still subscribe.
        ReservedNameRule.Reserve(RequestOperation.Publish, "MyHost/events/"),
    });

services.AddMessageRouterServer(mr => mr
    .UseWebSockets()
    .UseModuleAccessTokens()
    .UseRequestAuthorizer(authorizer));
```

- The first rule that matches a request decides, so put an `Allow` exception before the `Reserve` rule it belongs to.
- A request that no rule matches is allowed.
- A name matches if it starts with the prefix and, when there is a suffix, ends with it. A prefix that ends with `/` matches the names below that path and the name that is equal to the prefix, but not the path without the slash. Names are case sensitive.
- A rule applies only to its operations: `RegisterService`, `Invoke`, `Publish` and `Subscribe`, which can be combined.
- A name that a rule allows is open to every client. The authorizer does not check that a module registers only names that carry its own instance ID. The FDC3 instance ID that is part of a name is generated separately from the module instance ID of the access token, so checking it needs a mapping from the FDC3 desktop agent. Until then, a module can register the exempted names of another module before it does.

The ComposeUI shell reserves the services under `ComposeUI/` for itself, so modules cannot register them. The services that the FDC3 clients in the modules register themselves, the channel selector and the private channel context handlers, stay open. The shell also keeps the publishing of raised intent resolutions for the FDC3 desktop agent. An application that registers a service under `ComposeUI/` from a module has to use another name.

## Security notes

- Tokens are generated with a cryptographically secure random number generator.
- Tokens are compared in fixed time, and every stored token is compared on a lookup, so the time taken does not reveal which token matched.
- Tokens are kept in memory only. They are lost when the host stops, and nothing is persisted.
- The host token is different from every module token and is valid for the lifetime of the store. It is only available to the in-process connection of the host (through `IHostAccessTokenProvider`), and it is not part of `IModuleTokenStore`.
- `IModuleTokenStore.Issue` rejects an empty module instance ID and an empty module ID.

## Dependencies

- `MorganStanley.ComposeUI.Messaging.Client` (for the environment variable names)
- `MorganStanley.ComposeUI.Messaging.Server`
- `MorganStanley.ComposeUI.ModuleLoader.Abstractions`
- [Microsoft.Extensions.DependencyInjection.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions)
- [Microsoft.Extensions.Hosting.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.Hosting.Abstractions)

## When to Use

- When your host starts modules and you want each module instance to have its own Message Router access token
- When you need the Message Router server to know which module a client belongs to
- When tokens must stop working as soon as their module stops
