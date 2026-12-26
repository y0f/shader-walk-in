"""Draws the shader sets from metadata. Fixed before any shader code was read.

usage: select.py <folder with the annotated .jsonl files> <output folder>

Rules
- Licence tag is permissive (list below).
- Public, single pass: no buffers, no cubemap pass, no sound pass, no texture inputs.
- Tagged as raymarched or raytraced, not tagged 2d.
- At least 5 likes, so it is something a person would plausibly paste.
- One shader per author, over both sets together.
- Shaders with a mainVR function are kept apart, because they need no camera swap.
- Order is random with a fixed seed. The first 20 are the gate set, the rest the dev set.
- That left only 12 for the dev set, so it is filled up to 30 with shaders by authors
  who are not in the gate set: any number of likes, at most 3 per author.
- A shader is only replaced (by the next in the order) if its original does not draw
  or shows no 3D scene. Every replacement is written down in RESULTS.md.
"""
import collections, glob, json, os, random, re, sys

OPEN = {'mit', 'cc0-1.0', 'public-domain', 'unlicense', 'isc', 'wtfpl-2.0', 'apache-2.0',
        'bsd-new', 'bsd-simplified', 'cc-by-3.0', 'cc-by-4.0', 'cc-by-4.0 OR cc-by-3.0', 'cc-by-3.0 AND mit'}
MARCHED = re.compile(r'ray-?_? ?(march|trac|cast)|sphere ?trac', re.I)
EXTRA = ['buffer_a_code', 'buffer_b_code', 'buffer_c_code', 'buffer_d_code', 'cube_a_code', 'sound_code', 'image_inputs']

src, out = sys.argv[1], sys.argv[2]
seen = {}
for f in sorted(glob.glob(os.path.join(src, '*.jsonl'))):
    for line in open(f, encoding='utf8'):
        d = json.loads(line)
        seen[d['id']] = d
pool = [d for d in seen.values() if str(d['license']) in OPEN and not any(d.get(k) for k in EXTRA)]
flat = lambda d: any(t.lower() == '2d' for t in d['tags'])
marched = [d for d in pool if any(MARCHED.search(t) for t in d['tags']) and not flat(d) and (d['likes'] or 0) >= 5]
is_vr = lambda d: re.search(r'\bvoid\s+mainVR\s*\(', d['image_code'])
vr = sorted((d for d in pool if is_vr(d)), key=lambda d: d['id'])
order = sorted((d for d in marched if not is_vr(d)), key=lambda d: d['id'])
random.Random(20261226).shuffle(order)
authors, one = set(), []
for d in order:
    if d['author'] not in authors:
        authors.add(d['author']); one.append(d)
print(len(seen), 'shaders;', len(pool), 'open and single pass;', len(marched), 'marched;', len(one), 'authors;', len(vr), 'with mainVR')
gate, dev = one[:20], one[20:50]
taken, count = {d['id'] for d in one}, collections.Counter(d['author'] for d in dev)
more = sorted((d for d in pool if any(MARCHED.search(t) for t in d['tags']) and not flat(d) and not is_vr(d)
               and d['id'] not in taken and d['author'] not in {g['author'] for g in gate}), key=lambda d: d['id'])
random.Random(20261226).shuffle(more)
for d in more:
    if len(dev) < 30 and count[d['author']] < 3:
        count[d['author']] += 1; dev.append(d)
sets = {'gate': gate, 'dev': dev, 'vr': vr}
index = []
for name, items in sets.items():
    os.makedirs(os.path.join(out, name), exist_ok=True)
    for d in items:
        code = (d.get('common_code') or '') + '\n' + d['image_code']
        open(os.path.join(out, name, d['id'] + '.glsl'), 'w', encoding='utf8', newline='\n').write(code)
        index.append({k: d[k] for k in ('id', 'name', 'author', 'license', 'likes', 'tags')} | {'set': name})
json.dump(index, open(os.path.join(out, 'index.json'), 'w'), indent=1)
print(collections.Counter(i['set'] for i in index))
for i in index:
    if i['set'] in ('gate', 'vr'): print(i['set'], i['id'], i['license'], i['likes'], i['name'], '|', i['author'])
