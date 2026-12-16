# Plan: click hold time

Owner asks: Skippy (relaying the RimWorld run): agent clicks must register in Unity/RimWorld IMGUI widgets that poll the mouse button per frame.

Diagnosis: none (code reading by Skippy: click sent down+up in one batch, so both land in one game frame; RimWorld CheckboxLabeled toggled twice).

Goal: hold the left button ~80 ms (ClickHoldMs) between down and up; pill click-through covers the whole hold plus the 150 ms tail.
Out of scope: right/double click (no such tools exist), configurability, window checks.
Fast gate: dotnet build 0/0, test project 149 checks. Passed on 6f19a9f.

Validation: post-apply, by the RimWorld lead: click a RimWorld checkbox (ButtonInvisibleDraggable widget) on the live exe; before (ee89ce0/11f260c) no change, after the box toggles once. Unit tests only prove ordering.

Sign-off: code PASS (no P0/P1) in one narrow round; the validation record above is the only gate item.
