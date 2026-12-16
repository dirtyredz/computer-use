# Benchmark evidence: computer-use tools (research, 2026-12-16)

Web research only; nothing installed or run. "UNVERIFIED" = not confirmed from a primary page. Star counts and
commit dates come from page snapshots and drift; recheck before relying on them.

## 1. Anthropic Claude computer use

### 1a. API tool (`computer_toolset_20260801`)
- Stack: client toolset; your code captures and injects input. Reference env is Linux/Docker (Xvfb). Windows is not
  mentioned; you build the Windows side yourself.
- Actions (17): screenshot, zoom(region), left/right/middle/double/triple click, left_click_drag, mouse_move,
  left_mouse_down/up, cursor_position, scroll, type, key(repeat), hold_key, wait.
- Capture/scaling: client resizes screenshots; the toolset rejects oversize images rather than downscaling. Recommended
  1024x768 to 1280x720 for desktop, avoid above 1920x1080. Limit 2,576 px long edge on Opus 4.7+. About
  1,000-1,800 input tokens per screenshot. Over 20 images in a request triggers stricter limits (prune history).
- Latency: no numbers published. Mitigations: batch actions in one turn, stop on first failure, end with a screenshot;
  0.5 s post-action sleep in examples.
- Safety: docs recommend dedicated VM/container, no secrets, domain allowlist, human confirm for consequential actions;
  classifier scans screenshots for prompt injection.
- RDP: not mentioned. Per-window targeting: none (full-screen coordinates).
- Source: https://platform.claude.com/docs/en/agents-and-tools/tool-use/computer-use-tool
  (last ~17k chars of page unread).

### 1b. Claude desktop app (Windows, Pro/Max/Ultra)
- Per-app approval before accessing each app; grant expires after 2 h idle or 24 h max. Esc stops when Claude has full
  control. Computer must be awake, app open.
- Tiers: browsers and many trading/crypto apps are view-only; terminals/editors are click+scroll, no typing; rest full.
- Support doc says screen interaction is "slower than connectors", "much longer and more error-prone", may struggle with
  multi-step workflows.
- RDP/mstsc as see-only: NOT found in the support article (it does not mention remote desktop). The owner's claim is
  plausible (view-only class) but UNVERIFIED from a primary source.
- Sources: https://support.claude.com/en/articles/14128542-let-claude-use-your-computer-in-cowork.md ,
  https://code.claude.com/docs/en/computer-use
- Closed source; stars/licence n/a.

## 2. OpenAI Codex computer use (Windows)
- Shipped on Windows with Codex app 26.527 (2026-05-29) per secondary press (UNVERIFIED vs OpenAI changelog).
  Invoked with `@computer` or `@AppName`. Vision-driven (reads screen, moves cursor, types); falls back from plugins/APIs
  to clicking.
- Windows reportedly foreground-only on the active desktop (no stealth background operation) (aiweekly, UNVERIFIED).
- Safety: scoped per-app grant via Windows sandbox handler; one blogger describes a `computer-use.toml` with
  allow/deny apps, deny-by-default network, `require_human` list (send_message, submit_form, purchase), session log.
  Single-blog claim, UNVERIFIED.
- Reliability (one author, 3 tasks, macOS apparently): clicked beside small targets ~30% in Figma canvas, aborted after
  8 min; CSV reconcile ~11 min vs ~40 manual. No per-action latency published anywhere I found.
- RDP: no mention found. Operator is a cloud-browser sandbox, not local desktop (blog, UNVERIFIED).
- Sources: https://dev.to/ji_ai/i-gave-codex-my-mouse-for-a-day-heres-what-broke-5098 ,
  https://aiweekly.co/alerts/openai-codex-adds-computer-use-to-windows-desktops ,
  https://thurrott.com/a-i/openai-a-i/336754/openai-brings-computer-use-to-codex-app-on-windows
- Closed source.

## 3. Open-source Windows MCP servers

| Field | CursorTouch/Windows-MCP | sbroenne/mcp-windows | sshh12/windows-computer-use-mcp |
|---|---|---|---|
| Stack | Python >=3.14 (PyPI `windows-mcp` 0.9.1, 2026-12-02) | .NET 10; VS Code ext + release zip, `wincli` | Python >=3.10 |
| Stars | ~13.0k (GitHub page); other snapshots 9.6k/6.4k, stale | 148 | 6 |
| Licence | MIT | MIT | MIT |
| Last commit | not shown (953 commits); PyPI 2026-12-02 | not shown (238 commits) | not shown (9 commits) |
| Capture | dxcam > mss > pillow, capped 1920x1080; Snapshot adds UIA element ids | UIA first; screenshot of screen, monitor or single window (even partly occluded) | full desktop/display/window (PrintWindow, occluded and DirectX ok)/region; DPI-aware |
| Input | simulated input + UIA; Click/Type/Scroll/Move/Shortcut | UIA named actions + SendInput mouse/keyboard (per search summary) | SendInput with hardware scan codes; UIA click_element |
| Per-window | open-windows list in snapshot; no strong per-window capture noted | yes (window tools, SetWindowPos) | yes (`window:` title prefix, `display:N`) |
| Safety | policies relaxed/balanced/strict, consent countdown, takeover by mouse move or Ctrl+Alt+Shift+Backspace ("best-effort, not a security boundary"); HTTP auth/TLS/allowlists | defers to client approval; says not a sandbox; no stop key | "no security gating"; only stale-screenshot click rejection |
| RDP | not mentioned | not mentioned | not mentioned |
| Latency/reliability | README: 0.2-0.5 s action-to-action (vendor claim, excludes LLM) | 16 trials: UIA-first 8/8 vs screenshot-only 7/8; ~34% less time/tokens median; high variance | none listed |

Notes:
- Windows-MCP: anonymous telemetry ON by default (`ANONYMIZED_TELEMETRY=false` to disable).
  CVE-2026-48989 / GHSA-vrxg-gm77-7q5g: unauthenticated HTTP transports with wildcard CORS exposed a PowerShell tool
  (RCE); fixed in 0.7.5; stdio default not affected.
  Sources: https://github.com/CursorTouch/Windows-MCP , https://advisories.gitlab.com/pypi/windows-mcp/GHSA-vrxg-gm77-7q5g/ ,
  https://pypi.org/project/windows-mcp/
- sbroenne: https://github.com/sbroenne/mcp-windows ; sshh12: https://github.com/sshh12/windows-computer-use-mcp
- Others seen, not evaluated (UNVERIFIED maintenance): felenko/WindowsOSMCP, kblood/MCPComputerUse (C#),
  sandraschi/pywinauto-mcp, winch-opencode-computer-use-mcp (Rust; Unicode SendInput may be ignored by remote-desktop
  surfaces per its docs summary).

## Supply-chain red flags
- Windows-MCP: ships a PowerShell tool and full-system access; past unauth RCE on HTTP transport; default telemetry;
  single maintainer on PyPI (jeomon, differs from the CursorTouch GitHub org name; likely same person, verify); needs
  Python 3.14 (bleeding edge). Pin version, stdio only, telemetry off.
- MCP ecosystem: typosquats/lookalikes are 10-16% of servers in registries studied (UpGuard); a campaign of ~910 fake MCP
  repos (StepSecurity "MIOU"). Not tied to these three, but install only from verified repo and pinned hash.
  https://www.upguard.com/labs/research/typosquatting-in-the-mcp-ecosystem ,
  https://www.stepsecurity.io/blog/miou-malicious-mcp-servers-after-disclosure
- sshh12 (6 stars, 9 commits) is too small to trust without code audit; sbroenne ships prebuilt binaries (verify hashes).
- None of the three documents RDP behavior. All RDP claims for them are UNVERIFIED and must be tested.

## Gaps
- No published per-step latency for Claude or Codex. No OSWorld numbers retrieved. Commit dates not retrieved.
- RDP-window behavior of SendInput (scan codes vs Unicode, focus on mstsc client, DPI/scaling, capturing the mstsc
  window while minimized or occluded) is untested by any source. Needs our own spike.

## (a) Recommended felt target for our tool
Grounded in: Windows-MCP claims 0.2-0.5 s action-to-action (tool side); Anthropic says screen use is slower than human;
model round trip dominates (seconds).
- Tool-side screenshot-to-returned-image: p50 <= 300 ms, p95 <= 800 ms for a single window up to 1920x1080
  (scaled to <= 1280 long edge before return).
- Tool-side action latency (click/key injected, ack returned): <= 100 ms; with optional settle-wait + post-action
  screenshot in the same call: <= 700 ms. Batch support so one model turn does action + screenshot.
- Steps to click a button in an RDP window: 2 model steps (screenshot window; click with coordinates then auto
  screenshot returned) after a one-time window select; no more than 1 extra step for focus. User-felt: button click
  confirmed in under ~5 s end to end including model inference.
- Safety felt target: stop key halts within 200 ms; user sees clear "agent in control" indicator; nothing sends
  (message, submit) without a confirm.
- These are proposals for us to validate by a spike, not measured facts.

## (b) Reuse or build?
- Do not adopt wholesale for the RDP use case: no source proves RDP works, and Windows-MCP is a large attack surface
  (PowerShell tool, telemetry, RCE history) incompatible with our approval/stop/time-box goals.
- Best reference to read, not depend on: sshh12 (per-window PrintWindow capture, SendInput scan codes, stale-capture
  guard; tiny, auditable, MIT) and Windows-MCP's takeover/consent design. sbroenne is the best reuse candidate if we want
  UIA-first for native apps (MIT, .NET), but UIA is useless inside an RDP bitmap, so our differentiator remains
  pixel-first RDP-window capture + scan-code input.
- Recommendation: build a small own server (window capture + SendInput + safety layer), borrowing patterns (MIT) from
  sshh12 and Windows-MCP; run a 1-day RDP spike first to settle scan-code vs Unicode input and capture method.
