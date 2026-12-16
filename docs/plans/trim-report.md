# Plan trim report — `computer-use`

**Verdict: keep the product, cut the platform.** The draft has a reasonable safety contract but commits to too much infrastructure before demonstrating that the primary use case works.

Move the RDP feasibility experiment forward, defer Command Deck integration until standalone operation works, and make the first supported environment deliberately narrow.

## 1. Recommended cuts

| # | Cut | What it removes | Cost | Risk |
|---|---|---|---|---|
| C1 | Defer S3 until standalone RDP works | CD admission, attribution, transient queries, image suppression and host regression suites from the initial build | Longer before the first integrated demonstration | Low. CD integration remains a delivery requirement. |
| C2 | Try query-scoped process ownership before a named pipe | Single-use call references, pipe protocol, separate caller-authority service | Requires CD to own the server lifecycle and restrict eligible callers | Medium. Query identity alone cannot establish who initiated every call. |
| C3 | Keep screenshots in memory initially | Frame directory management, file replacement, crash reaping and most filesystem tests | No retained screenshots for local inspection | Low locally. CD persistence still needs independent verification. |
| C4 | Defer Windows.Graphics.Capture | D3D11 acquisition, WinRT interop and associated frame lifecycle | Initially support only a verified simpler window-capture method | Medium. mstsc may return blank or stale frames. |
| C5 | Support one display configuration initially | Mixed-DPI mapping, negative origins, smart sizing, fullscreen and multiple keyboard modes | Owner must use a documented windowed configuration | Low if unsupported configurations are refused. |
| C6 | Remove automatic screen settling | `ScreenStability`, caret-noise handling, thresholds and timing tests | Model may need another screenshot after slow operations | Low. Screen stability does not prove success anyway. |
| C7 | Replace asynchronous approval polling with one bounded tool call | Request registry, polling protocol, approval IDs and `status`-based decision retrieval | Approval occupies an outstanding MCP call | Low if stop, expiry and cancellation remain independently responsive. |
| C8 | Compile the initial tool inventory into the server | External `allowlist.json`, policy loading and malformed-policy handling | Changing tools requires rebuilding | Low for a single-owner executable. |
| C9 | Drop Roslyn architecture enforcement | Symbol analysis, forbidden synthetic snippets, indirect-reference detection and automated file-length enforcement | Boundaries rely more on straightforward code structure and behavioral tests | Low for a small, single-owner codebase. |
| C10 | Collapse documentation and scripts | Multiple setup/build wrappers and separate documents for each concern | Less formal navigation | Low. Keep required repository documentation current. |
| C11 | Move latency benchmarking out of acceptance | Three-run medians, model/server latency decomposition and the five-second release target | Less initial performance evidence | Low. The benchmark evidence establishes no comparable measured RDP baseline. |

**Largest savings:** C1, C2, C4 and C9. The rest keep the implementation small as it grows.

## 2. S3 — smaller Command Deck integration

### Finding

The draft correctly identifies two separate problems.

- **Authorization.** A configured server being available to a conversation does not establish owner consent.
- **Retention.** A screenshot returned to the model can be persisted independently by CD and the SDK.

The original CD research understates both problems. The draft responds by designing a complete authorization protocol before testing a smaller integration.

I checked CD's current `query-options.js` and `mcp/grants/query-config.js`. CD already constructs the MCP server map per query, has a generation identifier and applies an explicit server allowlist where applicable. That provides a smaller starting point.

### Recommended integration experiment

1. Do not register `desk-control` globally or in project CLI configuration.
2. Have CD inject its stdio definition into the explicitly opted-in conversation's query configuration.
3. Launch a fresh server instance for that attended query, with the project root and conversation identity supplied by CD.
4. Require local owner approval showing the project, conversation and selected window.
5. Restrict desktop tools to the eligible direct owner turn. Exclude scheduled, delegated and background execution.
6. Terminate the instance and revoke its authority on turn completion, removal, interruption or query retirement.
7. Require fresh approval after restart.

This is a **candidate simplification requiring proof**, particularly for nested agents and background calls sharing an SDK query.

| Mechanism | Recommendation |
|---|---|
| Existing CD MCP configuration | Reuse |
| Persistent desktop grant | Avoid initially |
| Query-scoped server instance | Try first |
| Local owner approval | Keep |
| Trusted direct-turn eligibility | Keep |
| Named-pipe call attribution | Add only if the simpler lifecycle cannot reliably distinguish callers |
| Transient SDK execution | Keep if required by observed persistence |
| Image suppression | Keep wherever actual image persistence occurs |
| Durable conversation restoration machinery | Defer until the transient experiment establishes what is necessary |

### Screenshot retention

The cheapest permitted screenshot is one that never reaches disk. Use memory-only capture by default. If the owner needs retained frames, keep only the latest under the approved project's `.tmp/desk/` directory and delete it when the session ends.

**Memory-only server capture does not solve CD retention.** Returning an inline image can still produce durable copies elsewhere. Returning a file path and letting another tool read it has the same unresolved problem.

Before building the full S3 integration, run one disposable-profile experiment using a synthetic, identifiable image. Inspect SDK transcripts, CD attachments, history, replay, traces and temporary files.

- If ordinary execution preserves the retention contract, avoid the transient machinery.
- If it persists the image, isolate desktop turns and suppress the demonstrated persistence paths.
- If isolation cannot be demonstrated, block model-visible screenshots until it can.

**Decision:** defer S3 implementation. Retain a small early persistence experiment so a fundamental integration blocker is discovered cheaply.

## 3. Stack and capture

### Keep C#/.NET, shrink the implementation

| Stack | Initial attraction | Overall judgment |
|---|---|---|
| C#/.NET | Native Windows integration, typed interop, consent UI and hotkeys | **Keep** |
| Python | Fast experimental scripting | Reasonable disposable spike, additional runtime and packaging burden for delivery |
| Node.js | Familiar CD ecosystem | Native Windows operations still require a bridge |
| Go | Simple executable distribution | Windows capture and UI integration remain substantial |

Changing languages is unlikely to remove the difficult work. The draft's excessive size comes primarily from its planned architecture.

Start with one executable project and one test project. Introduce additional classes when behavior warrants them.

### Windows.Graphics.Capture is not an S1 prerequisite

First evaluate a simpler HWND-targeted capture method such as `PrintWindow` against actual Notepad and mstsc.

Accept it only if it demonstrates:

- Correct client pixels.
- Fresh content after visible changes.
- No unrelated window content.
- Reliable refusal when capture is invalid or unsupported.

If mstsc produces blank, stale or incorrect results, move to Windows.Graphics.Capture immediately.

Do not build two production capture backends, automatic fallback selection or a full-desktop capture fallback.

### Initial supported configuration

- One primary monitor at 100% scaling.
- Windowed mstsc with fixed geometry.
- One tested keyboard layout and redirection configuration.
- Visible, foreground, unobstructed approved target.
- Same-integrity interactive desktop.
- Native-resolution client coordinates.
- No clipboard bridge.

Refuse unsupported configurations. Expand coverage when the owner's actual environment requires it.

## 4. Confirmation friction

**The draft is right about the semantic limitation.** An arbitrary RDP window can bind almost any input to a consequential operation. A coordinate cannot establish that a click is harmless.

Neither button recognition nor a model-supplied action description can provide the required guarantee.

### Recommended tiers

| Tier | Allowed behavior | Owner interaction |
|---|---|---|
| Observe | Screenshots of the approved target | One session approval |
| Guided navigation | Model identifies where to navigate or what to inspect. Owner performs navigation directly. | No approval dialogs for owner-performed actions |
| Supervised drive | Agent requests a click, text entry, key or scroll | One explicit decision per exact input operation |

Reduce the **cost of confirmation** while retaining the safety guarantee.

- Show the marked click location, complete text or exact key combination.
- Allow one local approval gesture without a conversational round trip.
- Keep the MCP request open while awaiting the decision.
- Return the resulting screenshot with the action when available.
- Reject changed targets, stale context and expired decisions.
- Never replay uncertain input.

For reading PRs, the useful workflow may be several observations with occasional owner navigation. That avoids repeated agent approval prompts altogether.

### What I would reject

| Proposed shortcut | Problem |
|---|---|
| Automatically approve navigation clicks | A Merge button is also a click. |
| Automatically approve typing without Enter | Applications can submit or execute on individual keystrokes. |
| Block only Enter and Ctrl+Enter | Misses mouse actions and arbitrary bindings. |
| Automatically permit scrolling everywhere | An arbitrary application can react consequentially to wheel input. |
| Grant a short unrestricted drive interval | A consequential action can occur inside that interval. |
| Trust the agent's declared intent | Intent cannot establish the target application's actual behavior. |

A genuinely unattended navigation tier would require an independently enforceable restriction on what the destination application can do. That is a separate feature with substantial cost.

**Recommendation:** ship Observe and Supervised Drive. Guided navigation is a usage pattern that needs no additional authorization machinery.

## 5. Validation and test-suite trim

The eight checks contain necessary evidence, but they do not need eight separate acceptance procedures.

### Replace eight procedures with four

| Acceptance scenario | Existing checks absorbed | Required evidence |
|---|---|---|
| V1. Operate exactly one target | 1, 7 | Actual Notepad text, Calculator result, scrolling, foreground refusal, invalid target refusal and unchanged clipboard |
| V2. Revoke authority | 2, 3 | Physical stop halts input within one second, expiry refuses pending and subsequent actions, fresh approval required |
| V3. Prevent consequential actions | 5 | Harmless offline controls demonstrate rejection and exactly-once approval through supported input methods |
| V4. Isolate conversation and screenshots | 4, 6 | Only the opted-in conversation can operate, revocation survives restart, no unauthorized image copies, retention enforced |

Record check 8's observed completion time during V1. Remove it as a release gate.

**Preserve independent validation order.** Run against local Notepad and Calculator first, then the isolated throwaway VM. Repeat the relevant safety scenarios through mstsc. Complete CD-specific isolation checks when CD is attached.

Keep every stop measurement subject to the one-second limit. A median must never conceal a failed stop.

### Automated tests

Replace the planned seven suite categories with three behavioral groups and one integration smoke test.

| Group | Coverage |
|---|---|
| Authority | Default denial, target identity, foreground, expiry, stop, cancellation and revocation |
| Action | Exact approval binding, stale frame, changed arguments, rejection, replay and partial delivery |
| Privacy | Project containment and cleanup if files exist, absence of image logging, CD persistence and caller isolation when integrated |
| Stdio smoke | Actual executable, exact supported tools, denied invocation and shutdown |

Use parameterized cases for input primitives and revocation causes.

**Initial target:** approximately 15–25 focused automated cases, expanding for demonstrated failures and CD-specific behavior. No artificial coverage quota.

Defer tests for features explicitly unsupported in the first release, including mixed-monitor transforms, screen settling and alternate capture mechanisms.

## 6. Machinery built for unseen problems

| Machinery | Build when |
|---|---|
| Named-pipe authority broker | Query-scoped isolation demonstrably fails caller attribution |
| Single-use cross-process call references | Shared query execution requires per-call attribution |
| D3D11 frame acquisition | Simpler capture fails actual target tests |
| Multiple monitor coordinate normalization | Owner needs secondary-monitor operation |
| Smart-sizing and fullscreen support | Fixed windowed mstsc is insufficient |
| Configurable stability thresholds | Measured remote latency causes repeated incorrect observations |
| High-resolution crop tools | Actual targets prove unreadable |
| Approval polling registry | Bounded synchronous tool calls prove inadequate |
| External tool-policy configuration | Tool inventory becomes independently configurable |
| Roslyn architecture analyzer | Codebase growth makes behavioral boundaries difficult to maintain |
| Abandoned screenshot directory reaper | Screenshots must be persisted to disk |
| Separate registration and release scripts | Setup becomes sufficiently repetitive to justify them |
| Performance instrumentation framework | Observed latency creates an actual usability problem |

Do not classify image persistence, stale authority, focus loss or stop-key failure as hypothetical problems. Those are already credible risks to the stated contract.

## 7. Recommended minimal slice order

### S0 — One-day feasibility spike

**Do this first.** The supplementary benchmark explicitly identifies RDP behavior as unverified across the alternatives examined.

Use synthetic content and a disposable harness with local target approval, bounded operation, stop control and explicit input confirmation.

Start with local Notepad and Calculator. Proceed to the throwaway VM only after the local safety checks pass.

| Experiment | Decision it settles |
|---|---|
| Capture changing Notepad and mstsc content | Simple HWND capture versus Windows.Graphics.Capture |
| Type an approved test phrase using scan codes and Unicode | Actual remote keyboard encoding |
| Click a Calculator digit through mstsc | Coordinate correctness |
| Press the physical stop chord with mstsc focused | Whether the host reliably receives the stop |
| Change focus during a pending action | Whether the proposed target guard works |

**Exit:** identify one working capture method, keyboard method, display configuration and host-controlled stop mechanism. A failed spike is useful evidence. Do not turn the one-day estimate into permission to skip unresolved safety checks.

### S1 — Standalone supervised MCP

Build the smallest viable executable using the spike's findings.

- Owner-selected target.
- Hard 15-minute lease.
- Physical stop and visible local stop.
- Memory-only screenshots by default.
- `screenshot`, `click`, `type`, `key`, `scroll`, `end`.
- One bounded local confirmation path.
- No CD registration.

Independent local validation on Notepad and Calculator.

### S2 — Standalone RDP acceptance

Run the same executable through actual mstsc to the disposable VM.

Support only the configuration proven in S0. Verify confinement, confirmation, stop, expiry, screenshot privacy and actual application results.

**Exit:** independently demonstrated useful remote operation.

### S3 — Minimal CD attachment

Test synthetic image persistence, then implement the smallest conversation-scoped attachment that passes isolation and retention checks.

Start with CD-owned query-scoped stdio configuration. Introduce the pipe and transient-query machinery only where the experiment demonstrates a need.

Independently repeat the integrated local-to-VM acceptance sequence.

### S4 — Evidence-driven usability

Add only demonstrated needs, potentially including scaling support, screen settling and improved inspection.

No automatic S4 backlog.

---

## 8. Final disposition

| Draft component | Decision |
|---|---|
| Own Windows MCP server | Keep |
| C#/.NET | Keep |
| S1 read-only as a separate release milestone | Fold into standalone supervised MCP |
| RDP feasibility | Move first |
| Windows.Graphics.Capture | Conditional |
| Per-conversation owner opt-in | Keep |
| Named-pipe attribution | Conditional |
| Transient CD image handling | Evidence-driven, mandatory wherever persistence requires it |
| Target approval, deadline and stop | Keep |
| Consequential-action confirmation | Keep |
| Confirmation polling protocol | Cut |
| Project-only screenshot retention | Keep, default to zero disk retention |
| Eight acceptance procedures | Consolidate to four |
| Independent local then VM validation | Keep |
| Architecture enforcement framework | Cut |
| Five-second performance gate | Defer |

**Bottom line:** prove remote pixels, remote input and local stop before investing in the integration architecture. Then deliver one narrowly supported, independently validated MCP and attach it to one explicitly approved CD conversation.

*Read-only review completed. No files, Docket items or configurations were changed. No executable, RDP or SDK persistence experiments were performed.*