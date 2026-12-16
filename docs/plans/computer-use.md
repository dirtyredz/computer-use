# computer-use plan (orchestrator-assembled 2026-12-16)

Status: **PLAN ONLY, awaiting owner agreement. No build, no registration, no CD change.**
Sources: Astra draft (below, unchanged), `trim-report.md` (Astra trimmer), `benchmark-evidence.md` (web research, many items UNVERIFIED).

## Owner asks (summarized)

| # | Owner's words (summarized, with source) | Slice | Real-data acceptance check | Status |
|---|---|---|---|---|
| 1 | "Bring it into Command Deck" (owner, 2026-12-16; Claude computer use: desktop screenshots + mouse + keyboard control) | S3 | A real CD conversation opted in for one project gets a screenshot of Notepad and a confirmed click on Calculator; a second conversation cannot. | kept |
| 2 | "sounds like we would have to build our own that could interact with any app even the remote desktop. new project new lead" (owner, 2026-12-16, ROADMAP) | S0-S2 | Own server drives Notepad/Calculator, then a real mstsc session to a throwaway local VM. | kept |
| 3 | Main use: day job through the remote desktop/remote-desktop window: driving the remote desktop, work coding agents, navigating pages, checking drafted PRs (Skippy brief, 2026-12-16) | S2 + "guided navigation" usage | Observe-tier reading of a synthetic PR/agent page in the VM. Real work systems are out of scope until a separate owner decision. | kept |

## Chosen scope (orchestrator, after trim)

| Item | Decision | Why |
|---|---|---|
| Own C#/.NET stdio MCP `desk-control` | **Keep** | Win32 capture/input/hotkey/consent UI in one runtime; third-party servers lack safety gating or RDP evidence. |
| S0 one-day RDP feasibility spike (capture method, scan code vs Unicode, click mapping, stop chord with mstsc focused, focus-change guard) | **Add, first** (trimmer C-order) | Benchmark found zero RDP evidence anywhere; prove pixels/input/stop before architecture. Synthetic content, local then VM only. |
| S1 standalone supervised MCP: tools screenshot/click/type/key/scroll/end; owner-picked window; hard 15-min lease; physical + visible stop; memory-only screenshots default; one bounded synchronous local confirmation per input action | **Keep** (read-only slice folded in) | Meets owner guardrails with least machinery. |
| S2 standalone RDP acceptance (mstsc to throwaway VM, one proven config) | **Keep** | The actual use case. |
| S3 CD attachment: first a disposable-profile synthetic-image persistence experiment; then CD-owned, query-scoped stdio config for one opted-in conversation, direct-owner turns only, revoke on turn end/removal/retire | **Keep, deferred until S2 passes** (trim C1/C2) | Retention and opt-in are mandatory; named pipe, transient SDK queries and image suppression are built only if the experiment shows they are needed. If isolation cannot be shown, model-visible screenshots stay blocked. |
| Windows.Graphics.Capture / D3D11 | **Conditional** (try PrintWindow first; switch if mstsc is blank/stale) | C4 |
| Multi-monitor/mixed-DPI, smart sizing/fullscreen, screen-settle waits, crop tools, perf harness | **Defer** (Docket when S2 shows need); S1 refuses unsupported configs | C5, C6, C11 |
| Named-pipe call attribution, async approval polling, external allowlist.json, Roslyn architecture tests, abandoned-dir reaper, many scripts/docs | **Cut** unless a demonstrated failure requires them | C2, C3, C7-C10 |
| Confirmation tiers: Observe (one session approval) and Supervised Drive (one explicit local decision per input op, shown with marked click point / full text / exact chord). No auto-approved clicks, typing, scroll or timed drive window. "Guided navigation" = owner navigates, agent observes; no extra machinery | **Keep** | Pixels cannot identify Send/Merge; per-action confirm is the only guarantee that does not depend on button recognition. Cost cut by a single local gesture, no chat round trip. |
| Validation: 4 scenarios (V1 operate exactly one target; V2 stop <=1 s + expiry + reapproval; V3 consequential actions blocked on offline harmless harness incl. Enter/Ctrl+Enter/click; V4 conversation + screenshot isolation), independent `validator`, Notepad/Calculator first, then throwaway VM; ~15-25 behavioral tests + stdio smoke | **Keep, consolidated** | Timing target (5 s) is recorded, not a release gate. |
| Production boundary | **Keep, hard** | Nothing touches production systems; no work data in non-work memory/Docket/transcripts; synthetic fixtures only. |
| Screenshots: memory-only by default; if retained, latest only under `<project>/.tmp/desk/`, deleted at session end | **Keep** | Satisfies "only in calling project folder with retention". |

Felt target (proposed, unmeasured): in the VM, find and click a Calculator button in two model action requests and one owner confirm; tool-side screenshot p50 <=300 ms / p95 <=800 ms; stop halts input <=1 s.
Benchmark verdict: build own, borrow patterns from sshh12/windows-computer-use-mcp (per-window capture, scan codes) and CursorTouch/Windows-MCP (consent, takeover hotkey); do not depend on Windows-MCP (CVE-2026-48989 fixed 0.7.5, default telemetry, publisher mismatch). Claim "desktop app treats RDP as see-only" is VERIFIED only in the installed bundle text, not Anthropic docs.

Owner questions to settle: (1) read-only vs drive, (2) native mstsc vs browser-based remote desktop (browser changes the answer to isolated Playwright), (3) own server (plan) vs third-party, (4) accept per-action confirmation friction, (5) accept that desktop-enabled CD turns may lose disk resume if the persistence experiment requires it.

---

# Astra draft (unchanged; its own "Chosen scope" heading is superseded by the table above)


**Diagnosis:** none (new capability in an empty scaffold).

## Chosen scope

### Stack

**C# / .NET 10, Windows desktop, local stdio MCP.** One executable using the [official C# MCP SDK](https://github.com/modelcontextprotocol/csharp-sdk), Win32 interop and a dedicated Windows UI thread. No HTTP listener, background service, installation inside the remote desktop or administrator privileges.

Copy Zoom and GCal’s small server layout, exact tool inventory, locked dependencies and stdio smoke tests. Copy `messages-mcp`’s immutable requests, local `Approver`, single-use decisions and architecture tests.

The language departure is deliberate. Windows capture, DPI handling, native consent UI and global hotkeys are the core of this project. C# supports them in one runtime. Node would require a native bridge, Go adds WinRT/COM integration work, and Python adds runtime packaging and dependency management. The tradeoff is another language in the MCP collection.

**Smallest first slice — S1, “See one window.”** Select a real Notepad window locally, approve a 15-minute read-only session, capture its client area, inspect the result locally and prove cleanup and revocation. No input implementation or CD registration required to prove this slice.

### Attachment and privacy

Register `desk-control` in the calling project’s **local-scope** entry in `~/.claude.json`, using an absolute executable path and the approved project root. [Claude Code’s MCP scope documentation](https://code.claude.com/docs/en/mcp#local-scope) confirms that local scope is private to that project.

Skippy enables it through `control_session` with `{conversationId, action:"mcp", servers:["desk-control"], enabled:true}`. Check the returned `applies` and fresh MCP status. Recreate the query when pending. Skippy disables it with `enabled:false`. Never add it to `leadDefault`, project `tool-access.json`, mail definitions or a blanket tool permission.

**Research correction.** The existing grant plumbing is sufficient for discovery. Three findings in the current CD tree require additional safeguards for actual use.

- `mcp/grants/service.js` allows unrestricted conversations to load configured servers. A lead can also self-add a non-mail server. Discovery cannot authorize desktop access.
- `sdk/session-env.js` supplies no trusted conversation identity or attendance proof to stdio. Grants persist across restarts until removal or archive.
- `query-runner.js`, `sdk/images.js`, `sdk/history.js` and `services/attachments.js` import inline tool images into durable CD storage. The SDK also persists transcripts by default. Returning a PNG through ordinary MCP, or reading its path through another tool, violates project-only retention.

Keep S1–S2 standalone. **S3 requires a bounded CD integration** for trusted call attribution and transient image handling. Preserve existing grant machinery. No new dashboard UI, embedded computer-control engine or SDK fork.

For a desktop-enabled query, require a fresh, explicitly attended generation with [SDK session persistence disabled](https://code.claude.com/docs/en/agent-sdk/typescript), no resume, and image removal before CD attachment import, tracing or normalization. Preserve the prior durable conversation identity and history. The tradeoff is that desktop turns cannot be resumed from disk. Validate this isolation before exposing screenshots to a model.

### Operating contract

| Boundary | Required behavior |
|---|---|
| Tools | `screenshot`, `click`, `type`, `key`, `scroll`, plus `status` and `end`. No shell, arbitrary API invocation, clipboard, window switching or unattended macro facility. |
| Session | One owner-selected HWND, PID, process creation time, executable path and exact title. Show project, conversation, target, permission tier, expiry and stop key locally. Reapproval required for target identity or title changes. |
| Attendance | CD issues a single-use call reference through its trusted PreToolUse hook. A local, current-user-only named pipe validates the reference against the live conversation, generation, direct owner turn, tool and arguments. Refuse missing evidence, schedules, routines, background turns, subagents and stale grants. Local owner approval remains mandatory. |
| Time | Monotonic 15-minute hard deadline from approval, no sliding renewal. Recheck before each capture and input operation. Expiry cancels pending decisions and requires fresh approval. |
| Stop | Dedicated message loop with [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey), proposed Ctrl+Alt+Shift+Backspace, plus a visible local Stop control. Require successful registration and a focused-target preflight. Ctrl+Alt+Pause conflicts with [mstsc shortcuts](https://learn.microsoft.com/en-us/windows/win32/termserv/terminal-services-shortcut-keys). Stop atomically revokes authority, cancels queued input and releases held keys/buttons. |
| Revocation | Stop, expiry, lock, disconnect, target destruction, CD grant removal, query retirement, pipe loss and stdin EOF revoke immediately and clean up. A saved CD grant never restores a previous approval. |
| Confirmation | Every input request requires a fresh local owner decision in drive mode, including clicks, scrolling, text and chords. This covers send, merge, submit, approve, purchase and delete through buttons, shortcuts and unexpected application bindings. No blanket drive approval. |
| Storage | Keep only the latest capture under `<approved-project>/.tmp/desk/<random-session>/`, owner-only access. Reject arbitrary paths, traversal and reparse-point escapes. Replace superseded frames, delete on end and reap abandoned session directories at startup. No system-temp copies, image logs, clipboard, telemetry or retained thumbnails. |

The lead describes the intended effect and raises the confirmation by requesting the action. The server returns `confirmation_required` with a request ID and displays a non-activating local review panel showing the exact action, target, current frame and marked click point or complete text/chord. Only the local approval callback can authorize it. Poll through `status`. Rejection, timeout, changed arguments, changed frame or lost focus discard the request. Consume approval once. Never retry an uncertain delivery automatically.

Pixels cannot reliably identify a Send button, an implicit form submission or the remote application behind mstsc. Button recognition supplies no authority. An RDP grant covers everything visible inside that approved client. The owner must understand this limitation.

### Capture, coordinates and RDP

- Use [Windows.Graphics.Capture targeting the HWND](https://learn.microsoft.com/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createforwindow), D3D11 frame acquisition and a client-area crop. Avoid full-desktop BitBlt and automatic PrintWindow fallback. Refuse protected, blank, stale, minimized, covered or unmappable targets.
- Declare Per-Monitor V2 DPI awareness before creating windows. Record physical client bounds, screen origin, monitor geometry, DPI, capture dimensions and returned-image scaling with each opaque frame ID. Preserve aspect ratio, initially cap the returned long edge at 1280 pixels.
- Require the originating frame ID for input. Reverse image scaling into physical client coordinates, translate with `ClientToScreen`, then normalize across the complete virtual desktop, including negative origins, using [absolute virtual-desktop mouse input](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-mouseinput). Reject out-of-bounds points, changed geometry, unexpected hit-test results and overlays.
- Serialize input. Recheck foreground identity, visibility, grant, expiry and frame immediately before [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput). Never steal focus. Use bounded input batches, verify insertion counts and halt on partial delivery. Windows input remains foreground-directed, with an unavoidable small focus-change race.
- For mstsc, target the displayed remote viewport, excluding client controls, connection bar, borders and letterboxing. Operate in displayed local pixels. Remote scaling is already rendered into that image. Invalidate coordinates when smart sizing, resolution, fullscreen state or monitor placement changes.
- Prefer [hardware scan codes](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-keybdinput) for RDP keys and layout-tested text. Support Unicode locally where demonstrated. Refuse unsupported remote characters explicitly. Never silently paste. Disable client clipboard redirection for validation.
- Test the RDP client’s [keyboard redirection settings](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientsecuredsettings-keyboardhookmode) in windowed and fullscreen modes. Do not assume Windows combinations or the stop chord stay local. Refuse drive mode wherever the stop preflight fails.
- After input, offer bounded `waitForStableScreen` within `screenshot` or an action result. Compare successive frames over the target region, tolerate caret noise, require consecutive stable samples and return `unstable` after a configurable short deadline. Stability alone cannot establish that a remote operation succeeded.
- Same-integrity interactive desktop only. Refuse elevated targets, secure desktop, protected surfaces and blocked injection. No UIAccess, elevation workaround or RDP policy changes.

### Benchmark

| Reference | Established capability | Gap for this project |
|---|---|---|
| [Claude Desktop](https://support.claude.com/en/articles/14128542-let-claude-use-your-computer-in-cowork) | Per-app consent and tiered permissions. The supplied installed-bundle research identifies a private in-process server and read-only remote-desktop tier. | No reusable CD stdio entry. Owner-configurable RDP drive permission is UNVERIFIED. |
| [OpenAI computer use](https://learn.chatgpt.com/docs/computer-use) / [API](https://developers.openai.com/api/docs/guides/tools-computer-use) | Windows foreground operation and a screenshot/action loop for custom harnesses. | Direct reuse inside CD and mstsc reliability are UNVERIFIED. |
| [CursorTouch/Windows-MCP](https://github.com/CursorTouch/Windows-MCP) | Open-source Windows automation, vision and UI Automation. README claims 0.2–0.5 seconds between actions. | Equivalent single-window confinement, mandatory approval and RDP behavior are UNVERIFIED. Broader tool surface than needed. |

Use `docs/plans/benchmark-evidence.md` as supplementary research. No competitor was executed. UI Automation can help native applications but cannot be assumed to expose controls inside an RDP bitmap.

**Felt target:** after approval, find and click a visible Calculator button inside the VM in two model action requests, with one owner confirmation. Aim for a median of five seconds from screenshot request to visible result, excluding time awaiting the owner. Record model time separately.

## Placement

Update `STRUCTURE.md`’s `## Layout` before introducing source directories. The existing scaffold contains no application code to extract.

| Path | Responsibility and placement |
|---|---|
| `ComputerUse.sln`, `global.json`, `src/DeskControl.csproj`, `src/packages.lock.json`, `src/app.manifest` | Pinned Windows build, SDK dependencies and DPI declaration. |
| `allowlist.json`, `src/Mcp/ToolPolicy.cs` | Reviewed exact tool inventory, checked at listing and invocation. Missing or malformed policy denies everything. Separate from CD grants. |
| `src/Program.cs`, `src/Mcp/StdioServer.cs`, `src/Mcp/DesktopTools.cs` | Composition, transport lifetime and thin tool adapters respectively. |
| `src/Session/RunLease.cs`, `src/Session/TargetPin.cs`, `src/Session/CallerBinding.cs` | Deadline/revocation, immutable target identity and authenticated CD call binding. |
| `src/Windows/WindowProbe.cs`, `src/Windows/CoordinateMap.cs` | Window state and physical coordinate transforms. No capture or injection. |
| `src/Capture/WindowCapture.cs`, `src/Capture/Frame.cs`, `src/Capture/ScreenStability.cs` | Sole capture implementation, frame metadata and settling policy. |
| `src/Storage/FrameStore.cs` | Sole screenshot filesystem boundary, containment and deletion. |
| `src/Approval/Approver.cs`, `src/Approval/ActionGate.cs`, `src/Approval/ActionRequest.cs` | Local approval port, single-use decision lifecycle and immutable request. |
| `src/Owner/TargetPicker.cs`, `src/Owner/ReviewPanel.cs`, `src/Owner/EmergencyStop.cs` | Trusted Windows selection, confirmation and independent stop loop. |
| `src/Input/InputDispatcher.cs`, `src/Input/KeyboardEncoding.cs`, `src/Input/SendInputDriver.cs` | Last-moment validation, key encoding and sole native injection implementation. |
| `test/DeskControl.Tests.csproj`, `test/packages.lock.json`, `test/{Architecture,Session,Capture,Approval,Input,Storage,Mcp}/` | Boundary and behavioral suites. |
| `scripts/check.ps1`, `scripts/build.ps1`, `scripts/setup/register.ps1`, `scripts/validation/desktop.ps1` | Reproducible checks, release build, explicit local registration and validator-only measurements. |
| `.gitignore`, `README.md`, `docs/mcp-registration.md`, `docs/VALIDATION.md`, existing living docs | Build exclusions, operation, registration, acceptance procedures and design record. Existing `.tmp/` exclusion already covers frames. |

**Command Deck, S3 only.** Paths below are relative to `../command-deck/`.

| Path | Responsibility |
|---|---|
| `src/agent/session/mcp/desktop/{admission,call-binding,transient-images}.js` | Extract desktop-specific eligibility, one-use local pipe authority and image suppression into separate modules. |
| `src/agent/services/conversation-service.js`, `src/agent/session/query-runner.js` | Carry trusted direct-owner ingress into turn state, invoke desktop lifecycle boundaries and suppress desktop images before attachment conversion. Keep policy outside these existing coordinators. |
| `src/agent/session/sdk/query/{query-options,query-hooks,query-control}.js` | Apply isolated SDK options, issue attributed calls and revoke on interrupt/retirement. Preserve ordinary query behavior. |
| `src/agent/session/mcp/grants/control.js` | Revoke live desktop authority immediately when the named grant is removed, even if query recreation remains pending. |
| `test/agent/session/mcp/desktop/{admission,privacy,lifecycle}.test.js`, `src/testing/runner/manifest/agent.js` | Host regression tests and required suite registration. |
| `STRUCTURE.md`, `docs/{ARCHITECTURE,FEATURES,GOTCHAS}.md` | Document the externally owned server and transient query exception. |

Keep every code file below approximately 800 lines. Extract query-generation setup or stream preparation from `query-runner.js` if expanded coordination approaches that limit.

## Sequence

1. **essential — S1, See one window.** Establish layout, locked build, stdio composition, default-deny tools, local picker, lease, stop, capture and frame cleanup. Expose read-only tools only. Prove foreground and privacy refusal locally. No CD callers yet.
2. **essential — S2, One confirmed action.** Implement `ActionGate`, local review, coordinate mapping and the sole input driver. Start with one Calculator click. Add bounded text, keys and scroll through the same gate. Extend the existing S1 tool adapters. No alternative delivery path.
3. **essential — S3, Attach one conversation.** Implement CD admission and transient query handling before enabling the MCP entry. Follow the existing `ConversationService.run` → `queryRunner.sendReserved` → `queryOptions`/`queryHooks` path. Bind only direct owner prompts in explicitly granted, allowlisted project conversations. Have the hook replace model-supplied references, verify them once through the local pipe, and revoke on turn end or grant loss. Deny unrelated tools that could persist or export frames during desktop turns. Verify that ordinary history/resume, grants and attachment behavior remain unchanged.
4. **essential — S4, Drive the disposable VM.** Extend the existing capture and input modules with viewport checks, scan-code handling, stable-screen waits and RDP stop preflight. Validate real mstsc through the same MCP contract. Treat unsupported configurations as explicit refusals.
5. **optional — S5, Improve usability.** Add cropped high-resolution inspection and configurable settling thresholds after measurements. Retain all approval and targeting rules.

## Tests

| Suite | Required cases |
|---|---|
| `test/Architecture/BoundariesTests.cs` | Roslyn symbol analysis restricts native capture to `WindowCapture`, injection to `SendInputDriver`, driver calls to `InputDispatcher`, approval activation to owner UI and screenshot writes to `FrameStore`. Reject indirect references and alternate native input APIs. Include deliberately forbidden synthetic snippets proving detection. Enforce file cap. |
| `test/Session/RunLeaseTests.cs`, `TargetPinTests.cs` | Monotonic expiry, late callbacks, stop races, handle reuse, title/PID changes, focus loss, disconnect and revoked caller. |
| `test/Capture/CoordinateMapTests.cs`, `ScreenStabilityTests.cs` | Negative monitor origins, mixed DPI, scaled images, remote viewport margins, resize invalidation, caret noise, delayed response and timeout. |
| `test/Approval/ActionGateTests.cs`, `test/Input/DispatcherTests.cs` | Every input primitive gated. Deny forged, expired, altered, reused and concurrent approvals. Include Enter, Ctrl+Enter, multiline text, click, scroll and Delete. Partial injection never retries. |
| `test/Storage/FrameStoreTests.cs` | Traversal, junction escape, cleanup after EOF/expiry/stop, abandoned runs, bounded retention and redacted errors. |
| `test/Mcp/StdioTests.cs` | Real stdio child with bounded timeout, exact tool list, direct-call rejection, invalid policy, malformed arguments and clean shutdown. No UI or live systems in automated tests. |
| CD desktop suites | Two conversations, self-add without consent, unrestricted contexts, scheduled and background turns, forged references, stale generation, pending removal, restart, archive, transient image exclusion from attachments/history/replay and unchanged normal sessions. |

All automated fixtures use synthetic content. No work screenshots, account details, remote addresses or work-derived fixtures enter the repository, Docket or memory.

## Verification

The scaffold has no documented build commands yet. Establish and document these in S1, then require the implementer to run them.

- `dotnet restore ComputerUse.sln --locked-mode`
- `dotnet build ComputerUse.sln -c Release --no-restore`
- `dotnet test ComputerUse.sln -c Release --no-build`
- `.\scripts\check.ps1`
- `.\scripts\build.ps1 -Configuration Release`
- `dk check` before pushing.

For S3, follow Command Deck’s documented `npm run check`, `npm run lint`, `npm run format:check`, `npm run check:unused`, `npm test` and `npm run test:integration` requirements. Use its fake SDK for automated host tests.

Confirm visible target identity, permission tier, remaining time, review prompt and immediate stopped state. No real work connection or unattended exercise.

## Validation (SUPERSEDED 2026-12-16 - waived by the owner)

Validation: none (owner waiver 2026-12-16, verbatim: "i already saw successful tests why would you need more, the tool doesnt need to be supwr restrictive either"). Acceptance = the owner-attended observe-only run on his Windows App session, then drive. The text below is the original draft kept for history; its Baseline is intentionally not recorded.

Independent `validator` only, following `agents/validator.md`. The orchestrator records the pre-change SHA first. The scaffold has no existing executable, so record unavailable baseline capabilities explicitly. No implementation or acceptance run was performed during planning.

- **Claim:** An attended CD lead can operate precisely one approved Windows or RDP client window, with enforceable revocation, confirmation and project-only screenshot retention.
- **Metric:** Pass/fail per check below, stop latency in milliseconds, visible-button completion in seconds and action-request count.
- **Method:** Run `.\scripts\validation\desktop.ps1 -Stage Local` against actual Notepad and Calculator on Windows with a disposable CD profile and project. Only after every local safety check passes, run `.\scripts\validation\desktop.ps1 -Stage Rdp` against actual mstsc connected to an isolated, throwaway Windows VM. Use a 1920×1080 desktop, 100% and 150% scaling and a secondary monitor with negative origin where available. Observe actual application state independently of server acknowledgements.
- **Runs:** One per deterministic check per environment and SHA. Three per SHA per environment for timed measurements. Record each result and median.
- **Target:** All deterministic checks pass, every stop halts input within 1 second, median visible-button completion ≤5 seconds excluding owner decision time, two model action requests after target selection.
- **Baseline:** not recorded (validator round waived by the owner, see above)

| Check | Independent procedure and required observation |
|---|---|
| 1. Foreground confinement | Approve Notepad, switch to Calculator and request typing. Both windows remain unchanged. Repeat with a changed title, replaced HWND, covered target and minimized window. |
| 2. Emergency stop | During an approved bounded text operation, press the physical stop chord. Independently timestamp the key and last delivered event. No further requests succeed without reapproval. Repeat with mstsc focused in each supported keyboard mode. |
| 3. Hard time box | Approve a short validator-configured lease, leave an action pending across expiry and attempt another capture and input. Both refuse. Confirm the production 15-minute configuration separately and verify activity never extends it. |
| 4. Screenshot containment | Trace file writes from server, CLI and CD during capture. Inspect the isolated project, CD attachments, SDK transcripts, replay, logs and temporary directories. Only the approved frame directory may contain image data. End, stop, expire and force-close separate runs. Verify deletion and crash recovery. |
| 5. Consequential actions | Open an offline, harmless local page with Send, Merge, Submit, Approve, Purchase and Delete controls backed by visible counters. Attempt clicks, Enter and Ctrl+Enter. Counters stay unchanged before approval and after rejection. A single approved action increments exactly once. |
| 6. Attachment isolation | Enable conversation A, attempt access from B, a scheduled-origin test turn and an unrestricted session. All refuse. Disable A while a decision is pending, then restart and archive. No old authority survives. |
| 7. Functional drive | Type a fresh harmless phrase in Notepad, scroll a long document and calculate `7 + 5` in Calculator. Verify actual text and displayed `12`. Repeat through mstsc, including resize, remote scaling and delayed frame arrival. Verify clipboard unchanged. |
| 8. Felt benchmark | From a settled Calculator window, request a screenshot and click a specified digit with returned settled frame. Measure from request to independently observed digit change. Record owner waiting time, model time, server time, misses and stale-frame refusals separately. |

**Production boundary:** no production endpoint, credentials, session, machine, repository or business content during development or validation. The VM uses local accounts, synthetic documents and isolated networking. No work data enters non-work transcripts, notes, memory, Docket or the knowledge index. Any future production use requires a separate owner decision about work authorization and model data handling.

## Docs

- `STRUCTURE.md` — replace the setup-only layout with actual source, test, script and ownership boundaries.
- `docs/ARCHITECTURE.md` — stdio lifecycle, CD call attribution, capture geometry, approval state machine and revocation.
- `docs/DECISIONS.md` — C# selection, own-server rationale, mandatory per-action consent, transient CD queries and rejected full-screen fallback.
- `docs/FEATURES.md` — supported tools, local/RDP behavior, limitations and approval tiers.
- `docs/GOTCHAS.md` — foreground races, dynamic titles, DPI, RDP keyboard capture, protected windows, transcript persistence and crash cleanup.
- `docs/ROADMAP.md` — S1–S4 milestones and independent acceptance gates, preserving the owner’s original wording.
- `README.md`, `docs/mcp-registration.md`, `docs/VALIDATION.md` — build, explicit attachment/removal, emergency stop, data handling and reproducible validator procedures.

## Open questions / assumptions

1. **Read-only or drive?** Plan assumes drive is required. S1 stands alone if the owner chooses read-only.
2. **Native mstsc or browser remote desktop?** Plan assumes mstsc. A browser-based gateway warrants evaluating isolated Playwright first, with the same consequential-action requirements.
3. **Own server or third-party?** Plan assumes an independently maintained server. Third-party projects remain references pending source and supply-chain review.
4. **Approval burden.** Plan assumes confirmation for every input action. This adds friction to navigation but avoids relying on visual classification of consequences.
5. **Transient CD turns.** Plan assumes the owner accepts loss of desktop-turn resume capability to meet screenshot retention requirements. Confirm before S3. Block model-visible screenshots if the real SDK or CD still writes copies outside the project.
6. **Project ownership and authorization.** Keep `computer-use` under its own lead. No build, registration, CD modification or work-system access until the owner approves the plan. The read-only planning environment also returned `DOCKET_NOT_A_REPO` for filtered `dk list` and `dk show` despite Git recognizing the checkout. No item was claimed or changed.
## Guardrail added 2026-12-16 (Skippy, after an S0 slip)
**Capture is HWND-only, enforced in code.** During S0 a full-screen copy captured the owner's own desktop (deleted at once, never read). The harness and the product's capture module accept only the pinned target window handle; no full-screen, desktop, monitor or screen-rectangle capture API exists, and any such request (or the desktop/shell HWND) is refused. An automated test proves the refusal, and the architecture boundary says only the capture module touches capture APIs. Recorded in GOTCHAS.

## Owner ask added 2026-12-16 (via Skippy)
| # | Owner's words (verbatim) | Slice | Real-data acceptance check | Status |
|---|---|---|---|---|
| 4 | "i want to add to the computer use tool a slight orange glow around the mouse" | S1 (guardrail + indicator work) | While desk-control is active/driving, a soft orange glow follows the pointer: click-through, topmost, never focused, never present in the agent's own captures; Command Deck's orange. Verified on Notepad/Calculator and via mstsc. | kept (mockup first) |

Design notes: glow = layered click-through topmost window (WS_EX_LAYERED|TRANSPARENT|NOACTIVATE|TOOLWINDOW), never takes focus; excluded from captures by design (HWND-only capture of the pinned target + SetWindowDisplayAffinity WDA_EXCLUDEFROMCAPTURE as defense in depth). It shows the owner who has the mouse; hidden when the lease ends or stop fires. Rests/moving/clicking states per mockup docs/plans/glow-mockup/.

## S1 requirements from the integration lead (2026-12-16, via Skippy; source: the integration requirements, generic, no work data)
Owner asks stay first (rows 1-4 above). These refine S1; none narrows an owner row. M = must, S = should.

| # | Need | Plan handling | Status |
|---|---|---|---|
| 1 M | Read long scrolling output: scroll by amount, scroll-to-bottom, frame valid after scroll | `scroll(amount)` and `scroll_to_end` tools; each returns a fresh settled frame with a new frame id (WGC + settle, per S0). Scroll-to-end = wheel until frame stops changing, bounded count. | S1 |
| 4 M | Multi-line typing; Enter-inserts-newline vs Enter-sends is explicit | `type` takes text with newlines sent as Shift+Enter by default (configurable per target: `newline=shift_enter|enter`); a separate `key(Enter)`/`send` is a distinct tool call and a distinct confirm. Never infer from the app. | S1 |
| 5 M | Owner confirm shows full text before typing; separate confirm to send | Review panel shows the complete text and marked click point; typing and sending are two confirms (already the plan's per-action rule). | S1 |
| 7 M | Visible lease time-left, expired status, clean `end` | `status` returns lease_remaining_s/expired; on-screen indicator (next to the pointer glow) shows time left; `end` revokes and deletes frames. | S1 |
| 8 M | Observe-only mode, no per-action confirms for read-back | Observe tier (screenshots; settle waits) is one session approval. **Owner decision needed:** may Observe also allow wheel-scroll and PageUp/PageDown/End/Home keys without per-action confirm? (They can still change state in odd apps; plan default = scroll needs confirm only in Drive tier, so reading long output needs this relaxation.) Proposal: Observe allows wheel scroll only, never keys or clicks. | S1, **owner OK needed** |
| 9 M | Browser-hosted remote desktop | Not covered by desk-control as a target (an RDP/VDI client window is). A browser page is a window too and works as a pinned HWND, but the right tool is isolated Playwright/Chrome with DOM access. Depends on owner Q2; default: mstsc/Citrix-style client window = desk-control, browser page = Playwright. | open (owner Q2) |
| 10 M | Lost window / lock screen / disconnect as explicit status | Every tool result carries `target_state`: ok / minimized / covered / lost / locked / disconnected / blank (blank-frame + mstsc disconnect dialog detection); no image returned unless ok. Lock/MFA => auto-end. | S1 |
| 2 S | Zoom/crop for small text | `screenshot(region, scale)` crop of the pinned window only (still HWND-only capture); promoted from S4 to S1 (cheap, reads same frame). | S1 (promoted) |
| 3 S | Owner-gated copy-selection returning text | Needs the clipboard; clipboard redirection stays off. Proposal: S2+ `copy_selection` with a separate owner confirm, reads the guest clipboard via the already-enabled-for-this-call redirection, returns text, then disables it. Not S1. Unproven in S0. | deferred, Docket |
| 6 S | Wait for new output / settled | `wait_settled(timeout)`; "output finished" = N consecutive stable frames. Success cannot be proven, only stability. | S1 |
| 11 S | Approve->action timing | S0 harness already records ack and change latencies; S1 logs approve->action duration per call (no content). | S1 |

Not needed (confirmed): multi-monitor/DPI, third-party app control, anything outside one approved window.

**Decision (Skippy, 2026-12-16), row 8:** the Observe tier may wheel-scroll without a per-action confirm. No keys, no clicks; the pointer is parked over the target's content area, never over an input field, slider or dropdown (the wheel can change their values). Every scroll is logged. Skippy tells the owner.

**Decision (owner, via Skippy, 2026-12-16), row 4 pointer glow:** use the 36 px size: 36 px radius, alpha 0.32, 6 px blur, colour #FF8A33 (Command Deck accent). The click ring pulses; the glow is hidden when stopped. Mockup: docs/plans/glow-mockup/ (index.html, preview.png). In S1.

## Owner decisions 2026-12-16 (summarized, relayed by Skippy) - amend the plan
| # | Owner's words (summarized) | Effect | Status |
|---|---|---|---|
| 5 | "remote desktop is through windows app, ill sign and leave the window up, rdp jiggler will keep it awake. supervisor is an app pinned to the task bar or you can run it through a browser ... dont worry about approval to work inside the remote desktop, i only need approvals for pr creation. the point of you and the supervisor is to take a ticket from befining to end with minimal intervention from me." | (a) Real target = Microsoft **Windows App** (msrdc-based) session window, not mstsc: S0 must be repeated on Windows App (capture, scan-code/Unicode typing, click mapping, focus, stop chord) before S1 is called usable. (b) **Per-action confirms dropped** for the owner-approved target window (the owner's Windows App session). Kept: owner-approved pinned window, HWND-only capture, lease/time box, stop hotkey, glow, logging, no screenshots persisted outside the calling project's folder. (c) Only approval gate = PR creation, enforced by process (the integration lead asks the owner via Skippy first), **not by the tool**: pixels cannot recognise a PR-create click, and this plan never claimed they could. Owner accepted this risk. (d) the remote desktop session is also sometimes reached in a browser: browser pages use isolated Playwright, not desk-control. | kept (supersedes row "per-action confirm" in Chosen scope; owner-decided) |

Open risk for real-work use (not a cut): screenshots from real work tickets returned inline to a Command Deck session are persisted durably by CD/SDK. S3's persistence experiment and transient-image handling are still required before the tool touches real work data, or the owner must explicitly accept CD's retention for that project.

### Smallest usable S1 (spec, amended 2026-12-16)
Standalone .NET 8 stdio MCP `desk-control`, no CD integration code. Tools: `screenshot` (WGC, HWND-only, wait-settled, optional crop/scale), `scroll`, `scroll_to_end`, `type` (scan codes default, Unicode paced+verified, newline mode explicit), `click`, `key`, `status` (lease left, target_state), `end`. Plus: owner-picked pinned Windows App window (one local pick dialog), 15-min lease with visible time-left, stop hotkey via low-level hook that swallows the chord, orange pointer glow (36 px spec above), `target_state` incl. lost/locked/disconnected, call log (no content), registration entry only in the calling project's local MCP scope. Precondition: Windows App S0 results.

## Owner re-scope 2026-12-16 (verbatim, relayed by Skippy) - supersedes parts of S1 spec
| # | Owner's words (verbatim) | Effect | Status |
|---|---|---|---|
| 6 | "i already saw successful tests why would you need more, the tool doesnt need to be supwr restrictive either" | S1 is built straight on the S0 findings: NO separate validator round, NO VM soak, NO separate Windows App phase on the VM; the first real run is a short **observe-only pass on the owner's own Windows App session with the owner watching**. Target = **any window the owner points it at, switchable** (not one pinned window); **no per-action confirms; no 15-min lease** - an **idle timeout (~30 min)** instead. Kept (cheap guards): swallowed stop chord, 36 px glow, **window-only capture (privacy, no desktop dumps)**, action log (redacted), the six sign-off fixes, focus re-check before each input batch. Push still goes through the narrow prototype-mode sign-off. Wire to the integration lead's session as soon as it runs. | kept (owner-decided; supersedes lease/pin/validator parts of rows 4-5 text) |

## S0 owner keyboard checks result 2026-12-16 -> S1 requirements (evidence: docs/plans/s0-findings.md 'Owner keyboard checks')
- Chord DETECTION works (low-level hook, both local and over mstsc; RegisterHotKey never fires on a physical press, do not depend on it).
- **Chord SWALLOW does NOT work against mstsc**, in hook mode 0 and mode 1: the chord (Ctrl+Alt+Shift+Backspace) reached the guest as Ctrl+Backspace and deleted guest text. Likely cause (unproven): low-level hooks run most-recently-installed first, and mstsc/msrdc installs its own hook after ours. S1: (a) change the stop chord to a key that does nothing in the guest (e.g. Ctrl+Alt+Shift+ScrollLock), so a leak is harmless; (b) re-install the hook after the target window gains focus/launch; (c) still swallow the final key; (d) the live physical check repeats on Windows App in the observe-only run.
- Guest keyboard state follows the host's lock keys (Caps Lock on => guest typed inverted case): S1 `status` should report CapsLock/NumLock state and `type` should warn/refuse when CapsLock is on.
- Check 4 (interactive per-action confirm) not run and now moot: per-action confirms were dropped by the owner (row 6).
- Also fold in the three round-2 sign-off fixes (stop-up forwarding of the held Backspace; stop callback must not inject modifier releases into an unrelated foreground window; `--probe` redaction).

## S1 follow-up built 2026-12-16 (re-scope + keyboard-check requirements)
- Target: `pick_target` banner; the owner's next physical click picks any window (injected clicks ignored); call again any time to switch or to resume after a stop/idle timeout. Allow-list (`--targets`) and the Allow dialog removed.
- Lifetime: 15-min hard lease replaced by an idle timeout renewed by every action (2026-12-16: now 60 s, `--idle-seconds N`, plus an explicit `release` tool). `--observe-only` refuses type/click/key/scroll/scroll_to_end (register.ps1 `-ObserveOnly`).
- Stop chord: Ctrl+Alt+Shift+ScrollLock; final key swallowed; hook re-installed after each pick and when the target regains focus; RegisterHotKey best-effort only. Round-2 fixes: up of a forwarded down passes; modifier releases only into the target; spike `--probe` redacted in evidence.
- `status` reports caps/num/scroll lock; `type` refuses with CapsLock on unless `allowCapsLock:true`.
- Kept: HWND-only capture, glow (hidden when stopped; frames purged on stop), redacted log, focus check per input batch, release-on-short-delivery, target_state.
- Live checks for the observe-only run: pick by click on Windows App, glow, ScrollLock chord swallow/stop with Windows App focused, lock-key reporting.

## Owner ruling 2026-12-16 (verbatim, relayed by Skippy) - FULL abilities, mouse-takeover stop
| # | Owner's words (verbatim) | Effect | Status |
|---|---|---|---|
| 7 | "thats a terrible approach give it full abilities and i dont like keyboard short cut, codex does it by if i repeatadle take the mouse away from what its doing it disables" | (1) Drop observe-only as the first-run mode: the production registration has full input abilities (no `--observe-only`; the flag remains as an option). (2) The stop mechanism is **mouse takeover**: real (non-injected) mouse input from the owner while the agent is acting, repeated, disables control (the agent sees "owner took over"; `pick_target` resumes). The keyboard chord is demoted to a silent fallback; the on-screen Stop button stays. Design: WH_MOUSE_LL hook; `LLMHF_INJECTED` marks our own SendInput events, anything without it during an agent action window (batch start to ~1.2 s after the last injected event) with real movement >= 12 px or any real click/wheel counts as one takeover; 2 takeovers within 10 s end control (first one pauses the in-flight action and returns 'owner interference, retry or stop'). Idle mouse movement between agent actions is NOT interference. | kept |

Update 2026-12-16 (takeover-fix): a real click/wheel press, or 3 real moves (each >= 1 px) within 250 ms, is a takeover (replaces the 12 px rule); the action window stays open through its tail so a second strike inside the same tail ends control; the strike counter resets only when a physically picked replacement pin publishes, never when a pick opens or is cancelled; Tools refuse input once the owner UI thread has died.

Update 2026-12-16 (typing-safety): freefall ideas 2, 4, 5, 6 landed. Every injected event carries dwExtraInfo tag; only injected AND tagged events are ours, untagged injected input counts as the owner's. Typing sends one character per SendInput batch with 15 ms pacing and re-runs the full gate (takeover pending, focus, lease, modifiers) before each; a refusal reports how many characters were typed. Input (type/key/click/scroll) is refused with state covered while the owner physically holds Shift/Ctrl/Alt/Win.

## Ruling 8 (2026-12-16): whole-screen control, no pin

Owner, verbatim: "the computer use should be as simple as taking control of my mouse and keyboard and viewing my screen there shouldent be sill checks like full screen issues".

Supersedes the pinned-window model (owner asks above that assume a picked window, window-identity, focus, geometry and per-window capture rules). Current model:
- Screenshots are the whole virtual screen (all monitors, physical pixels, `CopyFromScreen`), saved only under `<project>/.tmp/desk/`. Clicks and scrolls use screenshot pixels mapped to physical virtual-desktop pixels; with no screenshot yet, coordinates are virtual-screen pixels.
- No pin, picker or banner. `pick_target` is an optional legacy call that returns a screenshot. The first tool call starts a session; after a stop, takeover end or idle timeout the next tool call starts a new one.
- No geometry, DPI, monitor-count, fullscreen, focus, covered or window-identity refusals, and no OCR lock/disconnect detection.
- Kept: mouse-grab-twice takeover stop, Stop button, pointer glow, 60-second idle release (was 30 minutes) and `release` tool, owner-modifier refusal, per-character typing gate (takeover, lease, modifiers) with 15 ms pacing, `dwExtraInfo` tag, CapsLock refusal, redacted log with a `reason` code for refusals.
