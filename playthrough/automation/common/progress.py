"""Small terminal heartbeat for slow offline preparation; no session ownership."""
import sys
import threading
import time


class Progress:
    def __init__(self,message,*,enabled=None,stream=None,interval=5,clock=time.monotonic):
        self.stream=stream or sys.stderr
        self.enabled=self.stream.isatty() if enabled is None else enabled
        self.interval,self.clock=interval,clock
        self.message=message
        self.started=clock();self.last=-float('inf')
        self.lock=threading.Lock();self.stop=threading.Event();self.thread=None

    def update(self,message):
        with self.lock:
            self.message=message
            if self.enabled and self.clock()-self.last>=1:self._write()

    def _write(self):
        self.last=self.clock()
        print(f'{self.message} ({self.last-self.started:.0f}s elapsed)',file=self.stream,flush=True)

    def __enter__(self):
        if self.enabled:
            self.update(self.message)
            def beat():
                while not self.stop.wait(self.interval):
                    with self.lock:
                        if self.clock()-self.last>=self.interval:self._write()
            self.thread=threading.Thread(target=beat,daemon=True);self.thread.start()
        return self

    def __exit__(self,*exc):
        self.stop.set()
        if self.thread:self.thread.join(timeout=1)
