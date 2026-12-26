"""sheet.py <set> [per sheet]: puts the pictures of a set on sheets, with their names."""
import glob, os, sys
from PIL import Image, ImageDraw
folder = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'out', sys.argv[1])
per = int(sys.argv[2]) if len(sys.argv) > 2 else 10
files = sorted(glob.glob(os.path.join(folder, 'shots', '*.png')))
for s in range(0, len(files), per):
    part = files[s:s + per]; w, h = Image.open(part[0]).size
    sheet = Image.new('RGB', (w * 2 + 10, (h + 16) * ((len(part) + 1) // 2)), 'white'); d = ImageDraw.Draw(sheet)
    for i, f in enumerate(part):
        x, y = i % 2 * (w + 10), i // 2 * (h + 16); sheet.paste(Image.open(f).convert('RGB'), (x, y + 14)); d.text((x + 2, y + 1), os.path.basename(f)[:-4], 'black')
    sheet.save(os.path.join(folder, f'sheet{s // per}.png'))
print(len(files), 'pictures')
