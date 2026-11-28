# Quartermaster

A companion app for Star Citizen that records what happens in play, works out what earned money over weeks of play, and talks with the player: spoken commands it carries out, and answers, callouts and debriefs it speaks. It reads the game's local telemetry service and `Game.log`, never the game's process.

## Run It

```powershell
pwsh scripts/check.ps1
```

It builds the solution, runs its tests and prints only what needs reading. Without the script, `dotnet test` at the root does the same.

## Documents

Start at [docs/README.md](docs/README.md). The rules for working in this repo are in [CLAUDE.md](CLAUDE.md).

## Licence

MIT, as [LICENSE](LICENSE) states.
