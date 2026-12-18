# snow-probe

Solves a saved game's snowmaking network with the game's own code (`HydraulicGraph.Compile`, `SnowSolve`) and no
Unity. It was written for Bug Bash 2's booster findings (BB131, BB132) and stays as the way to check a water finding,
and its fix, on a real saved network.

```
dotnet run --project tools/snow-probe -- <save.json> <resort folder>
dotnet run --project tools/snow-probe -- <save.json> <resort folder> place 2000 f close
```

- `<save.json>`: a **copy** of a save, never the live file.
- `<resort folder>`: the resort's package folder (the one holding `manifest.json` and `heights-core.grid`).
- `place <feet> f|b`: what-if. The first running booster is switched off and one like it is put on the way to the top
  guns at about that height, pushing forward or back along its line.
- `close`: what-if. Closes the valve the game suggests for each pump on a loop until none is left.
- `rule off`: compiles without the boosters' one-way valves (HY-06 v3), the network as it solved before BB131.
- `resolves <n>`: the re-solve limit (the game's is 10), to see what the limit costs.
- `dump <file>`: writes the first solve's pipes, valves, pumps and guns as tab-separated lines, for a map.
- `spots "<line name>"`: what the Inline pump tool would say at five spots up that line (a booster tried at each, guns
  off), then stops.

The probe has no lakes: it puts each source's water at the height of its pump house. Where the house stands above its
water the game's pressures are lower by that height (15 psi on the game this was written against), so compare the
probe with itself, and take a figure to quote from the game.

It prints the compile's time and its one-way valves, each solve's time, re-solves and Newton steps, what each running
pump can hold against the guns above it, each pump's state, flow and pressures, the water drawn from the sources, the guns by state and the six
highest guns, for no gun running and for the guns within 300 ft of the top (and, without a what-if, boosters off, the
pipe limit lifted, and every gun on).

Limits: the ground has no trail grading, each source stands at the ground under its pump house, and an asked gun is
forced on at 20 °F wet bulb. Expect a few psi of difference from the game.
