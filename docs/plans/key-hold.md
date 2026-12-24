# Plan: hold support in desk-control (dk-9cb7a34a)

## Chosen scope

| Item | Decision | Why |
|---|---|---|
| A: `hold` tool, 1-10,000 ms, one key or button, one timed `during` key, all validated before the first down | keep | rows 1-3, 6 |
| B: guarded loop (Gate at least every 25 ms), reverse-order release in `finally`, frame only after release | keep | rows 4, 5, 8, 9 |
| B: if ups stay unsent after the existing retry, use the existing `short delivery` refusal (revokes the lease); no separate critical-failure or pending-recovery path | keep smaller | existing behavior already covers it |
| C: release outstanding downs from one static list on `McpServer.Shutdown`, `ProcessExit`, `CancelKeyPress`, `UnhandledException` | keep | row 7 for every exit that runs handlers |
| C: `Input/HoldRecovery.cs` companion process, private pipe and entry point, its tests and its validator scenario | deferred, pending Skippy's answer on row 7 | only covers a force-kill or native crash while hung; no stuck key observed. Docket item if deferred |
| D: `build-host-mcp/scripts/build-host/desk-tools.json` refresh | keep, sibling repo (not the developer's work) | the bridge serves `tools/list` from this snapshot |
| Independent validator | keep, one pass: F, left button, W+D, cancel, takeover, foreground loss, release before capture | outcome claim. Baseline: `hold` does not exist on the base SHA |

Where the text below mentions recovery or a companion, this table wins. `Validation` Baseline: unsupported tool on base.

## Owner asks (verbatim)

Source S = Skippy brief, 2026-12-24. Source T = [dk-9cb7a34a](docs/items/dk-9cb7a34a.md).

| # | Owner's words (verbatim, with source) | Slice | Real-data acceptance check | Status |
|---|---|---|---|---|
| 1 | “hold a key or mouse button for a given duration, and press-and-hold while other input happens, for walking.” (S) | A–B | Walk forward, turn diagonally during the walk, then resume forward movement on build-host. | kept |
| 2 | “Moonlight Peaks "Start Game" on a new farm needs F or the left mouse button held about 0.6 s; it's a hold-to-confirm.” (S) | A–B | Start a new farm using each hold method on separate attempts. | kept |
| 3 | “Walking needs WASD held for a duration.” (S) | A–B | Observe sustained movement in each direction and stopping after release. | kept |
| 4 | “The input guards stay intact: the owner's mouse movement stops the agent.” (S) | B | Owner moves the mouse two seconds into a walk. Movement ceases and interference is reported. | kept |
| 5 | “A hold must always release, on timeout, error or lease end; never leave a key stuck down.” (S) | B–C | Cancel, release and stop during separate walks. Observe stationary character afterward. | kept |
| 6 | “Cap the hold duration, for example at 10 s per call.” (S) | A | build-host refuses 10,001 ms without movement. A 10,000 ms walk ends automatically. | kept |
| 7 | “A hold always releases: on timeout, error, cancel, Stop, owner takeover, lease release or expiry, and process exit. No key or button is ever left stuck down.” (T) | B–C | Observe the game during interruption and server shutdown, including unexpected server exit in an isolated lease. | kept |
| 8 | “The input guards stay intact: owner mouse movement still stops the agent, and the guard is re-checked during the hold (release if the foreground becomes a remote-desktop or sign-in window).” (T) | B | Switch foreground during walking. Verify release and refusal before any subsequent action. | kept |
| 9 | “Return a frame after release.” (T) | B | Inspect the returned inline build-host image and compare with a subsequent screenshot. | kept |

## Goal

Add one bounded `hold` MCP tool supporting a key or mouse button and one overlapping input, with continuous safety checks, guaranteed cleanup paths and a post-release frame. Preserve existing tap behavior and serialized execution.

Diagnosis: none (new input capability, dk-9cb7a34a).

## Placement

All product paths below are relative to `src/DeskControl/`.

| Path | Responsibility |
|---|---|
| `Catalog.cs` | Advertise `hold` and its nested arguments using existing `Schema` validation. |
| `Tools.cs` | Register the input tool, delegate execution, reuse session gate, logging and frame publication. |
| `Input/HoldPlan.cs` (new) | Validate the complete request and resolve key/button events, coordinates and deadlines before injection. |
| `Input/HoldRunner.cs` (new) | Own the bounded wait, overlapping action, guard polling and release lifetime. |
| `Input/Input.cs` | Extract reusable pointer event construction and checked release delivery from existing click handling. Remain the sole native injector. |
| `Input/HoldRecovery.cs` (new) | Release-only fallback for unexpected server death, isolated from normal MCP execution. |
| `Program.cs` | Wire shutdown for both transports and the private recovery entry point. |
| `test/DeskControl.Tests/HoldTests.cs` (new) | Exercise hold planning, delivery, interruption and cleanup with intercepted input. |
| `test/DeskControl.Tests/Program.cs` | Invoke the suite and update the exact ordered catalog assertion. |

Keep `McpServer.cs`, `Lease.cs`, `InputGuard.cs`, `Typing.cs`, owner hooks and the project file unchanged unless implementation demonstrates a specific dependency.

## Sequence

1. **A — essential. Define the bounded contract.** Add `hold(duration_ms, key? | button+x+y+frame_id, during?, inline?)`. `during` is one nested `{key, after_ms, duration_ms}`. This supports W+D, a timed F press while walking, and keyboard input during a mouse hold. No recursion or persistent down state.
   - Require integer duration 1–10,000 ms, exactly one primary input, a valid button, current frame ID and in-bounds screenshot coordinates for mouse input. Require nonnegative offset and positive overlapping duration wholly within the primary interval. Reject duplicate physical keys and malformed combinations before any input.
   - Reuse `Typing.Chord` for single nonmodifier keys resolving to one scan-code down/up pair. Preserve extended flags and `Input.Tag`. Reject chords and `shift_enter` for holds. Preserve ordinary `key` support unchanged. Unity should see one sustained down followed by up, without Unicode or synthesized repeats.
   - `McpServer.Dispatch` already returns busy for competing calls, except cancellation and `end`/`release`. Scheduling the second input inside the same call avoids cross-call authority and an abandoned `key_down`. The tradeoff is one preplanned overlap per call.

2. **B — essential. Implement guarded execution and reliable release.**
   - Extract pointer construction from `Input.Pointer` so click, wheel and hold share absolute coordinate conversion and button mapping. Keep ordinary clicks at 80 ms and key taps atomic.
   - Track actual inserted downs per call using the accepted prefix and `ReleasesFor`. Begin timing with the primary down. Use a monotonic absolute deadline and waits of at most 25 ms, shortened to the next transition. Never extend the outer deadline or execute a missed secondary action late.
   - Run the existing `Tools.Gate` before every down and throughout the wait, including pointer checks while a button is held. Recheck owner modifiers, cancellation and lease validity before renewal. Preserve remote declarations, foreground identity, first interference refusal and second takeover stop. Repeated `Takeover.Begin()` keeps its 1,200 ms action window alive.
   - Keep pill pass-through limited to actual injection batches and their existing tail. Extending the current click `holding` flag across seconds would disable Stop. Polling alone must leave the pill clickable.
   - Release the secondary input at its deadline and all outstanding inputs in reverse order in `finally`. Cleanup bypasses guards, cancellation and UI dependencies. Retry only unsent ups, never downs. Surface exhausted retries as a critical failure, revoke control and retain pending recovery.
   - Add `hold` to `Tools.InputTools`. Log the attempt without raw key text. On success, release fully before `Sample.Settled` and `Publish`, then apply existing final authority checks. Support `inline:true` for remote use. Return no successful frame on interruption.

3. **C — essential. Cover shutdown and unexpected exit.**
   - Reuse `McpServer.Shutdown` cancellation and join for EOF, HTTP `/stop` and signals. Give stdio equivalent exit handling. Make cleanup idempotent and independent of the owner UI thread.
   - The build-host watchdog escalates to `Stop-Process -Force` after five seconds. [Windows forced termination](https://learn.microsoft.com/en-us/windows/win32/procthread/terminating-a-process) skips termination handlers. Use a small release-only companion hosted through the existing .NET runtime and product assembly, with a private inherited pipe, independent of the `desk-control` process-name kill.
   - Establish recovery before a hold, fail closed if unavailable, and synchronize outstanding release records with delivery. Disarm acknowledged ups. On parent death or deadline, send only outstanding tagged ups and exit. Serialize normal and fallback cleanup to prevent duplicate delivery. No public input endpoint, persistent service or additional package.
   - Tradeoff: a companion adds lifecycle complexity, justified by the ticket's process-exit requirement and build-host's actual force-stop path.

4. **D — essential. Make the feature discoverable remotely.** Coordinate the sibling `build-host-mcp/scripts/build-host/desk-tools.json` refresh from the candidate's initialized stdio `tools/list` result array. The bridge imports this static snapshot. Existing forwarding and cancellation need no changes.

## Tests

- `HoldTests.cs` uses fake clocks, waits, injector, foreground/pointer probes and capture following `InputGuardTests.cs`. Restore static seams in `finally`. Intercept recovery delivery too. Never inject real input.
- Cover duration boundaries, malformed overlap, unsupported keys, aliases resolving to the same scan code, stale frames, invalid coordinates and observe-only refusal with zero deliveries.
- Assert F/WASD scan flags, all three mouse buttons, W-down/D-down/D-up/W-up ordering, early secondary release, deadline enforcement and capture strictly after final up.
- Exercise partial delivery, throwing waits/probes, failed ups and suffix retries, modifier interference, foreground change, remote/credential refusal, takeover after 1,200 ms, Stop, expiry, cancellation, concurrent `release`, busy refusal and shutdown.
- Exercise recovery with an isolated test child and recording sink, including parent death, successful disarm and deadline races. Assert no duplicate or unrelated ups. Preserve existing click timing, pill hit-testing, child smoke and runtimeconfig checks.

## Verification

Implementer runs only the README fast gate from the repository root.

```powershell
dotnet build ComputerUse.sln -c Release --disable-build-servers
dotnet run --project test/DeskControl.Tests -c Release --no-build
git diff --check
dk check
```

Lead installs from local workstation after confirming the shared desk lease is free. Use the actual sibling launcher documented in `../build-host-mcp/docs/runbooks/build-host.md`.

```powershell
..\build-host-mcp\scripts\build-host\desk-session.ps1 -Action status
dotnet publish .\src\DeskControl\DeskControl.csproj -c Release --no-restore -o .\.tmp\desk-publish
..\build-host-mcp\scripts\build-host\desk-session.ps1 -Action deploy -DeskControlDir .\.tmp\desk-publish
```

Before deployment verify published `desk-control.runtimeconfig.json` has `runtimeOptions.rollForward` equal to `Major`. Preserve `<RollForward>Major</RollForward>` for build-host's .NET 9 desktop runtime. Deployment installs under `G:\desk-control-ci\desk-control\` and verifies ACLs.

Refresh the bridge snapshot, restart the bridge/client and confirm `desk-build-host` lists `hold`. The lead starts `desk_lease`, takes a fresh screenshot and drives Moonlight Peaks through MCP.

- On separate new-farm attempts, hold F and the Start Game button for 700 ms. Inspect each returned inline frame.
- Walk with each WASD key for 1,500 ms. Hold W for 3,000 ms with D from 1,000–2,000 ms. Confirm the character stops without further input.
- Perform the interruption and cap checks in the owner table. Coordinate disruptive lease shutdown checks. Confirm Stop remains usable and sticky HTTP stop persists.
- Finish with `release` and coordinated `desk_lease` stop.

## Validation

- Claim: Bounded holds deliver sustained and overlapping input and release on completion or revocation.
- Metric: Ordered down/up events, outstanding input count and frame ordering per scenario.
- Method: Independent `validator` on local workstation builds each SHA with the README Release command. Use an independent temporary driver through `McpServer.Handle`, intercept the injector and recovery sink, and exercise the real catalog, session and guard paths. Request F for 700 ms, left button for 700 ms, W for 3,000 ms with D during the middle second, then repeat with cancellation, takeover, foreground loss and parent exit. Record unsupported-tool refusal on the baseline. The lead separately confirms game behavior on installed build-host.
- Runs: 1 per SHA for each deterministic pass/fail scenario.
- Target: All requested transitions in order, zero outstanding inputs after every scenario, zero subsequent downs after revocation, successful capture only after release.
- Baseline: pending

## Docs

- `STRUCTURE.md` — record hold planning, execution, recovery and test responsibilities under existing layout bullets.
- `README.md`, `docs/FEATURES.md` — document bounded holds, overlap examples, frame requirements, cap, remote inline usage and release behavior.
- `docs/ARCHITECTURE.md`, `docs/DECISIONS.md` — record serialized in-call overlap, periodic guards and process-exit recovery.
- `docs/GOTCHAS.md` — document Unity scan-code holds, Stop pass-through, bridge snapshot refresh and deployment runtime requirements.

## Open questions / assumptions

- One scheduled secondary key satisfies the walking use case. Arbitrary action sequences and persistent cross-call holds are outside the proposed API.
- Existing docs describe 12-pixel takeover and an effective `--observe-only` CLI switch. The tree uses three position-changing moves within 250 ms and ignores that switch in `Program.cs`. Preserve current behavior and the internal observe-only guard.
- Absolute delivery remains subject to [Windows SendInput restrictions](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput). Simultaneous loss of both processes or OS refusal of every release cannot be guaranteed away. Report these limits explicitly.
- Planning only. No build, tests, installation or live verification performed.