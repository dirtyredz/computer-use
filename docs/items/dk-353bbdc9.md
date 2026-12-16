---
id: dk-353bbdc9
type: feature
created: 2026-12-16
status: todo
since: 2026-12-16
area: DeskControl
priority: P2
rank: zzw
parent:
fixes: []
blocked_by: []
relates: []
---
# Refuse input when the foreground window changed since the agent's last screenshot


From the RimWorld lead's live run: when the owner switched to Teams mid-run, two agent clicks landed in Teams (chat pane, taskbar clock) because input goes to whatever is foreground.

Idea: before each input batch, verify the expected target window is still foreground (or that a cheap fresh capture still matches the agent's last screenshot) and refuse with a distinct "focus changed" error (reason code, state ok so the agent can re-screenshot and retry) otherwise.

Conflict to settle with the owner first: owner ruling 8 ("the computer use should be as simple as taking control of my mouse and keyboard and viewing my screen there shouldent be sill checks like full screen issues") deliberately removed the foreground/pin refusals. This would reintroduce one narrow check (foreground changed since the last screenshot, no geometry/fullscreen/DPI rules). Needs the owner's OK before building; keep it a soft refusal the agent can recover from with a new screenshot. Relates to dk-49b08569 (single acting lock) and dk-3c2e74a4.
