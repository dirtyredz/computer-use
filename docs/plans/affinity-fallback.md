# Plan: capture-exclusion fallback

Owner asks: "For testing on build-host i prefer to have the agent drive the test itself scripts can generate false positives." (build-host desk-control acceptance is blocked by this.)

Diagnosis: build-host status text (live, 2026-12-16): "indicator or stop key unavailable: glow failed (capture exclusion failed; hresult 0x80131500)". Challenge: none (direct error text).

Goal: SetWindowDisplayAffinity(0x11) failure no longer kills OwnerUi startup; glow and pill stay up without exclusion; status reports capture_exclusion; tool text tells the agent not to click the pill when false; pill/stop key/mouse watcher stay required; StopPill avoids null PrimaryScreen. local workstation unchanged. Out of scope: WDA_MONITOR, UpdateLayeredWindow handling.

Fast gate: build 0/0, 180 checks, git diff --check, dk check (passed on 7b56dee).

Validation: post-apply on build-host by the build-host-mcp lead + validator: status returns capture_exclusion and desktop tools work; then Calculator acceptance (plan desk-control-build-host item 8). Pending.
