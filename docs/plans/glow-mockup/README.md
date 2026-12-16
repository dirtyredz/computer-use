# Pointer glow

Open [index.html](index.html) directly at 100% zoom or view the
[1440 × 1000 preview](preview.png). Compare each column with its stopped row.

**Suggested default** — 36 px radius, 0.32 alpha, 6 px Gaussian blur.
The middle halo stays visible on white while covering less nearby text than
the 48 px version. All three use Command Deck's dashboard orange
`#FF8A33` (`--accent` in `command-deck/public/core/theme.css`).
Radius is measured before blur. Alpha applies to the whole radial gradient.

At rest the halo is round. Moving stretches it behind the pointer. Clicking
shows a single frame of a brief ring. Pausing or stopping removes both effects.

This static study only illustrates appearance. A Windows overlay would need
to stay topmost, pass clicks through, leave focus unchanged and stay out of
the agent's screenshots. The HTML cannot verify those behaviors.
