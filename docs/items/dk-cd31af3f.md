---
id: dk-cd31af3f
type: task
created: 2026-12-16
status: todo
since: 2026-12-16
area:
priority: P3
rank: n
parent:
fixes: []
blocked_by: []
relates: []
---
# Make wait_settled ignore regions already animating and require capture time after input


Idea from Freefall research (docs/plans/freefall-research.md row 8). Freefall only accepts a post-action frame whose capture timestamp is after the input timestamp (src/freefall/capture/ring.py:110-126) and tracks areas that already changed on their own, such as spinners and clocks, so they do not count as the action's result (src/freefall/brain/loop.py:1884-1900).

Acceptance: wait_settled/screenshot-after-input in desk-control uses capture time > input time, and a diff region that was already changing before the action does not keep the frame "unsettled" forever. Verify with a window containing a spinner or clock.
