#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using KingsValley.Engine.Navigation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace KingsValley.Engine.Diagnostics;

/// <summary>
/// Scripted editor demonstration for trailers and documentation: <c>KINGSVALLEY_EDITOR_DEMO=&lt;script.json&gt;</c>
/// replaces the editor's mouse and keyboard with a timeline of moves, clicks, drags and key presses, and draws the
/// project's own cursor so that frame captures show it. Targets are named (<c>button:From Game...</c>,
/// <c>cell:12,5</c>), so the script survives layout changes. While a demo runs, the game advances exactly 1/60 s
/// per frame, which makes a capture reproducible however long each frame takes to save.
/// </summary>
/// <remarks>
/// Steps, run in order (one JSON object each):
/// <c>{"mark":"name"}</c> records the capture frame in <c>KINGSVALLEY_EDITOR_DEMO_MARKERS</c>;
/// <c>{"wait":frames}</c>; <c>{"move":"target","frames":n}</c> glides the cursor;
/// <c>{"click":"target"}</c> moves there (optional <c>frames</c>) and clicks; with <c>"optional":true</c> a target
/// that does not appear (a confirmation dialog that was not needed) is skipped;
/// <c>{"drag":"from","to":"target","frames":n}</c> holds the left button along the way (paints or moves objects);
/// <c>{"rdrag":...}</c> is the same with the right button; <c>{"key":"F7"}</c> or <c>{"keys":["LeftControl","Z"]}</c>;
/// <c>{"wheel":-120}</c>; <c>{"returnFromTest":true}</c> leaves a play-test as Esc does;
/// <c>{"hideCursor":true}</c> / <c>{"showCursor":true}</c>; <c>{"end":true}</c> closes the game.
/// </remarks>
public static class EditorDemo
{
    private sealed record Step(JsonElement Json)
    {
        public string? Text(string name) => Json.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        public int Int(string name, int fallback) => Json.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : fallback;
        public bool Has(string name) => Json.TryGetProperty(name, out _);
    }

    private static readonly string? ScriptPath = Environment.GetEnvironmentVariable("KINGSVALLEY_EDITOR_DEMO");
    private static List<Step>? _steps;
    private static int _index, _stepFrame;
    private static Vector2 _cursor = new(960, 450), _from;
    private static Vector2? _to;
    private static bool _left, _right, _cursorVisible = true;
    private static int _wheel;
    private static Keys[] _keys = Array.Empty<Keys>();
    private static readonly List<object> Markers = new();
    private static Texture2D? _cursorTexture;
    private static SpriteBatch? _spriteBatch;

    /// <summary>True when a demo script is configured.</summary>
    public static bool Active => !string.IsNullOrWhiteSpace(ScriptPath);

    /// <summary>True once the last step has run and the game should close.</summary>
    public static bool Finished { get; private set; }

    /// <summary>Resolves a named target to back-buffer pixels; set by the editor workspace while it is open.</summary>
    public static Func<string, Point?>? Resolver { get; set; }

    /// <summary>The capture frame the next marker refers to; supplied by the game's frame capture.</summary>
    public static Func<int>? CaptureFrame { get; set; }

    /// <summary>The synthetic mouse, in back-buffer pixels.</summary>
    public static MouseState Mouse => new((int)MathF.Round(_cursor.X), (int)MathF.Round(_cursor.Y), _wheel,
        _left ? ButtonState.Pressed : ButtonState.Released, ButtonState.Released,
        _right ? ButtonState.Pressed : ButtonState.Released, ButtonState.Released, ButtonState.Released);

    /// <summary>The synthetic keyboard.</summary>
    public static KeyboardState Keyboard => new(_keys);

    /// <summary>Advances the script by one frame; called once per game update.</summary>
    public static void Tick()
    {
        if (!Active || Finished) return;
        _steps ??= Load(ScriptPath!);
        _keys = Array.Empty<Keys>();
        // Instant steps run back to back; a step that takes time ends the frame.
        for (int guard = 0; guard < 64 && _index < _steps.Count; guard++)
        {
            if (_stepFrame == 0 && _phase == 0 && _to == null && _waited == 0 && !_announced)
            {
                _announced = true;
                Console.WriteLine($"[EditorDemo] frame {CaptureFrame?.Invoke() ?? 0} step {_index}: {_steps[_index].Json.GetRawText()}");
            }
            if (!Run(_steps[_index])) return;
            _announced = false;
            _index++; _stepFrame = 0; _to = null; _phase = 0; _waited = 0; _optional = _skipped = false;
        }
        if (_index >= _steps.Count) Finish();
    }

    private static List<Step> Load(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var steps = new List<Step>();
        foreach (var element in document.RootElement.EnumerateArray()) steps.Add(new Step(element.Clone()));
        Console.WriteLine($"[EditorDemo] {steps.Count} steps from {path}");
        return steps;
    }

    /// <summary>Runs one frame of a step; true when the step is complete.</summary>
    private static bool Run(Step step)
    {
        if (step.Text("mark") is { } mark)
        {
            Markers.Add(new { mark, frame = CaptureFrame?.Invoke() ?? 0 });
            WriteMarkers();
            return true;
        }
        if (step.Has("wait")) return ++_stepFrame >= step.Int("wait", 1);
        if (step.Has("hideCursor")) { _cursorVisible = false; return true; }
        if (step.Has("showCursor")) { _cursorVisible = true; return true; }
        if (step.Has("end")) { Finish(); return true; }
        if (step.Has("returnFromTest"))
        {
            if (GameNavigation.StageOverride == null) return true;
            GameNavigation.StageOverride = null;
            UI.SystemMenu.Close();
            GameNavigation.GoTo(GameSceneId.Editor);
            return true;
        }
        if (step.Text("key") is { } key) return Press(new[] { key }, step);
        if (step.Json.TryGetProperty("keys", out var keys)) return Press(Names(keys), step);
        if (step.Has("wheel")) { if (_stepFrame++ == 0) _wheel += step.Int("wheel", -120); return _stepFrame > 1; }
        if (step.Text("move") is { } move) return Glide(move, step.Int("frames", 30));
        if (step.Text("click") is { } click)
        {
            _optional = step.Has("optional");
            if (_phase == 0)
            {
                if (!Glide(click, step.Int("frames", 24))) return false;
                if (_skipped) return true;
                _phase = 1; return false;
            }
            _left = _phase == 1 || _phase == 2;
            if (++_phase < 5) return false;
            _phase = 0; return true;
        }
        if (step.Text("drag") is { } dragFrom) return Drag(dragFrom, step.Text("to") ?? dragFrom, step.Int("frames", 45), right: false);
        if (step.Text("rdrag") is { } rdragFrom) return Drag(rdragFrom, step.Text("to") ?? rdragFrom, step.Int("frames", 45), right: true);
        throw new InvalidDataException($"Unknown editor demo step: {step.Json}");
    }

    private static string[] Names(JsonElement array)
    {
        var names = new List<string>();
        foreach (var item in array.EnumerateArray()) names.Add(item.GetString() ?? "");
        return names.ToArray();
    }

    /// <summary>Holds the keys for a few frames, so edge detection sees one press.</summary>
    private static bool Press(string[] names, Step step)
    {
        int hold = step.Int("hold", 3);
        if (_stepFrame++ < hold)
        {
            var list = new List<Keys>();
            foreach (var name in names) list.Add(Enum.Parse<Keys>(name, ignoreCase: true));
            _keys = list.ToArray();
            return false;
        }
        return _stepFrame > hold + 1;
    }

    /// <summary>
    /// Moves the cursor towards a target with an ease-in-out curve; true on arrival. A target that is not on screen
    /// yet (a dialog still opening) is retried for up to two seconds.
    /// </summary>
    private static bool Glide(string target, int frames)
    {
        if (_to == null)
        {
            var point = Resolve(target);
            if (point == null)
            {
                if (++_waited <= (_optional ? 20 : 120)) return false;
                if (_optional) { _skipped = true; return true; }
                throw new InvalidDataException($"Editor demo target not found: {target}");
            }
            _from = _cursor; _to = new Vector2(point.Value.X, point.Value.Y); _moveFrame = 0; _waited = 0;
        }
        _moveFrame++;
        float t = frames <= 0 ? 1 : Math.Min(1f, _moveFrame / (float)frames);
        _cursor = Vector2.Lerp(_from, _to.Value, t * t * (3 - 2 * t));
        return t >= 1;
    }

    private static int _moveFrame, _waited, _phase;
    private static bool _optional, _skipped, _announced;
    private static Vector2 _dragStart, _dragEnd;

    /// <summary>Glides to <paramref name="from"/>, holds the button, moves in a straight line, then releases.</summary>
    private static bool Drag(string from, string to, int frames, bool right)
    {
        const int Approach = 20, Settle = 4;
        switch (_phase)
        {
            case 0:
                if (!Glide(from, Approach)) return false;
                var end = Resolve(to) ?? throw new InvalidDataException($"Editor demo target not found: {to}");
                _dragStart = _cursor; _dragEnd = new Vector2(end.X, end.Y); _phase = 1; _stepFrame = 0;
                if (right) _right = true; else _left = true;
                return false;
            case 1:
                if (++_stepFrame < Settle) return false;
                _phase = 2; _stepFrame = 0; return false;
            case 2:
                float t = Math.Min(1f, ++_stepFrame / (float)Math.Max(1, frames));
                _cursor = Vector2.Lerp(_dragStart, _dragEnd, t);
                if (t >= 1) { _phase = 3; _stepFrame = 0; }
                return false;
            case 3:
                if (++_stepFrame < Settle) return false;
                _left = _right = false; _phase = 4; return false;
            default:
                _phase = 0; return true;
        }
    }

    private static Point? Resolve(string target)
    {
        if (target.StartsWith("px:", StringComparison.Ordinal))
        {
            var parts = target[3..].Split(',');
            return new Point(int.Parse(parts[0]), int.Parse(parts[1]));
        }
        return Resolver?.Invoke(target);
    }

    private static void Finish()
    {
        Finished = true;
        WriteMarkers();
        Console.WriteLine("[EditorDemo] finished");
    }

    private static void WriteMarkers()
    {
        string? path = Environment.GetEnvironmentVariable("KINGSVALLEY_EDITOR_DEMO_MARKERS");
        if (string.IsNullOrWhiteSpace(path)) return;
        File.WriteAllText(path, JsonSerializer.Serialize(Markers, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Draws the project's mouse cursor (tools/make_cursor.py) at the demo position, above everything.</summary>
    public static void DrawCursor(GraphicsDevice device, bool editorVisible)
    {
        if (!Active || !_cursorVisible || !editorVisible) return;
        if (_cursorTexture == null)
        {
            using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "cursor_hardware.png"));
            _cursorTexture = Texture2D.FromStream(device, stream);
            // Premultiply for BlendState.AlphaBlend, as the atlas loader does.
            var pixels = new Color[_cursorTexture.Width * _cursorTexture.Height];
            _cursorTexture.GetData(pixels);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.FromNonPremultiplied(pixels[i].ToVector4());
            _cursorTexture.SetData(pixels);
            _spriteBatch = new SpriteBatch(device);
        }
        _spriteBatch!.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
        _spriteBatch.Draw(_cursorTexture, new Vector2(MathF.Round(_cursor.X), MathF.Round(_cursor.Y)), Color.White);
        _spriteBatch.End();
    }
}
