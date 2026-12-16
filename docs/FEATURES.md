# FEATURES

## Desk Control S1

One owner-picked foreground window per server. Defaults include msrdc, Windows App, mstsc, Notepad and Calculator. Override the list with comma-separated process names via `--targets`. Every tool returns `target_state` and lease seconds.

- `screenshot` returns a project-local PNG path and frame ID. Optional `region` takes x, y, width and height in physical client pixels. `scale` is capped at a 1280-pixel long edge. Only `inline:true` includes image data.
- `click(frame_id,x,y)` uses the latest matching frame for up to 30 seconds. Request another after input or a window change.
- `scroll(amount)` uses signed wheel notches, positive down. `scroll_to_end` stops on unchanged pixels or after 20 steps. Both return a settled frame. Default parking is the client center. Pass frame_id, x and y together to select safe content.
- `type(text,newline)` accepts up to 4096 UTF-16 units and defaults to `shift_enter`. Use `enter` only where it inserts a line. Use a separate `key` call for Enter/send. Review the returned frame for Unicode.
- `wait_settled(timeout)` accepts 250–15000 ms. `status` probes the target. `end` revokes the lease and removes frames.
