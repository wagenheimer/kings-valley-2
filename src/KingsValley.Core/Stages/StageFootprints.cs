using KingsValley.Core.Common;

namespace KingsValley.Core.Stages;

/// <summary>Axis-aligned area in room pixels.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    /// <summary>Does the 8x8 cell at (<paramref name="column"/>, <paramref name="row"/>) overlap this area?</summary>
    public bool OverlapsCell(int column, int row) =>
        column * 8 < Right && column * 8 + 8 > X && row * 8 < Bottom && row * 8 + 8 > Y;
}

/// <summary>
/// The visible area of each stage object, shared by picking and erasing so that both react to the same
/// pixels the editor draws, and the terrain cells a solid mechanism turns into wall.
/// </summary>
public static class StageFootprints
{
    private const int Cell = 8;

    public static PixelRect Item(ItemDefinition item) => new(item.Position.X, item.Position.Y, 16, 16);

    public static PixelRect SoulStone(StagePoint stone) => new(stone.X, stone.Y, 16, 16);

    /// <summary>Mummy sarcophagi are drawn one cell above their anchor; guards and rocks use a 16x16 sprite.</summary>
    public static PixelRect Coffin(CoffinDefinition coffin) => coffin.Kind is EnemyKind.Mummy or EnemyKind.GoldMummy
        ? new(coffin.Position.X, coffin.Position.Y - Cell, 16, 24)
        : new(coffin.Position.X, coffin.Position.Y, 16, 16);

    public static PixelRect Mechanism(MechanismDefinition mechanism) => new(mechanism.Position.X, mechanism.Position.Y,
        Math.Max(1, mechanism.WidthCells) * Cell, Math.Max(1, mechanism.HeightCells) * Cell);

    /// <summary>Vick is drawn one cell above the start anchor.</summary>
    public static PixelRect PlayerStart(StagePoint start) => new(start.X, start.Y - Cell, 16, 24);

    public static PixelRect ExitDoor(DoorDefinition door) => new(door.Position.X, door.Position.Y,
        Math.Max(1, door.WidthCells) * Cell, Math.Max(1, door.HeightCells) * Cell);

    /// <summary>
    /// Cells a solid mechanism writes as wall when the stage loads (ROM 63CC..6438). Type 2 occupies one
    /// column only, chosen by its direction; types 3 and 5 write nothing (<see cref="MechanismDefinition.IsSolid"/>).
    /// </summary>
    public static IEnumerable<(int Column, int Row)> MechanismWallCells(MechanismDefinition mechanism)
    {
        if (!mechanism.IsSolid) yield break;
        int column = mechanism.Position.X >> 3, row = mechanism.Position.Y >> 3;
        int firstColumn = mechanism.Kind == MechanismKind.Unknown2 && mechanism.Direction == 1 ? column + 1 : column;
        int width = mechanism.Kind == MechanismKind.Unknown2 ? 1 : mechanism.WidthCells;
        for (int y = row; y < row + mechanism.HeightCells; y++)
            for (int x = firstColumn; x < firstColumn + width; x++)
                if (y >= 0 && y < GameConstants.RoomRows && x >= 0 && x < GameConstants.RoomColumns)
                    yield return (x, y);
    }
}
