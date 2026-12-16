# ARCHITECTURE

## Standalone S1

One stdio process binds a project directory at launch. One call runs at a time. Concurrent actions receive a busy refusal. Cancellation, EOF and end revoke outstanding authority. A dedicated STA thread (`Owner/OwnerUi`) owns the non-activating pick banner, pointer glow and Stop button, and holds the current target; a new pick replaces it. A separate message loop handles the low-level keyboard hook. Each target's lease lives in memory and ends after an idle period (default 60 seconds, renewed by every tool call and input batch), on `release`/`end`, on stop, or on lock/disconnect.

Ruling 8: no window pin. `Capture/ScreenCapture` copies the whole virtual screen (PerMonitorV2, physical pixels); `Frame` maps screenshot pixels back to virtual-desktop coordinates. Only the final crop is encoded.

Input rechecks identity, geometry, focus, overlap, layout and lease at each batch. Each down travels with its up. On partial delivery only outstanding releases are sent. The stop chord (Ctrl+Alt+Shift+ScrollLock) consumes ScrollLock down, repeats and up; it injects modifier releases only when the target has focus. The keyboard hook is re-installed after each pick and whenever the target regains focus, so it runs before an RDP client's own hook. `--observe-only` refuses input tools before any target check. Input cannot bring windows to the foreground.

FrameStore writes under the configured project's `.tmp/desk`. A session directory holds at most three recent PNGs and an exclusive marker. Startup reaps abandoned marked sessions. A stop or idle timeout deletes the frames; `release`/`end` deletes the session. Separate JSONL logs retain timing, action names, coordinates, text length and an eight-digit SHA-256 prefix.
