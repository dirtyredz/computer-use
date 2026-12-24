# ARCHITECTURE

## Standalone S1

One stdio process binds a project directory at launch. One call runs at a time. Concurrent actions receive a busy refusal. Cancellation, EOF and end revoke outstanding authority. A dedicated STA thread (`Owner/OwnerUi`) owns the pointer glow, Stop button and current session. A separate message loop handles the low-level keyboard hook. The lease lives in memory and ends after an idle period (default 60 seconds, renewed by tool calls and input batches), on `release`/`end`, on stop, or when the input desktop becomes unavailable.

Ruling 8: no window pin. `Capture/ScreenCapture` copies the whole virtual screen (PerMonitorV2, physical pixels); `Frame` maps screenshot pixels back to virtual-desktop coordinates. Only the final crop is encoded.

### S1 input boundary

A screenshot can be published without a confirmed foreground. The published frame carries the HWND, thread and process only when the same identity was observed before and after the selected capture. Input requires a fresh screenshot when that identity is unavailable or the foreground has changed. Before each action batch, `Input` invokes `InputGuard` to verify the foreground and, for pointer batches, check the window under the point after the Stop pill becomes click-through. `WindowProbe` follows owned windows and resolves the app inside ApplicationFrameHost using its cross-process children. An unresolved window fails closed. Focus refusals leave the lease active.

On partial delivery only outstanding releases are sent. The stop chord consumes ScrollLock down, repeats and up and releases the chord modifiers. `--observe-only` refuses input tools before any window check.

### Timed input

`HoldPlan` validates the complete call before delivery. `HoldRunner` schedules one optional key within the primary interval using monotonic deadlines. It checks authority before each down and polls at intervals of up to 25 ms, including the point for a mouse hold. Each poll renews the takeover window and the valid lease. Each pointer poll briefly makes the Stop pill click-through to check the window beneath it, then restores it. Foreground checks apply only while input is held, so a window opened by the release still returns a frame.

One locked list records releases for accepted downs in reverse order. Normal cleanup, MCP shutdown and the process exit, Ctrl+C and unhandled exception handlers drain the same list without waiting on the owner UI. Only unsent releases are retried. Exhaustion raises `short delivery` and ends control. A successful hold settles and publishes its frame after cleanup. A new lease (never observe-only) first sends tagged ups for any key or button `hold` can press that reads as down, clearing input a crashed earlier run left stuck; it also releases one the owner is physically holding at that moment.

### Frame storage

FrameStore writes under the configured project's `.tmp/desk`. A session directory holds at most three recent PNGs and an exclusive marker. Startup reaps abandoned marked sessions. A stop or idle timeout deletes the frames; `release`/`end` deletes the session. Separate JSONL logs retain timing, action names, coordinates, text length and an eight-digit SHA-256 prefix.
