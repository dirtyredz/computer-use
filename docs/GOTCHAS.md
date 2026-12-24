# GOTCHAS

## S1 validator notes

- Unity bindings need scan-code input. Use `hold` for a sustained press and `key` for a tap. Keep the click-only pass-through flag out of timed waits so the owner can press Stop after the injection tail.
- The build-host bridge advertises a static tool list. After adding a tool, refresh the sibling bridge's `scripts/build-host/desk-tools.json` from the initialized server's `tools/list` result array and restart the bridge and client. Verify `runtimeOptions.rollForward` is `Major` in the published runtimeconfig before deployment.

- Keep `RollForward` set to `Major` in `DeskControl.csproj`. The deploy target has only the .NET 9 desktop runtime. Without this setting the .NET 8 app exits with a missing-framework error (`-2147450730`). The offline test checks the generated `desk-control.runtimeconfig.json`.
- Capture covers the whole virtual screen. Take a fresh screenshot after changing focus, including after clicks and key chords that activate a different window.
- Desk Control cannot detect a lock screen or sign-in prompt drawn inside a declared remote window. Stop if the screenshot shows one. Focus can also change between the final check and delivery.
- Check the wheel location visually before scrolling. The server cannot identify guest controls from HWND hit tests. If the center contains a field, slider or dropdown, specify a safe content point.
- End, stop and expiry delete session files. Inline responses and files imported by clients can persist in client history. Use synthetic data until the separate Windows App and isolation checks pass.

From the S0 spike (`docs/plans/s0-findings.md`), Windows 11 build 26300, 125% DPI:

- **Windows 11 Notepad restores the owner's earlier tabs on launch.** It is not a synthetic-only target; check the tab count (UI Automation) before pinning, or use a harness-owned window.
- **Topmost from a non-foreground process**: `Form.TopMost` / `SetWindowPos(HWND_TOPMOST)` report success but the style does not stick. Set `WS_EX_TOPMOST` in `CreateParams` at creation.
- **A window in the harness's own process could not take foreground**; `AttachThreadInput` + `SetForegroundWindow` on another process's window worked.
- **Console confirmation steals focus from the target.** After an interactive confirm the console is foreground, so the foreground check refuses. Re-front the target or use a non-activating review panel.
- **Validate the whole text before typing.** Typing that refuses an invalid char mid-string has already typed the prefix.
- **Minimizing a target hands foreground to some other (owner) window.** Never minimize targets in product code.
- **WGC's first capture in a process costs 0.3-1.2 s** (D3D device creation); later one-shot captures cost 20-50 ms. The frame pool emits nothing for static content, so capture with a fresh session.
- **Capture coordinates are physical pixels.** The process must be Per-Monitor-V2 aware (manifest) or rects and click points disagree at 125%.
- **Full-screen capture exposed the owner's desktop during S0.** The S0 `DeskSpike` harness limited capture to the pinned HWND. `Capture/CaptureGate` enforced the restriction and `DeskSpike selftest` checked the refusals and the absence of screen capture APIs. S1 uses whole-screen capture with a separate [input boundary](ARCHITECTURE.md#s1-input-boundary).
- **mstsc in keyboard hook mode remote (`keyboardhook:i:1`) swallows hotkeys.** RegisterHotKey never fires; only a low-level keyboard hook installed after mstsc sees the stop chord, and the chord is still forwarded to the guest unless the hook swallows it (Ctrl+Alt+Shift+Backspace deleted a word in guest Notepad).
- **PrintWindow on mstsc can return a frame from before the last input** (the remote had not repainted yet). Wait for the frame to settle before reading results.
- **Unicode (VK_PACKET) bursts through mstsc corrupt letters d-n** (3 of 17 no-delay bursts turned some of `d`-`n` into space/digits). Pacing (one char per batch, 15 ms) is why `type` sends Unicode.
- **The mstsc unsigned-.rdp security warning ignores synthetic clicks**; `BM_CLICK` on its Connect button works.
- **Guest focus is not kept across an mstsc reconnect.** Typing after reconnect went to no visible window; click the guest target from a fresh screenshot first.

## S0 input boundary residuals (sign-off fixes)
- `Input.Send` re-runs the foreground/pin gate immediately before every `SendInput` batch, but focus can still change in the microseconds between the gate and the injector. This race cannot be closed from user mode; the batch is atomic (down+up) so a late focus change costs one character, not a held key.
- The product stop chord is **Ctrl+Alt+Shift+Scroll Lock** (was Backspace in S0). The low-level hook swallows Scroll Lock down/repeats/up, but in S0 the Backspace chord still reached the mstsc guest (likely because the RDP client hooks the keyboard after us; low-level hooks run most-recently-installed first). Scroll Lock does nothing in a guest, so a leak is harmless; the hook is also re-installed after each pick and whenever the target regains focus. Modifier key-ups are injected only when the target has focus. The live swallow on Windows App is checked in the owner's observe-only run; the tests cover the decision logic only.
- **An RDP guest follows the host's lock keys.** CapsLock on the host typed inverted case in the guest. `type` refuses while CapsLock is on unless `allowCapsLock:true`; `status` reports all three lock keys.
- **RegisterHotKey never fires on a physical chord press** (S0, local and mstsc). The product registers it only as a best-effort extra; the low-level hook is the stop path.
- **Stop is mouse takeover (owner ruling 2026-12-16).** `Owner/MouseTakeover.cs` counts real mouse input only inside an agent action window (batch start to 1.2 s after the last injected event); idle mouse movement is not interference. Same pattern as OpenAI Skydive (moving the mouse hands the desktop back; its help notes some actions may still continue) and open-source agents that pause on real input. Ctrl+Alt+Shift+Scroll Lock remains only as a silent fallback and is deliberately not mentioned in owner-facing text. Batches are atomic SendInput calls, so a takeover aborts at the next batch gate; the batch already injected cannot be recalled.

- **HTTRANSPARENT is same-thread only.** `WM_NCHITTEST -> HTTRANSPARENT` passes a click only to windows of the pill's own thread, so the game under the Beacon pill never got agent clicks. The pill gets `WS_EX_TRANSPARENT` (layered + transparent is skipped by the system hit test for every process) from `Input.ClickThrough` before each injected batch, and `Glow.RefreshGlow` clears it once `Input.Injecting` ends. The style change is delivered synchronously to the pill thread, so the pill thread must never wait on a tool thread. Real-window test in `test/DeskControl.Tests` guards it. Timed polls of a mouse hold set it around each pointer check (`Input.Beneath`) and clear it again, so the guard sees the window under the pill and Stop stays clickable.
- **`type` is Unicode (VK_PACKET), not key presses.** Games and hotkey bindings (Unity `KeyCode`) never see it as a key. Use `key` (scan codes, via `VkKeyScanEx` for punctuation) for bindings.
- **Idle release is 60 s without a tool call (owner ask 2026-12-16: the agent kept leaving control on).** The lease is the timer: `Tools.Call` touches it at the start, at every input gate and at the end, so a running action never expires. The next call after release starts a fresh session; HTTP sticky stop applies only to owner stops, not idle release.
- **Capture exclusion can fail (headless sessions, e.g. build-host).** SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE) failed there (hresult 0x80131500) and used to kill OwnerUi startup. It is now non-fatal: the glow and Stop pill stay up, status reports capture_exclusion:false, and a line goes to stderr/startup-error.log. WDA_MONITOR is not a fallback (it blacks the window out in captures). When false, the pill can appear in screenshots and must not be clicked by the agent.

- A mouse `hold` on a window that is not already foreground releases after a few tens of milliseconds and refuses: the button-down activates the window, which the input guard treats as a foreground change. Click the window first, then take a screenshot and hold. (Seen live on build-host, 2026-12-24.)
