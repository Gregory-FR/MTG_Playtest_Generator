using System.Diagnostics;
using Playtest.Core.Drives;
using Playtest.Core.Settings;

namespace Playtest.Core.Tests.Drives;

public class ArtNameTests
{
    private static DriveFile File(string name, string folder = "Things", int number = 0) =>
        new($"id-{folder}-{name}-{number}", name, folder, ArtFileName.IsUsableImage(name) ? DriveFileKind.Image : DriveFileKind.Other);

    private static string[] Find(string card, params string[] files) =>
        [.. new ArtNameIndex(files.Select(f => File(f))).Find(card).Select(m => m.File.Name)];

    [Theory]
    [InlineData("Mossy Hollow.png", "Mossy Hollow", null, null)]
    [InlineData("Mossy Hollow (Ada Brushwell).JPG", "Mossy Hollow", "Ada Brushwell", null)]
    [InlineData("Mossy Hollow [Full art].jpeg", "Mossy Hollow", "Full art", null)]
    [InlineData("Mossy Hollow (Ada Brushwell) [XYZ].webp", "Mossy Hollow", "Ada Brushwell, XYZ", null)]
    [InlineData("Mossy Hollow 2.png", "Mossy Hollow", null, 2)]
    [InlineData("Mossy Hollow (v2).png", "Mossy Hollow", null, 2)]
    [InlineData("Mossy Hollow (1).png", "Mossy Hollow", null, 1)]
    [InlineData("Mossy Hollow v3.png", "Mossy Hollow", null, 3)]
    [InlineData("Mossy_Hollow_1.png", "Mossy Hollow", null, 1)]
    [InlineData("Mossy Hollow (Ada Brushwell)-01.png", "Mossy Hollow", "Ada Brushwell", 1)]
    [InlineData("Mossy Hollow JP 2.png", "Mossy Hollow", "JP", 2)]
    [InlineData("Mossy Hollow (Ada Brushwell.png", "Mossy Hollow", "Ada Brushwell", null)] // never closed
    [InlineData("Mossy Hollow (Old (Ada Brushwell)).png", "Mossy Hollow", "Old (Ada Brushwell)", null)]
    [InlineData("(Saga) Mossy Hollow.png", "Mossy Hollow", "Saga", null)]
    [InlineData("Ash _ Snow (Rue Marrow).png", "Ash // Snow", "Rue Marrow", null)]
    [InlineData("Carry 100,000 Lanterns.png", "Carry 100,000 Lanterns", null, null)]
    [InlineData("Dr. Moth.png", "Dr. Moth", null, null)]
    public void Names_are_taken_apart(string file, string card, string? label, int? version)
    {
        var name = ArtFileName.Parse(file);
        Assert.Equal((card, label, version), (name.CardName, name.Label, name.Version));
    }

    [Theory]
    [InlineData("Lim-Dul's Attic", "Lim-Dûl’s attic (JP).png")]
    [InlineData("Ink-Eyed Toad", "Ink Eyed Toad.png")]
    [InlineData("Adel, Bright Cook", "Adel Bright Cook.png")]
    [InlineData("Aether Moth", "Æther Moth.png")]
    [InlineData("Salt & Pepper, Old Friends", "Salt and Pepper, Old Friends.png")]
    public void Case_accents_and_punctuation_do_not_matter(string card, string file) => Assert.Single(Find(card, file));

    [Fact]
    public void A_number_that_belongs_to_the_name_is_not_a_version()
    {
        var index = new ArtNameIndex([File("Keeper of Room 76.png")]);

        var match = Assert.Single(index.Find("Keeper of Room 76"));

        Assert.True(match.IsExact);
        Assert.Equal("Things", match.Style);
    }

    [Fact]
    public void A_name_with_real_brackets_is_found_and_not_confused_with_the_plain_one()
    {
        string[] files = ["Erase It (Not the Other One).png", "Erase It.png"];
        Assert.Equal(["Erase It (Not the Other One).png"], Find("Erase It (Not the Other One)", files));
    }

    [Theory]
    [InlineData("Ash // Snow")]
    [InlineData("Ash")]
    [InlineData("Snow")]
    public void Split_cards_are_found_by_either_half(string card)
    {
        Assert.Single(Find(card, "Ash _ Snow.png"));
        Assert.Single(Find(card, "Ash & Snow.png"));
    }

    [Fact]
    public void One_side_of_an_ampersand_never_mixes_with_a_real_match() =>
        Assert.Equal(["Pepper.png"], Find("Pepper", "Salt & Pepper.png", "Pepper.png"));

    [Fact]
    public void A_near_plural_is_only_offered_when_nothing_matches_exactly_and_says_so()
    {
        Assert.Equal(["Stony Ground.png"], Find("Stony Ground", "Stony Ground.png", "Stony Grounds.png"));

        var near = Assert.Single(new ArtNameIndex([File("Stony Ground (Rue Marrow).png")]).Find("Stony Grounds"));
        Assert.False(near.IsExact);
        Assert.Equal("Rue Marrow (file named Stony Ground)", near.Style);

        Assert.Empty(Find("Grass", "Gras.png")); // "ss" is not a plural
    }

    [Fact]
    public void Without_brackets_the_folder_is_the_style()
    {
        var index = new ArtNameIndex([File("Mossy Hollow.png", "Lands / Woodblock"), File("Mossy Hollow 2.png", ""), File("Mossy Hollow (Neon) 3.png")]);
        Assert.Equal(["Woodblock", "No style given, version 2", "Neon, version 3"], index.Find("mossy hollow").Select(m => m.Style));
    }

    [Fact]
    public void Files_that_are_not_images_are_never_offered() => Assert.Empty(Find("Mossy Hollow", "Mossy Hollow.zip", "Mossy Hollow", "Mossy Hollow.png.exe"));

    [Fact]
    public void Fifty_thousand_files_stay_quick_to_search()
    {
        var index = new ArtNameIndex(Enumerable.Range(0, 50_000).Select(i => File($"Beast {(char)('a' + i % 26)}{i / 26}x (Ada Brushwell).png", number: i)));
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++)
            Assert.Single(index.Find($"Beast a{i}x"));
        Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void The_kind_of_Drive_is_suggested_from_its_labels()
    {
        Assert.Equal(ArtSourceKind.ArtOnly, SourceKindGuess.For([File("A (Ada Brushwell).jpg"), File("B (Tomas de Inkling).jpg"), File("C (Izz).jpg"), File("D (R. A. Marrow & Sue Reed).jpg")]));
        Assert.Equal(ArtSourceKind.FinishedCards, SourceKindGuess.For([File("A (Full Art).png"), File("B.png"), File("C (Ada Brushwell).png"), File("D (JP EN).png")]));
        Assert.Equal(ArtSourceKind.FinishedCards, SourceKindGuess.For([]));
    }

    [Fact]
    public void Owners_notes_are_found_by_whole_words()
    {
        var index = new DriveIndex("folder-0001", "x", DateTimeOffset.UnixEpoch)
        {
            Files = [File("README.txt"), File("Read me first"), File("Licence.pdf"), File("Unlicensed Moth.png"), File("Millicent.png"), File("fonts.zip")],
        };
        Assert.Equal(["README.txt", "Read me first", "Licence.pdf"], index.OwnersNotes.Select(f => f.Name));
    }

    [Fact]
    public void Changes_are_matched_by_file_not_by_name()
    {
        static DriveFile F(string id, string name) => new(id, name, "", DriveFileKind.Image);
        var before = new DriveIndex("folder-0001", "x", DateTimeOffset.UnixEpoch) { Files = [F("1", "A.png"), F("2", "B.png"), F("3", "C.png")] };

        var changes = DriveChanges.Between(before, before with { Files = [F("1", "A.png"), F("2", "Bee.png"), F("4", "C.png")] });

        Assert.Equal(("4", "3", "2"), (changes.Added.Single().Id, changes.Removed.Single().Id, changes.Renamed.Single().Id));
        Assert.True(DriveChanges.Between(before, before).IsEmpty);
    }
}
