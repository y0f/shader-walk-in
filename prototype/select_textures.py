"""Draws the shaders with textures from metadata. Fixed before the conversion of textures was written.

usage: select_textures.py <folder with the annotated .jsonl files> <output folder>

- Licence tag is one of OPEN in select.py, one pass, no buffers and no sound pass.
- All inputs are textures, cubemaps or volumes.
- A hash of the id puts one half in tex-dev and the other in tex-blind. The first run over tex-blind counts.
- channels.json tells the test bench which kind of texture each input is. The converter has to find that out by itself.
"""
import glob, hashlib, json, os, sys

OPEN = {'mit', 'cc0-1.0', 'public-domain', 'unlicense', 'isc', 'wtfpl-2.0', 'apache-2.0',
        'bsd-new', 'bsd-simplified', 'cc-by-3.0', 'cc-by-4.0', 'cc-by-4.0 OR cc-by-3.0', 'cc-by-3.0 AND mit'}
MORE_PASSES = ['buffer_a_code', 'buffer_b_code', 'buffer_c_code', 'buffer_d_code', 'cube_a_code', 'sound_code']
KINDS = {'texture': '2D', 'cubemap': 'Cube', 'volume': '3D'}

if __name__ == '__main__':
    seen = {}
    for f in sorted(glob.glob(os.path.join(sys.argv[1], '*.jsonl'))):
        for line in open(f, encoding='utf8'):
            d = json.loads(line)
            seen[d['id']] = d
    channels = {'tex-dev': {}, 'tex-blind': {}}
    for d in sorted(seen.values(), key=lambda d: d['id']):
        inputs = d.get('image_inputs') or []
        if str(d['license']) not in OPEN or any(d.get(k) for k in MORE_PASSES) or not inputs or any(i['ctype'] not in KINDS for i in inputs):
            continue
        half = 'tex-blind' if hashlib.sha256(d['id'].encode()).digest()[0] % 2 else 'tex-dev'
        os.makedirs(os.path.join(sys.argv[2], half), exist_ok=True)
        with open(os.path.join(sys.argv[2], half, d['id'] + '.glsl'), 'w', encoding='utf8', newline='\n') as out:
            out.write((d.get('common_code') or '') + '\n' + d['image_code'])
        channels[half][d['id']] = {str(i['channel']): KINDS[i['ctype']] for i in inputs}
    for half, c in channels.items():
        json.dump(c, open(os.path.join(sys.argv[2], half, 'channels.json'), 'w'), indent=1)
        print(half, len(c))
