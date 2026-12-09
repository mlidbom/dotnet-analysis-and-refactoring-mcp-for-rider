# What closing a wait throws

**Closing a socket, an `HttpListener` or an HTTP read while code waits on it throws one exception type each, on .NET
11 on Windows.** The CA1031 fixes of 2026-12-09 narrowed three general catches to these types: `PublicPort.Accept`,
`PrivateRiderBasePort.Answering` and the development environment's `ServerEvents.ReadTheLines`. Each catch also
checks that the code closed the wait itself, so an unexpected failure still surfaces.

## Run

```powershell
dotnet run --file experiments/WhatClosingThrows/what-a-close-throws.cs
```

It needs nothing but the .NET SDK: it listens on free loopback ports, and its `HttpListener` uses `localhost`, which
needs no URL reservation.

## Observed on 2026-12-09, .NET 11.0.0

| Wait | Closed by | Throws |
| --- | --- | --- |
| `Socket.Accept`, waiting | `Dispose` on another thread | `SocketException` `Interrupted` (10004) |
| `Socket.Accept`, called after | `Dispose` | `ObjectDisposedException` |
| `Socket.Accept`, waiting | `DuplicateAndClose` on another thread | `SocketException` `Interrupted` (10004) |
| `Socket.Accept`, called after | `DuplicateAndClose` | `ObjectDisposedException` |
| `HttpListener.GetContextAsync`, waiting | `Close` | `ObjectDisposedException` |
| `HttpListener.GetContextAsync`, called after | `Close` | `ObjectDisposedException` |
| `StreamReader.ReadLineAsync` of an HTTP response, waiting | its token cancelled | `TaskCanceledException`, wrapping an `IOException`, which wraps a `SocketException` `OperationAborted` (995) |

The host is not covered. Rider's backend runs it on its own runtime, and its `McpHttpServer.ListenLoop` also catches
`HttpListenerException` when its listener closes. Run the experiment on that runtime before narrowing the host's
catches.
