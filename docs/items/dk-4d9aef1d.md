---
id: dk-4d9aef1d
type: task
created: 2026-12-24
status: todo
since: 2026-12-24
area:
priority: P2
rank: zzzy
parent:
fixes: []
blocked_by: []
relates: []
---
# Add unused-code check to the fast gate


Add the unused-code check (IDE0051, IDE0052, CA1823 as errors) to the fast gate, following ~/.claude/templates/dead-code/README.md, and document it with the offline gate in README. Remove any existing dead code it flags; do not suppress it. Do after dk-9cb7a34a is live (Skippy ruling 2026-12-24).
