"""Non-authoritative diagnostic I/O; never buffers gameplay or transaction writes."""
import queue
from copy import deepcopy
import threading

class BufferedDiagnostics:
    def __init__(self,callback,passive=()):
        self.callback=callback;self.passive_statuses=frozenset(passive)
        self.pending=queue.Queue();self.latest={};self.lock=threading.Lock()
        self.coalesced=0;self.error=None;self.closed=False
        self.worker=threading.Thread(target=self._write,daemon=True);self.worker.start()

    def submit(self,kind,value):
        try:value=deepcopy(value)
        except Exception as error:self.error=type(error).__name__;return
        status=value.get('status')
        with self.lock:
            if self.closed:return
            if kind=='event' and status in self.passive_statuses:
                if status in self.latest:
                    self.coalesced+=1;self.latest[status][1]=value
                else:
                    entry=[kind,value];self.latest[status]=entry;self.pending.put(entry)
            else:
                # A command/safety boundary freezes earlier passive snapshots;
                # later progress must never be moved ahead of that boundary.
                self.latest.clear()
                self.pending.put([kind,value])

    def _write(self):
        while True:
            item=self.pending.get()
            try:
                if item is None:return
                with self.lock:
                    kind,value=item
                    status=value.get('status')
                    if self.latest.get(status) is item:del self.latest[status]
                try:self.callback(kind,value)
                except Exception as error:self.error=type(error).__name__
            finally:self.pending.task_done()

    def close(self):
        with self.lock:
            if self.closed:return
            self.closed=True
            self.pending.put(None)
        self.worker.join()
