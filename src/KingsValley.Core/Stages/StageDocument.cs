using KingsValley.Core.Common;

namespace KingsValley.Core.Stages;

/// <summary>The mechanism variants the editor offers, in palette order.</summary>
public enum MechanismPreset
{
    DoorLeftRight,
    DoorRightLeft,
    TrapLeftRight,
    TrapRightLeft,
    FallingWall,
    FloorTrap,
    PushBlock,
    TemporaryLadder,
}

/// <summary>What kind of placed object a <see cref="StageObject"/> refers to.</summary>
public enum StageObjectKind
{
    PlayerStart,
    ExitDoor,
    SoulStone,
    Item,
    Enemy,
    Mechanism,
}

/// <summary>A placed object: its kind and, for listed objects, its index in that list.</summary>
public readonly record struct StageObject(StageObjectKind Kind, int Index = 0);

/// <summary>
/// The level being edited, without any user interface: terrain per room, the room map and every placed object.
/// The editor scene draws it and turns input into calls on it; tests drive it directly.
/// Coordinates are room pixels (0..255, 0..191) for objects and cells (0..31, 0..23) for terrain.
/// </summary>
public sealed class StageDocument
{
    public const int Columns = GameConstants.RoomColumns;
    public const int Rows = GameConstants.RoomRows;
    public const int MaximumRooms = 64;

    private readonly List<TerrainKind[]> _rooms;

    private StageDocument(StageDefinition stage)
    {
        Number = stage.Number;
        Pyramid = stage.Pyramid;
        Music = stage.MusicIndex;
        RoomGrid = (int[,])stage.RoomGrid.Clone();
        _rooms = stage.Rooms.Select(r => (TerrainKind[])r.Cells.Clone()).ToList();
        if (_rooms.Count == 0) _rooms.Add(new TerrainKind[Columns * Rows]);
        Ladders = stage.Ladders.ToList();
        GoldenLadders = stage.GoldenLadders.ToList();
        PlayerStart = stage.PlayerStart with { Room = Math.Clamp(stage.PlayerStart.Room, 1, _rooms.Count) };
        ExitDoor = stage.ExitDoor with { Position = stage.ExitDoor.Position with { Room = Math.Clamp(stage.ExitDoor.Position.Room, 1, _rooms.Count) } };
        SoulStones = stage.SoulStones.ToList();
        Items = stage.Items.ToList();
        Coffins = stage.Coffins.ToList();
        Mechanisms = stage.Mechanisms.ToList();
    }

    /// <summary>An editable copy; the definition is not changed by later edits.</summary>
    public static StageDocument From(StageDefinition stage) => new(stage);

    public int Number { get; set; }
    public int Pyramid { get; set; }
    public int Music { get; set; }
    public int[,] RoomGrid { get; }
    public int RoomCount => _rooms.Count;

    /// <summary>The ladder table of the loaded stage. Ladder cells are authoritative; this only feeds the background builder.</summary>
    public List<LadderDefinition> Ladders { get; }
    public List<LadderDefinition> GoldenLadders { get; }
    public StagePoint PlayerStart { get; set; }
    public DoorDefinition ExitDoor { get; set; }
    public List<StagePoint> SoulStones { get; }
    public List<ItemDefinition> Items { get; }
    public List<CoffinDefinition> Coffins { get; }
    public List<MechanismDefinition> Mechanisms { get; }

    /// <summary>The terrain cells of room <paramref name="room"/> (1-based), row by row. Changes are live.</summary>
    public TerrainKind[] Cells(int room) => _rooms[room - 1];

    public TerrainKind CellAt(int room, int column, int row) => _rooms[room - 1][row * Columns + column];

    /// <summary>
    /// The level as a definition. Terrain cells are authoritative, so the ladder table is empty and temporary
    /// ladders survive only while their cells are still ladder. Cell arrays and the room map are shared, not copied.
    /// </summary>
    public StageDefinition ToDefinition() => new()
    {
        Number = Number,
        SourcePyramid = Pyramid,
        SourceMusicIndex = Music,
        RoomGrid = RoomGrid,
        Rooms = _rooms.Select((cells, index) => new RoomDefinition { Index = index + 1, Cells = cells }).ToList(),
        Ladders = [],
        GoldenLadders = GoldenLadders.Where(IsIntactGoldenLadder).ToList(),
        Items = Items.ToList(),
        SoulStones = SoulStones.ToList(),
        ExitDoor = ExitDoor,
        Coffins = Coffins.ToList(),
        Mechanisms = Mechanisms.ToList(),
        PlayerStart = PlayerStart,
    };

    private bool IsIntactGoldenLadder(LadderDefinition g) =>
        g.Room >= 1 && g.Room <= _rooms.Count && g.Column >= 0 && g.Column <= Columns - 2 && g.Row >= 0 &&
        g.Length >= 1 && g.Row + g.Length <= Rows &&
        Enumerable.Range(0, g.Length).All(y => CellAt(g.Room, g.Column, g.Row + y) == TerrainKind.Ladder &&
                                              CellAt(g.Room, g.Column + 1, g.Row + y) == TerrainKind.Ladder);

    /// <summary>Adds a walled, empty room at a free room-map cell. Returns its number, or 0 when it cannot.</summary>
    public int AddRoom(int gridX, int gridY)
    {
        if (gridX is < 0 or >= 8 || gridY is < 0 or >= 8 || RoomGrid[gridY, gridX] != 0 || _rooms.Count >= MaximumRooms) return 0;
        var cells = new TerrainKind[Columns * Rows];
        for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
                cells[y * Columns + x] = x < 2 || x >= Columns - 2 || y < 2 || y >= Rows - 2 ? TerrainKind.Wall : TerrainKind.Empty;
        _rooms.Add(cells);
        RoomGrid[gridY, gridX] = _rooms.Count;
        return _rooms.Count;
    }

    /// <summary>Sets a block of terrain, clipped to the room.</summary>
    public void PaintTerrain(int room, int column, int row, int width, int height, TerrainKind kind)
    {
        var cells = Cells(room);
        for (int y = Math.Max(0, row); y < Math.Min(Rows, row + height); y++)
            for (int x = Math.Max(0, column); x < Math.Min(Columns, column + width); x++)
                cells[y * Columns + x] = kind;
    }

    /// <summary>Replaces the connected area of equal terrain that contains the cell. Returns false when nothing changes.</summary>
    public bool Fill(int room, int column, int row, TerrainKind kind)
    {
        var cells = Cells(room);
        TerrainKind from = cells[row * Columns + column];
        if (from == kind) return false;
        var pending = new Queue<(int X, int Y)>();
        pending.Enqueue((column, row));
        while (pending.TryDequeue(out var current))
        {
            if (current.X < 0 || current.X >= Columns || current.Y < 0 || current.Y >= Rows || cells[current.Y * Columns + current.X] != from) continue;
            cells[current.Y * Columns + current.X] = kind;
            pending.Enqueue((current.X - 1, current.Y)); pending.Enqueue((current.X + 1, current.Y));
            pending.Enqueue((current.X, current.Y - 1)); pending.Enqueue((current.X, current.Y + 1));
        }
        return true;
    }

    /// <summary>
    /// Erases the terrain cell and every object whose drawn area covers it. A ladder takes its paired column
    /// with it, and a solid mechanism its wall cells, because the loader turned them into terrain.
    /// </summary>
    public void Erase(int room, int column, int row)
    {
        var cells = Cells(room);
        var old = cells[row * Columns + column];
        cells[row * Columns + column] = TerrainKind.Empty;
        if (old == TerrainKind.Ladder)
        {
            if (column > 0 && cells[row * Columns + column - 1] == TerrainKind.Ladder) cells[row * Columns + column - 1] = TerrainKind.Empty;
            else if (column + 1 < Columns && cells[row * Columns + column + 1] == TerrainKind.Ladder) cells[row * Columns + column + 1] = TerrainKind.Empty;
        }
        SoulStones.RemoveAll(s => s.Room == room && StageFootprints.SoulStone(s).OverlapsCell(column, row));
        Items.RemoveAll(i => i.Position.Room == room && StageFootprints.Item(i).OverlapsCell(column, row));
        Coffins.RemoveAll(c => c.Position.Room == room && StageFootprints.Coffin(c).OverlapsCell(column, row));
        foreach (var mechanism in Mechanisms.Where(m => m.Position.Room == room && StageFootprints.Mechanism(m).OverlapsCell(column, row)).ToArray())
        {
            Mechanisms.Remove(mechanism);
            ClearWallCells(mechanism);
        }
    }

    /// <summary>Puts Vick's start at the cell, kept inside the playable rows.</summary>
    public void PlacePlayer(int room, int column, int row) =>
        PlayerStart = new StagePoint(room, ObjectX(column), Math.Clamp(ObjectY(row), 8, 168));

    public void PlaceExitDoor(int room, int column, int row) =>
        ExitDoor = ExitDoor with { Position = new StagePoint(room, Math.Min(ObjectX(column), 224), Math.Min(ObjectY(row), 160)) };

    /// <summary>Adds a soul stone; false when the level already has the maximum the door can show.</summary>
    public bool PlaceSoulStone(int room, int column, int row)
    {
        int x = ObjectX(column), y = ObjectY(row);
        SoulStones.RemoveAll(p => p.Room == room && p.X == x && p.Y == y);
        if (SoulStones.Count >= LevelValidator.MaximumSoulStones) return false;
        SoulStones.Add(new StagePoint(room, x, y));
        return true;
    }

    public void PlaceItem(int room, int column, int row, ItemKind kind)
    {
        int x = ObjectX(column), y = ObjectY(row);
        Items.RemoveAll(p => p.Position.Room == room && p.Position.X == x && p.Position.Y == y);
        Items.Add(new ItemDefinition(kind, new StagePoint(room, x, y)));
    }

    public void PlaceEnemy(int room, int column, int row, EnemyKind kind, int level)
    {
        int x = ObjectX(column), y = Math.Clamp(ObjectY(row), 8, 168);
        Coffins.RemoveAll(p => p.Position.Room == room && p.Position.X == x && p.Position.Y == y);
        Coffins.Add(new CoffinDefinition(new StagePoint(room, x, y), kind, level));
    }

    /// <summary>
    /// Places a mechanism (or a temporary ladder) at the cell. Solid mechanisms also write their wall cells, as the
    /// loader does at Test time, so the canvas shows the same solid cells.
    /// </summary>
    public void PlaceMechanism(int room, int column, int row, MechanismPreset preset, int height)
    {
        height = Math.Clamp(height, 1, Rows);
        if (preset == MechanismPreset.TemporaryLadder)
        {
            int col = Math.Min(column, Columns - 2), top = Math.Min(row, Rows - height);
            PaintTerrain(room, col, top, 2, height, TerrainKind.Ladder);
            GoldenLadders.RemoveAll(g => g.Room == room && g.Column == col && g.Row == top);
            GoldenLadders.Add(new LadderDefinition(room, col, top, height));
            return;
        }
        var kind = preset switch
        {
            MechanismPreset.DoorLeftRight or MechanismPreset.DoorRightLeft => MechanismKind.RotatingDoor,
            MechanismPreset.TrapLeftRight or MechanismPreset.TrapRightLeft => MechanismKind.Unknown2,
            MechanismPreset.FallingWall => MechanismKind.FallingWall,
            MechanismPreset.FloorTrap => MechanismKind.Unknown4,
            _ => MechanismKind.MovableBlock,
        };
        int width = kind == MechanismKind.Unknown4 ? 4 : kind == MechanismKind.FallingWall ? 1 : 2;
        int cellsHigh = kind == MechanismKind.FallingWall ? height : kind is MechanismKind.Unknown2 or MechanismKind.MovableBlock ? 2 : 1;
        int x = Math.Min(column, Columns - width) * 8, y = Math.Min(row, Rows - cellsHigh) * 8;
        Mechanisms.RemoveAll(m => m.Position.Room == room && m.Position.X == x && m.Position.Y == y);
        var mechanism = new MechanismDefinition(kind, new StagePoint(room, x, y), width, cellsHigh,
            preset == MechanismPreset.DoorRightLeft ? 3 : 0, preset == MechanismPreset.TrapRightLeft ? 1 : 0);
        Mechanisms.Add(mechanism);
        WriteWallCells(mechanism);
    }

    /// <summary>
    /// The topmost object drawn over the cell, in the order the editor draws them: enemies, items, mechanisms,
    /// soul stones, Vick and the exit door. Null when the cell only has terrain.
    /// </summary>
    public StageObject? ObjectAt(int room, int column, int row)
    {
        bool Hit(PixelRect area) => area.OverlapsCell(column, row);
        int index = Coffins.FindLastIndex(c => c.Position.Room == room && Hit(StageFootprints.Coffin(c)));
        if (index >= 0) return new StageObject(StageObjectKind.Enemy, index);
        index = Items.FindLastIndex(i => i.Position.Room == room && Hit(StageFootprints.Item(i)));
        if (index >= 0) return new StageObject(StageObjectKind.Item, index);
        index = Mechanisms.FindLastIndex(m => m.Position.Room == room && Hit(StageFootprints.Mechanism(m)));
        if (index >= 0) return new StageObject(StageObjectKind.Mechanism, index);
        index = SoulStones.FindLastIndex(s => s.Room == room && Hit(StageFootprints.SoulStone(s)));
        if (index >= 0) return new StageObject(StageObjectKind.SoulStone, index);
        if (PlayerStart.Room == room && Hit(StageFootprints.PlayerStart(PlayerStart))) return new StageObject(StageObjectKind.PlayerStart);
        if (ExitDoor.Position.Room == room && Hit(StageFootprints.ExitDoor(ExitDoor))) return new StageObject(StageObjectKind.ExitDoor);
        return null;
    }

    /// <summary>The anchor position of a placed object.</summary>
    public StagePoint PositionOf(StageObject target) => target.Kind switch
    {
        StageObjectKind.PlayerStart => PlayerStart,
        StageObjectKind.ExitDoor => ExitDoor.Position,
        StageObjectKind.SoulStone => SoulStones[target.Index],
        StageObjectKind.Item => Items[target.Index].Position,
        StageObjectKind.Enemy => Coffins[target.Index].Position,
        _ => Mechanisms[target.Index].Position,
    };

    /// <summary>
    /// Moves a placed object to a new anchor in <paramref name="room"/>, clamped so it stays inside the room. A solid
    /// mechanism takes its wall cells along. Returns the position actually used.
    /// </summary>
    public StagePoint Move(StageObject target, int room, int x, int y)
    {
        if (room < 1 || room > _rooms.Count) throw new ArgumentOutOfRangeException(nameof(room));
        StagePoint At(int maxX, int minY, int maxY) => new(room, Math.Clamp(x, 0, maxX), Math.Clamp(y, minY, maxY));
        switch (target.Kind)
        {
            case StageObjectKind.PlayerStart: return PlayerStart = At(240, 8, 168);
            case StageObjectKind.ExitDoor:
                var door = At(256 - ExitDoor.WidthCells * 8, 0, 192 - ExitDoor.HeightCells * 8);
                ExitDoor = ExitDoor with { Position = door };
                return door;
            case StageObjectKind.SoulStone: return SoulStones[target.Index] = At(240, 0, 176);
            case StageObjectKind.Item:
                var item = At(240, 0, 176);
                Items[target.Index] = Items[target.Index] with { Position = item };
                return item;
            case StageObjectKind.Enemy:
                var enemy = At(240, 8, 168);
                Coffins[target.Index] = Coffins[target.Index] with { Position = enemy };
                return enemy;
            default:
                var old = Mechanisms[target.Index];
                var position = At(256 - old.WidthCells * 8, 0, 192 - old.HeightCells * 8);
                ClearWallCells(old);
                var moved = old with { Position = position };
                Mechanisms[target.Index] = moved;
                WriteWallCells(moved);
                return position;
        }
    }

    /// <summary>
    /// Copies the terrain and the objects anchored inside a rectangle of <paramref name="source"/>'s room to this
    /// document, with the rectangle's corner at (<paramref name="column"/>, <paramref name="row"/>). Objects that
    /// would leave the room are skipped, and soul stones stop at the maximum.
    /// </summary>
    public void Paste(StageDefinition source, int sourceRoom, int left, int top, int width, int height, int room, int column, int row)
    {
        var from = source.Rooms[sourceRoom - 1].Cells;
        var to = Cells(room);
        for (int y = 0; y < height && row + y < Rows; y++)
            for (int x = 0; x < width && column + x < Columns; x++)
                to[(row + y) * Columns + column + x] = from[(top + y) * Columns + left + x];
        int dx = (column - left) * 8, dy = (row - top) * 8;
        bool Inside(StagePoint p) => p.Room == sourceRoom && p.X / 8 >= left && p.X / 8 < left + width && p.Y / 8 >= top && p.Y / 8 < top + height;
        bool Fits(StagePoint p, int maxX, int maxY) => p.X + dx >= 0 && p.X + dx <= maxX && p.Y + dy >= 0 && p.Y + dy <= maxY;
        StagePoint Shift(StagePoint p) => new(room, p.X + dx, p.Y + dy);
        bool Same(StagePoint a, StagePoint b) => a.Room == b.Room && a.X == b.X && a.Y == b.Y;

        foreach (var item in source.Items.Where(i => Inside(i.Position) && Fits(i.Position, 240, 176)))
        { var p = Shift(item.Position); Items.RemoveAll(i => Same(i.Position, p)); Items.Add(item with { Position = p }); }
        foreach (var coffin in source.Coffins.Where(c => Inside(c.Position) && Fits(c.Position, 240, 176)))
        { var p = Shift(coffin.Position); Coffins.RemoveAll(c => Same(c.Position, p)); Coffins.Add(coffin with { Position = p }); }
        foreach (var mechanism in source.Mechanisms.Where(m => Inside(m.Position) && Fits(m.Position, 240, 176)))
        { var p = Shift(mechanism.Position); Mechanisms.RemoveAll(m => Same(m.Position, p)); Mechanisms.Add(mechanism with { Position = p }); }
        foreach (var stone in source.SoulStones.Where(s => Inside(s) && Fits(s, 240, 176)))
        {
            var p = Shift(stone); SoulStones.RemoveAll(s => Same(s, p));
            if (SoulStones.Count < LevelValidator.MaximumSoulStones) SoulStones.Add(p);
        }
        foreach (var golden in source.GoldenLadders.Where(g => g.Room == sourceRoom && g.Column >= left && g.Column < left + width && g.Row >= top && g.Row < top + height))
        {
            int col = golden.Column + dx / 8, r = golden.Row + dy / 8;
            if (col >= 0 && col <= Columns - 2 && r >= 0 && r + golden.Length <= Rows) GoldenLadders.Add(golden with { Room = room, Column = col, Row = r });
        }
        if (Inside(source.PlayerStart) && Fits(source.PlayerStart, 224, 160)) PlayerStart = Shift(source.PlayerStart);
        if (Inside(source.ExitDoor.Position) && Fits(source.ExitDoor.Position, 224, 160)) ExitDoor = ExitDoor with { Position = Shift(source.ExitDoor.Position) };
    }

    private void WriteWallCells(MechanismDefinition mechanism)
    {
        var cells = Cells(mechanism.Position.Room);
        foreach (var (column, row) in StageFootprints.MechanismWallCells(mechanism)) cells[row * Columns + column] = TerrainKind.Wall;
    }

    private void ClearWallCells(MechanismDefinition mechanism)
    {
        var cells = Cells(mechanism.Position.Room);
        foreach (var (column, row) in StageFootprints.MechanismWallCells(mechanism))
            if (cells[row * Columns + column] == TerrainKind.Wall) cells[row * Columns + column] = TerrainKind.Empty;
    }

    private static int ObjectX(int column) => Math.Min(column, Columns - 2) * 8;
    private static int ObjectY(int row) => Math.Min(row, Rows - 2) * 8;
}
