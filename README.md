# MTG Playtest Generator

A private desktop app for making Magic playtest cards for family use: design cards, lay them
out on 3 x 3 sheets for a die cutter, and prepare MakePlayingCards uploads. No sales features.

All app code is written for this project. Nothing is copied from other proxy tools. The pictures
of real frames, their fonts and mana symbols are downloaded; see [Real frames](#real-frames).

## Download

For Windows 10 or 11 (64-bit). Nothing needs to be installed.

1. Get `MTG-Playtest-Generator.zip` from the [latest release](https://github.com/Gregory-FR/MTG_Playtest_Generator/releases/latest).
2. Right-click it and choose "Extract All".
3. In the new folder, double-click "Start MTG Playtest Generator". The app opens in your browser.

Windows may warn you, as the app isn't signed: choose "More info", then "Run anyway".

## Layout

| Folder | What it holds |
| --- | --- |
| `src/Playtest.Core` | Card sizes, sheet layout, projects, undo and other rules. Knows nothing about screens or files |
| `src/Playtest.Rendering` | Draws finished cards. The screen, the PDF and the MPC files all use it |
| `src/Playtest.Services` | Files on disk, image safety checks, and everything that comes from the internet |
| `src/Playtest.ImageWorker` | A small separate program that opens untrusted images and redraws them |
| `src/Playtest.UI` | The screens: Blazor components, scripts and CSS, one folder per feature |
| `src/Playtest.Web` | The app as people run it: those screens in a browser on this computer |
| `src/Playtest.Desktop` | The same screens in a Windows window of their own |
| `tests` | Unit tests, one project per source project, in the same folders |
| `scripts` | Starts the app, and makes and tries the download |

## Build and test

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet test
```

On Windows, double-click `Start.cmd` to get the latest version and use it in your browser.

Run the Windows app:

```
dotnet run --project src/Playtest.Desktop
```

It saves to `%LOCALAPPDATA%\MTG Playtest Generator`. The app needs Microsoft's WebView2
runtime, which is part of Windows 11. Its window loads only the app's own pages.

Run it in a browser on Windows, Mac or Linux at <http://localhost:5199>:

```
dotnet run --project src/Playtest.Web
```

Packages come from nuget.org only, with exact versions in `Directory.Packages.props` and
contents recorded in each `packages.lock.json`. Known vulnerabilities fail the build.

## Image safety

Every image from outside goes through `IImageSanitizer` before anything else may use it:

1. The download stops at a size cap and is held in memory, never saved.
2. The first bytes must be a real PNG, JPEG or WebP header with sensible dimensions.
3. A separate process decodes it, under time and memory limits, and draws a new PNG.
4. Only that new PNG is stored. The original is thrown away.

The separate process has limits but not its own locked-down Windows account.

## Real frames

The real frames aren't in this repository. The app downloads each file the first time it is needed,
from one fixed version of the public Investigamer/cardconjurer collection:

1. `src/Playtest.Services/Frames/FramePack.txt` lists every file allowed, with its size and SHA-256.
   Each was checked in quarantine before it was listed.
2. A file that isn't exactly the listed one is thrown away unopened.
3. Pictures then go through the same steps as any other image. Symbols are read by a small reader
   that accepts plain shapes only. Fonts are used as they are.

There are about 60 frames: the usual ones, showcase frames from single sets, and some for planeswalkers,
sagas and tokens only. A frame is offered for a card only if it was printed in that card's colours.
`RealFrames.cs` and `RealFrames.Showcase.cs` say which pictures each is made of and where the text goes.

Real frames print the set symbol of the printing the art is from, in its rarity colour. Coloured ones for 291 sets
are in the frame collection. For the rest, new sets included, the app takes the plain one from Scryfall and
gives it the rarity's colours. In the card creator a real card brings its own symbol, and "Set symbol" changes it.
Right-click a card on the sheet to make it full art, put your own picture on it or open it in the card creator.
Dropping a picture file on a card does the same as "Use my own picture". `ICardRemaker` draws these, and they are
then like any other real frame: "Try other frames" keeps the picture. A picture added in the card creator is cropped to suit whichever frame is chosen
(`ArtFocus.cs`), until it is moved by hand.

"Move the art…" moves and zooms the picture inside its frame, for that frame only. `EdgeSketch` and `GapPainter`
in `Playtest.Rendering/Creator` fill any gap that leaves, going by the picture's own edge.

They are kept in the `frames` folder of the app's data. The artwork belongs to Wizards of the Coast,
and is for private playtest cards only.

## Printing

The print PDF has one page per sheet at the exact paper size, with cards drawn at 600 DPI. Pages of
backs are mirrored left to right for "Flip on long edge". Print at Actual size, never Fit to page. The
test sheet's rulers show how far a printer stretches the page, and the app then cancels it out.

## Saved files

Projects are JSON files, one each, in a `Projects` folder. Cards made in the card creator are
kept the same way in `Cards`, but a project never needs them: it holds the finished picture. `settings.json` holds what every
project shares, including the art sources. `recovery.json` holds unsaved changes after a crash.
Each file records a format version, and an older app refuses a newer file rather than guess.

## Drive art

`DriveSources` lists public Google Drive folders from the page Google makes for embedding them,
and keeps the names in `Drives/<folder ID>.json`. `ArtNameIndex` matches file names to cards.
Google doesn't document that page, so it sits behind `IDriveLister` and can be swapped for the
official service. Previews are fetched when shown; full-size files only when asked for.

## Made-up cards

`Playtest.Rendering/Creator` draws cards made in the app: our own frames and symbols, all in code.
A frame style is one `IFrameStyle`, and `FrameStyles` lists them all.
`CardFonts` picks from fonts already on the PC, so text can look a little different elsewhere.

## Internet access

`AllowedHttp` is the only way out. Each feature names the exact hosts it needs; anything else,
including a redirect elsewhere, is refused. Tests use made-up answers and never go online.

Card names, text and printings come from `api.scryfall.com`, at most twice a second, and their pictures
from `cards.scryfall.io`. Card text is remembered in `Cards/scryfall.json`, which is safe to delete.
