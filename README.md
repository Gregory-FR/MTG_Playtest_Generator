# MTG Playtest Generator

A private desktop app for making Magic playtest cards for family use: design cards, lay them
out on 3 x 3 sheets for a die cutter, and prepare MakePlayingCards uploads. No sales features.

All app code is written for this project. Nothing is copied from other proxy tools.

## Layout

| Folder | What it holds |
| --- | --- |
| `src/Playtest.Core` | Card sizes, sheet layout and other rules. Knows nothing about screens or files |
| `tests` | Unit tests, one project per source project |

## Build and test

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet test
```

Packages come from nuget.org only, with exact versions in `Directory.Packages.props` and
contents recorded in each `packages.lock.json`. Known vulnerabilities fail the build.
