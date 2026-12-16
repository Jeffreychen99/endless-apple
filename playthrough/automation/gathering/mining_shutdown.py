"""Cooperative miner shutdown: never disconnect before native safety confirmation."""
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.common.session_control import request_safe_stop
import json
import os
import signal
import threading
import uuid

class SafeShutdown:
    def __init__(self, root, args, start_worker=True):
        self.args=args
        self.directory=root/'playthrough/state/farming-runtime'
        self.control=self.directory/'mining-control.json'
        self.request_file=self.directory/'mining-stop-request.json'
        self.record=dict(pid=os.getpid(),token=uuid.uuid4().hex,closed=False,safe=False)
        args.safe_stop=threading.Event()
        args.safe_stop_confirmed=threading.Event()
        args.active_host=None
        args.host_starting=False
        args.shutdown_control=self
        self.done=threading.Event()
        self.start_worker=start_worker
        self.worker=None
        self.handlers={}
        self.sent_host=None
        self.had_host=False

    def write(self):
        atomic_json(self.control,self.record,durable=True)

    def attach(self, host):
        self.had_host=True
        self.args.active_host=host
        self.args.host_starting=False
        self.record['hostPid']=host.process.pid
        self.write()

    def request(self, *_):
        # Signal handlers only set a flag: they never reenter the stdin lock.
        self.args.safe_stop.set()

    def poll(self):
        try:
            requested=json.loads(self.request_file.read_text())
        except (OSError,ValueError):
            requested={}
        if requested.get('pid')==self.record['pid'] and requested.get('token')==self.record['token']:
            self.request()
        if not self.args.safe_stop.is_set() or self.args.host_starting:return
        host=self.args.active_host
        if host is None:
            if not self.had_host:self.args.safe_stop_confirmed.set()
            self.args.stop_event.set()
        elif host is not self.sent_host and host.process.poll() is None:
            if request_safe_stop(host):
                self.sent_host=host

    def monitor(self):
        while not self.done.wait(.2):self.poll()

    def __enter__(self):
        self.write()
        if self.start_worker:
            for sig in (signal.SIGINT,signal.SIGTERM,signal.SIGHUP):
                self.handlers[sig]=signal.signal(sig,self.request)
            self.worker=threading.Thread(target=self.monitor,daemon=True)
            self.worker.start()
        return self

    def __exit__(self, *_):
        self.done.set()
        if self.worker:self.worker.join(timeout=2)
        self.record.update(closed=True,safe=self.args.safe_stop_confirmed.is_set())
        self.write()
        for sig,handler in self.handlers.items():signal.signal(sig,handler)
