# computer-use

A Command Deck-usable computer-use tool (drive any app, including the remote desktop).

## Desk Control S1

Standalone Windows .NET 8 stdio server for independent validation on synthetic data. Windows App capture, input and physical stop still need live validation. No Command Deck integration. The offline build uses a small JSON-RPC transport pending the official C# MCP SDK (dk-525e79b5).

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

Preview local registration with `.\scripts\setup\register.ps1 -Project C:\sandbox -DryRun`. The default is preview. Replace `-DryRun` with `-Apply` to invoke Claude Code in that directory. The registered command uses an absolute path to the Release executable. For manual stdio clients use `desk-control.exe --project C:\sandbox --targets notepad,CalculatorApp`.

Open the synthetic target first. Request `screenshot`, bring the target forward, select it in the picker and click **Allow**. This grants capture and input for up to 15 minutes without further prompts. Press **Ctrl+Alt+Shift+Backspace** or click **Stop** to revoke immediately. Use `end` to close the session and delete frames. Restart the server for a new approval.
