## Chosen scope (orchestrator, 2026-12-16; supersedes the draft below where they conflict)

Transport and launch are decided by the build-host-side plan (build-host-mcp `docs/plans/build-host-interactive-desktop.md`, owner: build-host-mcp lead): console lease via tscon, launcher starts desk-control in maintainer's interactive session, local workstation reaches it with `ssh -L`. The draft's named pipe, ssh stdio relay and scheduled-job design below are **cut**. This repo only builds the desk-control side.

Owner ask row 1 stays **kept** (no narrowing): A3 RimWorld end-to-end acceptance remains, run by the RimWorld lead after A1/A2; it needs no code in this repo.

| # | Item | Verdict | Why |
|---|---|---|---|
| 1 | Refactor MCP loop in `Program.cs` into `Handle(string line)` returning reply or null; stdio loop calls it | **keep** | Needed to serve the same loop over HTTP; no new Transport/ folder unless Program.cs passes ~150 lines |
| 2 | `--http <port> --token-file <path>`: POST `/mcp` on 127.0.0.1 only, bearer token (constant-time compare, read from file), JSON reply, 202 for notifications, no SSE/session ids; same-port rule documented for `ssh -L` | **keep** | The build-host contract; screenshots already inline |
| 3 | Clean stop: authenticated `POST /stop`, plus CancelKeyPress/ProcessExit/SIGTERM, exits via existing cleanup (purges frames) | **keep** | The "stop signal" and stop flag ask in one piece |
| 4 | Sticky owner stop in `--http` mode only (~10 lines): after Stop pill / takeover / stop chord, refuse a new session | **keep** | Otherwise an RDP owner's Stop is silently undone by the lead's next call. Departs from local ruling 8 auto-restart in HTTP mode only; local unchanged |
| 5 | Check Stop pill visibility/clickability and mouse takeover over a real RDP client (Glow uses display-affinity exclusion) | **keep as a check** | Code (`--rdp-visible`) only if the pill is invisible; do not build speculatively |
| 6 | Small tests in `test/DeskControl.Tests/Program.cs`: Handle parity, HTTP 401 without token / initialize with it / exit after /stop | **keep** | Fast gate: build, test project, `git diff --check`, `dk check` |
| 7 | Docs: STRUCTURE.md layout, README + FEATURES "build-host / HTTP mode" paragraph (flags, token, /stop, sticky stop, one-line `claude mcp add --transport http` registration), one DECISIONS line | **keep (small)** | |
| 8 | Real acceptance by the validator on build-host via the build-host launcher + tunnel: Calculator digit click read back, Stop pill then next call refused, /stop exits and no PNGs remain, RDP mouse takeover | **keep** | Needs the build-host spike (live desktop, non-black frame, resolution) first |
| 9 | `--relay`, named pipe host, `Transport/McpServer.cs`, WTS interop `Remote/InteractiveDesktop.cs`, `RemoteRun.cs`, remote gates in Tools/ScreenGuard, `register-build-host.ps1`, `start-build-host.ps1`, Command Deck schedule_job path, `docs/desk-control-build-host.md`, extra RDP/SSH-loss validator runs | **cut** | Superseded by the HTTP+lease contract; speculative |
| 10 | Stale-doc cleanup (ruling 8 leftovers, ignored --observe-only, frame_id validity, takeover rule description) | **deferred** | File a Docket item |
| 11 | A3 optional launch-friction slice | **cut** | |

Open for the build-host-mcp lead: their `desk-session.ps1` copies the published desk-control output to `G:\desk-control-ci\` and passes port + token file (draft path `G:\computer-use-ci` is void). Open for the owner (via Skippy): none beyond the build-host plan's console-lease questions (cd-ci disconnect, RimWorld ownership).

Validation (kept from draft, scoped to item 8): independent validator on build-host; Baseline pending.

---

# Draft plan (Astra, superseded in part by the Chosen scope above)

## Owner asks (verbatim)

| # | Owner's words (verbatim, with source) | Slice | Real-data acceptance check | Status |
|---|---|---|---|---|
| 1 | "For testing on build-host i prefer to have the agent drive the test itself scripts can generate false positives." (owner, dk-3571e394, 2026-12-16) | A1–A3 | A local workstation lead reads build-host's actual Calculator screen, chooses and clicks a digit, then reads the changed display. Subsequently it drives a real RimWorld mod scenario on build-host, identifies the expected and observed in-game behavior from returned screenshots, and reports failure or uncertainty when the expected change is absent. No scripted gameplay or script-generated verdict. | kept |

## Goal

Run the existing `desk-control` server in build-host's live `maintainer` desktop and expose it as an opt-in stdio MCP server to a local workstation lead. Prove the complete screenshot, input, visual verification and owner takeover loop before installing RimWorld.

**Diagnosis:** none (new deployment capability, dk-3571e394).

**Live-test prerequisite:** build-host currently has `cd-ci` active on the console and `maintainer` disconnected. Windows 10 Pro RDP can displace the console user. The owner must establish a live `maintainer` desktop without disrupting the protected account before remote acceptance can proceed.

## Placement

Keep one Windows .NET 8 executable with three entry modes. Preserve the existing local stdio mode. Add an interactive pipe host and a session-0 stdio relay.

| Path | Responsibility and rationale |
|---|---|
| `STRUCTURE.md` | Update `## Layout` first. Record the transport, remote-session, deployment and test boundaries. |
| `src/DeskControl/Program.cs` | Parse mutually exclusive modes and compose their dependencies. Construct `FrameStore`, `Tools` and owner UI only on the desktop-serving side. |
| `src/DeskControl/Transport/McpServer.cs` | Extract the existing JSON-RPC loop from `Program.cs` into a stream-backed runner. Share initialization, catalog, serialization, cancellation and EOF handling between local stdio and the interactive pipe. |
| `src/DeskControl/Transport/DesktopPipe.cs` | Own local named-pipe creation, access restrictions, peer verification, one-client admission and bounded connection wait. |
| `src/DeskControl/Transport/StdioRelay.cs` | Pump stdin/stdout and the pipe concurrently without interpreting MCP messages. Own transport shutdown and diagnostic output. |
| `src/DeskControl/Remote/InteractiveDesktop.cs` | Query the process's Windows session identity, connection state, RDP protocol and input desktop. Contain the additional WTS interop. |
| `src/DeskControl/Remote/RemoteRun.cs` | Own the single remote run, terminal revocation, connection cancellation and cleanup coordination. Keep this policy separate from local lease renewal. |
| `src/DeskControl/Owner/OwnerUi.cs` | Connect remote session-change notifications and stop callbacks to `RemoteRun` on the existing STA thread. Preserve local `Begin` behavior. |
| `src/DeskControl/Tools.cs` | Apply the optional remote lifetime gate at session acquisition, input batches and image publication. Reuse existing tool implementations and frame mapping. |
| `src/DeskControl/Capture/ScreenGuard.cs` | Pass the remote gate through `Sample.Settled` so each capture attempt can abort, including scrolling and waits. |
| `scripts/setup/start-build-host.ps1` | Fixed interactive task entry point. Validate installation and project paths, run the host synchronously, propagate its exit status. No application-control logic. |
| `scripts/setup/register-build-host.ps1` | Preview or apply the separate project-local SSH MCP registration on local workstation, following `register.ps1` conventions. Leave existing local registrations untouched. |
| `test/DeskControl.Tests/Program.cs` | Invoke the new suites from the existing dependency-free test executable. Retain the real local child smoke. |
| `test/DeskControl.Tests/TransportTests.cs` | Stream framing, relay lifecycle and pipe integration tests. |
| `test/DeskControl.Tests/RemoteRunTests.cs` | Remote desktop eligibility, revocation, cleanup and local compatibility tests. |
| `docs/desk-control-build-host.md` | Deployment, owner handoff, operating procedure, failure recovery and real-app acceptance checklist. |
| `README.md`, `docs/ARCHITECTURE.md`, `docs/DECISIONS.md`, `docs/FEATURES.md`, `docs/GOTCHAS.md` | Correct the living documentation and distinguish local operation from build-host operation. |

No separate service, network listener, MCP SDK migration, Command Deck source changes, new tool definitions or gameplay automation framework. Keep code files below approximately 800 lines.

## Sequence

### A1 — local workstation to build-host, one screenshot and one click

1. **essential — Establish the desktop and deployment contract.**

   Use a persistent, connected, unlocked RDP session as `maintainer`, with a fixed-resolution window kept visible on local workstation. The RDP client supplies desktop availability and lets the owner watch. Input and capture execute directly inside build-host.

   - Verify the actual Windows build supports the current target and display-affinity behavior, and that the .NET 8 Desktop Runtime is available. Prefer the existing Release build with its complete runtime files. Use a self-contained Windows publish if the runtime is absent and the build environment supports it.
   - Verify the SSH identity resolves to `maintainer` and can communicate with the interactive process at compatible integrity levels. Do not assume the existing `build-host` SSH alias satisfies this.
   - Use `G:\computer-use-ci\` for the deployed product and task entry point, and `G:\rimworld-ci\` as the server's fixed project root for this consumer. Validate existing contents and avoid overwriting unrelated files.
   - Never touch Plex, `E:\`, `C:\ProgramData\CommandDeckCI`, `cd-ci`, or `G:\ci`. No reboot, account changes, automatic logon, session transfer with `tscon`, or RDP policy changes.
   - Abort if connecting would displace `cd-ci`. The current disconnected `maintainer` session and its `explorer.exe` are insufficient evidence of a usable desktop.

   **Tradeoff:** a persistent RDP client costs an attended desktop connection. It avoids storing logon credentials and commandeering the protected console. Unattended operation after reboot is outside this slice.

2. **essential — Extract and prove the shared MCP transport.**

   Move the JSON-RPC loop from `Program.cs` into `Transport/McpServer.cs`. Keep the local command line, UTF-8 newline framing, protocol negotiation, ten-tool catalog, busy refusal, request-ID cancellation, `end` handling and EOF behavior unchanged.

   Preserve concurrent reading during an active tool call and serialized response writes. Run the existing local child smoke before adding the remote modes.

3. **essential — Add the one-connection interactive host and relay.**

   Recommended connection shape:

   `local workstation lead → ssh -T build-host → desk-control --relay → build-host-local named pipe → desk-control --interactive-host --project G:\rimworld-ci → maintainer desktop`

   - Schedule the interactive host separately through `mcp__command_deck__schedule_job`, using the task-scheduler engine and principal `build-host-maintainer-interactive`. Deploy `start-build-host.ps1` as the approved `G:\computer-use-ci\script.ps1` entry point and invoke it with the required `C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe -File G:\computer-use-ci\script.ps1` form.
   - Use a single explicitly initiated job per run. Disable recurrence and automatic restart. The script waits for the host to finish. SSH never creates or modifies a scheduled task.
   - The host checks the interactive desktop before accepting connections. Session 0, the wrong user, a disconnected session or an inaccessible desktop must fail closed.
   - Create one fixed, project-specific pipe with a `maintainer`-only ACL, first-instance protection and remote pipe clients rejected. Verify the expected peer identity on both ends. Refuse a second server or client. Windows supports these protections through [CreateNamedPipe](https://learn.microsoft.com/en-us/windows/win32/api/namedpipeapi/nf-namedpipeapi-createnamedpipew).
   - Give the host a bounded initial connection wait, proposed two minutes. Give the relay a short connection timeout with a clear host-unavailable diagnostic.
   - Pump bytes in both directions. No PowerShell line conversion, pseudo-terminal, stdout banners, message-size assumptions, automatic reconnect or input replay. Send diagnostics to stderr.
   - Close both sides on EOF, broken pipe or terminal revocation. Cancel outstanding work, allow outstanding input releases, dispose the UI and frame store, and exit the scheduled process.

   **Tradeoff:** explicit scheduling before MCP connection adds one orchestration step. It keeps interactive startup within the approved principal and avoids a permanently running desktop-control endpoint. The pipe authenticates the Windows identity, not an individual Command Deck conversation.

4. **essential — Make the first remote run safe to stop.**

   `RemoteRun` owns a single control lifetime from host admission through termination. Query the current process session dynamically, never hard-code session 2. Require `WTSActive`, the expected user, an RDP connection and an accessible input desktop. Subscribe to lock, disconnect, logoff and session-transition notifications.

   `Session.Desktop()` alone is insufficient. Microsoft documents that [OpenInputDesktop can succeed in a disconnected session](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-openinputdesktop). Use [WTS session information](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/ne-wtsapi32-wts_info_class) and [session-change notifications](https://learn.microsoft.com/en-us/windows/win32/termserv/wm-wtssession-change) together.

   Apply the gate before `OwnerUi.Begin`, each input batch, each capture attempt and publication of a result. Recheck after settling. Terminal revocation must prevent a late frame from being returned or retained.

   Preserve local automatic restart under Ruling 8. In remote mode, Stop, second takeover, idle expiry, desktop loss, `end`, active-call cancellation, UI failure or transport loss terminate the run. A subsequent `status`, screenshot or client reconnect cannot silently acquire fresh control. Resumption requires a new explicit host launch.

5. **essential — Register one lead and prove Calculator.**

   `register-build-host.ps1` registers `desk-control-build-host` with local scope in the local workstation RimWorld project. Use the absolute SSH executable, the verified host alias, noninteractive authentication, no PTY and the fixed remote relay command. Retain normal host-key verification. The relay accepts no caller-supplied project path.

   Keep the remote server off by default. Skippy enables it for one conversation through `control_session`. Start a fresh lead after registration and verify the actual server and tool list. The existing dk-3c2e74a4 records that reconnecting an already running lead may fail to discover a newly registered server. Do not enable the local and build-host desktop servers together for this test.

   Use the existing `screenshot(inline:true)` result. It already contains MCP `image/png` data, dimensions, frame ID and the remote path. No SSH file fetch or new screenshot tool is necessary.

   The owner opens Calculator on build-host. The lead reads the returned image, chooses a visible digit, clicks using that image's coordinates and obtains another inline screenshot to read the new display. The owner independently observes the change over RDP.

   **A1 exit:** the lead sees the actual build-host image, its selected click changes that desktop exactly once, the owner sees the change, and `end` removes the session frames and closes the host. No Steam dependency.

### A2 — Owner takeover and failure recovery

6. **essential — Prove the actual RDP handoff.**

   Keep the existing mouse semantics from `Owner/MouseTakeover.cs` and `MouseWatcher.cs`.

   - A real click, wheel gesture or three position-changing moves within 250 ms counts while the agent acts, including the 1.2-second action tail.
   - The first takeover interrupts the action. The lead must pause and inspect the owner-interference result before deciding whether to continue. Never automatically replay the interrupted action.
   - A second qualifying takeover within ten seconds ends remote control. Idle movement does not count.
   - The owner can click the visible **Agent active | Stop** pill. Verify it is visible and clickable through the actual RDP client, including immediately after the existing injection pass-through period.
   - Preserve the 80 ms Unity click hold and outstanding button-up delivery. Revocation prevents subsequent input batches. Already delivered input cannot be recalled.

   The owner connects as `maintainer` before the run, watches the same desktop and takes control directly. A later reconnect or session transition ends the old run before another can start. Disconnecting RDP is the independent fallback if the owner cannot reach the pill.

   `Owner/Glow.cs` currently applies capture exclusion to both overlays. [Windows display affinity](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity) makes visibility over RDP a real acceptance question. If the pill is absent or unusable, block A3 and address remote overlay visibility in `Owner/Glow.cs` while preserving local behavior.

7. **essential — Prove failure cleanup and screenshot handling.**

   Exercise lock, RDP disconnect, SSH termination, idle expiry, double connection and owner stop during a multi-batch action. Confirm the host exits, input ceases and neither reconnection nor another tool call resumes the old run.

   Keep `FrameStore`'s existing three-PNG bound, redacted JSONL logs, project-local storage and startup reaping. Inline images can survive in the local workstation client or Command Deck history. Use a cleared `maintainer` desktop containing only the test application and non-sensitive content. End control before credentials, Steam Guard or personal dialogs appear.

   Whole-screen capture remains deliberate. Treat blank, stale, unexpected or ambiguous images as a reason to halt. `Sample.Settled` can return the latest moving frame at timeout, and `Tools` uses the most recently published mapping without enforcing `frame_id` freshness. Obtain a fresh inline screenshot after input, scrolling, resizing or unexpected changes. Never infer success from an MCP acknowledgement.

### A3 — RimWorld as the first consumer

8. **essential — Prepare Steam and the real game.**

   Steam is already installed, with an existing `the local Steam library` and approximately 68 GB free. RimWorld is absent. Have the owner sign into the licensed account and complete installation through Steam while desktop control is stopped. Prefer the existing library after checking available space for the selected mods and DLC.

   Coordinate an exclusive account test window across machines. If another game is running on that account, defer the test. Do not terminate another game, force a session takeover or change account-sharing settings.

   build-host's RTX 2060 and 32 GB RAM comfortably exceed [RimWorld's published minimum graphics and memory requirements](https://store.steampowered.com/app/294100/RimWorld/). The remaining uncertainty is rendering and input through this Windows 10 RDP session. Start windowed at a fixed resolution, verify readable moving game frames and test a real checkbox or menu action. No driver changes or graphics-policy changes in this scope.

9. **essential — Have the lead conduct a real mod test.**

   Use the RimWorld project's actual mod build, dependencies, supported game version and a disposable test colony or save. Record the build identity, enabled mod list, scenario, expected visible behavior and starting state.

   The lead launches or navigates the game through MCP, confirms the mod is active, chooses actions from current screenshots, exercises a mod-specific behavior and inspects the resulting game state. Include a negative or unchanged-state check capable of exposing a false positive.

   Report the observed behavior, discrepancies and confidence. Missing evidence, a frozen screen, an unexpected dialog or an unchanged expected control is a failed or inconclusive test. Build scripts may prepare files. Gameplay decisions and the verdict remain with the agent.

   Finish through the game UI without overwriting owner saves, exit the game, call `end`, disable the conversation grant and release the Steam account window.

10. **optional — Reduce launch friction after acceptance.**

    Consider a single orchestrator operation that schedules the approved host and enables the existing server registration together. Keep universal project resolution and global machine-wide arbitration in dk-3c2e74a4 and dk-49b08569 respectively. Neither is required for the single-project, single-client proof.

## Tests

| Suite | Required coverage |
|---|---|
| `test/DeskControl.Tests/TransportTests.cs` | Existing MCP initialization and exact tool inventory through the shared runner. Fragmented UTF-8, large inline PNG responses, concurrent cancellation, busy refusal, clean stdout, EOF in either direction, failed peer admission, second-client rejection, timeout and no replay. Exercise real child processes and a real local named pipe. |
| `test/DeskControl.Tests/RemoteRunTests.cs` | Reject session 0, wrong identity, disconnected or locked sessions, failed WTS queries and failed UI startup. Revoke between capture samples, before publication, during typing and during the click hold. Verify release delivery, frame purge and terminal refusal after every stop reason. |
| `test/DeskControl.Tests/Program.cs` | Retain existing local restart-after-stop, restart-after-end and cancellation tests. Extend the child smoke to decode an inline PNG and compare dimensions with returned metadata. Preserve existing coordinate mapping, takeover timing and click-hold coverage. |
| `scripts/setup/register-build-host.ps1` | Dry-run output contains only the intended project-local SSH registration, fixed relay path and distinct server name. Reject invalid local project paths. Preview must make no registration change. |
| Real build-host acceptance | Calculator, visible Stop pill, physical RDP mouse takeover, disconnect, SSH loss, session cleanup and actual RimWorld behavior. Offline substitutes cannot establish these outcomes. |

## Verification

The implementer runs the documented fast gate on an unlocked Windows build desktop with the required .NET 8 reference packs.

```powershell
dotnet build ComputerUse.sln -c Release --disable-build-servers
dotnet run --project test/DeskControl.Tests -c Release --no-build
git diff --check
dk check
```

Then verify deployment and registration previews, the interactive task's actual identity and session, and the clean MCP handshake from the intended fresh local workstation lead. Check that `G:\rimworld-ci\.tmp\desk\` contains only the expected bounded images and redacted logs during a run, and no session PNGs after clean termination.

Confirm the owner can describe what is happening from the RDP view, stop it, and retain control after the lead attempts another request.

No build, deployment, registration, remote connection or live test was performed during planning.

## Validation

- Claim: A local workstation lead can visually drive build-host's interactive desktop, verify a real RimWorld mod behavior and relinquish control reliably to the RDP owner.
- Metric: Successful real desktop action and independent visual readback, successful owner-stop and disconnect cases, zero subsequent unauthorized input batches or returned images, and an evidence-backed mod verdict.
- Method: Independent `validator` runs A1–A3 on build-host with the owner present and a fresh opted-in RimWorld lead. First record the pre-change availability of the remote MCP route. On the candidate SHA, observe an agent-selected Calculator digit change from both endpoints. In separate runs exercise the Stop pill, two qualifying mouse grabs, RDP disconnect and SSH termination, attempting a follow-up action after each. Check frame cleanup and a fresh explicit restart. Finally observe the lead exercising the selected real mod scenario and compare its reported outcome against the RDP view. Use no scripted gameplay.
- Runs: One per SHA for each deterministic pass/fail scenario, with independent host launches for terminal-stop cases.
- Target: All applicable remote desktop and handoff checks pass. Each Calculator click changes the intended display exactly once. No control resumes after terminal revocation without a new launch. The mod report agrees with independently observed game behavior, including when the mod itself fails.
- Baseline: pre-change SHA 1b26f93 has no HTTP mode, so the remote route does not exist (unavailable by construction; no measurement possible). Post-apply: the build-host Calculator/Stop//stop checks above run by the validator after the build-host-mcp spike + launcher; this slice is not "done" until that reports. Slice-level evidence: 167 checks incl. real HTTP child (401/initialize/screenshot//stop exit 0).

## Docs

- `STRUCTURE.md` — Add transport, remote-session, deployment and focused test responsibilities. Remove stale picker ownership.
- `README.md` — Separate local and build-host startup, prerequisites, registration, shutdown and current mouse takeover behavior.
- `docs/ARCHITECTURE.md` — Document the SSH relay, interactive pipe host, single remote lifetime, capture and input boundaries.
- `docs/DECISIONS.md` — Record persistent RDP, principal-controlled launch, local named pipe, inline images and remote terminal revocation.
- `docs/FEATURES.md` — Document actual screenshot coordinate semantics, remote opt-in and owner handoff.
- `docs/GOTCHAS.md` — Record Windows 10 console displacement, disconnected desktops, RDP overlay visibility, image retention, moving game frames and Steam account contention.
- `docs/desk-control-build-host.md` — Provide the complete operating checklist, protected-resource boundaries, deployment paths, task invocation, registration, owner recovery and RimWorld acceptance procedure.

Several existing descriptions are stale against the tree. Ruling 8 supersedes window pinning, OCR and focus checks. `Program.cs` currently ignores `--observe-only`. `Tools.cs` does not enforce the documented 30-second frame-ID validity. Mouse takeover uses the three-move burst rule, and the merged click-hold change uses separate down and up batches. Correct these descriptions without expanding this change into unrelated behavior fixes.

## Open questions / assumptions

- **Protected console availability.** Assume the owner can arrange an active `maintainer` RDP desktop without disturbing `cd-ci`. The supplied snapshot does not establish that condition. If unavailable, implementation and offline tests can proceed, but build-host acceptance remains blocked.
- **SSH identity.** Assume a verified `maintainer` SSH route already exists or can be provided through the normal machine-access arrangement. A mismatched identity blocks the proposed pipe connection. Do not widen the ACL or use the protected account.
- **Remote restart policy.** Recommend terminal revocation for build-host because automatic renewal would let a remote client retake the owner's desktop immediately. This deliberately differs from local Ruling 8 behavior, which remains unchanged.
- **Screenshot retention.** Assume non-sensitive Calculator and game screenshots are acceptable in the selected lead's history. This does not authorize work desktops, credentials or private owner content.
- **RimWorld scenario.** Assume the RimWorld lead supplies the actual mod build and a concrete expected behavior from its current test work. Select that case before A3 validation. No mod-specific test implementation belongs in `computer-use`.
- **Docket scope.** dk-3571e394 is design-only. The related universal-registration item remains separate. `dk show --json` and filtered `dk list --json` returned `DOCKET_NOT_A_REPO` in the planning sandbox despite Git recognizing the checkout. Both supplied item bodies were read directly. No item was claimed or changed.