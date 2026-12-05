#nullable enable
using Perf = KingsValley.Engine.Diagnostics.EditorPerformanceLog;
using System;
using System.Collections.Generic;
using Gum.DataTypes;
using KingsValley.Core.Stages;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Gum.GueDeriving;

namespace KingsValley.Engine.Scenes;

public partial class EditorScene
{
    private sealed partial class EditorRenderer
    {
        /// <summary>Schematic level pictures: the room-map minimap and the From Game stage browser.</summary>
        private sealed partial class Workspace
        {
            private static readonly Color[] ThumbnailColors =
            {
                Color.Transparent,         // Outside
                new(14, 20, 34),           // Empty
                new(111, 182, 216),        // Ladder
                new(200, 145, 60),         // Soft
                new(140, 150, 180),        // Wall
                new(155, 227, 123),        // Item
                new(255, 90, 90),          // Enemy
                new(255, 211, 78),         // Soul stone
                new(245, 245, 245),        // Exit door
                new(0, 255, 255),          // Player
            };

            private Texture2D? _roomMapTexture;
            /// <summary>What the stage browser shows for one cartridge stage.</summary>
            private sealed record StagePreview(Texture2D? Texture, int Rooms, int Stones, int Enemies, int Pyramid);
            private readonly Dictionary<(string Variant, int Stage), StagePreview> _stageThumbnails = new();

            /// <summary>Copies a thumbnail into a texture, reusing <paramref name="existing"/> when it has the same size.</summary>
            private static Texture2D ToTexture(StageThumbnail image, Texture2D? existing)
            {
                var texture = existing is { IsDisposed: false } && existing.Width == image.Width && existing.Height == image.Height
                    ? existing : new Texture2D(Nez.Core.GraphicsDevice, image.Width, image.Height);
                if (!ReferenceEquals(texture, existing)) existing?.Dispose();
                var colors = new Color[image.Pixels.Length];
                for (int i = 0; i < colors.Length; i++) colors[i] = ThumbnailColors[(int)image.Pixels[i]];
                texture.SetData(colors);
                return texture;
            }

            /// <summary>The whole 8 x 8 room map as one texture, refreshed on every rebuild (it is 256 x 192).</summary>
            private Texture2D RoomMapTexture()
            {
                using var timing = Perf.Measure("ui.room_map_thumbnail");
                return _roomMapTexture = ToTexture(StageThumbnail.RoomMap(_editor.CurrentDefinition()), _roomMapTexture);
            }

            /// <summary>A stage's room layout and counts from an extracted cartridge, made once per stage and kept.</summary>
            private StagePreview StagePreviewFor(EditorTemplateSource source, int number)
            {
                if (_stageThumbnails.TryGetValue((source.Variant, number), out var cached)) return cached;
                var preview = new StagePreview(null, 0, 0, 0, 0);
                try
                {
                    using var timing = Perf.Measure("ui.stage_thumbnail", $"{source.Variant} {number}");
                    var stage = StageLoader.Load(source.Directory, number);
                    preview = new StagePreview(ToTexture(StageThumbnail.Layout(stage), null), stage.Rooms.Count, stage.SoulStones.Count, stage.Coffins.Count, stage.Pyramid);
                }
                catch (Exception ex) when (IsRecoverableEditorAction(ex)) { Console.WriteLine($"[Editor] No thumbnail for {source.Variant} stage {number}: {ex.Message}"); }
                return _stageThumbnails[(source.Variant, number)] = preview;
            }

            /// <summary>Draws part of a texture inside <paramref name="bounds"/>, keeping its proportions.</summary>
            private void Thumbnail(Texture2D texture, Rectangle source, Rectangle bounds)
            {
                float scale = Math.Min((float)bounds.Width / source.Width, (float)bounds.Height / source.Height);
                int width = Math.Max(1, (int)(source.Width * scale)), height = Math.Max(1, (int)(source.Height * scale));
                var sprite = new SpriteRuntime
                {
                    Texture = texture, TextureWidth = texture.Width, TextureHeight = texture.Height,
                    SourceRectangle = source, TextureAddress = Gum.Managers.TextureAddress.Custom,
                };
                Position(sprite, new Rectangle(bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height));
                _root!.AddChild(sprite);
            }

            /// <summary>
            /// The minimap: every room at its room-map position, drawn from level data, as large as the space allows.
            /// Clicking a room makes it the active room.
            /// </summary>
            private void DrawStageMap(Rectangle area)
            {
                var grid = _editor._doc.RoomGrid;
                int minX = 8, minY = 8, maxX = -1, maxY = -1;
                for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
                    if (grid[y, x] > 0) { minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); }
                if (maxX < 0 || area.Height < 70) return;
                SectionHeader("STAGE MAP", new(area.X + 7, area.Y, area.Width - 14, 24));
                int columns = maxX - minX + 1, rows = maxY - minY + 1;
                int width = area.Width - 36, height = area.Height - 34;
                float scale = Math.Min(3f, Math.Min((float)width / (columns * (StageThumbnail.RoomWidth + 2)), (float)height / (rows * (StageThumbnail.RoomHeight + 2))));
                if (scale >= 1) scale = MathF.Floor(scale);
                int roomWidth = (int)(StageThumbnail.RoomWidth * scale) + 2, roomHeight = (int)(StageThumbnail.RoomHeight * scale) + 2;
                int left = area.X + 18 + (width - columns * roomWidth) / 2, top = area.Y + 32;
                var texture = RoomMapTexture();
                for (int y = minY; y <= maxY; y++) for (int x = minX; x <= maxX; x++)
                {
                    int room = grid[y, x];
                    if (room <= 0) continue;
                    var bounds = new Rectangle(left + (x - minX) * roomWidth, top + (y - minY) * roomHeight, roomWidth - 1, roomHeight - 1);
                    Button("", bounds, () => { FinishStroke(); SelectWorldRoom(room, center: true); _selection = null; _rebuild = true; },
                        room == _editor.RoomNumber, diagnosticName: $"stage_map.room_{room}");
                    Thumbnail(texture, new Rectangle(x * StageThumbnail.RoomWidth, y * StageThumbnail.RoomHeight, StageThumbnail.RoomWidth, StageThumbnail.RoomHeight),
                        new Rectangle(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2));
                }
            }

            private void DisposeThumbnails()
            {
                _roomMapTexture?.Dispose();
                foreach (var preview in _stageThumbnails.Values) preview.Texture?.Dispose();
                _stageThumbnails.Clear();
            }
        }
    }
}
