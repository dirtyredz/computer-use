# STRUCTURE

## Layout

- `README.md` - purpose
- `docs/` - living docs; `docs/items/` is the Docket store; `docs/plans/` plans and spike findings
- `spike/DeskSpike/` - S0 throwaway feasibility harness (.NET 8 console); not product code. Build: `dotnet build spike/DeskSpike`; then `DeskSpike selftest` (capture refusal test, exit 1 on failure)
  - `Program.cs` CLI dispatch; `Experiments.cs` scripted E1/E4/E5/E6
  - `Session.cs` pinned target + 15-min lease; `Guard.cs` last-moment checks + per-action confirm; `StopWatcher.cs` stop chord (RegisterHotKey + low-level hook)
  - `Actions.cs` gated type/key/click; `Input.cs` the only SendInput caller (atomic down+up batches)
  - `Capture/` PrintWindow and Windows.Graphics.Capture one-shot captures, frame metadata; `CaptureGate` (HWND-only, pinned target only) and `CaptureSelfTest` (`DeskSpike selftest`)
  - `Targets.cs` launch/find synthetic targets + UIA readback; `PadWindow.cs` harness-owned text target; `CoverWindow.cs` occluder; `Evidence.cs` JSON/PNG to `<main checkout>/.tmp/s0/`; `Native.cs` P/Invoke
- `scripts/spike/` - S0 throwaway-VM scripts (new-vm.ps1, remove-vm.ps1, shared _common.ps1); run on build-host over ssh

Product code does not exist yet. Last full review: none.
