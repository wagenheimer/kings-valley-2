namespace KingsValley.Core.Stages;

/// <summary>Whole-stage edits that renumber rooms. Pure functions: the input definition is never changed.</summary>
public static class StageEditing
{
    /// <summary>
    /// Removes room <paramref name="room"/>, its objects and its ladders, and renumbers the rooms after it so the
    /// room list stays consecutive. A player start or exit door inside the removed room moves to room 1 with the
    /// same coordinates, because a stage always needs both.
    /// </summary>
    public static StageDefinition RemoveRoom(StageDefinition stage, int room)
    {
        if (stage.Rooms.Count <= 1) throw new InvalidOperationException("A level needs at least one room.");
        if (room < 1 || room > stage.Rooms.Count) throw new ArgumentOutOfRangeException(nameof(room));
        int Map(int id) => id > room ? id - 1 : id;
        bool Keep(int id) => id != room;
        StagePoint Move(StagePoint point) => point with { Room = Map(point.Room) };
        StagePoint Required(StagePoint point) => Keep(point.Room) ? Move(point) : point with { Room = 1 };

        var grid = new int[8, 8];
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                grid[y, x] = stage.RoomGrid[y, x] == room ? 0 : Map(stage.RoomGrid[y, x]);

        var rooms = stage.Rooms.Where((_, index) => index + 1 != room)
            .Select((definition, index) => new RoomDefinition { Index = index + 1, Cells = (TerrainKind[])definition.Cells.Clone() })
            .ToList();
        return new StageDefinition
        {
            Number = stage.Number,
            SourcePyramid = stage.Pyramid,
            SourceMusicIndex = stage.MusicIndex,
            RoomGrid = grid,
            Rooms = rooms,
            Ladders = stage.Ladders.Where(l => Keep(l.Room)).Select(l => l with { Room = Map(l.Room) }).ToList(),
            GoldenLadders = stage.GoldenLadders.Where(l => Keep(l.Room)).Select(l => l with { Room = Map(l.Room) }).ToList(),
            Items = stage.Items.Where(i => Keep(i.Position.Room)).Select(i => i with { Position = Move(i.Position) }).ToList(),
            SoulStones = stage.SoulStones.Where(s => Keep(s.Room)).Select(Move).ToList(),
            Coffins = stage.Coffins.Where(c => Keep(c.Position.Room)).Select(c => c with { Position = Move(c.Position) }).ToList(),
            Mechanisms = stage.Mechanisms.Where(m => Keep(m.Position.Room)).Select(m => m with { Position = Move(m.Position) }).ToList(),
            ExitDoor = stage.ExitDoor with { Position = Required(stage.ExitDoor.Position) },
            PlayerStart = Required(stage.PlayerStart),
        };
    }
}
