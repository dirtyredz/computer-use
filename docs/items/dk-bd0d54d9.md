---
id: dk-bd0d54d9
type: idea
created: 2026-12-16
status: todo
since: 2026-12-16
area:
priority: P3
rank: w
parent:
fixes: []
blocked_by: []
relates: []
---
# Capture a local app's popup and menu windows (same pid) with the pinned target


Idea from Freefall research (row 12; freefall clients/windows/src/win/capture.rs:380-420, frame.rs:78-130, clients/core/src/privacy.rs:1-25). Their Private mode captures every top-level window of the bound process (pid plus start time) and composites them on black, refusing on owner change. For local apps, menus, combo lists and dialogs are separate HWNDs and are missing from a single-HWND capture. Not needed for the Windows App/mstsc target (one HWND). Only pursue if a local-app need appears; must keep the HWND-only capture guardrail (only windows of the picked process, never the desktop).
