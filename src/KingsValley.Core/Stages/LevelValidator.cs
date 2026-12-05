using KingsValley.Core.Common;

namespace KingsValley.Core.Stages;

public enum LevelIssueSeverity
{
    /// <summary>The level loads, but something probably does not play as intended.</summary>
    Warning,

    /// <summary>The level cannot be completed as it stands.</summary>
    Error,
}

/// <summary>One gameplay problem, located at a room pixel so the editor can jump to it.</summary>
public sealed record LevelIssue(LevelIssueSeverity Severity, int Room, int X, int Y, string Message);

/// <summary>
/// Gameplay checks on top of <see cref="LevelDocument.Validate"/>, which only covers the file structure.
/// The rules are deliberately conservative: every cartridge stage passes them without issues.
/// </summary>
public static class LevelValidator
{
    public const int MaximumSoulStones = 16;

    public static IReadOnlyList<LevelIssue> Check(StageDefinition stage)
    {
        var issues = new List<LevelIssue>();
        var door = stage.ExitDoor.Position;
        if (stage.SoulStones.Count == 0)
            issues.Add(new(LevelIssueSeverity.Error, door.Room, door.X, door.Y,
                "No soul stones: the exit door only opens after every soul stone is collected."));
        if (stage.SoulStones.Count > MaximumSoulStones)
            issues.Add(new(LevelIssueSeverity.Error, door.Room, door.X, door.Y,
                $"{stage.SoulStones.Count} soul stones: the door shows at most {MaximumSoulStones}."));

        var start = stage.PlayerStart;
        if (Solid(stage, start.Room, new PixelRect(start.X, start.Y, 16, 16)))
            issues.Add(new(LevelIssueSeverity.Error, start.Room, start.X, start.Y,
                "Vick starts inside a wall or block."));

        // No terrain rule for the exit door: every cartridge stage embeds it in the walls.
        foreach (var stone in stage.SoulStones.Where(s => Solid(stage, s.Room, StageFootprints.SoulStone(s))))
            issues.Add(new(LevelIssueSeverity.Warning, stone.Room, stone.X, stone.Y, "A soul stone is buried in terrain."));
        foreach (var item in stage.Items.Where(i => Solid(stage, i.Position.Room, StageFootprints.Item(i))))
            issues.Add(new(LevelIssueSeverity.Warning, item.Position.Room, item.Position.X, item.Position.Y,
                $"The {item.Kind.ToString().ToLowerInvariant()} is buried in terrain."));

        AddDuplicates(issues, stage.SoulStones, "Two soul stones share one position.");
        AddDuplicates(issues, stage.Items.Select(i => i.Position), "Two items share one position.");
        AddDuplicates(issues, stage.Coffins.Select(c => c.Position), "Two enemies share one position.");

        if (stage.Rooms.Count > 1)
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    int id = stage.RoomGrid[y, x];
                    if (id > 0 && !HasNeighbor(stage.RoomGrid, x, y))
                        issues.Add(new(LevelIssueSeverity.Warning, id, 0, 0,
                            $"Room {id:00} does not touch any other room on the room map."));
                }

        return issues.OrderByDescending(i => i.Severity).ThenBy(i => i.Room).ThenBy(i => i.Y).ThenBy(i => i.X).ToList();
    }

    private static bool Solid(StageDefinition stage, int room, PixelRect area)
    {
        if (room < 1 || room > stage.Rooms.Count) return false;
        var cells = stage.Rooms[room - 1].Cells;
        for (int row = Math.Max(0, area.Y / 8); row < Math.Min(GameConstants.RoomRows, (area.Bottom + 7) / 8); row++)
            for (int column = Math.Max(0, area.X / 8); column < Math.Min(GameConstants.RoomColumns, (area.Right + 7) / 8); column++)
                if (area.OverlapsCell(column, row) && cells[row * GameConstants.RoomColumns + column].IsSolid())
                    return true;
        return false;
    }

    private static void AddDuplicates(List<LevelIssue> issues, IEnumerable<StagePoint> points, string message)
    {
        foreach (var point in points.GroupBy(p => p).Where(g => g.Count() > 1).Select(g => g.Key))
            issues.Add(new(LevelIssueSeverity.Warning, point.Room, point.X, point.Y, message));
    }

    private static bool HasNeighbor(int[,] grid, int x, int y) =>
        (x > 0 && grid[y, x - 1] > 0) || (x < 7 && grid[y, x + 1] > 0) ||
        (y > 0 && grid[y - 1, x] > 0) || (y < 7 && grid[y + 1, x] > 0);
}
