#!/usr/bin/env python3
# OpenJamboree desktop launcher: the self-update, through the real launcher.
#   update.py --launcher <OpenJamboree exe or AppImage> --other <any other program, put in its place>
# A copy of the launcher finds a newer release on a local server, replaces itself with it and starts it. Only a packed
# launcher can show what goes wrong there: a single-file .exe reads its own parts from a path that holds another file by then.
import argparse, hashlib, http.server, json, os, shutil, subprocess, sys, tempfile, threading

ap = argparse.ArgumentParser()
for o in ('--launcher', '--other'): ap.add_argument(o, required=True)
a = ap.parse_args()
NAME = 'OpenJamboree.exe' if os.name == 'nt' else 'OpenJamboree-x86_64.AppImage'
os.environ['APPIMAGE_EXTRACT_AND_RUN'] = '1'   # CI machines have no FUSE
work = tempfile.mkdtemp(prefix='oj update é ')
launcher = os.path.join(work, NAME)
with open(a.other, 'rb') as f: new = f.read()
sent = new


class Server(http.server.BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'   # 1.0 closes right after the last byte, and on Windows that can lose the end of the file

    def do_GET(self):
        data = sent if self.path == '/file' else json.dumps([{
            'tag_name': 'launcher-v99.0.0.1', 'draft': False, 'prerelease': False, 'html_url': url, 'assets': [{
                'name': NAME, 'browser_download_url': url + 'file', 'size': len(new), 'digest': 'sha256:' + hashlib.sha256(new).hexdigest()}]}]).encode()
        self.send_response(200); self.send_header('Content-Length', str(len(data))); self.end_headers(); self.wfile.write(data)

    def log_message(self, *args): pass


def update(expect, what):
    p = subprocess.run([launcher, '--update', '--releases', url, '--config-dir', os.path.join(work, 'config'), '--install-dir', os.path.join(work, 'game')],
                       stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
    with open(launcher, 'rb') as f: replaced = f.read() == new
    ok = p.returncode == expect and replaced == (expect == 0)
    print(('ok    ' if ok else 'FAIL  ') + what, flush=True)
    if not ok: sys.exit('exit %d, file replaced: %s\n%s' % (p.returncode, replaced, p.stdout.decode('utf-8', 'replace')[-3000:]))


server = http.server.ThreadingHTTPServer(('127.0.0.1', 0), Server)
server.handle_error = lambda *args: None   # the launcher hanging up is fine
url = 'http://127.0.0.1:%d/' % server.server_port
threading.Thread(target=server.serve_forever, daemon=True).start()
try:
    shutil.copy2(a.launcher, launcher)
    sent = new[:-1] + bytes([new[-1] ^ 1])
    update(1, 'a damaged download changes nothing')
    sent = new
    update(0, 'the launcher replaces itself and starts the new one')
finally:
    shutil.rmtree(work, ignore_errors=True)
