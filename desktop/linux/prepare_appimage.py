#!/usr/bin/env python3
# OpenJamboree desktop launcher: the AppImage's setup step.
#   prepare_appimage.py <install folder> <launcher/prepare.py's own arguments>
#
# Runs the package's launcher/prepare.py with two of its steps changed, because a Steam Deck or a fresh desktop has
# no compiler and no X11/OpenGL headers, and setup.py then asks the player to install them:
#   setup.py --deps-only             gets the GCC the project already pins (tool/get_deps.py, conda-forge) into gcc/,
#                                    through get_gcc below so the install folder may have spaces in its name
#   switchrecomp.py --build-runtime  skipped: the package carries bin/runtime_linux_x11, built by desktop/build_appimage.sh
# The game's code still goes through prepare.py and is compiled here, from the player's own dump.
# desktop/tests/e2e.py runs all of this on a made-up game for every release, so a change upstream shows there first.
import os, re, sys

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

sys.path.insert(0, os.path.join(INSTALL, 'launcher'))
sys.argv = [os.path.join(INSTALL, 'launcher', 'prepare.py')] + sys.argv[2:]
import prepare

upstream_run = prepare.run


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
