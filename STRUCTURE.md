# STRUCTURE

## Layout

- `README.md` - purpose
- `docs/` - living docs; `docs/items/` is the Docket store; `docs/plans/` plans and spike findings
- `ComputerUse.sln` builds the standalone S1 server and focused test executable. See README for the offline gate.
- `src/DeskControl/` contains the Windows .NET 8 product.
  - `Program.cs` parses flags and runs stdio or HTTP mode; `McpServer.cs` is the JSON-RPC `Handle(line)` loop shared by both; `Catalog.cs`, `Tools.cs` own schemas and serialized tool execution.
  - `Http/HttpHost.cs` owns the loopback HTTP transport (`--http`): bearer auth, `POST /mcp`, `POST /stop`.
  - `Lease.cs`, `Session.cs` own the 60 s idle lease, the session's remote declaration and the last published frame.
  - `Owner/` owns the owner-facing UI thread: `OwnerUi` (session lifecycle), `Glow` (pointer glow + Stop button), `StopWatcher`/`StopChord` (stop-chord hook).
  - `Input/` owns text plans and lock keys (`Typing.cs`), injection (`Input.cs`), hold validation (`HoldPlan.cs`), timed input and exit cleanup (`HoldRunner.cs`), the per-batch input policy (`InputGuard.cs`), and foreground and pointer window identification (`WindowProbe.cs`). `Native.cs` holds shared Win32 declarations.
  - `Capture/` owns whole-screen capture, settling, cropping and coordinate mapping. `FrameStore.cs` owns session PNGs and redacted logs.
- `test/DeskControl.Tests/` contains offline safety tests and the stdio child smoke. `HoldTests.cs` intercepts timed delivery and exercises interruption, release and frame ordering. `TestOwner.cs` simulates the owner session for headless tests.
- `scripts/setup/register.ps1` previews or applies Claude Code local registration.
- `spike/DeskSpike/` - S0 throwaway feasibility harness (.NET 8 console); not product code. Build: `dotnet build spike/DeskSpike`; then `DeskSpike selftest` (capture refusal test, exit 1 on failure)
  - `Program.cs` CLI dispatch; `Experiments.cs` scripted E1/E4/E5/E6
  - `Session.cs` pinned target + 15-min lease; `Guard.cs` last-moment checks + per-action confirm; `StopWatcher.cs` stop chord (RegisterHotKey + low-level hook)
  - `Actions.cs` gated type/key/click; `Input.cs` the only SendInput caller (key batches atomic; click (left/right/middle) = down, 80 ms hold, up so Unity IMGUI sees it)
  - `Capture/` PrintWindow and Windows.Graphics.Capture one-shot captures, frame metadata; `CaptureGate` (HWND-only, pinned target only) and `CaptureSelfTest` (`DeskSpike selftest`)
  - `Targets.cs` launch/find synthetic targets + UIA readback; `PadWindow.cs` harness-owned text target; `CoverWindow.cs` occluder; `Evidence.cs` JSON/PNG to `<main checkout>/.tmp/s0/`; `Native.cs` P/Invoke
- `scripts/spike/` - S0 throwaway-VM scripts (new-vm.ps1, remove-vm.ps1, shared _common.ps1); run on build-host over ssh

Last full review pending.
