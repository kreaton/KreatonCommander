# Grabs one frame per listed beat from a rendered preview and puts them on contact sheets, to review a render.
# Usage: python scripts/frames.py <video.mp4> <out dir> <beat> [<beat> ...]
import json, os, subprocess, sys
from PIL import Image
video, out, beats = sys.argv[1], sys.argv[2], [float(x) for x in sys.argv[3:]]
beat = json.load(open(os.path.join(os.path.dirname(__file__), '..', 'src', 'beat.json')))
os.makedirs(out, exist_ok=True)
files = []
for i, n in enumerate(beats):
    t = beat['firstBeat'] + n * 60 / beat['bpm']
    f = os.path.join(out, f'f{i:02d}.png')
    subprocess.run(f'npx remotion ffmpeg -y -loglevel error -ss {t:.2f} -i "{video}" -frames:v 1 "{f}"', shell=True, check=True)
    files.append(f)
per = 6
for k in range(0, len(files), per):
    ims = [Image.open(f) for f in files[k:k + per]]
    w, h = ims[0].size
    cols = 2 if w > h else 3
    rows = (len(ims) + cols - 1) // cols
    c = Image.new('RGB', (cols * w + (cols - 1) * 10, rows * h + (rows - 1) * 10), (128, 128, 128))
    for i, im in enumerate(ims):
        c.paste(im, ((i % cols) * (w + 10), (i // cols) * (h + 10)))
    c.save(os.path.join(out, f'sheet{k // per}.png'))
print(len(files), 'frames')
