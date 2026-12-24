---
id: dk-f70dcc16
type: task
created: 2026-12-16
status: todo
since: 2026-12-16
area:
priority: P3
rank: zt
parent:
fixes: []
blocked_by: []
relates: []
---
# status tool starts a new session after idle release instead of reporting expiry

Live check 2026-12-16 (2c675d8): after 66 s idle the pill/glow released, but the next 'status' call returned expired:false idle_remaining_s:60 and brought the pill back, so status can't confirm an expiry and re-acquires control. Consider making status read-only (report released/expired without starting a session).
