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

The test executable uses synthetic input and a child server with no allowed targets. It never opens a picker or injects input.

### Run + stop key

Preview local registration with `.\scripts\setup\register.ps1 -Project C:\sandbox -DryRun` (`-ObserveOnly` is an optional input-free mode). The default is preview. Replace `-DryRun` with `-Apply` to invoke Claude Code in that directory. The registered command uses an absolute path to the Release executable. For manual stdio clients use `desk-control.exe --project C:\sandbox [--observe-only] [--idle-minutes 30]`.

Desk Control sees the whole screen and drives the mouse and keyboard; no window is picked (`pick_target` is optional). The first tool call starts control, which lasts until 30 minutes pass without an action (`--idle-minutes`), with no further prompts. `--observe-only` refuses every input tool. Take the mouse while the agent acts (real click, wheel or 12+ px of movement) and the current action is abandoned with "owner interference"; do it again within 10 s and control ends. Click **Stop** to revoke immediately; `status` and every result report `interference_count`; the next tool call starts a new session. `type` refuses while CapsLock is on unless `allowCapsLock:true`. Use `end` to close the session and delete frames.
