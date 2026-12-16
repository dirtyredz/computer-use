---
id: dk-5c1ecfb9
type: task
created: 2026-12-16
status: todo
since: 2026-12-16
area: DeskControl
priority: P2
rank: zn
parent:
fixes: []
blocked_by: []
relates: []
---
# Remove dead GlowHandle/StopHandle fields from Session


Session.cs:9: GlowHandle and StopHandle are leftovers from the removed window pin; set in OwnerUi.Begin but never read. Delete both and the initializer. From the pick-fix sign-off (5fc44b7).
