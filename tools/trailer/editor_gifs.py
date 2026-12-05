"""Make documentation GIFs from the scripted level editor capture.

Reads artifacts/editor-trailer/frames/editor (1920x900 PNGs) and markers.json, and writes one GIF per entry
of a GIF list JSON: {"name", "mark", "offset", "duration", "crop": [x0, y0, x1, y1], "width", "fps"}.
Frames are cropped, scaled with Lanczos to "width" and quantized to one shared palette per GIF,
so the image does not flicker between frames. Only files in --output are written.
"""
import argparse
import json
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
CAPTURE_FPS = 60


def build(entry, frames, markers, output):
    fps = int(entry.get('fps', 15))
    step = max(1, round(CAPTURE_FPS / fps))
    first = markers[entry['mark']] + round(float(entry.get('offset', 0)) * CAPTURE_FPS)
    last = first + round(float(entry['duration']) * CAPTURE_FPS)
    if last > len(frames):
        raise RuntimeError(f"GIF runs past the capture: {entry['name']}")
    x0, y0, x1, y1 = entry.get('crop', [0, 0, 1920, 900])
    width = int(entry.get('width', 720))
    height = round(width * (y1 - y0) / (x1 - x0))
    images = []
    for path in frames[first:last:step]:
        with Image.open(path) as source:
            images.append(source.convert('RGB').crop((x0, y0, x1, y1)).resize((width, height), Image.Resampling.LANCZOS))
    strip = Image.new('RGB', (width, height * 8))
    for index, image in enumerate(images[::max(1, len(images) // 8)][:8]):
        strip.paste(image, (0, index * height))
    palette = strip.quantize(colors=255, method=Image.Quantize.MEDIANCUT)
    quantized = [image.quantize(palette=palette, dither=Image.Dither.NONE) for image in images]
    target = output / f"{entry['name']}.gif"
    hold = int(entry.get('hold', 1.2) * 1000)
    durations = [round(1000 * step / CAPTURE_FPS)] * (len(quantized) - 1) + [hold]
    quantized[0].save(target, save_all=True, append_images=quantized[1:], duration=durations, loop=0,
                      optimize=True, disposal=1)
    return target, len(quantized), target.stat().st_size


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('gifs', type=Path)
    parser.add_argument('--capture', type=Path, default=ROOT / 'artifacts/editor-trailer')
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--only', help='Build only the GIF with this name.')
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    markers = {m['mark']: m['frame'] for m in json.loads((args.capture / 'markers.json').read_text(encoding='utf-8'))}
    frames = sorted((args.capture / 'frames/editor').glob('frame_*.png'))
    for entry in json.loads(args.gifs.read_text(encoding='utf-8-sig')):
        if args.only and entry['name'] != args.only:
            continue
        target, count, size = build(entry, frames, markers, args.output)
        print(f'{target.name}: {count} frames, {size / 1024:.0f} KiB')


if __name__ == '__main__':
    main()
