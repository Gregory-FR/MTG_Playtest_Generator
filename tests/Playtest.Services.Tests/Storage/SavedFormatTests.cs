using Playtest.Core.Creator;
using Playtest.Core.Projects;
using Playtest.Services.Storage;

namespace Playtest.Services.Tests.Storage;

/// <summary>The exact text of saved files, so that tidying a type can't change them unnoticed.</summary>
public sealed class SavedFormatTests : IDisposable
{
    private static readonly Guid Id = new("11111111-2222-3333-4444-555555555555");
    private readonly TempFolder _folder = new();
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task Art_in_a_project()
    {
        var project = new Project(Id, "Deck")
        {
            Cards =
            [
                new CardEntry(Id, "Forest") { Nickname = "Home", Art = new ArtRef(ArtKind.Scryfall, "a b", "Set #1", "full", "small") },
                new CardEntry(Id, "Island"),
            ],
        };
        await new JsonProjectStore(_folder.Path).SaveAsync(project, Cancel);
        await AssertSaved("""
            {
              "version": 1,
              "content": {
                "id": "11111111-2222-3333-4444-555555555555",
                "name": "Deck",
                "cards": [
                  {
                    "id": "11111111-2222-3333-4444-555555555555",
                    "name": "Forest",
                    "nickname": "Home",
                    "art": {
                      "kind": "Scryfall",
                      "key": "a b",
                      "label": "Set #1",
                      "libraryKey": "full",
                      "previewKey": "small",
                      "isReadyToPrint": true,
                      "canBeFetchedAgain": true
                    },
                    "back": null
                  },
                  {
                    "id": "11111111-2222-3333-4444-555555555555",
                    "name": "Island",
                    "nickname": null,
                    "art": null,
                    "back": null
                  }
                ],
                "back": {
                  "kind": "BuiltIn",
                  "key": "plain-back",
                  "label": "Plain back",
                  "libraryKey": null,
                  "previewKey": null,
                  "isReadyToPrint": true,
                  "canBeFetchedAgain": false
                },
                "paper": {
                  "name": "US Letter",
                  "widthMm": 215.9,
                  "heightMm": 279.4
                },
                "cutter": {
                  "card": {
                    "name": "Standard card",
                    "widthMm": 63,
                    "heightMm": 88,
                    "cornerRadiusMm": 3
                  },
                  "bleedMm": 1.5,
                  "printGuillotineMarks": true,
                  "printCentreMarks": false,
                  "printDieCorners": false,
                  "correction": {
                    "x": 1,
                    "y": 1,
                    "isValid": true
                  },
                  "backOffsetXMm": 0,
                  "backOffsetYMm": 0
                },
                "sheetCount": 1
              }
            }
            """);
    }

    [Fact]
    public async Task A_card_made_in_the_app()
    {
        var card = new CustomCard(Id, new CustomFace
        {
            Name = "Queen", Nickname = "Gran", ManaCost = "{2}{G}", TypeLine = "Creature", RulesText = "One.\nTwo.", FlavorText = "Three.", Power = "1", Toughness = "2",
            Artist = "Me", SetSymbol = "khm-m", Colour = CardColour.Gold, Style = "real-modern", ArtKey = "art", Crop = new ArtCrop(1.5, .25, .75),
        })
        {
            Back = new CustomFace { Crop = ArtCrop.Automatic, InFront = [new BrushStroke("0.1 0.2", .05)], Solid = FramePart.Title | FramePart.Text },
        };
        await new JsonCustomCardStore(_folder.Path).SaveAsync(card, Cancel);
        await AssertSaved("""
            {
              "version": 1,
              "content": {
                "id": "11111111-2222-3333-4444-555555555555",
                "front": {
                  "name": "Queen",
                  "nickname": "Gran",
                  "manaCost": "{2}{G}",
                  "typeLine": "Creature",
                  "rulesText": "One.\nTwo.",
                  "flavorText": "Three.",
                  "power": "1",
                  "toughness": "2",
                  "loyalty": "",
                  "defense": "",
                  "artist": "Me",
                  "setSymbol": "khm-m",
                  "colour": "Gold",
                  "style": "real-modern",
                  "artKey": "art",
                  "crop": {
                    "zoom": 1.5,
                    "x": 0.25,
                    "y": 0.75,
                    "isAutomatic": false
                  },
                  "hasNickname": true,
                  "title": "Gran",
                  "statsKind": "PowerToughness",
                  "stats": "1/2"
                },
                "back": {
                  "name": "",
                  "nickname": null,
                  "manaCost": "",
                  "typeLine": "",
                  "rulesText": "",
                  "flavorText": "",
                  "power": "",
                  "toughness": "",
                  "loyalty": "",
                  "defense": "",
                  "artist": "",
                  "setSymbol": "",
                  "colour": null,
                  "style": "standard",
                  "solid": "Title, Text",
                  "artKey": null,
                  "crop": {
                    "zoom": 1,
                    "x": 0.5,
                    "y": 0.5,
                    "isAutomatic": true
                  },
                  "inFront": [
                    {
                      "points": "0.1 0.2",
                      "width": 0.05,
                      "isErasing": false
                    }
                  ],
                  "hasNickname": false,
                  "title": "",
                  "statsKind": "PowerToughness",
                  "stats": ""
                },
                "displayName": "Gran"
              }
            }
            """);
    }

    private async Task AssertSaved(string expected) =>
        Assert.Equal(expected.ReplaceLineEndings("\n"), (await File.ReadAllTextAsync(Assert.Single(_folder.Files), Cancel)).ReplaceLineEndings("\n"));
}
