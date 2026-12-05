using KingsValley.Core.Common;

namespace KingsValley.Core.Stages;

/// <summary>What one pixel of a <see cref="StageThumbnail"/> shows. Later values are drawn over earlier ones.</summary>
public enum ThumbnailPixel : byte
{
    Outside,
    Empty,
    Ladder,
    Soft,
    Wall,
    Item,
    Enemy,
    SoulStone,
    ExitDoor,
    Player,
}

/// <summary>
/// A schematic picture of a level for the editor's minimap and stage browser: one pixel per terrain cell, with
/// objects as small marks. It reads only level data, so it works for any cartridge without its artwork.
/// </summary>
public sealed record StageThumbnail(int Width, int Height, ThumbnailPixel[] Pixels)
{
    public const int RoomWidth = GameConstants.RoomColumns;
    public const int RoomHeight = GameConstants.RoomRows;

    public ThumbnailPixel At(int x, int y) => Pixels[y * Width + x];

    /// <summary>Every room-map cell as a <see cref="RoomWidth"/> x <see cref="RoomHeight"/> tile, 8 x 8 tiles in all.</summary>
    public static StageThumbnail RoomMap(StageDefinition stage)
    {
        var image = new StageThumbnail(8 * RoomWidth, 8 * RoomHeight, new ThumbnailPixel[64 * RoomWidth * RoomHeight]);
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                if (stage.RoomGrid[y, x] is > 0 and var room && room <= stage.Rooms.Count)
                    image.DrawRoom(stage, room, x * RoomWidth, y * RoomHeight);
        return image;
    }

    /// <summary>
    /// The rooms that are in use, at their room-map positions, cropped to the occupied area. Rooms are separated by
    /// a one-pixel <see cref="ThumbnailPixel.Outside"/> gap.
    /// </summary>
    public static StageThumbnail Layout(StageDefinition stage)
    {
        int minX = 8, minY = 8, maxX = -1, maxY = -1;
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                if (stage.RoomGrid[y, x] > 0) { minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); }
        if (maxX < 0) return new StageThumbnail(RoomWidth, RoomHeight, new ThumbnailPixel[RoomWidth * RoomHeight]);
        int columns = maxX - minX + 1, rows = maxY - minY + 1;
        int width = columns * (RoomWidth + 1) - 1, height = rows * (RoomHeight + 1) - 1;
        var image = new StageThumbnail(width, height, new ThumbnailPixel[width * height]);
        for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
                if (stage.RoomGrid[y, x] is > 0 and var room && room <= stage.Rooms.Count)
                    image.DrawRoom(stage, room, (x - minX) * (RoomWidth + 1), (y - minY) * (RoomHeight + 1));
        return image;
    }

    private void DrawRoom(StageDefinition stage, int room, int left, int top)
    {
        var cells = stage.Rooms[room - 1].Cells;
        for (int row = 0; row < RoomHeight; row++)
            for (int column = 0; column < RoomWidth; column++)
                Pixels[(top + row) * Width + left + column] = cells[row * RoomWidth + column] switch
                {
                    TerrainKind.Wall => ThumbnailPixel.Wall,
                    TerrainKind.Soft => ThumbnailPixel.Soft,
                    TerrainKind.Ladder => ThumbnailPixel.Ladder,
                    _ => ThumbnailPixel.Empty,
                };
        void Mark(StagePoint p, int w, int h, ThumbnailPixel kind)
        {
            if (p.Room != room) return;
            for (int y = Math.Max(0, p.Y / 8); y < Math.Min(RoomHeight, p.Y / 8 + h); y++)
                for (int x = Math.Max(0, p.X / 8); x < Math.Min(RoomWidth, p.X / 8 + w); x++)
                    Pixels[(top + y) * Width + left + x] = kind;
        }
        foreach (var item in stage.Items) Mark(item.Position, 2, 2, ThumbnailPixel.Item);
        foreach (var coffin in stage.Coffins) Mark(coffin.Position, 2, 2, ThumbnailPixel.Enemy);
        Mark(stage.ExitDoor.Position, stage.ExitDoor.WidthCells, stage.ExitDoor.HeightCells, ThumbnailPixel.ExitDoor);
        foreach (var stone in stage.SoulStones) Mark(stone, 2, 2, ThumbnailPixel.SoulStone);
        Mark(stage.PlayerStart, 2, 2, ThumbnailPixel.Player);
    }
}
