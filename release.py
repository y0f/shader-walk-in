"""python release.py: writes the zip of the package to out/ and lists it in index.json, the listing that the Creator Companion reads."""
import hashlib, json, pathlib, zipfile

root = pathlib.Path(__file__).parent
name = 'io.github.y0f.shader-walk-in'
folder = root / 'Packages' / name
package = json.loads((folder / 'package.json').read_text(encoding='utf8'))
version = package['version']
file = root / 'out' / f'{name}-{version}.zip'
if not package['url'].endswith(f'/v{version}/{file.name}'):
    raise SystemExit(f'the url in package.json does not belong to version {version}')

file.parent.mkdir(exist_ok=True)
with zipfile.ZipFile(file, 'w', zipfile.ZIP_DEFLATED) as z:
    for f in sorted(folder.rglob('*')) + [root / 'LICENSE']:
        if f.is_dir():
            continue
        entry = zipfile.ZipInfo((f.relative_to(folder) if folder in f.parents else pathlib.Path('LICENSE.md')).as_posix())
        entry.compress_type = zipfile.ZIP_DEFLATED
        data = f.read_bytes()
        z.writestr(entry, data if f.suffix == '.png' else data.replace(b'\r\n', b'\n'))

listing = root / 'index.json'
index = json.loads(listing.read_text(encoding='utf8')) if listing.exists() else {
    'name': 'shader walk-in', 'id': 'io.github.y0f.vpm', 'author': 'y0f',
    'url': 'https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json', 'packages': {}}
package['zipSHA256'] = hashlib.sha256(file.read_bytes()).hexdigest()
index['packages'].setdefault(name, {'versions': {}})['versions'][version] = package
listing.write_text(json.dumps(index, indent=2) + '\n', encoding='utf8', newline='\n')
print(file, package['zipSHA256'])
