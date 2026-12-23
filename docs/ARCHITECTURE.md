# ARCHITECTURE

## Standalone S1

One stdio process binds a project directory at launch. One call runs at a time. Concurrent actions receive a busy refusal. Cancellation, EOF and end revoke outstanding authority. A dedicated STA thread (`Owner/OwnerUi`) owns the pointer glow, Stop button and current session. A separate message loop handles the low-level keyboard hook. The lease lives in memory and ends after an idle period (default 60 seconds, renewed by tool calls and input batches), on `release`/`end`, on stop, or when the input desktop becomes unavailable.

Ruling 8: no window pin. `Capture/ScreenCapture` copies the whole virtual screen (PerMonitorV2, physical pixels); `Frame` maps screenshot pixels back to virtual-desktop coordinates. Only the final crop is encoded.

Each published frame records the foreground HWND, thread and process observed on both sides of the capture. The single `Input` boundary invokes the policy in `InputGuard` before each action batch. It compares the foreground with that observation and checks the target of any pointer batch after the Stop pill becomes click-through. `WindowProbe` follows owned windows and resolves the app inside ApplicationFrameHost using its cross-process children. An unresolved window fails closed. Focus refusals leave the lease active.

On partial delivery only outstanding releases are sent. The stop chord consumes ScrollLock down, repeats and up and releases the chord modifiers. `--observe-only` refuses input tools before any window check.

FrameStore writes under the configured project's `.tmp/desk`. A session directory holds at most three recent PNGs and an exclusive marker. Startup reaps abandoned marked sessions. A stop or idle timeout deletes the frames; `release`/`end` deletes the session. Separate JSONL logs retain timing, action names, coordinates, text length and an eight-digit SHA-256 prefix.
