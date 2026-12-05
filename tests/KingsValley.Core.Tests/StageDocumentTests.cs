using KingsValley.Core.Stages;

namespace KingsValley.Core.Tests;

/// <summary>The editor's document model: every edit the editor offers, without a window.</summary>
public class StageDocumentTests
{
    private static StageDocument OneRoom() => StageDocument.From(StageTestData.Stage(StageTestData.Json(new[] { StageTestData.Box() })));

    [Fact]
    public void EditsDoNotChangeTheSourceDefinition()
    {
        var stage = StageTestData.Stage(StageTestData.Json(new[] { StageTestData.Box() }));
        var doc = StageDocument.From(stage);

        doc.PaintTerrain(1, 5, 5, 2, 2, TerrainKind.Wall);
        doc.PlaceSoulStone(1, 10, 10);
        doc.AddRoom(1, 0);

        Assert.Equal(TerrainKind.Empty, stage.Rooms[0].Cells[5 * 32 + 5]);
        Assert.Single(stage.SoulStones);
        Assert.Equal(0, stage.RoomGrid[0, 1]);
        Assert.Equal(2, doc.ToDefinition().SoulStones.Count);
    }

    [Fact]
    public void AddRoomUsesFreeCellsOnly()
    {
        var doc = OneRoom();
        Assert.Equal(2, doc.AddRoom(1, 0));
        Assert.Equal(0, doc.AddRoom(1, 0));
        Assert.Equal(0, doc.AddRoom(8, 0));
        Assert.Equal(TerrainKind.Wall, doc.CellAt(2, 0, 0));
        Assert.Equal(TerrainKind.Empty, doc.CellAt(2, 10, 10));
    }

    [Fact]
    public void PaintAndFillStayInsideTheRoom()
    {
        var doc = OneRoom();
        doc.PaintTerrain(1, 31, 23, 4, 4, TerrainKind.Soft);
        Assert.Equal(TerrainKind.Soft, doc.CellAt(1, 31, 23));

        Assert.True(doc.Fill(1, 10, 10, TerrainKind.Soft));
        Assert.Equal(TerrainKind.Soft, doc.CellAt(1, 2, 2));
        Assert.Equal(TerrainKind.Wall, doc.CellAt(1, 0, 0));
        Assert.False(doc.Fill(1, 10, 10, TerrainKind.Soft));
    }

    [Fact]
    public void PlacementClampsAndCapsSoulStones()
    {
        var doc = OneRoom();
        doc.PlacePlayer(1, 31, 0);
        Assert.Equal(new StagePoint(1, 240, 8), doc.PlayerStart);
        doc.PlaceExitDoor(1, 31, 23);
        Assert.Equal(new StagePoint(1, 224, 160), doc.ExitDoor.Position);

        for (int i = 0; i < 20; i++) doc.PlaceSoulStone(1, i, 5);
        Assert.Equal(LevelValidator.MaximumSoulStones, doc.SoulStones.Count);
        Assert.False(doc.PlaceSoulStone(1, 25, 5));
        Assert.True(doc.PlaceSoulStone(1, 1, 5)); // replacing one in place is allowed
    }

    [Fact]
    public void MechanismsBakeAndReleaseTheirWallCells()
    {
        var doc = OneRoom();
        doc.PlaceMechanism(1, 10, 10, MechanismPreset.DoorLeftRight, 1);
        Assert.Equal(TerrainKind.Wall, doc.CellAt(1, 10, 10));
        Assert.Equal(TerrainKind.Wall, doc.CellAt(1, 11, 10));

        var door = doc.ObjectAt(1, 11, 10);
        Assert.Equal(StageObjectKind.Mechanism, door?.Kind);
        doc.Move(door!.Value, 1, 160, 80);
        Assert.Equal(TerrainKind.Empty, doc.CellAt(1, 10, 10));
        Assert.Equal(TerrainKind.Wall, doc.CellAt(1, 20, 10));

        doc.Erase(1, 21, 10);
        Assert.Empty(doc.Mechanisms);
        Assert.Equal(TerrainKind.Empty, doc.CellAt(1, 20, 10));
    }

    [Fact]
    public void TemporaryLadderIsTerrainAndSurvivesTheRoundTrip()
    {
        var doc = OneRoom();
        doc.PlaceMechanism(1, 6, 10, MechanismPreset.TemporaryLadder, 4);
        Assert.Equal(TerrainKind.Ladder, doc.CellAt(1, 7, 13));
        var again = StageLoader.Parse(StageJsonWriter.Write(doc.ToDefinition()));
        Assert.Equal(new LadderDefinition(1, 6, 10, 4), again.GoldenLadders.Single());

        doc.Erase(1, 6, 12);
        Assert.Empty(doc.ToDefinition().GoldenLadders);
    }

    [Fact]
    public void ObjectAtFindsTheDrawnObjectAndMoveClampsIt()
    {
        var doc = StageDocument.From(StageTestData.Stage(StageTestData.Json(new[] { StageTestData.Box() },
            items: "[{\"type\":3,\"room\":1,\"y\":64,\"x\":40}]", coffins: StageTestData.Coffin(1, 120, 64))));

        Assert.Equal(StageObjectKind.Item, doc.ObjectAt(1, 6, 9)?.Kind);
        Assert.Equal(StageObjectKind.Enemy, doc.ObjectAt(1, 15, 7)?.Kind); // the sarcophagus top
        Assert.Equal(StageObjectKind.PlayerStart, doc.ObjectAt(1, 8, 19)?.Kind);
        Assert.Equal(StageObjectKind.ExitDoor, doc.ObjectAt(1, 5, 20)?.Kind);
        Assert.Null(doc.ObjectAt(1, 20, 4));

        var item = doc.ObjectAt(1, 5, 8)!.Value;
        Assert.Equal(new StagePoint(1, 240, 176), doc.Move(item, 1, 999, 999));
        Assert.Equal(new StagePoint(1, 240, 176), doc.Items.Single().Position);
        var enemy = doc.ObjectAt(1, 15, 8)!.Value;
        Assert.Equal(new StagePoint(1, 0, 8), doc.Move(enemy, 1, -5, 0));
    }

    [Fact]
    public void PasteCopiesTerrainAndObjectsInsideTheRectangle()
    {
        var source = StageTestData.Stage(StageTestData.Json(new[] { StageTestData.Box() },
            items: "[{\"type\":1,\"room\":1,\"y\":40,\"x\":40},{\"type\":2,\"room\":1,\"y\":120,\"x\":120}]"));
        source.Rooms[0].Cells[5 * 32 + 5] = TerrainKind.Soft;
        var doc = StageDocument.From(source);

        doc.Paste(source, 1, 4, 4, 3, 3, 1, 15, 15);

        Assert.Equal(TerrainKind.Soft, doc.CellAt(1, 16, 16));
        Assert.Equal(3, doc.Items.Count);
        Assert.Contains(doc.Items, i => i.Position == new StagePoint(1, 128, 128) && i.Kind == ItemKind.Knife);
    }
}

/// <summary>The schematic pictures behind the editor's stage map and stage browser.</summary>
public class StageThumbnailTests
{
    [Fact]
    public void LayoutCropsToUsedRoomsAndMarksObjects()
    {
        var stage = StageTestData.Stage(StageTestData.Json(new[] { StageTestData.Box(), StageTestData.Box() },
            grid: "[[0,0,0,0,0,0,0,0],[0,0,1,0,0,0,0,0],[0,0,2,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0]]"));

        var image = StageThumbnail.Layout(stage);

        Assert.Equal((32, 24 * 2 + 1), (image.Width, image.Height));
        Assert.Equal(ThumbnailPixel.Wall, image.At(0, 0));
        Assert.Equal(ThumbnailPixel.Empty, image.At(10, 10));
        Assert.Equal(ThumbnailPixel.Outside, image.At(10, 24));            // gap between the two rooms
        Assert.Equal(ThumbnailPixel.SoulStone, image.At(200 / 8, 160 / 8));
        Assert.Equal(ThumbnailPixel.Player, image.At(64 / 8, 160 / 8));
        Assert.Equal(ThumbnailPixel.ExitDoor, image.At(32 / 8, 144 / 8));
        Assert.Equal(ThumbnailPixel.Wall, image.At(0, 25));                // second room starts after the gap
    }

    [Fact]
    public void RoomMapPlacesEachRoomAtItsGridCell()
    {
        var stage = StageTestData.Stage(StageTestData.Json(new[] { StageTestData.Box() },
            grid: "[[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,1,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0],[0,0,0,0,0,0,0,0]]"));

        var image = StageThumbnail.RoomMap(stage);

        Assert.Equal((256, 192), (image.Width, image.Height));
        Assert.Equal(ThumbnailPixel.Outside, image.At(0, 0));
        Assert.Equal(ThumbnailPixel.Wall, image.At(3 * 32, 2 * 24));
        Assert.Equal(ThumbnailPixel.Empty, image.At(3 * 32 + 10, 2 * 24 + 10));
    }
}
