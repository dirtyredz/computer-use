# DECISIONS

## S1

- The owner decisions in `plans/computer-use.md` supersede the original confirmation tiers. One foreground target receives a single local approval for capture and input. This cannot recognize or block consequential clicks. PR approval stays with the operator.
- Use window-only WGC and settled physical client pixels because S0 observed stale PrintWindow results. `type` sends printable text as paced Unicode (one char per batch, 15 ms) because scan-code typing of "@" was a Shift+2 chord that apps read as shortcuts; named keys and `key` chords (ctrl/alt/shift only, never win) stay scan/VK keys.
- The offline build uses the installed .NET 8 SDK and a dependency-free stdio transport. The official MCP package was absent from the cache. Migration is tracked in dk-525e79b5. Preserve the real child-process test when changing transports.
- build-host / HTTP mode (2026-12-16): desk-control gains `--http <port> --token-file <path>` (loopback `HttpListener`, bearer token, `POST /stop`) so a local workstation lead can drive build-host's interactive desktop through `ssh -L`. Owner Stop is sticky in HTTP mode only, so the lead's next call cannot silently undo it; local stdio keeps the auto-restart. Plan: `plans/desk-control-build-host.md`.
- Idle release and `release` tool (2026-12-16): the agent kept leaving control on, so the idle lease drops from 30 minutes to 60 seconds (`Lease.IdleReleaseSeconds`, `--idle-seconds`) and a `release` tool (alias of `end`) lets the agent hand the desktop back at the end of every run. The next call simply starts a new session.
