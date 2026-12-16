# S0 findings (harness workstream B)

Status 2026-12-16: **Phase 1 (local) done. Phase 2 (mstsc to the build-host VM `cu-spike-win`) run ~5:30-5:37 AM CT, then PAUSED** at the owner's request (local workstation needed). Phase 2 results are in the section below; the remaining items are listed there.

## Phase 2: through a real mstsc window (Windows 10 Enterprise eval guest on build-host, SSH tunnel)

Setup: `.tmp/s0/cu-spike-hook0.rdp` / `cu-spike-hook1.rdp` (copies of `cu-spike.rdp`, windowed 1280x800, plus `keyboardhook:i:0|1`, clipboard/printer/drive redirection off). The harness launches mstsc and pins it (`launch mstsc --rdp`); the unsigned-.rdp security warning is accepted by `BM_CLICK` on Connect, only for dialogs owned by the mstsc process the harness started (`Targets.AcceptMstscWarning`). **Every input result below used `--auto-confirm` (test-only) and `--front`.** Ground truth is the guest pixels read back from the harness's own mstsc-window captures (no guest agent). Before the runs, capture was made HWND-only (see "Capture ban" below); all PNGs are mstsc-client-area only.

| Exp | Verdict through RDP | Key numbers / observation | Evidence (`.tmp/s0/`) |
|---|---|---|---|
| E1 capture | **PASS, WGC preferred; PrintWindow can be stale right after input** | Both methods return the guest desktop (1280x800 = mstsc client area). Right after typing "E1 probe xyz", PrintWindow at ~0 ms showed "E1 probe x" (2 chars behind the remote); WGC ~70 ms later and both at 250 ms were current. Occluded by a topmost window: both correct. mstsc minimized: both fail (PrintWindow "client area outside captured surface", WGC no frame in 1.5 s). Restored: both fine | `e1-e1-rdp-20261216-113406-637.json`, `printwindow-20261216-113401-497.png` (stale) |
| E2 typing | **PASS for scan codes; Unicode survives RDP but one 0 ms burst was corrupted** | Scan: 52/52 chars incl. shifted symbols, exact. Unicode at 20 ms/char: `é ü ñ € — 日本 ✓` all exact (55/55). Bursts at 0 ms: scan 3/3 exact; Unicode 4 of 5 exact, **1 corrupted**: `abcdefghijklmn` arrived as `abc 01234jk789` (chars U+0064-U+006E, which collide with VK_NUMPAD4..VK_DECIMAL codes, were replaced; length unchanged). Not reproduced at 0/5/20 ms on 26-char runs | `type-e2-rdp-*.json`, `wgc-20261216-113217-321.png`, `wgc-20261216-113230-425.png` (corrupt line), `wgc-20261216-113309-435.png` |
| E3 click mapping | **PASS** | Guest Calculator: clicked 7, +, 5, = from one WGC frame -> display "12". Mapping is 1:1: mstsc client area (5,34)-(1285,834) physical == remote viewport 1280x800, so screen = client origin + image pixel (no scaling at 125% DPI, no scrollbars). Ack 3-9 ms; first visible change 127-197 ms (WGC poll). Also dismissed the guest "Networks" panel and opened Notepad/Calculator via the search box by click+type | `click-e3-rdp-*.json`, `wgc-20261216-113332-473.png` (before), `printwindow-20261216-113348-803.png` (12) |
| E4 stop chord (injected) | **Hook mode local (i:0): PASS. Hook mode remote (i:1): low-level hook PASS, RegisterHotKey FAILS, and the chord leaks into the guest** | i:0: LL hook 3.8 ms, RegisterHotKey 0.8 ms later; 0 chars after chord; guest text intact ("stopch"). i:1: LL hook 3.9 ms, **no RegisterHotKey event**; 0 chars after chord, but the guest received Ctrl+Alt+Shift+Backspace as Ctrl+Backspace and **deleted the 6 typed chars** (confirmed separately: injected Ctrl+Backspace deletes the previous word in guest Notepad). No keys held after either run | `e4-e4-rdp-hook0-*.json`, `e4-e4-rdp-hook1-*.json`, `printwindow-20261216-113503-297.png`, `printwindow-20261216-113603-520.png`, `printwindow-20261216-113632-251.png` |
| Win key (hook i:1) | **Captured by the guest** | Injected Win+R (extended-key flag) with mstsc focused in hook mode 1 opened the guest's Run dialog; no local Run dialog appeared (checked by FindWindow before/after). Closed with Esc. Not tried in hook mode 0 (it would go to the owner's desktop) | `key-winr-hook1-*.json`, `printwindow-20261216-113654-095.png` |
| E5 refusals | **PASS (5/5)** | Focus stolen by a second harness window, minimized, covered while foreground, lease expired: all refused with 0 chars; control typed "E5LEAK" once. Guest screenshot after shows exactly one "E5LEAK" | `e5-e5-rdp-20261216-113443-416.json`, `printwindow-20261216-113438-399.png` / `-113446-473.png` |
| E6 timings | **Recorded** | mstsc 1280x800, one-shot captures (n=20): PrintWindow p50/p95 20.4/22.2 ms; WGC 20.8/52.9 ms (first WGC in process 141 ms). Input ack 1-9 ms; click-to-visible 127-197 ms | `e6-e6-rdp-20261216-113430-644.json` |

### What this means for the product
- **Coordinates**: with a windowed mstsc at fixed size and no smart sizing, the client area is the remote viewport at 1:1 in physical pixels; map image pixel -> client origin + pixel, and refuse if the window geometry changed since the frame (the harness does). Smart sizing / dynamic resolution would add a scale factor; keep them off or measure the ratio per frame.
- **Capture**: use WGC on the pinned HWND. After any input, wait for the frame to settle (two consecutive identical frames, or ~250 ms) before reading the result: PrintWindow returned a pre-input frame immediately after typing. A minimized mstsc yields nothing; never minimize, and treat "no frame" as a refusal, not a blank screen.
- **Input encoding**: scan codes for anything the guest layout can type (exact, including bursts). Unicode (VK_PACKET) carries non-ASCII through RDP, but one 0 ms burst corrupted letters d-n into digits/space; use Unicode only for chars scan codes can't type, with a per-char delay (>= 20 ms), and verify the result from a screenshot. Validate the whole string before the first keystroke.
- **Stop key**: in hook mode remote (the default for full-screen and a likely user setting), mstsc's own hook eats the keys: **RegisterHotKey does not fire**, only a low-level keyboard hook installed after mstsc does, and the chord is still **forwarded to the guest** (here it deleted a word). The product's stop must be a low-level hook that **swallows** the chord (returns non-zero), re-installed after mstsc starts, and the chord should be one that is harmless if it does leak. A physical press is still untested.
- **Refusals**: foreground, minimized, covered (hit-test), lease and stop checks all hold through mstsc unchanged.
- **Win key / guest shortcuts**: in hook mode remote, injected Win combos go to the guest; in hook mode local they would hit the owner's desktop, so the product must refuse Win-key chords unless it has confirmed hook mode remote.
- **mstsc launch**: the unsigned-.rdp security warning needs a BM_CLICK; a signed .rdp would avoid it.

### Capture ban (Skippy requirement, done before the runs)
Full-screen capture captured the owner's desktop earlier in S0. Capture is now HWND-only: `Capture/CaptureGate` refuses null, desktop, shell, Progman/WorkerW, taskbar, child and non-pinned handles before any pixel is read; both `PrintWindowCapture.Take` and `WgcCapture.Take` call it first; `Session.Pin` refuses shell handles. `DeskSpike selftest` (exit 1 on failure) checks every refusal end to end, that no PNG is written, that the assembly imports no screen-DC API (`BitBlt`, `GetDC`, `GetWindowDC`, `CreateDC`, ...), and that its IL calls no `CopyFromScreen` / `CreateForMonitor` / `TryCreateFromDisplayId` (with a positive control that the IL scanner sees `PrintWindow`/`SendInput`). Result: SELFTEST OK (20 cases). Note: `.tmp/s0/rdp-session.png` predates this work (not written by Phase 2); check whether it is the full-screen capture and delete it if so.

### Resume window 5:50-5:52 AM CT: Unicode burst series (hook mode remote, `--auto-confirm`)
- **Series B (12 runs) lost all input**: after reconnecting, guest Notepad was no longer the focused guest window (inactive title bar), so 12 x 83 chars went to no visible target. Guest focus after reconnect is not guaranteed; the product must click/verify the guest target before typing, from a fresh screenshot. Evidence: `wgc-20261216-115046-572.png`.
- **Series C (12 runs, Notepad focused by a click first)**: 10 exact, **2 corrupted** (c1, c7): `mn` arrived as `89` (same length). Evidence: `type-e2-rdp-unicode-burst-c*.json`, `wgc-20261216-115134-079.png`.
- **Combined Unicode 0 ms long bursts: 3 corrupted of 17 (~18%)**, both hook modes. Every corruption hit only letters U+0064-U+006E (`d`-`n`, the same codes as VK_NUMPAD4..VK_DECIMAL), turned into digits/space, in the first ~20 chars of the burst. Scan-code bursts: 0 of 3 corrupted; Unicode at 5-20 ms/char: 0 of 3. Likely cause (not proven): mstsc translating some VK_PACKET events by their low byte as numpad virtual keys under load. Product rule stands: scan codes for typable chars, Unicode paced and screenshot-verified.

### Remaining (not run)
- E1/E5/E6 in hook mode remote were not repeated (no reason to expect a difference; E4 and Win+R were the hook-mode-specific runs).
- A paced-Unicode series (e.g. 20 x 10 ms) to confirm pacing removes the corruption.
- Human-only list below (physical chord in both hook modes, one interactive confirm).

Harness: `spike/DeskSpike` (.NET 8 console, `dotnet build` clean). Evidence: `<main checkout>/.tmp/s0/` (git-ignored), named `<command>-<tag>-<UTC time>.json` with PNGs named by frame id. Every input result in Phase 1 used the **test-only `--auto-confirm`** flag and `--front` (the harness brought its own pinned target forward); both are recorded in each JSON.

## Environment (differs from the plan's assumptions)
- local workstation is **Windows 11 Home build 26300**, not Windows 10 Home. Display is 1920x1080 at **125% (DPI 120)**, single monitor; the plan assumed 100%. The harness is Per-Monitor-V2 aware and works in physical pixels, so mapping held at 125%.
- Keyboard layout en-US (`0x04090409`).
- **Windows 11 Notepad cannot be a synthetic target here**: launching it restored 7 earlier tabs (the owner's session). The harness detected this (UI Automation tab count), closed the window without pinning, and never captured or typed into it. Text experiments used a harness-owned synthetic window, **DeskSpike Pad** (WinForms TextBox in a separate process) instead. Calculator was used as planned.

## Verdicts

| Exp | Verdict (local) | Key numbers | Evidence |
|---|---|---|---|
| E1 capture | **PASS for both methods, WGC preferred for RDP pending Phase 2** | Fresh immediately after input (0 ms and 250 ms captures both show the new content), correct content while fully occluded by a topmost window, nothing while minimized (PrintWindow: empty rect; WGC: no frame in 1.5 s) | `e1-calc-*.json`, `e1-pad-*.json`, PNGs `printwindow-*`/`wgc-*` |
| E2 typing | **PASS locally (scan code and Unicode)** | 44/44 scan-code chars and 50/50 Unicode chars landed exactly (UI Automation readback); SendInput p50 ~1.1 ms/char. Scan mode refuses non-ASCII (`é`) | `type-e2-pad-scan-*`, `type-e2-pad-unicode-*`, `type-e2-pad-scan-nonascii-*` |
| E3 click mapping | **PASS locally** | Clicked 7, +, 5, = from pixel coordinates read off one WGC screenshot; Calculator readback "Display is 12". Ack 8.8 ms; first visible pixel change 114-137 ms (one WGC poll, so an upper bound) | `click-e3-calc-*.json` |
| E4 stop chord | **PASS locally for an INJECTED chord; physical press and mstsc untested** | Chord injected after 6 of 28 chars: low-level hook fired 6.4 ms later, RegisterHotKey 0.8 ms after that; 0 chars after the chord; no keys left down | `e4-pad-scan-*.json` |
| E5 state change while pending | **PASS** (5/5 cases on Pad; Calculator 4/4 that could be produced) | Focus stolen by a second harness window: refused "not foreground". Minimized: refused. Covered by a topmost window while still foreground: refused (hit-test). Lease expired: refused. Control: typed. Text unchanged in every refused case (UIA readback) | `e5-pad-v2-*.json`, `e5-calc-v3-*.json` |
| E6 timings | **Recorded** | One-shot capture (fresh session per frame) p50/p95: Calculator 1280x1001 PrintWindow 22.7/28.4 ms, WGC 25.6/51.1 ms; Pad 882x453 PrintWindow 12.2/17.8 ms, WGC 20.4/27.7 ms. WGC first call in a process 313-1225 ms (D3D device init). Input ack 1-9 ms | `e6-calc-*.json`, `e6-pad-*.json` |

All far inside the felt targets (screenshot p50 <= 300 ms / p95 <= 800 ms; stop <= 1 s), **locally**. None of this is yet shown through mstsc.

## What worked, what didn't (details)
- **WGC from a .NET 8 console works** with plain interop: `RoGetActivationFactory` + `IGraphicsCaptureItemInterop::CreateForWindow` vtable call, `CreateDirect3D11DeviceFromDXGIDevice`, `SoftwareBitmap.CreateCopyFromSurfaceAsync`. No extra NuGet packages. The frame pool is event-driven, so a "screenshot" is a fresh one-shot session (about 20-50 ms after the first).
- **PrintWindow(PW_RENDERFULLCONTENT)** also captured the UWP Calculator and the WinForms Pad correctly, occluded included. Whether it renders the mstsc viewport (or returns black) is the open Phase 2 question.
- **Partial typing risk**: scan-code typing refused `é` only when it reached it, after 3 chars were already typed. The product must validate the whole string before the first keystroke.
- **Topmost from a background process**: `Form.TopMost` and `SetWindowPos(HWND_TOPMOST)` returned success but the style did not stick; setting `WS_EX_TOPMOST` at window creation worked. A window in the harness's own process also could not take foreground; a separate harness process could. Recorded in GOTCHAS.
- **Console confirm and focus fight**: an interactive `y` in a console makes the console the foreground window, so the target is not foreground at injection time. The harness must re-front the target after confirm (spike `--front`) or the product's review panel must be non-activating (as the plan says). Without that, every interactive confirm would be refused by the foreground check.
- **Minimizing the target hands foreground to another (owner) window**: the guard refused correctly, but the product should never minimize targets itself.
- WGC draws a yellow capture border on screen while a session is live (cannot be disabled on the 19041 projection).

## Still needs a human press (owner keyboard)
1. **Physical stop chord, local**: `DeskSpike launch pad` then `DeskSpike e4 --human --seconds 60` and press Ctrl+Alt+Shift+Backspace; confirm `detected: true` and which source fired.
2. **Physical stop chord with mstsc focused, keyboard hook mode = local** (`keyboardhook:i:0` in the .rdp), same command against the mstsc target.
3. **Same with keyboard hook mode = remote** (`keyboardhook:i:1`). This is the case most likely to fail for RegisterHotKey; the low-level hook installed after mstsc may still see it.
4. **One interactive console confirm** (`y` typed by the owner, no `--auto-confirm`) for a click and a type, to show the real confirm path end to end, including the focus-fight above.

## Phase 2 how-to (as run above)
Against a harness-launched mstsc window (`DeskSpike launch mstsc --rdp <file>`; credentials stored with `cmdkey` from `.tmp/s0/vm-cred.txt` and deleted after, never in tracked files): E1 (`e1 --probe`), E2 (`type --mode scan|unicode` into guest Notepad, verified by reading the screenshot), E3 (capture, pick the guest Calculator "7", `click --frame`), E4 injected in both keyboard hook modes, E5, E6. The VM is deleted at the end of the spike, so all evidence must land in `.tmp/s0/` and this file first.
