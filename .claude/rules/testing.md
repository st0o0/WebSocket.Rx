---
paths:
  - "src/WebSocket.Rx.UnitTests/**"
  - "src/WebSocket.Rx.IntegrationTests/**"
---

# Tests

## Test conventions

Base assertion and test philosophy rules: see Anvil Testing conventions.
WebSocket.Rx-specific patterns:

### Unit tests

- **xUnit v3** — not v2. Uses `Assert`, not FluentAssertions. **NSubstitute** for mocking.
- **Sync tests:** plain `[Fact]` / `[Theory]` — no `Timeout` (synchronous tests
  can't be cancelled via `CancellationToken`, so the timeout is ineffective).
- **Async tests:** `[Fact(Timeout = N)]` with inline millisecond values + pass
  `TestContext.Current.CancellationToken` through all async call chains.
  No `DefaultTimeoutMs` constants — use inline values per test:
  - Unit tests: `5000` default, `10000` for concurrency, `30000` for stress.
  - Integration tests: `15000` default, `30000` for stress/reconnection.

### Integration tests

- Full client↔server round-trips via `WebSocketTestServer` (in-process).
- Split by concern: Lifecycle, Connection, Reconnection, Sending, Receiving,
  Stress, Broadcast, KeepAlive, Encoding, ErrorHandling, Dispose, ResourceLeak, Property, Scenario, Stop.
- Inherit `ReactiveWebSocketClientTestBase` or `ReactiveWebSocketServerTestBase`.
- Both projects have `InternalsVisibleTo` access.

### Assertion patterns

- **No `Thread.Sleep`/arbitrary delay for async or reactive state.** Use
  `WaitForEventAsync`/`WaitUntilAsync`/`WaitForConditionAsync` from
  `TestBase` — they resolve on the real event/condition with a bounded,
  descriptive timeout instead of sleeping and hoping.
- Prefer `Theory`/`InlineData`/`MemberData` for small input/output sweeps;
  prefer separate named `[Fact]`s when each case needs a large distinct
  fixture — a readable failure name beats DRY in that case.
