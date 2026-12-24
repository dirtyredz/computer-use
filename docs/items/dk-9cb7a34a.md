---
id: dk-9cb7a34a
type: feature
created: 2026-12-22
status: done
since: 2026-12-24
area:
priority: P1
rank: z
parent:
fixes: []
blocked_by: []
relates: []
---
# desk-control: hold a key (or key down/up) for a duration

Need (Farm Together 2, 2026-12-22; Moonlight Peaks dk-192d3808, 2026-12-24): agent-driven game tests over desk-build-host cannot
run because `key` and `click` only tap. Games walk only while a key is held, and hold-to-confirm buttons need a long press.
This blocks verification runs (owner rule: verification runs are agent-driven via desk-control).

Real cases that must pass:
- Moonlight Peaks "Start Game" on a new farm (HoldButton): F or the left mouse button held about 0.6 s.
- Walking: WASD held for a duration.

Requirements:
- Hold a key or a mouse button for a given duration, and press-and-hold while other input happens.
- Duration capped, for example at 10 s per call.
- A hold always releases: on timeout, error, cancel, Stop, owner takeover, lease release or expiry, and process exit. No key or button is ever left stuck down.
- The input guards stay intact: owner mouse movement still stops the agent, and the guard is re-checked during the hold (release if the foreground becomes a remote-desktop or sign-in window).
- Return a frame after release.

Shipped 2026-12-24 (merge c3d8700, deployed to desk-build-host; build-host-mcp tool snapshot c587321). Live on build-host, measured in a test window:
F held 603 ms and left button 590 ms (600 asked); W 2991 ms with D 1018 ms during it (3000 / 1000 asked); 10001 ms refused.
Not checked live: Moonlight Peaks Start Game (seven_goblins does not own the game), and owner-mouse interruption (covered offline by the validator).

## Notes

### 2026-12-24T16:11:09.347Z · resolved · agent

Moonlight Peaks (dk-192d3808), 2026-12-24 on build-host: blocks all in-game mod checks. The game's Start Game button (HoldButton) needs F or the left mouse button held 0.6 s, with hold buttons fixed on for Steam, so tap-only key/click cannot create a new game. Walking also needs held keys. Needed: hold key for a duration AND hold mouse button for a duration (click hold).
