# S0 findings (harness workstream B)

Status 2026-12-16: **Phase 1 (local) done. Phase 2 (mstsc to the build-host VM) not run**: `docs/plans/s0-vm.md` did not exist in the s0-vm worktree when Phase 1 finished, and the harness agent stopped at its context cap.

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

## Phase 2 (not run): what to run when the VM is up
Against a harness-launched mstsc window (`DeskSpike launch mstsc --rdp <file>`; credentials stored with `cmdkey` from `.tmp/s0/vm-cred.txt` and deleted after, never in tracked files): E1 (`e1 --probe`), E2 (`type --mode scan|unicode` into guest Notepad, verified by reading the screenshot), E3 (capture, pick the guest Calculator "7", `click --frame`), E4 injected in both keyboard hook modes, E5, E6. The VM is deleted at the end of the spike, so all evidence must land in `.tmp/s0/` and this file first.
