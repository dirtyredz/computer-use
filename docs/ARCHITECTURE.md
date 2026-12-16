# ARCHITECTURE

## Standalone S1

One stdio process binds a project directory at launch. One call runs at a time. Concurrent actions receive a busy refusal. Cancellation, EOF and end revoke outstanding authority. A dedicated STA thread (`Owner/OwnerUi`) owns the non-activating pick banner, pointer glow and Stop button, and holds the current target; a new pick replaces it. A separate message loop handles the low-level keyboard hook. Each target's lease lives in memory and ends after an idle period (default 30 minutes, renewed by every action), on stop, or on lock/disconnect.

The pick banner's low-level mouse hook takes the owner's next physical click and pins that top-level HWND, class, process ID, executable path and process start time. Hosted UWP apps also pin their content process. CaptureGate rejects shell and unpinned handles before WGC creates a window capture item. Fresh one-shot sessions supply successive frames. The server compares client pixels and checks remote text locally with Windows OCR. Only the final crop is encoded. The latest frame maps returned pixel centers back into physical client coordinates.

Input rechecks identity, geometry, focus, overlap, layout and lease at each batch. Each down travels with its up. On partial delivery only outstanding releases are sent. The stop chord (Ctrl+Alt+Shift+ScrollLock) consumes ScrollLock down, repeats and up; it injects modifier releases only when the target has focus. The keyboard hook is re-installed after each pick and whenever the target regains focus, so it runs before an RDP client's own hook. `--observe-only` refuses input tools before any target check. Input cannot bring windows to the foreground.

FrameStore writes under the configured project's `.tmp/desk`. A session directory holds at most three recent PNGs and an exclusive marker. Startup reaps abandoned marked sessions. A stop or idle timeout deletes the frames; `end` deletes the session. Separate JSONL logs retain timing, action names, coordinates, text length and an eight-digit SHA-256 prefix.
