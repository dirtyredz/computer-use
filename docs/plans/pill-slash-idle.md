# Plan: pill click-through, punctuation keys, idle release

Owner asks (verbatim, via Skippy): "the agent keeps leaving computer use on" (desk-control releases the desktop automatically when the agent isn't acting, plus an explicit release tool); also two live bugs from the RimWorld run: clicks under the top-center Stop pill are swallowed; "/" can't be sent.

Diagnosis: docs/plans/diag-pill-slash.md (probe-proven). Challenge: none (probe .tmp/diag-out/hittest.ps1 shows HTTRANSPARENT passes through only for same-thread windows, WS_EX_TRANSPARENT works cross-process).

Chosen scope: A idle release 60 s + `release` tool (end kept as alias); B pill WS_EX_TRANSPARENT while injecting (+150 ms tail, click-hold unchanged); C `key` punctuation via VkKeyScanEx, shift needed => refuse with hint. Out of scope: window/foreground checks, type "/" as key code.

Fast gate: build 0/0, 176 checks, git diff --check, dk check (passed on 9042fa4).

Validation: post-apply, live on the installed exe by a lead/validator once the owner window is free: (1) click under the pill (y~41) into a test window: lands, logged down+up; before: swallowed. (2) `key "/"` in Notepad types "/"; before: unsupported key. (3) after ~60 s with no call the pill/glow disappear and the next call re-acquires; `release` hides immediately. Pending; not done until reported.
