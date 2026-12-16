---
id: dk-378ab0cd
type: task
created: 2026-12-16
status: todo
since: 2026-12-16
area: DeskControl
priority: P2
rank: zw
parent:
fixes: []
blocked_by: []
relates: []
---
# Remove dead observeOnly branch and observe_only status field


Tools.cs:7,51-52,118: observeOnly is always false since the flag is ignored (Program.cs); drop the parameter, the refusal branch and the status field. From the 7a801a3 sign-off.
