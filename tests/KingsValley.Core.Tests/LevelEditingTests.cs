using System.Text.Json.Nodes;
using KingsValley.Core.Stages;
using KingsValley.Engine.Assets;
using KingsValley.Engine.Scenes;

namespace KingsValley.Core.Tests;

/// <summary>Editor document logic that does not need a window: serialization, footprints, room removal, validation.</summary>
[Collection(Msx1ExtractionTestCollection.Name)]
public class LevelEditingTests
{
    private static StageDefinition TwoRooms(string stones = "[{\"room\":1,\"y\":160,\"x\":200}]", string player = "{\"room\":1,\"y\":160,\"x\":64}",
        string items = "[]", string coffins = "[]", string mechanisms = "[]", string door = "{\"room\":2,\"y\":144,\"x\":32,\"w\":4,\"h\":4}") =>
        StageTestData.Stage(StageTestData.Json(new[] { StageTestData.Box(), StageTestData.Box() },
            grid: "[[1,2,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0]]",
            stones: stones, player: player, items: items, coffins: coffins, mechanisms: mechanisms, door: door));

    [Fact]
    public void WriterRoundTripsEveryStageFieldWithoutExtractorExtras()
    {
        var stage = TwoRooms(items: "[{\"type\":5,\"room\":2,\"y\":160,\"x\":96}]", coffins: StageTestData.Coffin(3, 120, 160, 2),
            mechanisms: "[{\"type\":1,\"room\":1,\"y\":64,\"x\":40,\"raw\":\"000000000003000004\"},{\"type\":2,\"room\":2,\"y\":64,\"x\":80,\"raw\":\"000000000000000202\"}]");

        string json = StageJsonWriter.Write(stage, "msx1");
        var again = StageLoader.Parse(json);

        Assert.Equal(stage.Rooms.Select(r => r.Cells), again.Rooms.Select(r => r.Cells));
        Assert.Equal(stage.Items, again.Items);
        Assert.Equal(stage.Coffins, again.Coffins);
        Assert.Equal(stage.Mechanisms, again.Mechanisms);
        Assert.Equal(stage.SoulStones, again.SoulStones);
        Assert.Equal(stage.PlayerStart, again.PlayerStart);
        Assert.Equal(stage.ExitDoor, again.ExitDoor);
        Assert.Equal((stage.Pyramid, stage.MusicIndex), (again.Pyramid, again.MusicIndex));
        var root = JsonNode.Parse(json)!.AsObject();
        Assert.Equal("msx1", root["editorSourceVariant"]!.GetValue<string>());
        Assert.Equal(new[] { "index", "rows" }, root["rooms"]![0]!.AsObject().Select(p => p.Key));
        LevelDocument.Validate(json);
    }

    [Fact]
    public void FootprintsCoverTheDrawnPixelsNotOnlyTheAnchorCell()
    {
        var item = new ItemDefinition(ItemKind.Knife, new(1, 40, 64));
        Assert.True(StageFootprints.Item(item).OverlapsCell(6, 9));
        Assert.False(StageFootprints.Item(item).OverlapsCell(7, 9));
        var mummy = new CoffinDefinition(new(1, 40, 64), EnemyKind.Mummy, 1);
        Assert.True(StageFootprints.Coffin(mummy).OverlapsCell(5, 7));
        Assert.False(StageFootprints.Coffin(new CoffinDefinition(new(1, 40, 64), EnemyKind.Guard, 1)).OverlapsCell(5, 7));
        var unaligned = new PixelRect(12, 12, 16, 16);
        Assert.True(unaligned.OverlapsCell(1, 1) && unaligned.OverlapsCell(3, 3));
        Assert.False(unaligned.OverlapsCell(4, 3));
    }

    [Fact]
    public void MechanismWallCellsMatchTheLoader()
    {
        var door = new MechanismDefinition(MechanismKind.RotatingDoor, new(1, 40, 64), 2, 3);
        Assert.Equal(new[] { (5, 8), (6, 8), (5, 9), (6, 9), (5, 10), (6, 10) }, StageFootprints.MechanismWallCells(door));
        var right = new MechanismDefinition(MechanismKind.Unknown2, new(1, 40, 64), 2, 2, Direction: 1);
        Assert.Equal(new[] { (6, 8), (6, 9) }, StageFootprints.MechanismWallCells(right));
        Assert.Empty(StageFootprints.MechanismWallCells(new MechanismDefinition(MechanismKind.FallingWall, new(1, 40, 64), 1, 4)));

        var stage = TwoRooms(mechanisms: "[{\"type\":2,\"room\":1,\"y\":64,\"x\":40,\"raw\":\"000000000000000202\"}]");
        var cells = stage.Rooms[0].Cells;
        Assert.Equal(TerrainKind.Wall, cells[8 * 32 + 6]);
        Assert.Equal(TerrainKind.Empty, cells[8 * 32 + 5]);
    }

    [Fact]
    public void RemovingARoomRenumbersTheRestAndKeepsRequiredObjects()
    {
        var stage = StageTestData.Stage(StageTestData.Json(new[] { StageTestData.Box(), StageTestData.Box(), StageTestData.Box() },
            grid: "[[1,2,3,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0]]",
            stones: "[{\"room\":2,\"y\":160,\"x\":200},{\"room\":3,\"y\":160,\"x\":100}]",
            items: "[{\"type\":1,\"room\":3,\"y\":160,\"x\":96}]",
            player: "{\"room\":2,\"y\":160,\"x\":64}", door: "{\"room\":3,\"y\":144,\"x\":32,\"w\":4,\"h\":4}"));

        var result = StageEditing.RemoveRoom(stage, 2);

        Assert.Equal(2, result.Rooms.Count);
        Assert.Equal(new[] { 1, 2 }, result.Rooms.Select(r => r.Index));
        Assert.Equal((1, 0, 2), (result.RoomGrid[0, 0], result.RoomGrid[0, 1], result.RoomGrid[0, 2]));
        Assert.Equal(new[] { new StagePoint(2, 100, 160) }, result.SoulStones);
        Assert.Equal(2, result.Items.Single().Position.Room);
        Assert.Equal(new StagePoint(1, 64, 160), result.PlayerStart);
        Assert.Equal(2, result.ExitDoor.Position.Room);
        Assert.Equal(3, stage.Rooms.Count);
        LevelDocument.Validate(StageJsonWriter.Write(result));
        Assert.Throws<InvalidOperationException>(() => StageEditing.RemoveRoom(StageEditing.RemoveRoom(result, 1), 1));
    }

    [Fact]
    public void ACleanStageHasNoIssues() => Assert.Empty(LevelValidator.Check(TwoRooms()));

    [Fact]
    public void ValidatorReportsBlockingProblemsFirst()
    {
        var issues = LevelValidator.Check(TwoRooms(stones: "[]", player: "{\"room\":1,\"y\":8,\"x\":64}"));
        Assert.All(issues, issue => Assert.Equal(LevelIssueSeverity.Error, issue.Severity));
        Assert.Contains(issues, issue => issue.Message.Contains("No soul stones"));
        Assert.Contains(issues, issue => issue.Message.Contains("Vick starts inside") && issue.Room == 1 && issue.Y == 8);

        string seventeen = "[" + string.Join(",", Enumerable.Range(0, 17).Select(i => $"{{\"room\":1,\"y\":160,\"x\":{16 + i * 8}}}")) + "]";
        Assert.Contains(LevelValidator.Check(TwoRooms(stones: seventeen)), issue => issue.Severity == LevelIssueSeverity.Error && issue.Message.Contains("17 soul stones"));
    }

    [Fact]
    public void ValidatorWarnsAboutBuriedDuplicatedAndDisconnectedContent()
    {
        var stage = StageTestData.Stage(StageTestData.Json(new[] { StageTestData.Box(), StageTestData.Box() },
            grid: "[[1,0,2,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0]]",
            stones: "[{\"room\":1,\"y\":176,\"x\":40},{\"room\":1,\"y\":160,\"x\":200},{\"room\":1,\"y\":160,\"x\":200}]",
            items: "[{\"type\":3,\"room\":1,\"y\":0,\"x\":80}]"));

        var issues = LevelValidator.Check(stage);

        Assert.All(issues, issue => Assert.Equal(LevelIssueSeverity.Warning, issue.Severity));
        Assert.Contains(issues, issue => issue.Message.Contains("soul stone is buried") && issue.Y == 176);
        Assert.Contains(issues, issue => issue.Message.Contains("shovel is buried"));
        Assert.Contains(issues, issue => issue.Message.Contains("Two soul stones"));
        Assert.Equal(2, issues.Count(issue => issue.Message.Contains("does not touch")));
    }

    private sealed class EditorCollectionFactAttribute : FactAttribute
    {
        public EditorCollectionFactAttribute()
        {
            if (!Directory.Exists(Environment.GetEnvironmentVariable("KINGSVALLEY_TEST_EDITOR_COLLECTION")))
                Skip = "Set KINGSVALLEY_TEST_EDITOR_COLLECTION to a local collection with validated MSX1, MSX2 and Contest extractions.";
        }
    }

    /// <summary>The validator must never flag an original stage, and saving one must not change it.</summary>
    [EditorCollectionFact]
    public void EveryCartridgeStagePassesValidationAndRoundTrips()
    {
        string? previous = AudioBootstrap.ExtractedDirectoryOverrideForTests;
        try
        {
            AudioBootstrap.ExtractedDirectoryOverrideForTests = Environment.GetEnvironmentVariable("KINGSVALLEY_TEST_EDITOR_COLLECTION");
            var sources = EditorTemplateCatalog.Available();
            Assert.NotEmpty(sources);
            foreach (var source in sources)
                for (int number = 1; number <= source.StageCount; number++)
                {
                    var stage = StageLoader.Load(source.Directory, number);
                    Assert.Empty(LevelValidator.Check(stage));
                    var again = StageLoader.Parse(StageJsonWriter.Write(stage));
                    Assert.Equal(stage.Rooms.Select(r => r.Cells), again.Rooms.Select(r => r.Cells));
                    Assert.Equal(stage.Mechanisms, again.Mechanisms);
                    Assert.Equal(stage.PlayerStart, again.PlayerStart);
                }
        }
        finally { AudioBootstrap.ExtractedDirectoryOverrideForTests = previous; }
    }
}
