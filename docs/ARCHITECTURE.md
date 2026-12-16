# ARCHITECTURE

## Standalone S1

One stdio process binds a project directory at launch. One call runs at a time. Concurrent actions receive a busy refusal. Cancellation, EOF and end revoke outstanding authority. A dedicated STA thread owns the non-activating picker, pointer glow and Stop button. A separate message loop handles the low-level keyboard hook. The session lives in memory and has a monotonic 900-second limit.

The picker pins a top-level HWND, class, process ID, executable path and process start time. Hosted Calculator also pins its content process. CaptureGate rejects shell and unpinned handles before WGC creates a window capture item. Fresh one-shot sessions supply successive frames. The server compares client pixels and checks remote text locally with Windows OCR. Only the final crop is encoded. The latest frame maps returned pixel centers back into physical client coordinates.

Input rechecks identity, geometry, focus, overlap, layout and lease at each batch. Each down travels with its up. On partial delivery only outstanding releases are sent. The stop chord consumes Backspace down, repeats and up, then releases modifiers. Input cannot bring windows to the foreground.

FrameStore writes under the configured project's `.tmp/desk`. A session directory holds at most three recent PNGs and an exclusive marker. Startup reaps abandoned marked sessions. Revocation deletes images. Separate JSONL logs retain timing, action names, coordinates, text length and an eight-digit SHA-256 prefix.
