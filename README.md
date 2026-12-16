# computer-use

A Command Deck-usable computer-use tool (drive any app, including the remote desktop).

## Desk Control S1

Standalone Windows .NET 8 stdio server. Windows App capture, input and the physical stop chord get their first live check in an observe-only run on the owner's session. No Command Deck integration. The offline build uses a small JSON-RPC transport pending the official C# MCP SDK (dk-525e79b5).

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

Preview local registration with `.\scripts\setup\register.ps1 -Project C:\sandbox -DryRun` (add `-ObserveOnly` for a first run on a real session). The default is preview. Replace `-DryRun` with `-Apply` to invoke Claude Code in that directory. The registered command uses an absolute path to the Release executable. For manual stdio clients use `desk-control.exe --project C:\sandbox [--observe-only] [--idle-minutes 30]`.

Call `pick_target`, then click the window to control. Control lasts until 30 minutes pass without an action (`--idle-minutes`), with no further prompts. `--observe-only` refuses every input tool. Press **Ctrl+Alt+Shift+Scroll Lock** or click **Stop** to revoke immediately; `pick_target` again resumes or switches windows. `type` refuses while CapsLock is on unless `allowCapsLock:true`. Use `end` to close the session and delete frames.
