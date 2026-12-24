---
id: dk-9cb7a34a
type: feature
created: 2026-12-22
status: todo
since: 2026-12-22
area:
priority: P2
rank: zzzy
parent:
fixes: []
blocked_by: []
relates: []
---
# desk-control: hold a key (or key down/up) for a duration

Need (Farm Together 2 in-game checks over desk-build-host, 2026-12-22): game characters walk only while a key is held, and 'key' only taps, so agents cannot move. Would need: key action with hold_ms (bounded, e.g. <= 10000), sending key-down, waiting, key-up; key-up guaranteed on cancel, owner interference, Stop, release and process exit; the input guard re-checked during the hold (release if the foreground becomes a remote-desktop or sign-in window); return a frame after release.

## Notes

### 2026-12-24T16:11:09.347Z · open · agent

Moonlight Peaks (dk-192d3808), 2026-12-24 on build-host: blocks all in-game mod checks. The game's Start Game button (HoldButton) needs F or the left mouse button held 0.6 s, with hold buttons fixed on for Steam, so tap-only key/click cannot create a new game. Walking also needs held keys. Needed: hold key for a duration AND hold mouse button for a duration (click hold).
