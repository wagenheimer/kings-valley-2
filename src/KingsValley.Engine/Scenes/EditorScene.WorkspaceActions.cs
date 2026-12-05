#nullable enable
using Perf = KingsValley.Engine.Diagnostics.EditorPerformanceLog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using KingsValley.Core.Stages;
using KingsValley.Engine.Assets;
using KingsValley.Engine.Navigation;
using KingsValley.Engine.Platform;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace KingsValley.Engine.Scenes;

public partial class EditorScene
{
    private sealed partial class EditorRenderer
    {
        private sealed partial class Workspace
        {
            private sealed record ClipboardRegion(string Json, int Room, Rectangle Cells);

            private void Guard(Action action)
            {
                FinishStroke();
                if (!Dirty) { action(); return; }
                _pending = action; _modal = "confirm"; _rebuild = true;
            }
            private void DeleteRecovery() { if (File.Exists(RecoveryPath)) File.Delete(RecoveryPath); }
            private void RestoreJson(string json)
            {
                var stage = StageLoader.Parse(json);
                _editor.ApplyLoadedStage(stage, stage.Number, Math.Min(_editor.RoomNumber, stage.Rooms.Count));
                _selection = null; InvalidateWorld(); _rebuild = true;
            }
            private void Undo() { FinishStroke(); RestoreJson(_state.History.Undo(_editor.BuildJson())); _status = "Undo"; }
            private void Redo() { FinishStroke(); RestoreJson(_state.History.Redo(_editor.BuildJson())); _status = "Redo"; }
            private void SetEditorGraphics(string id)
            {
                FinishStroke();
                GfxVariant.Set(id);
                _status="Graphics: "+RomContent.Active.Name;
                _rebuild=true;
            }
            private void SetPyramid(int pyramid)
            {
                _editor._doc.Pyramid = pyramid;
                _editor.ReloadGraphics(); _status = $"Theme: Pyramid {pyramid}";
            }
            private void OpenExternal()
            {
                string? file = LevelFileDialog.Pick(false); _ignoreFrames = 3;
                if (file == null) return;
                LoadDocument(LevelDocument.Load(file, RomContent.Variant), file, saved: true);
            }
            private bool SaveExternal(bool saveAs)
            {
                FinishStroke();
                string? file = !saveAs ? _state.Path : null;
                if (file == null)
                {
                    file = LevelFileDialog.Pick(true, _state.Name + LevelDocument.Extension); _ignoreFrames = 3;
                    if (file == null) return false;
                    if (string.IsNullOrEmpty(Path.GetExtension(file))) file += LevelDocument.Extension;
                }
                string name = Path.GetFileNameWithoutExtension(file);
                var document = new LevelDocument(name, RomContent.Variant, _editor.BuildJson());
                document.Save(file, ProtectedRoots);
                _state.Name = name; _state.Path = Path.GetFullPath(file); _state.SavedJson = _editor.BuildJson();
                DeleteRecovery(); _status = "Saved: " + Path.GetFileName(file); _rebuild = true;
                return true;
            }
            private void LoadDocument(LevelDocument document, string? file, bool saved)
            {
                using var timing=Perf.Measure("document.open",$"variant={document.SourceVariant}");
                var source = EditorTemplateCatalog.Available().FirstOrDefault(s => s.Variant == document.SourceVariant);
                if (source == null) throw new InvalidOperationException("This level needs " + document.SourceVariant.ToUpperInvariant() + " graphics. Extract that cartridge first.");
                var stage = document.Stage;
                var set = RomContent.Available.First(s => s.Variant == source.Variant && RomContent.IsVariantAvailable(s.Variant));
                var scene = (EditorScene)_editor.Entity.Scene;
                scene._loadingTemplate = true;
                try { GfxVariant.Set(set.Id); } finally { scene._loadingTemplate = false; }
                _editor._bgBuilder?.Reset();
                foreach (var texture in _editor._roomTextures.Values) texture.Dispose();
                _editor._roomTextures.Clear();
                _editor.ApplyLoadedStage(stage, stage.Number, stage.PlayerStart.Room);
                _state.Path = file; _state.Name = document.Name; _state.History.Reset();
                _state.SavedJson = saved ? _editor.BuildJson() : "";
                _modal = null; _selection = null; _pending = null; InvalidateWorld(); _worldFitPending=true; _rebuild = true;
                _status = saved ? "Opened: " + document.Name : "Game template copied. Use Save As to keep your own level.";
            }
            private void LoadTemplate(EditorTemplateSource source, int number)
            {
                string json = File.ReadAllText(Path.Combine(source.Directory, $"stage{number:00}.json"));
                LoadDocument(LevelDocument.Parse(json, source.Variant) with { Name = (source.Variant == "msx2-contest" ? "Contest " : "Stage ") + number.ToString("00") + " copy" }, null, false);
            }
            private void NewDocument()
            {
                var root = JsonNode.Parse(_editor.BuildJson())!;
                root["stage"] = 1;
                var grid = new JsonArray();
                for (int row = 0; row < 8; row++) grid.Add(new JsonArray(Enumerable.Range(0,8).Select(col => (JsonNode?)JsonValue.Create(row == 3 && col == 3 ? 1 : 0)).ToArray()));
                root["roomGrid"] = grid;
                var rows = new JsonArray();
                for (int y = 0; y < 24; y++) rows.Add(new string(Enumerable.Range(0,32).Select(x => x < 2 || x >= 30 || y < 2 || y >= 22 ? '#' : '.').ToArray()));
                root["rooms"] = new JsonArray(new JsonObject { ["index"] = 1, ["rows"] = rows });
                foreach (string key in new[] { "items", "coffins", "mechanisms", "soulStones", "ladders", "goldenLadders" }) root[key] = new JsonArray();
                root["playerStart"] = new JsonObject { ["room"] = 1, ["x"] = 32, ["y"] = 160 };
                root["exitDoor"] = new JsonObject { ["room"] = 1, ["x"] = 208, ["y"] = 144, ["w"] = 4, ["h"] = 4 };
                LoadDocument(new LevelDocument("Untitled", RomContent.Variant, root.ToJsonString()), null, false);
            }
            private void Test()
            {
                Perf.Input("Test",$"stage={_editor._doc.Number} room={_editor.RoomNumber}");
                using var timing=Perf.Measure("test.launch");
                FinishStroke(); LevelDocument.Validate(_editor.BuildJson());
                _status = "Test mode: press Escape or F5 to return to the editor.";
                _editor.PlayTest();
            }

            private void UpdateCanvasInput()
            {
                if (Control)
                {
                    if (Pressed(Keys.S)) { SaveExternal(Shift); return; }
                    if (Pressed(Keys.O)) { Guard(OpenExternal); return; }
                    if (Pressed(Keys.N)) { Guard(NewDocument); return; }
                    if (Pressed(Keys.Z)) { if (Shift) Redo(); else Undo(); return; }
                    if (Pressed(Keys.Y)) { Redo(); return; }
                    if (Pressed(Keys.C)) { CopySelection(); return; }
                    if (Pressed(Keys.V)) { Change(Paste); return; }
                }
                if (Pressed(Keys.Escape)) { Guard(()=>{DeleteRecovery();GameNavigation.GoTo(GameSceneId.MainMenu);}); return; }
                if (Pressed(Keys.F5) || Pressed(Keys.P)) { TestWithCheck(); return; }
                if (Pressed(Keys.F1)) { FinishStroke(); _modal = "help"; _rebuild = true; return; }
                if (Pressed(Keys.F7)) { NextIssue(); return; }
                if (Pressed(Keys.PageDown)) { StepRoom(1); return; }
                if (Pressed(Keys.PageUp)) { StepRoom(-1); return; }
                if (Pressed(Keys.B)) { _editor._isEraser=false;_mode=1;_rebuild=true; }
                if (Pressed(Keys.F)) { _mode=2;_rebuild=true; }
                if (Pressed(Keys.V)) { _mode=0;_rebuild=true; }
                if (Pressed(Keys.E)) { _editor._isEraser=true;_mode=1;_rebuild=true; }
                if (Pressed(Keys.G)) { _editor._showGrid=!_editor._showGrid;InvalidateWorld();_rebuild=true; }
                bool leftDown = _mouse.LeftButton == ButtonState.Pressed, rightDown = _mouse.RightButton == ButtonState.Pressed;
                bool justDown = leftDown && _previousMouse.LeftButton != ButtonState.Pressed || rightDown && _previousMouse.RightButton != ButtonState.Pressed;
                if (justDown && _hoverCell is { } start)
                {
                    _stroke = _editor.BuildJson(); _painted.Clear();_worldStrokeLast=null;
                    if (_mode == 0 && !rightDown && _editor._doc.ObjectAt(_editor.RoomNumber,start.X,start.Y) is {} grabbed)
                        BeginDrag(grabbed,start);
                    else if (_mode == 0 && !rightDown) { _selectionRoom=_editor.RoomNumber;_selectionStart=start;_selection=new(start.X,start.Y,1,1); }
                }
                if ((leftDown || rightDown) && _hoverCell is { } cell)
                {
                    if(_overview&&_selectionStart!=null&&_selectionRoom!=_editor.RoomNumber)return;
                    _pasteAt = cell;
                    if (_drag != null) DragTo(cell);
                    else if (_mode == 0 && !rightDown && _selectionStart is { } anchor)
                        _selection = new Rectangle(Math.Min(anchor.X,cell.X),Math.Min(anchor.Y,cell.Y),Math.Abs(anchor.X-cell.X)+1,Math.Abs(anchor.Y-cell.Y)+1);
                    else if(_overview)ApplyWorldStrokeCell(cell,rightDown||_editor._isEraser);
                    else ApplyStrokeCell(cell,rightDown||_editor._isEraser);
                }
                if (!leftDown && !rightDown)
                {
                    if(_drag is {Moved:false} click) PickObject(click.Start);
                    else if(_drag==null && _selectionStart is {} selected && _selection is {Width:1,Height:1}) PickObject(selected);
                    if(_drag is {Moved:true}) _status="Moved. Undo puts it back.";
                    _drag=null;
                    FinishStroke(); _selectionStart=null;
                }
                if (Pressed(Keys.Delete) && _selection is { } selection) Change(()=>
                {
                    for (int y=selection.Top;y<selection.Bottom;y++) for(int x=selection.Left;x<selection.Right;x++) _editor.EraseAt(x,y);
                });
            }
            /// <summary>An object being dragged in Select mode: what, where the pointer took it, and its original anchor.</summary>
            private sealed record ObjectDrag(StageObject Target, int Room, Point Start, StagePoint Origin) { public bool Moved { get; set; } }
            private ObjectDrag? _drag;

            private void BeginDrag(StageObject target,Point cell)
            {
                _drag=new(target,_editor.RoomNumber,cell,_editor._doc.PositionOf(target));
                _selection=null;_selectionStart=null;
                _status="Drag to move. Release to drop; a click without moving picks its tool.";
            }
            /// <summary>Moves the dragged object by whole cells, keeping its offset from the pointer.</summary>
            private void DragTo(Point cell)
            {
                if(_drag is not {} drag||_editor.RoomNumber!=drag.Room)return;
                int x=drag.Origin.X+(cell.X-drag.Start.X)*8,y=drag.Origin.Y+(cell.Y-drag.Start.Y)*8;
                var current=_editor._doc.PositionOf(drag.Target);
                if(!drag.Moved&&cell==drag.Start)return;
                var moved=_editor._doc.Move(drag.Target,drag.Room,x,y);
                if(moved!=current){drag.Moved=true;_editor.UpdateRoomTexture(drag.Room);}
            }
            private void FinishStroke()
            {
                if (_stroke == null) return;
                string after = _editor.BuildJson(); _state.History.Record(_stroke, after);
                _dirty=_state.SavedJson!=after;
                if (_stroke != after) { _rebuild=true; ForgetIssue(); }
                _stroke=null;_painted.Clear();_worldStrokeLast=null;
            }
            private void ApplyStrokeCell(Point cell,bool erase)
            {
                if(_stroke==null||!_painted.Add((_editor.RoomNumber,cell)))return;
                if(_mode==2&&_painted.Count==1)Fill(cell,erase);
                else if(_mode!=2)Paint(cell,erase);
            }
            /// <summary>Selects the tool and settings of the object drawn under <paramref name="cell"/>.</summary>
            private void PickObject(Point cell)
            {
                var doc=_editor._doc;
                switch(doc.ObjectAt(_editor.RoomNumber,cell.X,cell.Y))
                {
                    case {Kind:StageObjectKind.Enemy} enemy:
                        var coffin=doc.Coffins[enemy.Index];_category=2;ChooseTool(EditorTool.Enemy,(int)coffin.Kind-1);_enemyLevel=coffin.Level;break;
                    case {Kind:StageObjectKind.Item} item:
                        _category=3;ChooseTool(EditorTool.Item,(int)doc.Items[item.Index].Kind-1);break;
                    case {Kind:StageObjectKind.Mechanism} found:
                        var mechanism=doc.Mechanisms[found.Index];
                        _category=4;_mechanismHeight=Math.Max(1,mechanism.HeightCells);
                        ChooseTool(EditorTool.Mechanism,(int)(mechanism.Kind switch
                        {
                            MechanismKind.RotatingDoor=>mechanism.InitialPhase==3?MechanismPreset.DoorRightLeft:MechanismPreset.DoorLeftRight,
                            MechanismKind.Unknown2=>mechanism.Direction==1?MechanismPreset.TrapRightLeft:MechanismPreset.TrapLeftRight,
                            MechanismKind.FallingWall=>MechanismPreset.FallingWall,
                            MechanismKind.Unknown4=>MechanismPreset.FloorTrap,
                            _=>MechanismPreset.PushBlock,
                        }));break;
                    case {Kind:StageObjectKind.SoulStone}:_category=1;ChooseTool(EditorTool.SoulStone);break;
                    case {Kind:StageObjectKind.PlayerStart}:_category=1;ChooseTool(EditorTool.Player);break;
                    case {Kind:StageObjectKind.ExitDoor}:_category=1;ChooseTool(EditorTool.ExitDoor);break;
                    default:_category=0;ChooseTool(_editor.Cells[cell.Y*32+cell.X] switch{TerrainKind.Soft=>EditorTool.Soft,TerrainKind.Ladder=>EditorTool.Ladder,_=>EditorTool.Wall});break;
                }
                _mode=0;
            }
            /// <summary>Activates <paramref name="tool"/> (null = eraser) with an optional subtype, in Brush mode.</summary>
            private void ChooseTool(EditorTool? tool,int sub=-1)
            {
                _editor._isEraser=tool==null;
                if(tool is {} chosen){_editor._tool=chosen;if(sub>=0)_editor._sub[chosen]=sub;}
                _mode=1;_rebuild=true;
            }
            private string ToolName()
            {
                if(_editor._isEraser)return "Eraser";
                var tool=_editor._tool;
                var option=Options().FirstOrDefault(o=>o.Tool==tool&&(o.Sub<0||o.Sub==_editor._sub[tool]));
                return option.Name??tool switch{EditorTool.SoulStone=>"Soul stone",EditorTool.ExitDoor=>"Exit door",_=>tool.ToString()};
            }
            private static TerrainKind TerrainFor(EditorTool tool)=>tool switch
            {
                EditorTool.Soft=>TerrainKind.Soft,
                EditorTool.Ladder=>TerrainKind.Ladder,
                _=>TerrainKind.Wall,
            };
            private static bool IsTerrain(EditorTool tool)=>tool is EditorTool.Soft or EditorTool.Wall or EditorTool.Ladder;
            private void Paint(Point cell, bool erase)
            {
                var doc=_editor._doc;int room=_editor.RoomNumber;
                if (erase)
                {
                    for(int y=cell.Y;y<Math.Min(24,cell.Y+_brush);y++) for(int x=cell.X;x<Math.Min(32,cell.X+_brush);x++) doc.Erase(room,x,y);
                }
                else if (IsTerrain(_editor._tool))
                    doc.PaintTerrain(room,cell.X,cell.Y,_editor._tool==EditorTool.Ladder?2:_brush,_brush,TerrainFor(_editor._tool));
                else switch (_editor._tool)
                {
                    case EditorTool.Player: doc.PlacePlayer(room,cell.X,cell.Y);break;
                    case EditorTool.ExitDoor: doc.PlaceExitDoor(room,cell.X,cell.Y);break;
                    case EditorTool.SoulStone:
                        if(!doc.PlaceSoulStone(room,cell.X,cell.Y)){_status=$"A level can contain at most {LevelValidator.MaximumSoulStones} soul stones.";return;}
                        break;
                    case EditorTool.Item: doc.PlaceItem(room,cell.X,cell.Y,(ItemKind)(_editor._sub[EditorTool.Item]+1));break;
                    case EditorTool.Enemy:
                        doc.PlaceEnemy(room,cell.X,cell.Y,new[]{EnemyKind.Mummy,EnemyKind.GoldMummy,EnemyKind.Guard,EnemyKind.Rock}[_editor._sub[EditorTool.Enemy]],_enemyLevel);break;
                    case EditorTool.Mechanism: doc.PlaceMechanism(room,cell.X,cell.Y,(MechanismPreset)_editor._sub[EditorTool.Mechanism],_mechanismHeight);break;
                }
                _editor.UpdateRoomTexture(room);
                _status = $"Room {room:00}  /  Cell {cell.X},{cell.Y}  /  Drag to paint, right-click to erase";
            }
            private void Fill(Point cell, bool erase)
            {
                if (!erase && !IsTerrain(_editor._tool)) { _status="Fill is available for terrain. Choose a terrain tile.";_rebuild=true;return; }
                if(!_editor._doc.Fill(_editor.RoomNumber,cell.X,cell.Y,erase?TerrainKind.Empty:TerrainFor(_editor._tool)))return;
                _editor.UpdateRoomTexture(_editor.RoomNumber);_status="Filled connected terrain.";
            }
            private void CopySelection()
            {
                FinishStroke();if(_selection is not {} selection)return;
                _clipboard=new(_editor.BuildJson(),_editor.RoomNumber,selection);_status="Selection copied. Point to a destination and press Ctrl+V.";_rebuild=true;
            }
            private void Paste()
            {
                if(_clipboard is not {} clip)return;
                var cells=clip.Cells;
                _editor._doc.Paste(StageLoader.Parse(clip.Json),clip.Room,cells.X,cells.Y,cells.Width,cells.Height,_editor.RoomNumber,_pasteAt.X,_pasteAt.Y);
                RestoreJson(_editor.BuildJson());_status="Selection pasted.";
            }
        }
    }
}
