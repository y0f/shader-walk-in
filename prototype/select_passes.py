"""Draws the 3D shaders with several passes from metadata. Fixed before the support for buffers was written.

usage: select_passes.py <folder with the annotated .jsonl files> <output folder>

- Licence tag is one of OPEN in select.py, tagged 3d or raymarching, with a Buffer A, without a cubemap pass.
- Every input is a buffer, a texture, a cubemap, a volume or the keyboard.
- A hash of the id puts one half in pass-dev and the other in pass-blind. The first run over pass-blind counts.
- passes.json tells what every channel reads: A to D, a kind of texture, or key. The picture of a shader is that of the first pass with a camera.
"""
import glob, hashlib, json, os, sys
from select_textures import KINDS, OPEN

PASSES = ['image', 'buffer_a', 'buffer_b', 'buffer_c', 'buffer_d']


def reads(i):
    if i['ctype'] == 'buffer' and '/previz/buffer0' in i['src']:
        return 'ABCD'[int(i['src'][-5])]
    return 'key' if i['ctype'] == 'keyboard' else KINDS.get(i['ctype'])


if __name__ == '__main__':
    seen = {}
    for f in sorted(glob.glob(os.path.join(sys.argv[1], '*.jsonl'))):
        for line in open(f, encoding='utf8'):
            d = json.loads(line)
            seen[d['id']] = d
    out = {'pass-dev': {}, 'pass-blind': {}}
    for d in sorted(seen.values(), key=lambda d: d['id']):
        tags = {str(t).lower() for t in d['tags']}
        if str(d['license']) not in OPEN or not tags & {'3d', 'raymarching', 'raymarch', 'raytracing'} or not d.get('buffer_a_code') or d.get('cube_a_code'):
            continue
        passes = {p: [[i['channel'], reads(i)] for i in d.get(p + '_inputs') or []] for p in PASSES if d.get(p + '_code')}
        if any(r is None for inputs in passes.values() for _, r in inputs):
            continue
        half = 'pass-blind' if hashlib.sha256(d['id'].encode()).digest()[0] % 2 else 'pass-dev'
        folder = os.path.join(sys.argv[2], half)
        os.makedirs(folder, exist_ok=True)
        for p in passes:
            with open(os.path.join(folder, f'{d["id"]}.{p}.txt'), 'w', encoding='utf8', newline='\n') as f:
                f.write(d[p + '_code'])
        with open(os.path.join(folder, d['id'] + '.common.txt'), 'w', encoding='utf8', newline='\n') as f:
            f.write(d.get('common_code') or '')
        out[half][d['id']] = passes
    for half, c in out.items():
        json.dump(c, open(os.path.join(sys.argv[2], half, 'passes.json'), 'w'), indent=1)
        print(half, len(c))
