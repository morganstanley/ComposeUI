# MorganStanley.ComposeUI.Messaging.Server

`MorganStanley.ComposeUI.Messaging.Server` is a .NET server package for ComposeUI's Message Router. It enables hosting and managing message routing infrastructure for distributed .NET applications, providing dependency injection support, extensibility, and seamless integration with ComposeUI messaging clients.

## Description

This package allows you to host a ComposeUI Message Router within your .NET application or service. It is designed for scenarios where you need to route messages between distributed components, microservices, or clients using the ComposeUI messaging infrastructure.

## Installation

Install via NuGet:

```shell
dotnet add package MorganStanley.ComposeUI.Messaging.Server
```

Or via the NuGet Package Manager:

```
PM> Install-Package MorganStanley.ComposeUI.Messaging.Server
```

## Usage

### 1. Register the Message Router Server

Add the server to your dependency injection container (e.g., in your `Program.cs`):

```csharp
using MorganStanley.ComposeUI.Messaging.Server;

var builder = Host.CreateDefaultBuilder(args)
    .ConfigureServices((context, services) =>
    {
        services.AddMessageRouterServer(options =>
        {
            options.UseWebSockets(
                opt =>
                {
                    opt.RootPath = _webSocketUri.AbsolutePath;
                    opt.Port = _webSocketUri.Port;
                });
        });
    });

var app = builder.Build();
await app.RunAsync();
```

### 2. Connection handling

A client must send a `Connect` request first, whether or not an access token validator is registered. The server closes the connection, without processing the message, if:

- the first message is anything other than `Connect`, or no `Connect` arrives within 10 seconds;
- the `Connect` request is rejected by the access token validator (the client still receives the error response first);
- a second `Connect` arrives on a connected client;
- a client sends a message type that only the server sends (for example `ConnectResponse` or `Topic`).

WebSocket connections are closed with the status `PolicyViolation` (1008). The messages of the .NET and JavaScript clients are not affected, they already send `Connect` first.

### 3. Who can use which names

The Message Router is a public pub/sub bus. By default every connected client can register any service name, invoke any service, and publish or subscribe to any topic. A client that relies on a service or a topic has to decide for itself how much it trusts it.

A host that keeps some names for itself can register an `IRequestAuthorizer`. The server asks it before it registers a service, invokes a service, publishes to a topic or subscribes to a topic, and passes it the identity of the client (see `IClientAuthenticator`). A denied request fails with the `AuthorizationFailed` error and changes nothing on the server. Without an authorizer nothing is checked.

```csharp
services.AddMessageRouterServer(
    options => options
        .UseWebSockets(...)
        .UseClientAuthenticator(authenticator)
        .UseRequestAuthorizer(authorizer));
```

The `MorganStanley.ComposeUI.Messaging.Server.ModuleAccessTokens` package has a ready-made authorizer that reserves names for the host.

## Dependencies

This package depends on the following NuGet packages:

- [Microsoft.Extensions.DependencyInjection](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection)
- [Microsoft.Extensions.Hosting.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.Hosting.Abstractions)
- [Microsoft.Extensions.Logging.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions)
- [Microsoft.Extensions.Options](https://www.nuget.org/packages/Microsoft.Extensions.Options)
- [System.IO.Pipelines](https://www.nuget.org/packages/System.IO.Pipelines)
- [System.Text.Json](https://www.nuget.org/packages/System.Text.Json)


### 2. Configure Routing and Services

You can configure endpoints, authentication, and other options using the provided configuration APIs.

### 3. Integrate with Clients

Clients can connect to your hosted message router using the ComposeUI messaging client libraries.

## Setup

- Register the message router server in your DI container.
- Configure server options as needed for your environment.
- Start your .NET application to host the message router.

## Documentation

For more details, see the [ComposeUI documentation](https://morganstanley.github.io/ComposeUI/).

&copy; Morgan Stanley. See NOTICE file for additional information.