# FEATURES

## Desk Control S1

The whole screen (all monitors). The first tool call starts a session. Control releases itself after 60 idle seconds (`Lease.IdleReleaseSeconds`, configurable via `--idle-seconds N`, 1-86400). The agent should call `release` when its run is done. Every tool returns `target_state` and `idle_remaining_s`.

- `--observe-only` refuses every input tool (`type`, `click`, `key`, `scroll`, `scroll_to_end`); picking, screenshots, waits and status still work. Optional; not the first-run default.
- Stop by mouse takeover: a real (non-injected) click, wheel or 12+ px move during an agent action window abandons that action ("owner interference"); a second within 10 s ends control. `interference_count` in every result. The on-screen Stop button stays; Ctrl+Alt+Shift+Scroll Lock is a silent fallback. Constants live in `Owner/MouseTakeover.cs`.
- `screenshot` returns a project-local PNG path and frame ID. Optional `region` takes x, y, width and height in physical screen pixels. `scale` is capped at a 1280-pixel long edge. Only `inline:true` includes image data.
- Input requires a published screenshot with the same foreground window. Click and wheel input also check the pointer window. Local credential surfaces and unidentified windows refuse input.
- `pick_target(remote_target)` is for leads assigned to drive a remote machine. Supply a distinctive, case-insensitive window title substring containing at least four letters or digits. The declaration lasts for the session and the tool returns a screenshot.
- `click(frame_id,x,y,button)` takes `button` left (default), right or middle. Use coordinates from the latest screenshot and request another after a foreground change.
- `hold` sustains one nonmodifier key or one button for 1–10,000 ms. Buttons require the latest `frame_id` and in-bounds screenshot pixels `x,y`. For a diagonal step use `{"key":"W","duration_ms":1500,"during":{"key":"D","after_ms":500,"duration_ms":500},"inline":true}`. One overlapping key is allowed. Interruption triggers release. Success returns a settled frame after all releases, with an image for remote clients when `inline` is true.
- `scroll(amount)` uses signed wheel notches, positive down. `scroll_to_end` stops on unchanged pixels or after 20 steps. Both return a settled frame. Default parking is the client center. Pass frame_id, x and y together to select safe content.
- `type(text,newline)` accepts up to 4096 UTF-16 units and defaults to `shift_enter`. Use `enter` only where it inserts a line. Use a separate `key` call for Enter/send. Review the returned frame for Unicode. Refused while CapsLock is on (an RDP guest follows host lock keys and would type inverted case) unless `allowCapsLock:true`.
- `wait_settled(timeout)` accepts 250–15000 ms. `status` probes the target and reports `caps_lock`, `num_lock`, `scroll_lock` and `observe_only`. `release` (and its alias `end`) revokes control and removes frames. `key` accepts single punctuation characters that need no Shift on the current layout (`/`, backtick, ...) as scan codes, also as the last chord key (`shift+/`).
- The pointer glows and shows a ring on click. The idle countdown appears only in tool results.
- Grab the mouse twice or click anywhere on the **Agent active | Stop** capsule at the top center of the primary monitor. Stopping hides the capsule and glow and deletes session frames. The next tool call resumes control.

## build-host / HTTP mode

`--http <port> --token-file <path>` serves the same tools over loopback HTTP (`POST /mcp`, bearer token, `POST /stop`). Once the owner stops a session, HTTP mode refuses new sessions until restart (idle release, `release` and `end` still restart). See README "build-host / HTTP mode".

- status reports capture_exclusion: false when the OS could not hide the glow and Stop pill from screenshots (headless sessions); control still works.
