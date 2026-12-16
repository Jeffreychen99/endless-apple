"""Loopback dashboard server and viewer liveness; no job-specific presentation."""
import os
import http.server
import json
import secrets
import threading
import time
from pathlib import Path

STYLE = Path(__file__).with_name('dashboard.css').read_text()
RUNTIME = Path(__file__).with_name('dashboard.js').read_text()

def dashboard_page(page):
    return page.replace('/*DASHBOARD_RUNTIME*/',RUNTIME)


class Display:
    HEARTBEAT_WARNING_SECONDS = 120
    CLOSE_GRACE_SECONDS = 3

    def __init__(self, port, stop, snapshot=None, *, notify=None, clock=time.monotonic, page, actions=None, registry_dir=None, auction=None):
        self.actions = actions or {}
        self.port = port
        self.page_template = dashboard_page(page) if page is not None else None
        self.token = secrets.token_urlsafe(32)
        self.clock = clock
        self.notify = notify
        self.warning_sent = False
        self.last = self.clock()
        self.closed = None
        self.done = threading.Event()
        owner = self

        class Handler(http.server.BaseHTTPRequestHandler):
            def log_message(self, *args):
                pass

            def do_POST(self):
                if auction is not None and self.path == "/" + owner.token + "/auction":
                    try:
                        length = int(self.headers.get("Content-Length", "0"))
                        if not 0 < length <= 2048:
                            raise ValueError()
                        self.connection.settimeout(5)
                        request = json.loads(self.rfile.read(length))
                    except (ValueError, OSError):
                        self.send_error(400)
                        return
                    payload = json.dumps(auction(request)).encode()
                    self.send_response(200)
                    self.send_header("Content-Type", "application/json")
                    self.send_header("Cache-Control", "no-store")
                    self.send_header("Content-Length", str(len(payload)))
                    self.end_headers()
                    self.wfile.write(payload)
                    return
                if owner.page_template is None:
                    self.send_error(404)
                    return
                if self.path == "/" + owner.token + "/close":
                    owner.closed = owner.clock()
                elif self.path == "/" + owner.token + "/alive":
                    owner.last = owner.clock()
                    owner.closed = None
                elif self.path.startswith('/'+owner.token+'/') and self.path.rsplit('/',1)[-1] in owner.actions:
                    origin=self.headers.get('Origin')
                    if origin and origin!='http://127.0.0.1:'+str(owner.server.server_port):
                        self.send_error(403);return
                    accepted=owner.actions[self.path.rsplit('/',1)[-1]]()
                    self.send_response(202 if accepted else 409)
                    self.end_headers();return
                else:
                    self.send_error(404)
                    return
                self.send_response(204)
                self.end_headers()

            def do_GET(self):
                if self.path == "/" + owner.token + "/stats":
                    page = json.dumps(snapshot() if snapshot else {}).encode()
                    kind = "application/json"
                elif owner.page_template is not None and self.path == "/" + owner.token:
                    owner.last = owner.clock()
                    owner.closed = None
                    page = (
                        owner.page_template.replace("PORT", str(owner.port))
                        .replace("TOKEN", owner.token)
                        .encode()
                    )
                    kind = "text/html; charset=utf-8"
                else:
                    self.send_error(404)
                    return
                self.send_response(200)
                self.send_header("Content-Type", kind)
                self.send_header("Cache-Control", "no-store")
                self.send_header("Content-Length", str(len(page)))
                self.end_headers()
                self.wfile.write(page)

        self.server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.url = "http://127.0.0.1:%s/%s" % (self.server.server_port, self.token)
        # Private discovery for Home Hub; never expose this capability URL to its browser.
        self.registry = (Path(registry_dir) if registry_dir else Path(__file__).resolve().parents[2] / 'state/automation') / ('dashboard-%s.json' % port)
        try:
            from playthrough.automation.common.persistence import atomic_json
            self.registry.parent.mkdir(parents=True, exist_ok=True)
            atomic_json(self.registry, dict(pid=os.getpid(), spectatorPort=port,
                                           port=self.server.server_port, token=self.token, auction=auction is not None))
            self.registry.chmod(0o600)
        except OSError:
            pass  # Reporting must never affect the owning game session.
        threading.Thread(target=self.server.serve_forever, daemon=True).start()

        def monitor():
            while not self.done.wait(0.5):
                if self.should_stop():
                    stop()
                    return

        if self.page_template is not None:
            threading.Thread(target=monitor, daemon=True).start()

    def should_stop(self):
        """Only an explicit close stops the job; a missing heartbeat is a warning."""
        now = self.clock()
        if self.closed is not None and now - self.closed >= self.CLOSE_GRACE_SECONDS:
            return True
        missing = now - self.last > self.HEARTBEAT_WARNING_SECONDS
        if missing != self.warning_sent:
            self.warning_sent = missing
            if self.notify:
                self.notify(dict(status="viewer-connection", missing=missing))
        return False

    def shutdown(self):
        try:
            current = json.loads(self.registry.read_text())
            if current.get('pid') == os.getpid() and current.get('token') == self.token:
                self.registry.unlink()
        except (OSError, ValueError, AttributeError):
            pass
        self.done.set()
        self.server.shutdown()
        self.server.server_close()

