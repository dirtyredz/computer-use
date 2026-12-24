# DECISIONS

## S1

- Timed holds (dk-9cb7a34a) keep one optional overlapping key in the serialized call. This supports diagonal walking without leaving a down awaiting another request. Cap the call's input interval at ten seconds, poll the existing guards every 25 ms or sooner and share release tracking with managed shutdown handlers. Forced termination can skip those handlers.

- Input guard (dk-21d3d6a3). The current foreground must match the last published frame. Click and wheel batches also check the top-level window under the point. Remote desktop defaults to blocked and can be declared by a specific title substring for the current session. Local sign-in, lock and credential windows have no override. Window identity is checked without interpreting the screenshot pixels.

- Owner ruling 8 moved S1 to whole-screen capture and desktop-wide control. The original target approval and WGC capture decisions live in `plans/computer-use.md` and the S0 findings.
- `type` sends printable text as paced Unicode (one char per batch, 15 ms) because scan-code typing of "@" was a Shift+2 chord that apps read as shortcuts. Named keys and `key` chords stay scan/VK keys and can use Ctrl, Alt and Shift.
- The offline build uses the installed .NET 8 SDK and a dependency-free stdio transport. The official MCP package was absent from the cache. Migration is tracked in dk-525e79b5. Preserve the real child-process test when changing transports.
- build-host / HTTP mode (2026-12-16): desk-control gains `--http <port> --token-file <path>` (loopback `HttpListener`, bearer token, `POST /stop`) so a local workstation lead can drive build-host's interactive desktop through `ssh -L`. Owner Stop is sticky in HTTP mode only, so the lead's next call cannot silently undo it; local stdio keeps the auto-restart. Plan: `plans/desk-control-build-host.md`.
- Idle release and `release` tool (2026-12-16): the agent kept leaving control on, so the idle lease drops from 30 minutes to 60 seconds (`Lease.IdleReleaseSeconds`, `--idle-seconds`) and a `release` tool (alias of `end`) lets the agent hand the desktop back at the end of every run. The next call simply starts a new session.
