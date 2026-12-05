"""Build the level editor trailer in FilmCraft from the scripted editor demo capture.

The capture comes from tools/trailer/editor-demo/demo.json (KINGSVALLEY_EDITOR_DEMO):
1920x900 PNG frames plus markers.json, which names the frame where each section starts.
An edit JSON cuts those sections into shots. Each shot is either footage
({"mark", "offset", "duration", ...}) or a title card on black ({"card": true, ...}).

Horizontal (1920x1080): the editor fills the top 900 rows and the titles sit in the strip below.
Vertical (1080x1920, --vertical): every footage shot names a "crop" rectangle in capture
pixels; it is cropped and scaled to fill the middle of the frame, with titles above and below.
Only files under --output are written. An existing project is never overwritten.
"""
import argparse
import json
from pathlib import Path
import subprocess
import textwrap

ROOT = Path(__file__).resolve().parents[2]
TICKS = 254016000000
FPS = 60
SOURCE = (1920, 900)
GOLD, WHITE, SOFT, BRAND = '#FFE09A', '#FFFFFF', '#E8E2D4', '#D4B866'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('edit', type=Path)
    parser.add_argument('--cli', type=Path, default=Path('C:/Program Files/ArtCraft/FilmCraft/filmcraft-cli.exe'))
    parser.add_argument('--capture', type=Path, default=ROOT / 'artifacts/editor-trailer')
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--music', type=Path, help='Mixed soundtrack (WAV) placed on A1.')
    parser.add_argument('--vertical', action='store_true')
    parser.add_argument('--export', action='store_true')
    args = parser.parse_args()

    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    project = output / 'editor-trailer.fcproj'
    if project.exists():
        raise RuntimeError(f'Preserve the existing edit: choose another --output directory: {project}')
    edit = json.loads(args.edit.read_text(encoding='utf-8-sig'))
    shots = edit['shots']
    markers = {m['mark']: m['frame'] for m in json.loads((args.capture / 'markers.json').read_text(encoding='utf-8'))}
    frames = sorted((args.capture / 'frames/editor').glob('frame_*.png'))
    if not frames:
        raise RuntimeError('No captured editor frames: run the editor demo capture first.')
    log = []

    def command(identifier, params):
        invocation = [str(args.cli), '--project', str(project), '--save', 'exec', identifier, json.dumps(params)]
        result = subprocess.run(invocation, capture_output=True, text=True)
        log.append({'id': identifier, 'params': params, 'stdout': result.stdout, 'stderr': result.stderr})
        (output / 'commands.json').write_text(json.dumps(log, indent=2), encoding='utf-8')
        if result.returncode:
            raise RuntimeError(f'{identifier}: {result.stderr or result.stdout}')
        return json.loads(result.stdout)

    width, height = (1080, 1920) if args.vertical else (1920, 1080)
    subprocess.run([str(args.cli), '--save-as', str(project), 'exec', 'file.newSequence',
                    json.dumps({'name': "King's Valley II - Level Editor", 'width': width, 'height': height,
                                'fps': FPS, 'video': 6, 'audio': 2})], check=True)

    item = command('file.importImageSequence', {'path': str(frames[0])})['items'][0]
    # The image sequence decoder reads 30000/1001; speed maps each captured frame back to one 60 fps frame.
    rate = json.loads(subprocess.check_output([str(args.cli), 'probe', str(frames[0]), '--image-sequence'],
                                              text=True))['video']['frame_rate']
    speed = FPS * rate['den'] / rate['num']

    def ticks(seconds):
        return round(seconds * TICKS)

    def text(content, position, size, color, track, at, duration, box=None, bold=True, tracking=10, animate=False):
        params = {'text': content, 'position': position, 'size': size, 'font': 'Segoe UI',
                  'seconds': duration, 'track': track, 'time': ticks(at)}
        if bold:
            params['fontStyle'] = 'Bold'
        if box:
            params['box'] = box
        clip = command('graphics.newText', params)['clip']
        command('graphics.set', {'clip': clip, 'layer': 0, 'props': {
            'fill_color': color, 'shadow': True, 'tracking': tracking, 'size': size,
            'font_style': 'Bold' if bold else 'Regular'}})
        if animate:
            x, y = position
            for moment, scale, offset, opacity in [(0, 112, 30, 0), (.14, 102, -4, 100), (.32, 100, 0, 100),
                                                   (duration - .3, 100, 0, 100), (duration - .04, 100, 0, 0)]:
                command('graphics.set', {'clip': clip, 'layer': 0, 'time': ticks(at + moment), 'keyframe': True,
                                         'props': {'scale': scale, 'position': [x, y + offset], 'opacity': opacity}})
        return clip

    def wrap(value, columns):
        return '\n'.join(line for part in value.split('\n') for line in textwrap.wrap(part, columns))

    at = 0.0
    for shot in shots:
        duration = float(shot['duration'])
        if not shot.get('card'):
            first = markers[shot['mark']] + round(float(shot.get('offset', 0)) * FPS)
            if first + round(duration * FPS) > len(frames):
                raise RuntimeError(f'Shot runs past the capture: {shot}')
            clip = command('timeline.place', {'item': item, 'track': 'V1', 'seconds': at,
                                              'sourceIn': {'seconds': first / FPS * speed},
                                              'duration': {'seconds': duration * speed}, 'audio': False})['clips'][0]
            command('clip.speedDuration', {'clips': [clip], 'speed': 100 * speed, 'reverse': False,
                                           'ripple': False, 'interpolation': 'frameSampling'})
            place(command, clip, shot, at, duration, args.vertical, ticks)
        kicker, title, subtitle = shot.get('kicker', ''), shot.get('title', ''), shot.get('subtitle', '')
        if shot.get('card'):
            if args.vertical:
                text(wrap(kicker.upper(), 34), [70, 700], 30, WHITE, 3, at, duration, box=[940, 120], tracking=40)
                text(wrap(title.upper(), 16), [70, 800], 92, GOLD, 2, at, duration, box=[940, 420], animate=True)
                text(wrap(subtitle, 40), [70, 1240], 34, SOFT, 4, at, duration, box=[940, 300], bold=False, tracking=0)
            else:
                text(kicker.upper(), [160, 360], 30, WHITE, 3, at, duration, tracking=40)
                text(wrap(title.upper(), 30), [160, 410], 96, GOLD, 2, at, duration, box=[1600, 280], animate=True)
                text(wrap(subtitle, 80), [160, 720], 34, SOFT, 4, at, duration, box=[1600, 200], bold=False, tracking=0)
        elif args.vertical:
            text(wrap(kicker.upper(), 40), [70, 200], 30, WHITE, 3, at, duration, box=[940, 90], tracking=40)
            text(wrap(title.upper(), 20), [70, 260], 74, GOLD, 2, at, duration, box=[940, 260], animate=True)
            text(wrap(subtitle, 44), [70, 1500], 36, SOFT, 4, at, duration, box=[940, 240], bold=False, tracking=0)
        else:
            text(kicker.upper(), [85, 936], 22, WHITE, 3, at, duration, tracking=30)
            text(title.upper(), [85, 964], 46, GOLD, 2, at, duration, box=[1150, 70], animate=True)
            text(wrap(subtitle, 40), [1290, 936], 26, SOFT, 4, at, duration, box=[600, 100], bold=False, tracking=0)
        if not shot.get('card'):
            brand = [70, 1790] if args.vertical else [1290, 1044]
            text("KING'S VALLEY II  ·  LEVEL EDITOR", brand, 22 if not args.vertical else 26, BRAND, 5, at, duration, tracking=30)
        at += duration

    if not args.vertical:
        # A black strip under the titles keeps zoomed footage out of the text area.
        strip = command('graphics.newRectangle', {'position': [960, 990], 'size': [1920, 180], 'seconds': at,
                                                  'track': 1, 'time': 0})['clip']
        command('graphics.set', {'clip': strip, 'layer': 0, 'props': {'fill_color': '#000000', 'stroke': False}})
    if args.music:
        music = command('file.import', {'paths': [str(args.music.resolve())]})['items'][0]
        command('timeline.place', {'item': music, 'track': 'A1', 'seconds': 0, 'duration': {'seconds': at}, 'video': False})
    subprocess.run([str(args.cli), '--project', str(project), 'render', '--seconds', '6',
                    '--out', str(output / 'preview.png')], check=True)
    if args.export:
        command('file.exportMedia', {'path': str(output / 'editor-trailer.mp4'), 'format': 'h264',
                                     'width': width, 'height': height, 'fps': FPS, 'bitrateKbps': 40000,
                                     'bitrateMode': 'vbr1Pass', 'range': 'custom', 'startSeconds': 0,
                                     'endSeconds': at, 'hardwareEncoding': 'auto', 'audio': bool(args.music),
                                     'quality': 100, 'wait': True})
    print(f'Saved editable FilmCraft project: {project} ({at:.2f} s)')


def place(command, clip, shot, at, duration, vertical, ticks):
    """Frame one footage shot: full editor (horizontal) or a cropped region (vertical), with an optional slow push."""
    sx, sy = SOURCE
    if vertical:
        x0, y0, x1, y1 = shot['crop']
        command('effects.apply', {'clips': [clip], 'effect': 'crop'})
        for side, value in [('left', x0 / sx), ('top', y0 / sy), ('right', 1 - x1 / sx), ('bottom', 1 - y1 / sy)]:
            command('effects.setParam', {'clip': clip, 'effect': 'crop', 'param': side, 'value': value * 100})
        scale = min(1000 / (x1 - x0), 1120 / (y1 - y0)) * 100
        focus, target = ((x0 + x1) / 2, (y0 + y1) / 2), (540, 900)
    else:
        scale, focus, target = 100.0, (sx / 2, sy / 2), (960, 450)
        if 'focus' in shot:
            fx, fy, scale = shot['focus']
            focus, target = (fx, fy), (960, 450)
    push = float(shot.get('push', 1.0))

    def position(s):
        return [target[0] - (focus[0] - sx / 2) * s / 100, target[1] - (focus[1] - sy / 2) * s / 100]

    if push == 1.0:
        command('effects.setParam', {'clip': clip, 'effect': 'motion', 'param': 'scale', 'value': scale})
        command('effects.setParam', {'clip': clip, 'effect': 'motion', 'param': 'position', 'value': position(scale)})
        return
    for moment, s in [(0, scale), (duration, scale * push)]:
        for param, value in [('scale', s), ('position', position(s))]:
            command('effects.setParam', {'clip': clip, 'effect': 'motion', 'param': param, 'value': value,
                                         'time': ticks(at + moment), 'keyframe': True})


if __name__ == '__main__':
    main()
