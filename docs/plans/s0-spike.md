# S0 - one-day RDP feasibility spike (owner-approved 2026-12-16 ~5:00 AM CT)

Owner decision (verbatim via Skippy): "Computer-use: approve the plan direction and start S0, the one-day remote-desktop feasibility test on a throwaway VM (never work systems). Report what works." Settled: it drives; own tool; per-input-action confirm stays default (owner may relax after S0).

## Owner asks (verbatim)
| # | Words | Check | Status |
|---|---|---|---|
| 1 | "approve the plan direction and start S0, the one-day remote-desktop feasibility test on a throwaway VM (never work systems). Report what works." | Findings report with evidence on a real mstsc session to a throwaway VM | kept |

## Chosen scope
- local workstation is Windows 10 Home: no Hyper-V, no RDP host, WSL broken. build-host (Windows 10 Pro, Hyper-V vmms running, RDP on, 54 GB free on G:, ~14 GB RAM free, no VMs) hosts the throwaway guest. Use only `G:\computer-use-ci\` and Hyper-V objects prefixed `cu-spike-`. Never touch Plex, E:\, C:\ProgramData\CommandDeckCI\, cd-ci, G:\ci. One heavy job at a time, >=8 GB free RAM and CPU <50% checked first, BelowNormal priority. Guest: Windows eval ISO (Microsoft Evaluation Center), local account, synthetic only, NAT/Default Switch, no domain, no work creds. Fallback if a Windows eval ISO cannot be fetched: Ubuntu + xrdp (client-side findings still valid; Calculator test uses gnome-calculator), state this in the report.
- Workstream A (VM): checked-in `scripts/spike/new-vm.ps1 -DryRun/-Apply` and `remove-vm.ps1`; guest reachable by RDP from local workstation; Calculator + Notepad present; log OK/FAILED.
- Workstream B (harness): throwaway .NET 8 console `spike/DeskSpike` (SDK 8.0.427 is installed; .NET 10 is the product target, irrelevant here). Experiments below; each logs JSON + PNG evidence to `.tmp/s0/` (git-ignored, synthetic content only).
- Experiments (local Notepad/Calculator first, then mstsc to the VM): E1 capture changing content with PrintWindow vs Windows.Graphics.Capture (fresh? blank? stale? while occluded/minimized); E2 typing a test phrase via SendInput scan codes vs Unicode into mstsc (windowed; layout en-US); E3 click a Calculator digit in the guest via coordinate mapping from the screenshot (100% DPI, primary monitor, windowed); E4 stop chord (RegisterHotKey candidate Ctrl+Alt+Shift+Backspace) received with mstsc focused, in both keyboard-hook modes; E5 focus change / minimized / covered during a pending action: input refused; E6 rough timings (screenshot ms, action ack ms).
- Safety in the harness: owner-picked window only (HWND pinned; refuses if not foreground), 15-min hard stop, hotkey stop, each input requires a console `y` confirm. No clipboard. No real data.
- Out of scope: MCP wiring, CD changes, multi-monitor/DPI, product architecture, any work system.
- Timebox: 1 working day, stop with findings. Fast gate: `dotnet build`.
- Validation: none (feasibility spike; findings report is the deliverable; product validation comes at S1/S2).

## Added 2026-12-16
Harness capture accepts only the pinned HWND; full-screen/desktop capture refused in code with a test (Skippy request after an S0 slip). See computer-use.md guardrails.
