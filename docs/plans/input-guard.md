# desk-control input guard (dk-21d3d6a3)

## Owner asks (verbatim, relayed by Skippy)

| Ask | Shipped as | Evidence |
|---|---|---|
| "refuses click/type/key when the foreground window belongs to a remote-desktop client (msrdc.exe, mstsc.exe, msrdcw.exe, Windows App/AVD)" | `InputGuard` remote processes, packages and classes (816cd85) | Validator V1; live remote client deferred to the next live session (Skippy ruling) |
| "or shows a sign-in or lock screen" | Local credential processes and packages. A screen drawn inside a remote window is not detectable | Validator V2 |
| "UNLESS the lease or session explicitly declares that window as its target ... that path must keep working with an explicit opt-in" | `pick_target` `remote_target` | Validator V3; live msrdc title match is pending the next live session (Skippy's ruling 2026-12-22, Skippy reports back) |
| "Also refuse an input batch when the foreground window changed since the last screenshot" | Screenshot foreground identity check | Validator V4; live focus change deferred to the next live session (Skippy ruling) |

## Validation

- Metric: input batches that reach the injection boundary, per scenario.
  - V1: a remote-desktop window is in the foreground.
  - V2: a local credential surface is in the foreground.
  - V3: a remote window with a matching `remote_target`, and with a non-matching one.
  - V4: the foreground changes after the screenshot.
- Method: an independent driver written by the validator. Injection is intercepted, so no real input is ever sent and no real remote session is used. Where possible the real window probe reads a harmless local dummy window whose process is named like a remote client (for example a copy of a tiny form exe named `msrdc.exe`).
- Target: V1, V2, V4 and non-matching V3 inject 0 batches; matching V3 injects.
- Baseline: `e3b7a33`. Compare: `d9de3c9`.
