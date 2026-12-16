# Plan: right/middle click and Escape

Owner asks (via Skippy, RimWorld run): agents can disarm game debug tools: right click (middle if trivial, Escape path) because RimWorld's debug spawner only disarms on right click.

Diagnosis: none (missing feature). Scope: `click` gets optional `button` left|right|middle (left unchanged, same 80 ms hold, tagged events, pill click-through, up always sent); `key` Escape/esc. Out of scope: double click, drag.

Fast gate: build 0/0, 184 checks, git diff --check, dk check (passed on 9ea1c43).

Validation: post-apply live check by a validator on the installed exe: right click in Notepad/Explorer opens a context menu; Escape closes it. Pending until swapped and run.
