#!/usr/bin/env python3
"""Resolve reviewed UI groups to unique exact methods before starting Xcode."""
import json
from pathlib import Path
import re
import sys

ROOT=Path(__file__).resolve().parents[2]
def plan(arguments,source=None,groups=None):
    source=source if source is not None else (ROOT/'client/tests/iphone-ui/EndlessUITests.swift').read_text()
    groups=groups if groups is not None else json.loads((ROOT/'client/tests/iphone-ui/groups.json').read_text())
    available=set(re.findall(r'^\s*func (test[A-Za-z0-9_]+)\(',source,re.M))
    result=[]
    i=0
    while i<len(arguments):
        name=arguments[i];i+=1
        if name=='--reuse-build':continue
        if name=='--group':
            if i==len(arguments):raise ValueError('--group requires a group name')
            name=arguments[i];i+=1
            if name not in groups:raise ValueError('Unknown UI group: '+name)
            methods=groups[name]
        else:methods=[name]
        for method in methods:
            if method not in available:raise ValueError('Unknown UI test method: '+str(method))
            if method not in result:result.append(method)
    return result
if __name__=='__main__':
    try:print('\n'.join(plan(sys.argv[1:])))
    except (ValueError,OSError) as error:
        print(str(error),file=sys.stderr);raise SystemExit(2)
