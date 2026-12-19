# AGENTS.md

## Project

WebSocket.Rx — .NET 10 NuGet library for reactive WebSocket client/server on
**R3** (modern Reactive Extensions, not System.Reactive). AOT-compatible, zero
reflection, `System.Threading.Channels` for send queuing, `ArrayPool<byte>` /
`RecyclableMemoryStream` for memory efficiency.

**Repository:** `github.com/st0o0/WebSocket.Rx` · **License:** MIT · **Target:** `net10.0`

## Conventions reference

Anvil (https://anvil.st0o0.net) is binding for all C# in this repository. It is a requirement, not background reading.

- Index of pages: https://anvil.st0o0.net/llms.txt (full text: https://anvil.st0o0.net/llms-full.txt)
- Look conventions and library docs up with the `snotra` MCP tools (`search_docs`, `read_page`, `list_pages`) before fetching URLs; the sources are listed in `.snotra.json`.
- Read the matching Anvil page before writing or changing code in an area. If the `anvil` Claude Code plugin is installed it hands the page over on the first edit per topic; otherwise read it yourself.
- When delegating C# work to a subagent, state in the prompt that Anvil is binding.

Below are WebSocket.Rx-specific extensions and overrides. When a rule here conflicts with Anvil, this file wins.

## Hard rules

These rules are binding and repeat the most-violated parts of Anvil. They are not the whole of Anvil: read the matching page (snotra `read_page`) before working in an area.

### Always

- Every new enum starts with `Unknown = 0`; every member of a persistence enum has an explicit `int` value that is never changed, reused or reordered.
- Convert between enum types only with an exhaustive `switch` expression whose `_ => throw new ArgumentOutOfRangeException(...)` arm covers `Unknown`; never `(Target)(int)source`.
- Never use `string` for a value from a known finite set and never call `.ToString()` on an enum in a response.
- Never modify `.editorconfig` (no custom style or naming rules, no severity changes), add `<NoWarn>` or `#pragma warning disable`; fix the code. The build stays at 0 warnings; run `dotnet format` after editing `.cs` files.
- Add and remove packages only with `dotnet add package` / `dotnet remove package`, never by editing `.csproj` or `Directory.Packages.props` by hand.
- No `async void`, `.Result` or `.Wait()`; pass a `CancellationToken` through wherever the signature allows one; inject `TimeProvider`, never read `DateTime.Now` / `DateTime.UtcNow`.
- Tests assert the exact value (never only "not null" or "did not throw"), never use `Thread.Sleep` / `Task.Delay`, and pass `TestContext.Current.CancellationToken`.

Details: `/csharp/coding-standards/`, `/csharp/async-patterns/`, `/csharp/type-design/`, `/csharp/enum-conventions/`, `/testing/philosophy/`, `/testing/assertions/`, `/getting-started/project-scaffolding/`.

## Solution structure

```
src/
  WebSocket.Rx.slnx
  WebSocket.Rx/                    # Library: client, server, messages, extensions
  WebSocket.Rx.UnitTests/          # xUnit v3 + NSubstitute
  WebSocket.Rx.IntegrationTests/   # Full client↔server round-trips
  WebSocket.Rx.Benchmarks/         # BenchmarkDotNet
  WebSocket.Rx.Example/            # Example app
```

## Architecture

### Send/Receive Model

```
Send:    caller → Channel<Payload> (unbounded, single-reader) → send loop → ClientWebSocket.SendAsync
Receive: receive loop → ClientWebSocket.ReceiveAsync → R3 Subject → subscriber observables
```

Critical sections use `AsyncLock` (internal, SemaphoreSlim-based with fast-path).

### Core Types (`WebSocket.Rx` namespace)

| Type | Role |
|------|------|
| `ReactiveWebSocketClient` | Wraps `ClientWebSocket`. Dedicated send/receive loops. Exposes `Observable<Message>`, `Observable<Connected>`, `Observable<Disconnected>`, `Observable<ErrorOccurred>` |
| `ReactiveWebSocketServer` | Wraps `HttpListener`. Each connection → `ServerWebSocketAdapter` (extends client). Tracks clients via `ConcurrentDictionary<Guid, Client>` (exposed as `ConnectedClients`: `IReadOnlyDictionary<Guid, Metadata>`) |
| `Message` (record) | Text (`ReadOnlyMemory<char>`) or binary (`ReadOnlyMemory<byte>`). Factory: `Message.Create(...)` |
| `Payload` (readonly struct) | Send-queue item. Rents from `ArrayPool<byte>`, returns on `Dispose()` |
| `Extensions` | C# 14 extension blocks on `IReactiveWebSocketClient` / `IReactiveWebSocketServer`: `.Send()`, `.SendInstant()`, `.TrySend()`, `.BroadcastInstant()`, `.BroadcastAsync()`, `.TryBroadcast()` |

### Namespaces

- `WebSocket.Rx` — public API: interfaces, client, server, records, extensions
- `WebSocket.Rx.Internal` — internal helpers (`AsyncLock`, internal extensions).
  `InternalsVisibleTo` test projects.

## Architecture guardrails

- **R3 only.** All observables are `R3.Observable<T>`, never `System.IObservable<T>`.
  Never suggest System.Reactive patterns.
- **AOT non-negotiable.** `IsAotCompatible=true`, ILCompiler + ILLink. No
  reflection, no `Activator.CreateInstance`, no runtime code generation.
- **InvariantGlobalization.** No `CultureInfo`, no locale-sensitive string
  operations. Text encoding explicit via `MessageEncoding` property.
- **C# 14 extensions.** `Extensions.cs` uses `extension(T)` blocks, not
  `static class` with `this` params.
- **Locked restore.** `packages.lock.json` checked in; CI uses `--locked-mode`.
- **Send via Channel.** `Channel<Payload>` is the thread-safe send queue: queued sends
  (`SendAsync`, `TrySend`, `BroadcastAsync`, `TryBroadcast`) go through it. `SendInstantAsync` / `BroadcastInstantAsync`
  are the only direct paths (under the send lock); never add another direct socket `SendAsync`.
- **ArrayPool rentals.** `Payload` rents buffers; ensure all disposal paths
  return them via `ArrayPool<byte>.Shared.Return()`.
- **Interface-first API.** Public surface is `IReactiveWebSocketClient` /
  `IReactiveWebSocketServer`. Consumers program against the interface.
- **Public API is pinned** by Microsoft.CodeAnalysis.PublicApiAnalyzers
  (`src/WebSocket.Rx/PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt`). A new public
  member goes into `PublicAPI.Unshipped.txt` (IDE code fix or
  `dotnet format analyzers --diagnostics RS0016`). Removing or changing a shipped member
  is a breaking change: it needs a `*REMOVED*` entry and a `feat!`/`fix!` commit. At
  release the unshipped entries move to `PublicAPI.Shipped.txt`. A NEW overload with
  optional parameters next to an existing one triggers RS0026; design it without a
  second optional-parameter overload.
- **Dependency-light library.** Do not add NuGet packages without good reason.
  This is a library consumed by others.

## C# conventions

Base rules: see Anvil C# Conventions. Additional WebSocket.Rx rules:

- `record` for message types.
- No XML docs. Code speaks through naming.

## Area guides

Area-specific rules live in `.claude/rules/`. Claude Code loads a file automatically when it reads or
edits a matching path; every other agent reads the matching file before working in that area.

| Working on | Read |
|------------|------|
| Unit or integration tests | `testing.md` (xUnit v3 patterns, timeouts, integration test bases, assertion patterns) |

## Commits & CI

**Conventional commits:** `feat:`, `fix:`, `perf:`, `docs:`, `chore:`,
`refactor:`, `test:`, `ci:`, `build:`, `deps:`.

Versioning: **Release Please** + conventional commits. Shared workflows from
`st0o0/github-workflows`.

| Workflow | Trigger | Purpose |
|----------|---------|---------|
| `ci.yml` | PR | slopwatch → restore → build → test with coverage |
| `release.yml` | push to main | Release Please PR; on merge: build → pack → NuGet publish → GitHub Release |
| `security.yml` | PR (deps changes) + weekly | Trivy filesystem scan |

## Build & test

Run `dotnet` commands from `src/` (the `global.json` there selects the Microsoft.Testing.Platform runner; from the repo root `dotnet test --solution` fails):

```shell
dotnet restore --locked-mode WebSocket.Rx.slnx
dotnet build --configuration Release WebSocket.Rx.slnx
dotnet test --configuration Release --solution WebSocket.Rx.slnx
dotnet test --configuration Release --project WebSocket.Rx.UnitTests -- --filter "FullyQualifiedName~AsyncLockTests"
dotnet test --configuration Release --project WebSocket.Rx.UnitTests
dotnet test --configuration Release --project WebSocket.Rx.IntegrationTests
dotnet run --configuration Release --project WebSocket.Rx.Benchmarks
```

Slopwatch runs from the repo root:

```shell
dotnet tool restore && dotnet tool run slopwatch analyze --fail-on warning
```

## Tech stack

- .NET 10 (`net10.0`), C# 14
- Central Package Management (`Directory.Packages.props`)
- R3 (reactive streams)
- xUnit v3 (`xunit.v3.mtp-v2`), NSubstitute
- BenchmarkDotNet (benchmarks)
- SourceLink, embedded debug symbols
- RecyclableMemoryStream, ArrayPool<byte>
