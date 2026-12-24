---
id: dk-ff8aea29
type: task
created: 2026-12-24
status: todo
since: 2026-12-24
area:
priority: P3
rank: zw
parent:
fixes: []
blocked_by: []
relates: []
---
# Release held input after a force-kill of desk-control


Deferred from dk-9cb7a34a (Skippy ruling 2026-12-24). A held key or button is released on every exit that runs handlers. A force-kill or native crash while desk-control is hung can leave it logically down until pressed again. Covering that needs a separate recovery companion process (see docs/plans/key-hold.md, Input/HoldRecovery.cs). No stuck key has been observed; reopen on a real one.
