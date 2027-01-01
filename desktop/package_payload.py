#!/usr/bin/env python3
# OpenJamboree desktop launcher: packs a release folder (launcher/make_release.* output) into the launcher's payload.zip.
#   package_payload.py <release folder> <payload.zip>
# Unix permissions are kept, links become copies (a zip has no portable way to store them). Refuses game files and keys.
import os, sys, zipfile

BAD = ('.nsp', '.nsz', '.xci', '.xcz', '.nca', '.ncz', '.nso', '.nro', '.keys')
src, out = sys.argv[1:3]
names = []
for d, dirs, files in os.walk(src):
    dirs[:] = sorted(x for x in dirs if x != '__pycache__')
    names += [os.path.relpath(os.path.join(d, f), src).replace(os.sep, '/') for f in sorted(files)]
bad = [n for n in names if n.lower().endswith(BAD) or n.split('/')[-1] in ('main', 'main.npdm') or n.split('/')[0] in ('games', 'data')]
if bad: raise SystemExit('game files in the package: ' + ', '.join(bad))
if 'recomplauncher.json' not in names: raise SystemExit('%s is not a release folder: no recomplauncher.json' % src)
with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for n in names:
        p = os.path.join(src, n); st = os.stat(p)
        info = zipfile.ZipInfo(n, (2026, 1, 1, 0, 0, 0))   # fixed dates: the same package gives the same zip
        info.compress_type = zipfile.ZIP_DEFLATED
        info.create_system = 3
        info.external_attr = (0o100000 | (0o755 if st.st_mode & 0o100 and os.name != 'nt' else 0o644)) << 16
        with open(p, 'rb') as f: z.writestr(info, f.read())
print('%s: %d files, %.1f MB' % (out, len(names), os.path.getsize(out) / 1e6))
