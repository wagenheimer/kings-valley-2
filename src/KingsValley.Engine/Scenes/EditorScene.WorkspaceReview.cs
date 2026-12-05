#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using KingsValley.Core.Stages;
using Microsoft.Xna.Framework;

namespace KingsValley.Engine.Scenes;

public partial class EditorScene
{
    private sealed partial class EditorRenderer
    {
        /// <summary>Level checks, the shortcut reference and room removal.</summary>
        private sealed partial class Workspace
        {
            private static readonly Color IssueColor = new(255, 86, 86);
            private int _issueIndex = -1;
            /// <summary>The problem the user jumped to: room and the cells to outline.</summary>
            private (int Room, Rectangle Cells)? _issueMarker;

            private IReadOnlyList<LevelIssue> CurrentIssues() => LevelValidator.Check(_editor.CurrentDefinition());

            /// <summary>Selects the next problem, wrapping around, and shows it in its room.</summary>
            private void NextIssue(bool restart = false)
            {
                FinishStroke();
                var issues = CurrentIssues();
                _rebuild = true; _worldDirty = true;
                if (issues.Count == 0) { _issueIndex = -1; _issueMarker = null; _status = "Check: no problems found."; return; }
                _issueIndex = restart ? 0 : (_issueIndex + 1) % issues.Count;
                var issue = issues[_issueIndex];
                int column = Math.Clamp(issue.X / 8, 0, 31), row = Math.Clamp(issue.Y / 8, 0, 23);
                _issueMarker = (issue.Room, new Rectangle(column, row, Math.Min(2, 32 - column), Math.Min(2, 24 - row)));
                SelectWorldRoom(issue.Room, center: true);
                _selection = null;
                string kind = issue.Severity == LevelIssueSeverity.Error ? "Error" : "Warning";
                _status = $"{kind} {_issueIndex + 1}/{issues.Count}, room {issue.Room:00}: {issue.Message}  (F7: next)";
            }

            /// <summary>Called when the document changes: an outlined problem may no longer exist.</summary>
            private void ForgetIssue() { _issueMarker = null; _issueIndex = -1; }

            /// <summary>Test, but stop first when the level cannot be completed.</summary>
            private void TestWithCheck()
            {
                FinishStroke();
                var errors = CurrentIssues().Where(i => i.Severity == LevelIssueSeverity.Error).ToList();
                if (errors.Count == 0) { Test(); return; }
                _message = errors[0].Message + (errors.Count > 1 ? $" (and {errors.Count - 1} more)" : "");
                _modal = "test-issues"; _rebuild = true;
            }

            private void ConfirmDeleteRoom()
            {
                FinishStroke();
                if (_editor._doc.RoomCount <= 1) { _status = "A level needs at least one room."; _rebuild = true; return; }
                _message = $"Delete room {_editor.RoomNumber:00}? Its terrain and objects are removed and the rooms after it are renumbered. Undo restores it.";
                _pending = DeleteCurrentRoom; _modal = "delete-room"; _rebuild = true;
            }

            private void DeleteCurrentRoom()
            {
                int room = _editor.RoomNumber;
                Change(() =>
                {
                    var stage = StageEditing.RemoveRoom(_editor.CurrentDefinition(), room);
                    _editor.ApplyLoadedStage(stage, _editor._doc.Number, Math.Min(room, stage.Rooms.Count));
                });
                _selection = null; _clipboard = null; _worldFitPending = true;
                if (_overview) RefreshWorldBounds();
                _status = $"Deleted room {room:00}. Undo restores it.";
            }

            /// <summary>Moves to the previous or next room by number.</summary>
            private void StepRoom(int delta)
            {
                FinishStroke();
                int count = _editor._doc.RoomCount;
                SelectWorldRoom((_editor.RoomNumber - 1 + delta + count) % count + 1, center: true);
                _selection = null; _rebuild = true;
                _status = $"Room {_editor.RoomNumber:00} of {count:00}  (PageUp / PageDown)";
            }

            private string Summary() =>
                $"{Count(_editor._doc.RoomCount, "room")} · {Count(_editor._doc.SoulStones.Count, "stone")} · {Count(_editor._doc.Coffins.Count, "foe")}";

            private static readonly (string Keys, string Action)[] Shortcuts =
            {
                ("Ctrl+N / Ctrl+O", "New / Open"),
                ("Ctrl+S / Ctrl+Shift+S", "Save / Save As"),
                ("Ctrl+Z / Ctrl+Y", "Undo / Redo"),
                ("Ctrl+C / Ctrl+V", "Copy / Paste selection"),
                ("Delete", "Erase the selection"),
                ("B / F / V / E", "Brush / Fill / Select / Eraser"),
                ("Right mouse button", "Erase while held"),
                ("G", "Grid on or off"),
                ("PageUp / PageDown", "Previous / next room"),
                ("F7", "Check level, next problem"),
                ("F5 or P", "Test; Escape or F5 returns"),
                ("Wheel / Space+drag", "Zoom / pan (full stage)"),
                ("F11", "Switch MSX1 / MSX2 graphics"),
                ("Escape", "Close dialog or leave"),
            };

            private void DrawHelp(Rectangle panel)
            {
                int x = panel.X + 24, y = panel.Y + 20, width = panel.Width - 48;
                Label("Keyboard and mouse", new(x, y, width, 34), 25, Gold);
                int column = width / 2;
                for (int i = 0; i < Shortcuts.Length; i++)
                {
                    int left = x + i / 7 * column, top = y + 52 + i % 7 * 36;
                    Label(Shortcuts[i].Keys, new(left, top, 170, 30), 15, Gold);
                    Label(Shortcuts[i].Action, new(left + 176, top, column - 186, 30), 15);
                }
                Label("Select mode: click an object to pick its tool and settings.", new(x, panel.Bottom - 75, width - 100, 35), 16, Muted);
            }

            private readonly bool _reviewProbe = Environment.GetEnvironmentVariable("KINGSVALLEY_EDITOR_REVIEW_PROBE") == "1";
            private int _reviewProbeUpdates;

            /// <summary>
            /// Integration check for Check, the Test guard, Delete room, dragging and Undo on a real template. It ends with
            /// the soul stones removed and the first problem outlined, so a screenshot shows the result; nothing is
            /// saved except the usual recovery copy.
            /// </summary>
            private void RunReviewProbe()
            {
                if (!_reviewProbe || ++_reviewProbeUpdates != 60) return;
                if (CurrentIssues().Count != 0) throw new InvalidOperationException("The review probe needs a template without problems.");
                int rooms = _editor._doc.RoomCount;
                if (rooms > 1)
                {
                    DeleteCurrentRoom();
                    if (_editor._doc.RoomCount != rooms - 1) throw new InvalidOperationException("Delete room did not remove the room.");
                    Undo();
                    if (_editor._doc.RoomCount != rooms) throw new InvalidOperationException("Undo did not restore the deleted room.");
                    Diagnostics.EditorPerformanceLog.Event("probe", "review_delete_room_pass", $"rooms={rooms}");
                }
                var start = _editor._doc.PlayerStart;
                SelectWorldRoom(start.Room);
                var grab = new Point(start.X / 8, start.Y / 8);
                if (_editor._doc.ObjectAt(start.Room, grab.X, grab.Y) is not { Kind: StageObjectKind.PlayerStart } vick)
                    throw new InvalidOperationException("The review probe could not pick up Vick.");
                _stroke = _editor.BuildJson(); BeginDrag(vick, grab); DragTo(new Point(grab.X - 2, grab.Y)); _drag = null; FinishStroke();
                if (_editor._doc.PlayerStart != start with { X = start.X - 16 }) throw new InvalidOperationException("Dragging did not move Vick two cells.");
                Undo();
                if (_editor._doc.PlayerStart != start) throw new InvalidOperationException("Undo did not return Vick.");
                Diagnostics.EditorPerformanceLog.Event("probe", "review_drag_pass", $"from={start}");
                Change(() => { foreach (int room in _editor._doc.SoulStones.Select(s => s.Room).Distinct().ToArray()) _editor.UpdateRoomTexture(room); _editor._doc.SoulStones.Clear(); });
                TestWithCheck();
                if (_modal != "test-issues") throw new InvalidOperationException("Test started a level without soul stones.");
                _modal = null;
                NextIssue(restart: true);
                if (_issueMarker == null || !_status.StartsWith("Error 1/")) throw new InvalidOperationException("Check did not locate the missing soul stones.");
                Diagnostics.EditorPerformanceLog.Event("probe", "review_check_pass", _status);
            }

            private void DrawIssueMarker(Nez.Batcher batcher)
            {
                if (_issueMarker is not { } marker || marker.Room != _editor.RoomNumber) return;
                var cells = marker.Cells;
                Outline(batcher, new Rectangle(cells.X * 8 - 1, cells.Y * 8 - 1, cells.Width * 8 + 2, cells.Height * 8 + 2), IssueColor);
            }
        }
    }
}
