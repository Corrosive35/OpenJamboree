#!/usr/bin/env python3
# OpenJamboree desktop launcher: runs the package's launcher/prepare.py with a few of its steps changed.
#   prepare_launcher.py <install folder> [--installed-data] <launcher/prepare.py's own arguments>
# The launcher carries this file and uses it in two cases; otherwise it runs prepare.py itself.
#
# --installed-data: the player no longer has the .nsp files and prod.keys. prepare.py asks for them on every update, but
# the first setup unpacked the whole game into data/dump, where the built game still reads it, and that is all a rebuild
# needs. reuse_installed_data below answers prepare.py's questions about the files from there.
#
# In the AppImage, always: a Steam Deck or a fresh desktop has no compiler and no X11/OpenGL headers, and setup.py then
# asks the player to install them:
#   setup.py --deps-only             gets the GCC the project already pins (tool/get_deps.py, conda-forge) into gcc/,
#                                    through get_gcc below so the install folder may have spaces in its name
#   switchrecomp.py --build-runtime  skipped: the package carries bin/runtime_linux_x11, built by desktop/build_appimage.sh
# The game's code still goes through prepare.py and is compiled here, from the player's own dump.
# desktop/tests/e2e.py runs all of this on a made-up game for every release, so a change upstream shows there first.
import json, os, re, sys

INSTALL = os.path.abspath(sys.argv[1])
RUNTIME = os.path.join(INSTALL, 'bin', 'runtime_linux_x11')
CC = os.path.join(INSTALL, 'gcc', 'bin', 'x86_64-conda-linux-gnu-gcc')

# the bundled Python looks for certificates where Debian and Arch keep them; Fedora and openSUSE have them elsewhere
for bundle in ('/etc/ssl/certs/ca-certificates.crt', '/etc/pki/tls/certs/ca-bundle.crt', '/etc/ssl/ca-bundle.pem', '/etc/ssl/cert.pem'):
    if 'SSL_CERT_FILE' not in os.environ and os.path.isfile(bundle): os.environ['SSL_CERT_FILE'] = bundle


def get_gcc():
    """tool/get_deps.py gcc, for any folder name. conda's GCC links with '-rpath <its folder>/lib' from its specs file,
    where a space ends the argument unless a backslash comes first, and % starts a directive"""
    sys.path.insert(0, os.path.join(INSTALL, 'tool'))
    import get_deps
    upstream_relocate = get_deps.relocate

    def relocate(paths, prefix):
        upstream_relocate(paths, prefix)
        escaped = re.sub(r'([\s\\])', r'\\\1', prefix).replace('%', '%%')
        for p in paths:
            f = os.path.join(get_deps.DEST, p['_path'])
            if escaped == prefix or os.path.basename(f) != 'specs' or not os.path.isfile(f): continue
            with open(f, 'rb') as h: data = h.read()
            with open(f, 'wb') as h: h.write(data.replace(prefix.encode(), escaped.encode()))

    get_deps.relocate = relocate
    sys.argv = ['get_deps.py', 'gcc']
    return get_deps.main()


if sys.argv[2:] == ['--get-gcc']: sys.exit(get_gcc())

INSTALLED_DATA = sys.argv[2:3] == ['--installed-data']
sys.path.insert(0, os.path.join(INSTALL, 'launcher'))
sys.argv = [os.path.join(INSTALL, 'launcher', 'prepare.py')] + sys.argv[3 if INSTALLED_DATA else 2:]
import prepare

upstream_run, upstream_run_logged = prepare.run, prepare.run_logged


def reuse_installed_data():
    import dump_state
    dump = os.path.join(next((a[len('--data='):] for a in sys.argv if a.startswith('--data=')), os.path.join(INSTALL, 'data')), 'dump')
    # what the last finished setup wrote about the data: the launcher's copy, since prepare.py drops its own during a rebuild
    record = {}
    for f in (os.path.join(INSTALL, '.openjamboree-launcher', 'game-data.json'), os.path.join(INSTALL, 'games', 'openjamboree_build.json')):
        try:
            with open(f) as h: record = json.load(h)
            break
        except (OSError, ValueError): pass

    def problem():
        why = dump_state.problem(dump, prepare.TITLE, for_build=True)
        if why: return why
        main = prepare.sha256(os.path.join(dump, 'exefs', 'main'))
        if main != record.get('main_sha256'): return 'exefs/main is not the one that was set up'
        if main not in prepare.KNOWN_MAIN: return 'this release needs another version of the game'

    def refuse(why):
        print('installed game data: %s' % why)
        print("The installed game data can't be reused. Pick your .nsp files and prod.keys again.", flush=True)   # Strings.cs, GameSetup.cs
        raise SystemExit(1)

    def run_logged(args, on_line=None):
        if args[0] != 'installed data': return upstream_run_logged(args, on_line)
        # "unpacking" into data/dump is already done; anywhere else, prepare.py found the data damaged and wants a fresh copy
        why = problem() if os.path.normcase(os.path.abspath(args[-1])) == os.path.normcase(os.path.abspath(dump)) else 'damaged'
        if why: refuse(why)
        return 0

    why = problem()
    if why: refuse(why)
    prepare.nsp_extract = lambda: 'installed data'
    prepare.check_inputs = lambda *a: print('copy checked: the game data of the last setup (exefs/main %s)' % record['main_sha256'][:16], flush=True)
    prepare.stamp = lambda *a: record.get('inputs')   # the same files as last time, so picking them again rebuilds nothing
    prepare.run_logged = run_logged
    sys.argv += ['--%s=%s' % (k, os.path.abspath(__file__)) for k in ('keys', 'base', 'update')]   # only has to exist


def run(args, what, on_line=None):
    names = [os.path.basename(a) for a in args]
    if 'setup.py' in names:
        os.environ['SWR_OWN_GCC'] = '1'   # the same compiler for everyone, whatever the system has
        return upstream_run([prepare.PY, '-u', os.path.abspath(__file__), INSTALL, '--get-gcc'], what)
    if '--build-runtime' in names:
        if not os.path.isfile(RUNTIME): prepare.fail('The package has no built runtime (%s).' % RUNTIME)
        print('runtime: the one built for this release', flush=True)
        return
    return upstream_run(args, what, on_line)


def main():
    if INSTALLED_DATA: reuse_installed_data()
    if 'OPENJAMBOREE_APPDIR' in os.environ:
        prepare.run = run
        prepare.setup_compiler = lambda: CC
    try: prepare.main()
    except SystemExit as e:
        if e.code: prepare.offer_issue()
        raise
    except BaseException as e:
        import traceback; traceback.print_exc(); sys.stderr.flush()
        prepare.LAST_ERROR = prepare.LAST_ERROR or '%s: %s' % (type(e).__name__, e)
        prepare.offer_issue()
        raise SystemExit(1)


if __name__ == '__main__': main()
