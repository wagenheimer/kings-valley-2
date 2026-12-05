#nullable enable
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using KingsValley.Core.Common;

namespace KingsValley.Core.Stages;

/// <summary>
/// Writes a <see cref="StageDefinition"/> in the extractor schema that <see cref="StageLoader.Parse"/> reads.
/// The document is built only from the definition: no cartridge stage is used as a template, so user levels
/// never inherit extractor-only fields from whichever stage happens to be installed.
/// </summary>
public static class StageJsonWriter
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Serializes <paramref name="stage"/>. <paramref name="sourceVariant"/> is kept for legacy slot files.</summary>
    public static string Write(StageDefinition stage, string? sourceVariant = null)
    {
        var root = new JsonObject { ["stage"] = stage.Number };
        if (sourceVariant != null) root["editorSourceVariant"] = sourceVariant;
        root["pyramid"] = stage.Pyramid;
        root["music"] = stage.MusicIndex;
        root["roomGrid"] = Grid(stage.RoomGrid);
        root["rooms"] = new JsonArray(stage.Rooms.Select((room, index) => (JsonNode)new JsonObject
        {
            ["index"] = index + 1,
            ["rows"] = Rows(room.Cells),
        }).ToArray());
        root["ladders"] = Ladders(stage.Ladders);
        root["goldenLadders"] = Ladders(stage.GoldenLadders);
        root["items"] = new JsonArray(stage.Items.Select(item => Point(item.Position, ("type", (int)item.Kind))).ToArray());
        root["soulStones"] = new JsonArray(stage.SoulStones.Select(stone => Point(stone)).ToArray());
        root["exitDoor"] = Point(stage.ExitDoor.Position, ("w", stage.ExitDoor.WidthCells), ("h", stage.ExitDoor.HeightCells));
        root["coffins"] = new JsonArray(stage.Coffins.Select(coffin =>
            Point(coffin.Position, ("type", (int)coffin.Kind), ("level", coffin.Level))).ToArray());
        root["mechanisms"] = new JsonArray(stage.Mechanisms.Select(Mechanism).ToArray());
        root["playerStart"] = Point(stage.PlayerStart);
        return root.ToJsonString(Indented);
    }

    /// <summary>Terrain → JSON character: <c>'.'</c> empty, <c>'?'</c> ladder, <c>'='</c> diggable, <c>'#'</c> wall.</summary>
    public static char RowChar(TerrainKind kind) => kind switch
    {
        TerrainKind.Ladder => '?',
        TerrainKind.Soft => '=',
        TerrainKind.Wall => '#',
        _ => '.',
    };

    private static JsonArray Rows(TerrainKind[] cells)
    {
        var rows = new JsonArray();
        for (int y = 0; y < GameConstants.RoomRows; y++)
        {
            var line = new StringBuilder(GameConstants.RoomColumns);
            for (int x = 0; x < GameConstants.RoomColumns; x++) line.Append(RowChar(cells[y * GameConstants.RoomColumns + x]));
            rows.Add((JsonNode)line.ToString());
        }
        return rows;
    }

    private static JsonArray Grid(int[,] grid)
    {
        var rows = new JsonArray();
        for (int row = 0; row < 8; row++)
        {
            var line = new JsonArray();
            for (int column = 0; column < 8; column++) line.Add(JsonValue.Create(grid[row, column]));
            rows.Add((JsonNode)line);
        }
        return rows;
    }

    private static JsonArray Ladders(IEnumerable<LadderDefinition> ladders) => new(ladders.Select(ladder => (JsonNode)new JsonObject
    {
        ["room"] = ladder.Room, ["col"] = ladder.Column, ["row"] = ladder.Row, ["length"] = ladder.Length,
    }).ToArray());

    // The loader reads the door phase at raw[10..11], the direction bit at raw[14..15] and the height at raw[16..17].
    private static JsonNode Mechanism(MechanismDefinition mechanism) => Point(mechanism.Position, ("type", (int)mechanism.Kind),
        ("raw", $"0000000000{mechanism.InitialPhase:X2}00{mechanism.Direction << 1:X2}{mechanism.HeightCells:X2}"));

    private static JsonObject Point(StagePoint point, params (string Key, object Value)[] extra)
    {
        var node = new JsonObject { ["room"] = point.Room, ["x"] = point.X, ["y"] = point.Y };
        foreach (var (key, value) in extra)
            node[key] = value switch
            {
                int number => JsonValue.Create(number),
                string text => JsonValue.Create(text),
                _ => throw new ArgumentException($"Unsupported stage field type for '{key}'.", nameof(extra)),
            };
        return node;
    }
}
