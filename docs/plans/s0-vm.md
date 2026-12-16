# S0 workstream A - throwaway guest VM

Status: built and reachable 2026-12-16 ~5:17 AM CT (about 17 min from script start; 1 min of that was the ISO download wait, install was ~8 min).

| Item | Value |
|---|---|
| Host | build-host, Hyper-V VM `cu-spike-win` (gen 2, 2 vCPU capped 70%, 3 GB static RAM, 40 GB dynamic disk) |
| Guest OS | Windows 10 Enterprise Evaluation 22H2 (10.0.19045), en-US, from Microsoft Evaluation Center |
| Guest address | `localhost` (Default Switch NAT, build-host-internal; DHCP, so it can change if the VM or build-host restarts; re-check with `Get-VMNetworkAdapter cu-spike-win` on build-host) |
| Account | local administrator `cuspike` (computer `CU-SPIKE`), auto-logon on the console |
| Password | NOT here. `.tmp/s0/vm-cred.txt` on local workstation (git-ignored, main repo) and `G:\computer-use-ci\vm-cred.txt` on build-host |
| Apps | `calc.exe` and `notepad.exe` present in System32 (verified through PowerShell Direct) |

## Connect from local workstation
The Default Switch is NAT inside build-host, so local workstation reaches it through an SSH tunnel (no change to build-host networking):

```powershell
# 1. tunnel (leave running; hidden window is fine)
ssh -N -o ServerAliveInterval=30 -L 13389:localhost:3389 build-host
# 2. credentials (read the password from .tmp\s0\vm-cred.txt) and connect
cmdkey /generic:TERMSRV/127.0.0.1 /user:CU-SPIKE\cuspike /pass:<password>
mstsc ./.tmp\s0\cu-spike.rdp     # or: mstsc /v:127.0.0.1:13389
```
`cu-spike.rdp` (git-ignored) is windowed 1280x800, 32 bpp, no multimon. Clean up with `cmdkey /delete:TERMSRV/127.0.0.1` and stop the tunnel.

Findings relevant to the harness:
- Recent mstsc shows a modal "Remote Desktop Connection security warning" (unknown publisher; resource checkboxes incl. Clipboard) for `.rdp` files. It is a native dialog whose buttons expose no UIA invoke pattern; a synthetic mouse click did not register, but `SendMessage(hwndConnect, BM_CLICK)` on the Connect button worked. This will appear on every launch unless the connection is avoided or the `.rdp` is signed.
- After connect, the window title is `cu-spike - 127.0.0.1:13389 - Remote Desktop Connection`; `PrintWindow(..., PW_RENDERFULLCONTENT)` on that HWND returned the guest desktop (Recycle Bin, taskbar, the "Networks / discoverable?" prompt on first logon).
- The guest first-logon "Networks" side panel is open until dismissed (Yes/No).

## Scripts
- `scripts/spike/new-vm.ps1 [-Apply]` (default dry run). Run from local workstation it copies itself to build-host, runs there, fetches the credentials. Idempotent: re-run resumes after a dropped session. Preflight: >= 8 GB free RAM and CPU < 50% (waits up to 30 min), ISO download via `curl.exe` at BelowNormal.
- `scripts/spike/remove-vm.ps1 [-Apply] [-RemoveIso]` (default dry run). Removes only `cu-spike-*` VMs and `G:\computer-use-ci\vm\<name>`; the shared unattend ISO and `vm-cred.txt` (build-host and local workstation) go when the last cu-spike VM is removed. The 5.5 GB eval ISO is kept unless `-RemoveIso`.
- Logs: `G:\computer-use-ci\logs\` on build-host and `.tmp\s0\logs\` on local workstation.
