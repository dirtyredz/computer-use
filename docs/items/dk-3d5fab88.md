---
id: dk-3d5fab88
type: task
created: 2026-12-24
status: dropped
since: 2026-12-24
area:
priority: P2
rank: zzzz
parent:
fixes: []
blocked_by: []
relates: [dk-9cb7a34a]
---
# Decide whether to cover desk-control holds interrupted by forced termination

The chosen scope in docs/plans/key-hold.md covers exits that run managed handlers. A force-kill or native crash can bypass those handlers. Confirm the required guarantee with Skippy before implementing or validating additional protection.
