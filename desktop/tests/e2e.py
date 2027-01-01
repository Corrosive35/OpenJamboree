#!/usr/bin/env python3
# OpenJamboree desktop launcher: the whole setup on a made-up game, through the real launcher.
#   e2e.py --launcher <OpenJamboree exe or AppImage> --payload <payload.zip> --fake-extract <nsp_extract stand-in> [--gcc <gcc folder to reuse>]
# The launcher installs upstream's package, gets the compiler and recompiles a one-function program with upstream's own
# prepare.py, so an upstream change that breaks the launcher fails here before a release. No Nintendo data is used and
# the built game is never started. Needs internet the first time (the compiler), unless --gcc is given.
import argparse, hashlib, os, re, shutil, subprocess, sys, tempfile, time, zipfile

ap = argparse.ArgumentParser()
for o in ('--launcher', '--payload', '--fake-extract'): ap.add_argument(o, required=True)
ap.add_argument('--gcc', help='an installed gcc/ folder, copied instead of downloading')
ap.add_argument('--keep-gcc', help='copy the gcc/ folder here afterwards (CI cache)')
a = ap.parse_args()
WIN = os.name == 'nt'
GAME = 'SuperMarioPartyJamboree'
work = tempfile.mkdtemp(prefix='oj e2e é ')   # a space and an accent, like many user folders
install = os.path.join(work, 'jeu installé')
launcher = os.path.abspath(a.launcher)
if not WIN: os.environ['APPIMAGE_EXTRACT_AND_RUN'] = '1'   # CI machines and containers have no FUSE


def check(ok, what):
    print(('ok    ' if ok else 'FAIL  ') + what, flush=True)
    if not ok: raise SystemExit(1)


def payload(name, edit=None):
    """the real package with the extractor replaced and the made-up game's hash accepted"""
    out = os.path.join(work, name)
    tool = 'tools/nsp_extract.exe' if WIN else 'tools/nsp_extract/out/nsp_extract'
    with zipfile.ZipFile(a.payload) as src, zipfile.ZipFile(out, 'w', zipfile.ZIP_STORED) as dst:
        for i in src.infolist():
            data = src.read(i)
            if i.filename == tool:
                with open(a.fake_extract, 'rb') as f: data = f.read()
            if i.filename == 'launcher/prepare.py':
                text, n = re.subn(r'(?m)^KNOWN_MAIN = \{', "KNOWN_MAIN = {\n    '%s': 'fixture'," % main_sha, data.decode('utf-8'))
                check(n == 1, 'prepare.py still has its KNOWN_MAIN table')
                data = text.encode('utf-8')
            if edit: data = edit(i.filename, data)
            i.compress_type = zipfile.ZIP_STORED
            if data is not None: dst.writestr(i, data)
    return out


def setup(zip_path, expect=0):
    args = [launcher, '--setup', '--payload', zip_path, '--config-dir', os.path.join(work, 'config'), '--install-dir', install]
    for i, f in inputs.items(): args += ['--input', '%s=%s' % (i, f)]
    t = time.time()
    p = subprocess.run(args, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=1500)
    text = p.stdout.decode('utf-8', 'replace')
    if p.returncode != expect: print(text[-6000:])
    check(p.returncode == expect, 'setup exits %d (%.0f s)' % (expect, time.time() - t))
    return text


def read(*p):
    with open(os.path.join(install, *p), 'rb') as f: return f.read()


try:
    inputs = {k: os.path.join(work, n) for k, n in (('game', 'base é.nsp'), ('update', 'update.nsp'), ('keys', 'prod.keys'))}
    for f in inputs.values():
        with open(f, 'wb') as h: h.write(b'not a real dump')
    probe = os.path.join(work, 'probe')
    subprocess.run([os.path.abspath(a.fake_extract), 'k', 'b', 'u', probe], check=True, stdout=subprocess.DEVNULL)
    with open(os.path.join(probe, 'exefs', 'main'), 'rb') as f: main_sha = hashlib.sha256(f.read()).hexdigest()
    first = payload('first.zip')
    if a.gcc and os.path.isdir(a.gcc): shutil.copytree(a.gcc, os.path.join(install, 'gcc'), symlinks=True)

    log = setup(first)
    exe, code = GAME + ('.exe' if WIN else ''), GAME + ('_code.dll' if WIN else '_code.so')
    check(os.path.getsize(os.path.join(install, 'games', exe)) > 1 << 20, 'the game program is there')
    check(read('games', code)[:2] == (b'MZ' if WIN else b'\x7fE'), 'the recompiled code is there')
    check('progress 1.00' in log, 'progress reaches 100%')
    if not WIN: check('the one built for this release' in log, 'the AppImage used its built runtime')
    if a.keep_gcc: shutil.copytree(os.path.join(install, 'gcc'), a.keep_gcc, symlinks=True, dirs_exist_ok=True)

    # an update: a file went away, the runtime changed, the release number moved. Saves and settings stay
    save = os.path.join('games', GAME + '_data', 'save', 'user', 'slot')
    os.makedirs(os.path.dirname(os.path.join(install, save)), exist_ok=True)
    with open(os.path.join(install, save), 'wb') as f: f.write(b'my save')
    with open(os.path.join(install, 'games', GAME + '.ini'), 'a') as f: f.write('\n[LAN]\nnickname=Test\n')

    def newer(release, bump):
        def edit(name, data):
            if name == 'REGRESSION.md': return None
            if name == 'recomplauncher.json': return re.sub(rb'release-[^"]*?\.txt', b'release-%s.txt' % release, re.sub(rb'--release=[^"]*', b'--release=' + release, data))
            if name == 'launcher/prepare.py': return re.sub(rb'(?m)^BUILD_VERSION = (\d+)', lambda m: b'BUILD_VERSION = %d' % (int(m[1]) + bump), data)
            return data
        return edit

    def update(zip_path):
        # same launcher version, so the package is only replaced because this says it isn't installed
        os.remove(os.path.join(install, '.openjamboree-launcher', 'package.txt'))
        return setup(zip_path)
    second = payload('second.zip', newer(b'9.9.9', 1))
    log = update(second)
    check(os.path.isfile(os.path.join(install, 'games', 'release-9.9.9.txt')), 'the update rebuilt the game')
    check(not os.path.exists(os.path.join(install, 'REGRESSION.md')), 'a file dropped from the package is gone')
    check(read(save) == b'my save', 'the save is untouched')
    check(b'nickname=Test' in read('games', GAME + '.ini'), 'the settings are untouched')
    log = setup(second)
    check('Already built' in log and 'compiled' not in log, 'nothing is rebuilt when nothing changed')

    # the next update without the .nsp files and prod.keys: built from the game data the first setup unpacked
    for f in inputs.values(): os.remove(f)
    third = payload('third.zip', newer(b'10.0.0', 2))
    log = update(third)
    check('the game data of the last setup' in log and 'Recompiling the game code' in log, 'the update used the installed game data')
    check(os.path.isfile(os.path.join(install, 'games', 'release-10.0.0.txt')), 'the update without the files rebuilt the game')
    check(read(save) == b'my save' and b'nickname=Test' in read('games', GAME + '.ini'), 'the save and the settings are untouched')
    # the same, stopped halfway: prepare.py has dropped its record of the build
    for f in ('openjamboree_build.json', 'release-10.0.0.txt'): os.remove(os.path.join(install, 'games', f))
    setup(third)
    check(os.path.isfile(os.path.join(install, 'games', 'release-10.0.0.txt')), 'an interrupted update without the files can be finished')
    # damaged data is never built from: the files are asked for, and repair it
    part = os.path.join(install, 'data', 'dump', 'romfs', 'boot.nbinit')
    os.remove(part)
    log = setup(third, expect=1)
    check("error: The installed game data can't be reused" in log and 'To report this' not in log, 'damaged game data asks for the files')
    for f in inputs.values():
        with open(f, 'wb') as h: h.write(b'not a real dump, picked again')
    setup(third)
    check(os.path.isfile(part), 'picking the files again repairs the game data')

    # the wrong file: refused in seconds, with prepare.py's own reason as the message
    shutil.rmtree(os.path.join(install, 'games'))
    inputs['game'], inputs['update'] = inputs['update'], inputs['game']
    log = setup(third, expect=1)
    check('error: The base game and the update are swapped' in log, 'swapped files are explained')
    print('all good')
finally:
    shutil.rmtree(work, ignore_errors=True)
