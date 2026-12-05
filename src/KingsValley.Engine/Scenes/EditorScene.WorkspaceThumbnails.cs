#nullable enable
using Perf = KingsValley.Engine.Diagnostics.EditorPerformanceLog;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Gum.GueDeriving;
using KingsValley.Core.Stages;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace KingsValley.Engine.Scenes;

public partial class EditorScene
{
    private sealed partial class EditorRenderer
    {
        /// <summary>
        /// Level pictures with the active cartridge's artwork: the Stage map minimap and the From Game browser.
        /// Rooms are drawn at native size into mipmapped targets and scaled down with linear filtering to the exact
        /// on-screen size, so they stay readable. The browser shows the schematic map until a stage's art is ready.
        /// </summary>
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
            private const int ArtBudgetMilliseconds = 12;

            /// <summary>What the stage browser shows for one cartridge stage; art targets are kept per display size.</summary>
            private sealed class StagePreview
            {
                public StageDefinition? Stage;
                public Texture2D? Schematic;
                public readonly Dictionary<Point, RenderTarget2D> Art = new();
                public readonly HashSet<Point> Painted = new();
            }
            private readonly Dictionary<(string Variant, int Stage), StagePreview> _stagePreviews = new();
            private readonly Queue<(StagePreview Preview, Point Size)> _artQueue = new();
            private RoomBackgroundBuilder? _artBuilder;
            private RenderTarget2D? _artRoom;
            private long _artRebuildAt;

            // Stage map: one native-size picture per room, composed into a target the size of the map on screen.
            private RenderTarget2D? _stageMapTarget;
            private readonly Dictionary<int, RenderTarget2D> _mapRooms = new();
            private readonly HashSet<int> _mapValid = new();
            private readonly List<(int Room, Rectangle Pixels)> _stageMapCells = new();
            private bool _stageMapDirty;

            /// <summary>Copies a schematic thumbnail into a new texture.</summary>
            private static Texture2D ToTexture(StageThumbnail image)
            {
                var texture = new Texture2D(Nez.Core.GraphicsDevice, image.Width, image.Height);
                var colors = new Color[image.Pixels.Length];
                for (int i = 0; i < colors.Length; i++) colors[i] = ThumbnailColors[(int)image.Pixels[i]];
                texture.SetData(colors);
                return texture;
            }

            private static RenderTarget2D NativeRoomTarget() =>
                new(Nez.Core.GraphicsDevice, 256, 192, true, SurfaceFormat.Color, DepthFormat.None);

            /// <summary>A cartridge stage, loaded once, with its schematic map and counts.</summary>
            private StagePreview StagePreviewFor(EditorTemplateSource source, int number)
            {
                if (_stagePreviews.TryGetValue((source.Variant, number), out var cached)) return cached;
                var preview = new StagePreview();
                try
                {
                    using var timing = Perf.Measure("ui.stage_thumbnail", $"{source.Variant} {number}");
                    preview.Stage = StageLoader.Load(source.Directory, number);
                    preview.Schematic = ToTexture(StageThumbnail.Layout(preview.Stage));
                }
                catch (Exception ex) when (IsRecoverableEditorAction(ex)) { Console.WriteLine($"[Editor] No preview for {source.Variant} stage {number}: {ex.Message}"); }
                return _stagePreviews[(source.Variant, number)] = preview;
            }

            /// <summary>
            /// Shows a cartridge stage inside <paramref name="bounds"/>: its artwork when it has been drawn at this size,
            /// otherwise the schematic map while the artwork is queued.
            /// </summary>
            private void StagePicture(EditorTemplateSource source, int number, Rectangle bounds)
            {
                var preview = StagePreviewFor(source, number);
                var size = new Point(bounds.Width * _uiScale, bounds.Height * _uiScale);
                if (preview.Stage != null && size.X > 8 && size.Y > 8)
                {
                    if (preview.Painted.Contains(size)) { ShowTarget(preview.Art[size], bounds); return; }
                    if (!preview.Art.ContainsKey(size))
                    {
                        preview.Art[size] = new RenderTarget2D(Nez.Core.GraphicsDevice, size.X, size.Y, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
                        _artQueue.Enqueue((preview, size));
                    }
                }
                if (preview.Schematic is { } schematic) Thumbnail(schematic, schematic.Bounds, bounds);
            }

            private void ShowTarget(Texture2D texture, Rectangle bounds)
            {
                var sprite = new SpriteRuntime { Texture = texture, TextureWidth = texture.Width, TextureHeight = texture.Height };
                Position(sprite, bounds); _root!.AddChild(sprite);
            }

            /// <summary>Draws queued stage artwork for a few milliseconds per frame, then refreshes the dialog.</summary>
            private void PaintQueuedArt()
            {
                if (_artQueue.Count == 0) return;
                if (_modal != "templates") { _artQueue.Clear(); return; }
                var clock = Stopwatch.StartNew();
                bool painted = false;
                while (_artQueue.Count > 0 && clock.ElapsedMilliseconds < ArtBudgetMilliseconds)
                {
                    var (preview, size) = _artQueue.Dequeue();
                    if (preview.Painted.Contains(size) || !preview.Art.TryGetValue(size, out var target)) continue;
                    try { PaintStage(preview.Stage!, target); preview.Painted.Add(size); painted = true; }
                    catch (Exception ex) when (IsRecoverableEditorAction(ex)) { Console.WriteLine($"[Editor] Stage art failed: {ex.Message}"); preview.Art.Remove(size); target.Dispose(); }
                }
                if (painted && (_artQueue.Count == 0 || Stopwatch.GetTimestamp() > _artRebuildAt))
                {
                    _rebuild = true; _artRebuildAt = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 4;
                }
            }

            /// <summary>Draws every room of a cartridge stage, with its objects, at its room-map position.</summary>
            private void PaintStage(StageDefinition stage, RenderTarget2D target)
            {
                using var timing = Perf.Measure("ui.stage_art", $"stage={stage.Number} rooms={stage.Rooms.Count}");
                var device = Nez.Core.GraphicsDevice;
                _artBuilder ??= new RoomBackgroundBuilder(device);
                _artRoom ??= NativeRoomTarget();
                var placement = Place(stage.RoomGrid, new Rectangle(0, 0, target.Width, target.Height), 4);
                var previous = device.GetRenderTargets();
                try
                {
                    device.SetRenderTarget(target); device.Clear(Color.Transparent);
                    foreach (var (room, rect) in placement)
                    {
                        if (room > stage.Rooms.Count) continue;
                        using var background = _artBuilder.BuildCustomRoomTexture(stage.Pyramid, stage.Number, room, stage.Rooms[room - 1].Cells,
                            stage.Ladders, stage.GoldenLadders, stage.Mechanisms);
                        device.SetRenderTarget(_artRoom); device.Clear(Color.Black);
                        _batcher.Begin(BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
                        _batcher.Draw(background, Vector2.Zero, Color.White);
                        DrawRoomObjects(_batcher, stage.Pyramid, room, stage.SoulStones, stage.Coffins, stage.Items, stage.Mechanisms, stage.ExitDoor, stage.PlayerStart);
                        _batcher.End();
                        device.SetRenderTarget(target);
                        _batcher.Begin(BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
                        _batcher.Draw(_artRoom, rect, Color.White);
                        _batcher.End();
                    }
                }
                finally { device.SetRenderTargets(previous); }
            }

            /// <summary>
            /// Where each used room goes when the occupied part of the room map is fitted into <paramref name="area"/>,
            /// keeping the 4:3 room shape and leaving <paramref name="gap"/> pixels between rooms.
            /// </summary>
            private static List<(int Room, Rectangle Pixels)> Place(int[,] grid, Rectangle area, int gap)
            {
                int minX = 8, minY = 8, maxX = -1, maxY = -1;
                for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
                    if (grid[y, x] > 0) { minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); }
                var result = new List<(int, Rectangle)>();
                if (maxX < 0) return result;
                int columns = maxX - minX + 1, rows = maxY - minY + 1;
                float scale = Math.Min((area.Width - (columns - 1) * gap) / (columns * 256f), (area.Height - (rows - 1) * gap) / (rows * 192f));
                int width = Math.Max(1, (int)(256 * scale)), height = Math.Max(1, (int)(192 * scale));
                int left = area.X + (area.Width - (columns * width + (columns - 1) * gap)) / 2;
                int top = area.Y + (area.Height - (rows * height + (rows - 1) * gap)) / 2;
                for (int y = minY; y <= maxY; y++) for (int x = minX; x <= maxX; x++)
                    if (grid[y, x] > 0) result.Add((grid[y, x], new Rectangle(left + (x - minX) * (width + gap), top + (y - minY) * (height + gap), width, height)));
                return result;
            }

            /// <summary>
            /// The minimap: every room of the edited level at its room-map position, with its artwork and objects.
            /// Clicking a room makes it the active room; the active room is outlined.
            /// </summary>
            private void DrawStageMap(Rectangle area)
            {
                _stageMapCells.Clear();
                if (area.Height < 70) return;
                SectionHeader("STAGE MAP", new(area.X + 7, area.Y, area.Width - 14, 24));
                var map = new Rectangle(area.X + 16, area.Y + 32, area.Width - 32, area.Height - 36);
                var placement = Place(_editor._doc.RoomGrid, new Rectangle(1, 1, map.Width - 2, map.Height - 2), 4);
                if (placement.Count == 0) return;
                int top = int.MaxValue, bottom = 0;
                foreach (var (_, rect) in placement) { top = Math.Min(top, rect.Y); bottom = Math.Max(bottom, rect.Bottom); }
                var view = new Rectangle(map.X, map.Y, map.Width, bottom - top + 2);
                var size = new Point(view.Width * _uiScale, view.Height * _uiScale);
                if (_stageMapTarget == null || _stageMapTarget.Width != size.X || _stageMapTarget.Height != size.Y)
                {
                    _stageMapTarget?.Dispose();
                    _stageMapTarget = new RenderTarget2D(Nez.Core.GraphicsDevice, size.X, size.Y);
                }
                foreach (var (room, rect) in placement)
                {
                    var inner = new Rectangle(rect.X, rect.Y - top + 1, rect.Width, rect.Height);
                    int id = room;
                    Button("", new Rectangle(view.X + inner.X - 1, view.Y + inner.Y - 1, inner.Width + 2, inner.Height + 2),
                        () => { FinishStroke(); SelectWorldRoom(id, center: true); _selection = null; _rebuild = true; },
                        room == _editor.RoomNumber, diagnosticName: $"stage_map.room_{room}");
                    _stageMapCells.Add((room, new Rectangle(inner.X * _uiScale, inner.Y * _uiScale, inner.Width * _uiScale, inner.Height * _uiScale)));
                }
                ShowTarget(_stageMapTarget, view);
                _stageMapDirty = true;
            }

            /// <summary>Redraws rooms that changed since the last frame and recomposes the minimap.</summary>
            private void RefreshStageMap()
            {
                if (_stageMapTarget == null || _stageMapCells.Count == 0) return;
                bool changed = _stageMapDirty;
                int active = _editor._room;
                try
                {
                    foreach (var (room, _) in _stageMapCells)
                    {
                        if (_mapValid.Contains(room) || room > _editor._doc.RoomCount) continue;
                        if (!_mapRooms.TryGetValue(room, out var target)) _mapRooms[room] = target = NativeRoomTarget();
                        _editor._room = room - 1; _editor._renderPlain = true;
                        DrawPreview(target);
                        _mapValid.Add(room); changed = true;
                    }
                }
                finally { _editor._room = active; _editor._renderPlain = false; }
                if (!changed) return;
                var device = Nez.Core.GraphicsDevice;
                device.SetRenderTarget(_stageMapTarget); device.Clear(Color.Transparent);
                _batcher.Begin(BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
                foreach (var (room, pixels) in _stageMapCells)
                    if (_mapRooms.TryGetValue(room, out var texture)) _batcher.Draw(texture, pixels, Color.White);
                _batcher.End();
                _stageMapDirty = false;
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

            /// <summary>Artwork depends on the active graphics: drop it when they change.</summary>
            private void ForgetArt()
            {
                _artQueue.Clear(); _artBuilder?.Reset();
                foreach (var preview in _stagePreviews.Values)
                {
                    foreach (var target in preview.Art.Values) target.Dispose();
                    preview.Art.Clear(); preview.Painted.Clear();
                }
                _mapValid.Clear(); _stageMapDirty = true;
            }

            private void DisposeThumbnails()
            {
                ForgetArt();
                foreach (var preview in _stagePreviews.Values) preview.Schematic?.Dispose();
                _stagePreviews.Clear();
                foreach (var target in _mapRooms.Values) target.Dispose();
                _mapRooms.Clear();
                _stageMapTarget?.Dispose(); _artRoom?.Dispose();
            }
        }
    }
}
