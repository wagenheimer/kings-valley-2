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

        /// <summary>The level being edited; everything else in this class is view state.</summary>
        private StageDocument _doc;

        private RoomBackgroundBuilder? _bgBuilder;
        private readonly Dictionary<int, Texture2D> _roomTextures = new();
        private readonly HashSet<int> _invalidRooms = new();

        private int _room;
        private EditorTool _tool = EditorTool.Wall; // floor2, which the ROM paints first
        private bool _showGrid;
        private bool _isEraser;

        private int Pyramid => _doc.Pyramid;

        /// <summary>Subtype per tool (the ROM's <c>E261</c>): enemy kind, mechanism variant, item kind.</summary>
        private readonly Dictionary<EditorTool, int> _sub = new() { [EditorTool.Enemy] = 0, [EditorTool.Mechanism] = 0, [EditorTool.Item] = 0 };

        public EditorRenderer(StageDefinition stage, int stageNumber = 1, int initialRoom = 1)
        {
            _doc = StageDocument.From(stage);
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
            using var timing=Perf.Measure("room.assemble_upload",$"stage={_doc.Number} room={roomId} pyramid={Pyramid}");
            _bgBuilder ??= new RoomBackgroundBuilder(Nez.Core.GraphicsDevice);
            if (roomId < 1 || roomId > _doc.RoomCount) return;
            _roomTextures.TryGetValue(roomId, out var existing);
            _roomTextures[roomId] = _bgBuilder.BuildCustomRoomTexture(
                Pyramid, _doc.Number, roomId, _doc.Cells(roomId),
                _doc.Ladders, _doc.GoldenLadders, _doc.Mechanisms, existing);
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
            int room = _doc.AddRoom(gridX, gridY);
            if (room == 0) return;
            _room = room - 1;
            UpdateRoomTexture(room);
        }

        /// <summary>Replaces the whole edited stage (load, undo/redo, room removal).</summary>
        private void ApplyLoadedStage(StageDefinition stage, int stageNumber, int room = 1)
        {
            DisposeRoomTextures();
            _doc = StageDocument.From(stage);
            _doc.Number = stageNumber;
            _room = Math.Clamp(room - 1, 0, _doc.RoomCount - 1);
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

        private TerrainKind[] Cells => _doc.Cells(Math.Clamp(_room, 0, _doc.RoomCount - 1) + 1);

        private int RoomNumber => _room + 1;

        public void Update() => _workspace?.Update();

        /// <summary>Erases the cell and every object drawn over it in the active room.</summary>
        private void EraseAt(int cx, int cy)
        {
            _doc.Erase(RoomNumber, cx, cy);
            UpdateRoomTexture(RoomNumber);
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

        // The ROM shares an atlas across kinds: frame 0 is a mummy, not a generic enemy pose. A guard is shown as
        // the statue it first appears as after its cloud (B2FE: frames 0x18/0x19, then 7), and RockRoll uses 17.
        private static string EditorEnemySprite(EnemyKind kind)
        {
            bool msx1=RomContent.Flavor==ArtFlavor.Msx1;
            return kind switch
            {
                EnemyKind.Guard=>$"enemy_t{(msx1?3:2)}_07",
                EnemyKind.Rock=>$"enemy_t{(msx1?4:6)}_17",
                EnemyKind.GoldMummy=>"enemy_t2_00",
                _=>"enemy_t1_00"
            };
        }

        private static string CoffinSprite(int pyramid) => $"coffin_p{pyramid}";

        /// <summary>A one-letter badge on a dark square, drawn beside an object rather than over its art.</summary>
        private static void KindBadge(Batcher batcher, string letter, int x, int y)
        {
            MsxScreen.Fill(batcher, new Rectangle(x, y, 10, 10), Color.Black);
            MsxScreen.Text(batcher, letter, x + 1, y + 1, Color.Yellow);
        }

        /// <summary>The edited stage as a definition (see <see cref="StageDocument.ToDefinition"/>).</summary>
        private StageDefinition CurrentDefinition() => _doc.ToDefinition();

        /// <summary>The edited stage in the extractor schema (the same the loader reads).</summary>
        private string BuildJson()
        {
            using var timing=Perf.Measure("document.snapshot",$"rooms={_doc.RoomCount}");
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
            LastEditedStageNumber = _doc.Number;
            LastEditedRoom = RoomNumber;
            GameNavigation.StageOverride = def;
            Console.WriteLine($"[Editor] play-test: stage {def.Number}, {def.Rooms.Count} rooms, " +
                              $"start R{def.PlayerStart.Room} ({def.PlayerStart.X},{def.PlayerStart.Y}), {def.SoulStones.Count} gems");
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

            if (_showGrid && !_renderPlain)
            {
                var gridColor = new Color(28, 28, 42, 160);
                for (int x = 0; x <= Columns; x++) MsxScreen.Fill(batcher, new Rectangle(x * Cell, 0, 1, Rows * Cell), gridColor);
                for (int y = 0; y <= Rows; y++) MsxScreen.Fill(batcher, new Rectangle(0, y * Cell, Columns * Cell, 1), gridColor);
            }

            DrawRoomObjects(batcher, p, RoomNumber, _doc.SoulStones, _doc.Coffins, _doc.Items, _doc.Mechanisms, _doc.ExitDoor, _doc.PlayerStart, labels: !_renderPlain);
            if (_renderPlain) return;
            var start = _doc.PlayerStart;
            if (start.Room == RoomNumber) Outline(batcher, new Rectangle(start.X - 1, start.Y - 9, 18, 26), Color.Cyan);

            _workspace?.DrawCanvasOverlay(batcher);
        }

        /// <summary>
        /// Draws a room's objects over its background, as the editor shows them: the exit door with its studs, soul
        /// stones, sarcophagi and enemies, items, push blocks and Vick. Rotating doors, traps and falling walls are part
        /// of the background texture. With <paramref name="labels"/>, a sarcophagus gets a small M (mummy) or G (gold
        /// mummy) badge in its corner, because both kinds share the same sarcophagus art.
        /// </summary>
        private static void DrawRoomObjects(Batcher batcher, int pyramid, int room, IReadOnlyList<StagePoint> stones,
            IReadOnlyList<CoffinDefinition> coffins, IReadOnlyList<ItemDefinition> items, IReadOnlyList<MechanismDefinition> mechanisms,
            DoorDefinition exitDoor, StagePoint start, bool labels = false)
        {
            int p = pyramid;
            var door = exitDoor.Position;
            if (door.Room == room)
            {
                MsxScreen.Draw(batcher, $"door_f0_p{p}", door.X, door.Y);
                foreach (byte b in DoorStudLayouts.For(stones.Count))
                    MsxScreen.Draw(batcher, $"door_stud_p{p}", door.X + (b & 3) * 8, door.Y + ((b >> 2) & 3) * 8);
            }
            foreach (var s in stones.Where(s => s.Room == room))
                MsxScreen.Draw(batcher, $"soulstone_p{p}", s.X, s.Y);

            // Mummies use the 24 px sarcophagus; guards and rocks have no sarcophagus (they appear in a cloud), so they
            // are shown with their own 16 x 16 sprite. Nothing is written over the art.
            foreach (var c in coffins.Where(c => c.Position.Room == room))
            {
                if (c.Kind is EnemyKind.Mummy or EnemyKind.GoldMummy)
                {
                    MsxScreen.Draw(batcher, CoffinSprite(p), c.Position.X, c.Position.Y - 8);
                    if (labels) KindBadge(batcher, c.Kind == EnemyKind.Mummy ? "M" : "G", c.Position.X + 11, c.Position.Y - 13);
                }
                else MsxScreen.Draw(batcher, EditorEnemySprite(c.Kind), c.Position.X, c.Position.Y);
            }

            foreach (var item in items.Where(i => i.Position.Room == room))
                MsxScreen.Draw(batcher, ItemSprite(item.Kind), item.Position.X, item.Position.Y);

            foreach (var m in mechanisms.Where(m => m.Position.Room == room && m.Kind == MechanismKind.MovableBlock))
            {
                if (RomContent.Flavor == ArtFlavor.Msx1)
                    MsxScreen.Draw(batcher, $"movable_block_p{p}", m.Position.X, m.Position.Y);
                else for (int i = 0; i < 4; i++)
                    MsxScreen.Draw(batcher, $"soft_p{p}_{i}", m.Position.X + (i % 2) * 8, m.Position.Y + (i / 2) * 8);
            }

            if (start.Room == room) MsxScreen.Draw(batcher, "vick_s0_00", start.X, start.Y - 8);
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
