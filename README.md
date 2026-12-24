# computer-use

A Command Deck-usable computer-use tool (drive any app, including the remote desktop).

## Desk Control S1

Standalone Windows .NET 8 stdio server. Full input abilities; the owner stops it by taking the mouse (real mouse input while the agent acts), or with the on-screen Stop button. Windows App capture and input get their first live check on the owner's session. No Command Deck integration. The offline build uses a small JSON-RPC transport pending the official C# MCP SDK (dk-525e79b5).

### Fast gate

Use the installed .NET 8 SDK with Windows desktop and Windows SDK 10.0.19041 reference packs cached. NuGet sources are cleared for offline builds.

```powershell
dotnet build ComputerUse.sln -c Release --disable-build-servers
dotnet run --project test/DeskControl.Tests -c Release --no-build
git diff --check
dk check
```

The tests intercept input. The default suite opens real owner windows and runs desktop child smokes. On local workstation, set `$env:DESK_TEST_HEADLESS='1'` before the test command to skip live hooks, owner windows and desktop smokes. The guard and hold tests then use a simulated owner and synthetic frames.

### Run + stop key

Preview local registration with `.\scripts\setup\register.ps1 -Project C:\sandbox -DryRun` (`-ObserveOnly` is an optional input-free mode). The default is preview. Replace `-DryRun` with `-Apply` to invoke Claude Code in that directory. The registered command uses an absolute path to the Release executable. For manual stdio clients use `desk-control.exe --project C:\sandbox [--observe-only] [--idle-seconds 60]`.

Desk Control sees the whole screen and drives the mouse and keyboard; no window is picked (`pick_target` is optional). The first tool call starts control, which lasts until the agent calls `release` (or `end`) or 60 seconds pass without a tool call (`--idle-seconds`); then the pill and glow disappear and the next call starts a fresh session, with no further prompts. `--observe-only` refuses every input tool. Take the mouse while the agent acts (real click, wheel or 12+ px of movement) and the current action is abandoned with "owner interference"; do it again within 10 s and control ends. Click **Stop** to revoke immediately; `status` and every result report `interference_count`; the next tool call starts a new session. `type` refuses while CapsLock is on unless `allowCapsLock:true`. Call `release` at the end of every run: it closes the session and deletes frames (`end` is the same). `click` takes `button` left (default), right or middle (right click disarms game debug tools; `key Escape`/`esc` also cancels). `key` also sends single punctuation keys such as `/` and backtick (current layout; `?` is `shift+/`).

### Hold a key or button

Take a screenshot first. Call `hold` with a duration of 1–10,000 ms and one nonmodifier key or one left, right or middle button. For a button, use pixels and `frame_id` from the latest screenshot. A single optional `during` key must fit entirely within the hold. Its offset starts at the primary press.

| Action | Example arguments |
|---|---|
| Confirm with F | `{"key":"F","duration_ms":700}` |
| Confirm with the mouse | `{"button":"left","x":320,"y":240,"frame_id":"<latest id>","duration_ms":700}` |
| Walk forward and turn right for the middle second | `{"key":"W","duration_ms":3000,"during":{"key":"D","after_ms":1000,"duration_ms":1000},"inline":true}` |

Success returns a settled frame after release. Use `inline:true` for remote images. Cancellation, Stop, mouse takeover, lease loss and guard failures interrupt the hold and trigger release. Exit cleanup depends on shutdown handlers running and Windows accepting the releases.

### Input safety

Before sending input, take a screenshot in the current session. Take another after the foreground
window changes. Clicks and wheel input also check the window at the pointer. Unidentified windows and
local sign-in, lock and credential surfaces refuse input.

A lead assigned to drive a remote machine can call `pick_target` with `{"remote_target":"specific window title substring"}`.
Use a distinctive substring with at least four letters or digits. The match is case-insensitive and
the declaration expires with the session. Desk Control cannot detect a guest lock screen drawn inside
a declared remote window.

### build-host / HTTP mode

`desk-control.exe --http <port> --token-file <path> [--project <dir>]` serves MCP over HTTP instead of stdio, for the build-host interactive desktop. It binds `127.0.0.1` only. `POST /mcp` takes one JSON-RPC message (JSON reply, `202` for a notification; `GET` is `405`; no SSE or session ids) and `POST /stop` exits cleanly (cancels the in-flight call, purges frames). Both need `Authorization: Bearer <token>`; the token is read from the file at startup, never argv. Ctrl+C and SIGTERM also exit cleanly. Sticky stop: once the owner ends a session (Stop pill, mouse takeover, stop chord), later calls are refused with "owner stopped control" until the process is restarted; idle release, `release` and `end` still restart as usual. Stdio mode is unchanged.

Reach it from local workstation with a tunnel on the same port, `ssh -N -L <port>:127.0.0.1:<port> build-host`, then register it:

```powershell
claude mcp add --transport http desk-control http://127.0.0.1:<port>/mcp --header "Authorization: Bearer <token>"
```
