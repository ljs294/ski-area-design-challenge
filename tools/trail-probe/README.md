# trail-probe

Reads a saved game's trails with the game's own network code (`TrailSections`, `TrailLines.Relink`) and no Unity. It
was written for Bug Bash 2's BB126 (trail edits) and stays as the way to check what opening a save will read again.

```
dotnet run --project tools/trail-probe -- <save.json> <resort folder> [--svg <picture.svg>]
```

- `<save.json>`: a **copy** of a save, never the live file. Nothing is written back.
- `<resort folder>`: the resort's package folder (the one holding `manifest.json` and `heights-core.grid`).
- `--svg`: also draws each saved trail that would be read again: its stretches, where each renamed end is now (dot)
  and where the run its old name pointed at is now (ring).

It prints, by trail name, every saved stretch whose named end is gone or elsewhere, every saved trail that holds
nothing, runs under 100 ft, cut points off their run and names used twice; then checks that reading again leaves every
trail holding the same stretches, that a second reading changes nothing, and that a save and reopen (in memory) reads
back the same. Exit code 0 when all three hold.
