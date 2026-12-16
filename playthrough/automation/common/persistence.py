"""Collision-safe JSON replacement for telemetry and write-ahead checkpoints."""
import json
import os
from pathlib import Path
import tempfile


def atomic_json(path,value,*,durable=False,indent=None):
    path=Path(path)
    path.parent.mkdir(parents=True,exist_ok=True)
    descriptor,temporary=tempfile.mkstemp(prefix=path.name+'.',dir=path.parent)
    try:
        with os.fdopen(descriptor,'w') as stream:
            json.dump(value,stream,allow_nan=False,indent=indent,
                      separators=(',',':') if indent is None else None)
            stream.write('\n')
            if durable:
                stream.flush()
                os.fsync(stream.fileno())
        os.replace(temporary,path)
        if durable:
            directory=os.open(path.parent,os.O_RDONLY)
            try:os.fsync(directory)
            finally:os.close(directory)
    finally:
        if os.path.exists(temporary):os.unlink(temporary)
