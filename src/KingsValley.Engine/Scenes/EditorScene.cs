#nullable enable
using Perf = KingsValley.Engine.Diagnostics.EditorPerformanceLog;
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Nez;
using KingsValley.Core.Common;
using KingsValley.Core.Gameplay;
using KingsValley.Core.Stages;
using KingsValley.Engine.Assets;
using KingsValley.Engine.Graphics;
using KingsValley.Engine.Navigation;

namespace KingsValley.Engine.Scenes;

/// <summary>
/// **Stage editor.** The tool set follows the ROM editor's legend (<c>cont_edit</c> 0x7B08, legend
/// <c>print_legend</c> 0xBC54: floor1, floor2, ladder, player, enemy, trap, tool weapon, soul stone, exit door),
/// presented as a desktop workspace (see the <c>EditorScene.Workspace*</c> partials).
///
/// <see cref="EditorRenderer"/> owns the edited stage and draws one native 256 x 192 room into the workspace's
/// render target; the workspace owns input, layout, history and files.
/// </summary>
public partial class EditorScene : SceneBase
{
    internal static bool IsRecoverableEditorAction(Exception ex) =>
        ex is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException or
        InvalidOperationException or ArgumentException or System.Text.Json.JsonException or FormatException;

    /// <summary>Stage in memory during a play-test; the editor resumes it when the test ends.</summary>
    public static StageDefinition? LastEditedStageDef { get; set; }
    public static int LastEditedStageNumber { get; set; } = 1;
    public static int LastEditedRoom { get; set; } = 1;

    private bool _loadingTemplate;
    private bool _resumeWorkspace;

    protected override void OnInitialize()
    {
        Perf.Start("variant="+RomContent.Variant);
        using var timing=Perf.Measure("scene.editor_initialize");
        _resumeWorkspace = LastEditedStageDef != null;
        if (LastEditedStageDef is { } resumed)
        {
            LastEditedStageDef = null; // consumed
            AddEntity(new Entity("editor")).AddComponent(new EditorRenderer(resumed, LastEditedStageNumber, LastEditedRoom));
            return;
        }

        var envStage = Environment.GetEnvironmentVariable("KINGSVALLEY_EDITOR_STAGE") ??
                       Environment.GetEnvironmentVariable("KINGSVALLEY_LEVEL");
        var number = int.TryParse(envStage, out var n) ? Math.Clamp(n, 1, RomContent.StageCount) : LastEditedStageNumber;
        var def = StageLoader.Load(RomContent.LevelsDirectory, number);
        AddEntity(new Entity("editor")).AddComponent(new EditorRenderer(def, number, LastEditedRoom));
    }

    public override void OnGfxVariantChanged()
    {
        if (_loadingTemplate) return;
        var renderer = FindEntity("editor")?.GetComponent<EditorRenderer>();
        renderer?.ReloadGraphics();
    }

    /// <summary>Editor tools, numbered after the ROM legend entries they place.</summary>
    private enum EditorTool
    {
        Soft = 0,
        Wall = 1,
        Ladder = 2,
        Player = 3,
        Enemy = 4,
        Mechanism = 5,
        Item = 6,
        SoulStone = 7,
        ExitDoor = 8,
    }

    private sealed partial class EditorRenderer : RenderableComponent, IUpdatable
    {
        private const int Columns = GameConstants.RoomColumns;
        private const int Rows = GameConstants.RoomRows;
        private const int Cell = 8;
        private const int MaximumCustomSlots = 10;

        private StageDefinition _stage;
        private TerrainKind[][] _rooms;
        private int _currentStageNumber;

        private RoomBackgroundBuilder? _bgBuilder;
        private readonly Dictionary<int, Texture2D> _roomTextures = new();
        private readonly HashSet<int> _invalidRooms = new();

        private int _room;
        private EditorTool _tool = EditorTool.Wall; // floor2, which the ROM paints first
        private bool _showGrid;
        private bool _isEraser;

        private int _editorPyramid;
        private int _editorMusic;
        private int Pyramid => _editorPyramid;

        /// <summary>Edited positions and rooms (written to the JSON along with the cells).</summary>
        private int _startRoom, _startX, _startY;
        private int _exitRoom, _exitX, _exitY;
        private readonly List<StagePoint> _stones = [];

        /// <summary>Subtype per tool (the ROM's <c>E261</c>): enemy kind, mechanism variant, item kind.</summary>
        private readonly Dictionary<EditorTool, int> _sub = new() { [EditorTool.Enemy] = 0, [EditorTool.Mechanism] = 0, [EditorTool.Item] = 0 };
        private readonly List<ItemDefinition> _items = [];
        private readonly List<CoffinDefinition> _coffins = [];
        private readonly List<MechanismDefinition> _mechs = [];

        public EditorRenderer(StageDefinition stage, int stageNumber = 1, int initialRoom = 1)
        {
            _stage = stage;
            _rooms = [];
            ApplyLoadedStage(stage, stageNumber, initialRoom);
        }

        private void EnsureRoomTextures()
        {
            bool invalid = _invalidRooms.Remove(RoomNumber);
            if (!_roomTextures.ContainsKey(RoomNumber) || invalid) BuildRoomTexture(RoomNumber);
        }

        private void UpdateRoomTexture(int roomId)
        {
            _invalidRooms.Add(roomId);_workspace?.InvalidateWorldRoom(roomId);
        }

        private void BuildRoomTexture(int roomId)
        {
            using var timing=Perf.Measure("room.assemble_upload",$"stage={_currentStageNumber} room={roomId} pyramid={Pyramid}");
            _bgBuilder ??= new RoomBackgroundBuilder(Nez.Core.GraphicsDevice);
            if (roomId < 1 || roomId > _rooms.Length) return;
            _roomTextures.TryGetValue(roomId, out var existing);
            _roomTextures[roomId] = _bgBuilder.BuildCustomRoomTexture(
                Pyramid, _stage.Number, roomId, _rooms[roomId - 1],
                _stage.Ladders, _stage.GoldenLadders, _mechs, existing);
        }

        private void DisposeRoomTextures()
        {
            foreach (var texture in _roomTextures.Values) texture?.Dispose();
            _roomTextures.Clear(); _invalidRooms.Clear();
        }

        public void ReloadGraphics()
        {
            _bgBuilder?.Reset();
            DisposeRoomTextures();
            EnsureRoomTextures();
            _workspace?.OnGraphicsReloaded();
        }

        /// <summary>Adds an empty walled room at an unused room-map cell and makes it the active room.</summary>
        private void AddRoomAt(int gridX, int gridY)
        {
            if (gridX is < 0 or >= 8 || gridY is < 0 or >= 8 || _stage.RoomGrid[gridY, gridX] != 0) return;
            var cells = new TerrainKind[Columns * Rows];
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Columns; x++)
                    cells[y * Columns + x] = x < 2 || x >= Columns - 2 || y < 2 || y >= Rows - 2 ? TerrainKind.Wall : TerrainKind.Empty;
            _rooms = [.. _rooms, cells];
            _stage.RoomGrid[gridY, gridX] = _rooms.Length;
            _room = _rooms.Length - 1;
            UpdateRoomTexture(_rooms.Length);
        }

        /// <summary>Replaces the whole edited stage (load, undo/redo, room removal).</summary>
        private void ApplyLoadedStage(StageDefinition stage, int stageNumber, int room = 1)
        {
            DisposeRoomTextures();
            _stage = stage;
            _editorPyramid = stage.Pyramid;
            _editorMusic = stage.MusicIndex;
            _currentStageNumber = stageNumber;
            _rooms = stage.Rooms.Select(r => (TerrainKind[])r.Cells.Clone()).ToArray();
            if (_rooms.Length == 0) _rooms = [new TerrainKind[Columns * Rows]];

            _startRoom = Math.Clamp(stage.PlayerStart.Room, 1, _rooms.Length);
            (_startX, _startY) = (stage.PlayerStart.X, stage.PlayerStart.Y);
            _exitRoom = Math.Clamp(stage.ExitDoor.Position.Room, 1, _rooms.Length);
            (_exitX, _exitY) = (stage.ExitDoor.Position.X, stage.ExitDoor.Position.Y);

            _stones.Clear(); _stones.AddRange(stage.SoulStones);
            _items.Clear(); _items.AddRange(stage.Items);
            _coffins.Clear(); _coffins.AddRange(stage.Coffins);
            _mechs.Clear(); _mechs.AddRange(stage.Mechanisms);

            _room = Math.Clamp(room - 1, 0, _rooms.Length - 1);
            EnsureRoomTextures();
        }

        /// <summary>Writes the stage into a local slot read by the title menu's custom-level entry.</summary>
        public void SaveToSlot(int slot)
        {
            slot = Math.Clamp(slot, 1, MaximumCustomSlots);
            var json = BuildJson();
            LevelDocument.Validate(json);
            var path = System.IO.Path.Combine(RomContent.CustomLevelsDirectory, $"custom_stage_{slot:D2}.json");
            if (path.StartsWith(RomContent.LevelsDirectory, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Operation blocked: the cartridge levels are protected from writing.");
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { System.IO.File.WriteAllText(temporary, json); System.IO.File.Move(temporary, path, true); }
            finally { if (System.IO.File.Exists(temporary)) System.IO.File.Delete(temporary); }
            Console.WriteLine($"[Editor] Saved to {path} ({json.Length} bytes, slot {slot})");
        }

        public override RectangleF Bounds => new(0, 0, GameConstants.DesignWidth, GameConstants.DesignHeight);

        private TerrainKind[] Cells => _rooms[Math.Clamp(_room, 0, _rooms.Length - 1)];

        private int RoomNumber => _room + 1;

        public void Update() => _workspace?.Update();

        /// <summary>
        /// Erases the terrain cell and every object whose drawn area covers it. A solid mechanism also takes its
        /// wall cells with it, because the loader turned them into terrain.
        /// </summary>
        private void EraseAt(int cx, int cy)
        {
            var cells = Cells; int room = RoomNumber;
            var old = cells[cy * Columns + cx];
            cells[cy * Columns + cx] = TerrainKind.Empty;
            if (old == TerrainKind.Ladder)
            {
                if (cx > 0 && cells[cy * Columns + cx - 1] == TerrainKind.Ladder)
                    cells[cy * Columns + cx - 1] = TerrainKind.Empty;
                else if (cx + 1 < Columns && cells[cy * Columns + cx + 1] == TerrainKind.Ladder)
                    cells[cy * Columns + cx + 1] = TerrainKind.Empty;
            }
            _stones.RemoveAll(s => s.Room == room && StageFootprints.SoulStone(s).OverlapsCell(cx, cy));
            _items.RemoveAll(i => i.Position.Room == room && StageFootprints.Item(i).OverlapsCell(cx, cy));
            _coffins.RemoveAll(c => c.Position.Room == room && StageFootprints.Coffin(c).OverlapsCell(cx, cy));
            foreach (var mechanism in _mechs.Where(m => m.Position.Room == room && StageFootprints.Mechanism(m).OverlapsCell(cx, cy)).ToArray())
            {
                _mechs.Remove(mechanism);
                foreach (var (column, row) in StageFootprints.MechanismWallCells(mechanism))
                    if (cells[row * Columns + column] == TerrainKind.Wall) cells[row * Columns + column] = TerrainKind.Empty;
            }
            UpdateRoomTexture(room);
        }

        private static string ItemSprite(ItemKind kind) => kind switch
        {
            ItemKind.Boomerang => "boomerang",
            ItemKind.Shovel => "shovel",
            ItemKind.Pickaxe => "pickaxe",
            ItemKind.Hammer => "hammer",
            ItemKind.Drill => "drill",
            _ => "knife",
        };

        // The ROM shares an atlas across kinds: frame 0 is a mummy, not a
        // generic enemy pose. GuardGround uses 9 and RockRoll uses 17.
        private static string EditorEnemySprite(EnemyKind kind)
        {
            bool msx1=RomContent.Flavor==ArtFlavor.Msx1;
            return kind switch
            {
                EnemyKind.Guard=>$"enemy_t{(msx1?3:2)}_09",
                EnemyKind.Rock=>$"enemy_t{(msx1?4:6)}_17",
                EnemyKind.GoldMummy=>"enemy_t2_00",
                _=>"enemy_t1_00"
            };
        }

        private static string CoffinSprite(int pyramid) => $"coffin_p{pyramid}";

        /// <summary>Draws the exit door with the golden studs for the stage's soul-stone count, as the ROM does.</summary>
        private void DrawExitDoor(Batcher batcher, int pyramid, float x, float y)
        {
            MsxScreen.Draw(batcher, $"door_f0_p{pyramid}", x, y);
            foreach (byte b in DoorStudLayouts.For(_stones.Count))
                MsxScreen.Draw(batcher, $"door_stud_p{pyramid}", x + (b & 3) * 8, y + ((b >> 2) & 3) * 8);
        }

        /// <summary>
        /// The edited stage as a definition. Terrain cells are authoritative, so the ladder table is empty and
        /// temporary ladders survive only while their cells are still ladder. Cell arrays are shared, not copied.
        /// </summary>
        private StageDefinition CurrentDefinition() => new()
        {
            Number = _currentStageNumber,
            SourcePyramid = _editorPyramid,
            SourceMusicIndex = _editorMusic,
            RoomGrid = _stage.RoomGrid,
            Rooms = _rooms.Select((cells, index) => new RoomDefinition { Index = index + 1, Cells = cells }).ToList(),
            Ladders = [],
            GoldenLadders = _stage.GoldenLadders.Where(g => g.Room >= 1 && g.Room <= _rooms.Length &&
                g.Column >= 0 && g.Column <= Columns - 2 && g.Row >= 0 && g.Length >= 1 && g.Row + g.Length <= Rows &&
                Enumerable.Range(0, g.Length).All(y => Enumerable.Range(0, 2).All(x =>
                    _rooms[g.Room - 1][(g.Row + y) * Columns + g.Column + x] == TerrainKind.Ladder))).ToList(),
            Items = _items.ToList(),
            SoulStones = _stones.ToList(),
            ExitDoor = _stage.ExitDoor with { Position = new StagePoint(_exitRoom, _exitX, _exitY) },
            Coffins = _coffins.ToList(),
            Mechanisms = _mechs.ToList(),
            PlayerStart = new StagePoint(_startRoom, _startX, _startY),
        };

        /// <summary>The edited stage in the extractor schema (the same the loader reads).</summary>
        private string BuildJson()
        {
            using var timing=Perf.Measure("document.snapshot",$"rooms={_rooms.Length}");
            return StageJsonWriter.Write(CurrentDefinition(), RomContent.Variant);
        }

        /// <summary>
        /// **Play-test**: takes the in-memory stage to the <see cref="GameScene"/> (via
        /// <see cref="GameNavigation.StageOverride"/>), without going through disk.
        /// </summary>
        private void PlayTest()
        {
            var def = StageLoader.Parse(BuildJson());
            _workspace?.RememberForTest();
            LastEditedStageDef = def;
            LastEditedStageNumber = _currentStageNumber;
            LastEditedRoom = RoomNumber;
            GameNavigation.StageOverride = def;
            Console.WriteLine($"[Editor] play-test: stage {def.Number}, {def.Rooms.Count} rooms, " +
                              $"start R{_startRoom} ({def.PlayerStart.X},{def.PlayerStart.Y}), {def.SoulStones.Count} gems");
            GameNavigation.GoTo(GameSceneId.Level);
        }

        /// <summary>Draws the active room for the workspace's render target; the scene itself draws nothing.</summary>
        public override void Render(Batcher batcher, Camera camera)
        {
            if (!_renderWorkspaceRoom) return;
            EnsureRoomTextures();
            int p = Pyramid;

            // Room background with the ROM graphics assembled at runtime (mural, decorations, blocks, ladders).
            if (_roomTextures.TryGetValue(RoomNumber, out var texture) && texture is { IsDisposed: false })
                batcher.Draw(texture, Vector2.Zero, Color.White);
            else
                MsxScreen.Fill(batcher, new Rectangle(0, 0, GameConstants.DesignWidth, GameConstants.DesignHeight), Color.Black);

            if (_showGrid)
            {
                var gridColor = new Color(28, 28, 42, 160);
                for (int x = 0; x <= Columns; x++) MsxScreen.Fill(batcher, new Rectangle(x * Cell, 0, 1, Rows * Cell), gridColor);
                for (int y = 0; y <= Rows; y++) MsxScreen.Fill(batcher, new Rectangle(0, y * Cell, Columns * Cell, 1), gridColor);
            }

            if (_exitRoom == RoomNumber) DrawExitDoor(batcher, p, _exitX, _exitY);
            foreach (var s in _stones.Where(s => s.Room == RoomNumber))
                MsxScreen.Draw(batcher, $"soulstone_p{p}", s.X, s.Y);

            // Mummies use the 24 px sarcophagus; guards and rocks use their own 16 x 16 sprite.
            foreach (var c in _coffins.Where(c => c.Position.Room == RoomNumber))
            {
                if (c.Kind is EnemyKind.Mummy or EnemyKind.GoldMummy)
                {
                    MsxScreen.Draw(batcher, CoffinSprite(p), c.Position.X, c.Position.Y - 8);
                    MsxScreen.Text(batcher, c.Kind == EnemyKind.Mummy ? "M" : "G", c.Position.X + 4, c.Position.Y, Color.Yellow);
                }
                else
                {
                    MsxScreen.Draw(batcher, EditorEnemySprite(c.Kind), c.Position.X, c.Position.Y);
                    MsxScreen.Text(batcher, c.Kind == EnemyKind.Guard ? "P" : "R", c.Position.X + 4, c.Position.Y, Color.Yellow);
                }
            }

            foreach (var item in _items.Where(i => i.Position.Room == RoomNumber))
                MsxScreen.Draw(batcher, ItemSprite(item.Kind), item.Position.X, item.Position.Y);

            // Rotating doors, trap doors and falling walls are part of the assembled room texture.
            foreach (var m in _mechs.Where(m => m.Position.Room == RoomNumber && m.Kind == MechanismKind.MovableBlock))
            {
                if (RomContent.Flavor == ArtFlavor.Msx1)
                    MsxScreen.Draw(batcher, $"movable_block_p{p}", m.Position.X, m.Position.Y);
                else for (int i = 0; i < 4; i++)
                    MsxScreen.Draw(batcher, $"soft_p{p}_{i}", m.Position.X + (i % 2) * 8, m.Position.Y + (i / 2) * 8);
            }

            if (_startRoom == RoomNumber)
            {
                MsxScreen.Draw(batcher, "vick_s0_00", _startX, _startY - 8);
                Outline(batcher, new Rectangle(_startX - 1, _startY - 9, 18, 26), Color.Cyan);
            }

            _workspace?.DrawCanvasOverlay(batcher);
        }

        private static void Outline(Batcher batcher, Rectangle r, Color color)
        {
            MsxScreen.Fill(batcher, new Rectangle(r.X, r.Y, r.Width, 1), color);
            MsxScreen.Fill(batcher, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), color);
            MsxScreen.Fill(batcher, new Rectangle(r.X, r.Y, 1, r.Height), color);
            MsxScreen.Fill(batcher, new Rectangle(r.Right - 1, r.Y, 1, r.Height), color);
        }
    }
}
