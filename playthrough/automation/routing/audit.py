"""Offline directed round-trip coverage from explicit origins and arrival positions."""
import argparse
import json
import math
from .costs import CostModel
from .router import destination_route
from .errors import RouteError


def audit_round_trips(origins,destinations,*,planner=destination_route,model=None):
    results=[];model=model or CostModel()
    for origin,position in origins:
        for destination in destinations:
            row=dict(origin=origin,destination=destination,originPosition=position)
            return_position=None
            for label,start,target,point in [('outbound',origin,destination,position),('return',destination,origin,return_position)]:
                if label=='return':point=return_position
                try:
                    steps=planner(start,target,origin=point,report=None)
                    estimate=model.journey(steps,point)
                    if label=='outbound':return_position=estimate['arrival']
                    if label=='return' and position is not None:
                        last=dict(op='walk',mapId=origin,arrivalMap=origin,x=position[0],y=position[1])
                        if not math.isfinite(model.journey([last],estimate['arrival'])['scoreSeconds']):
                            raise RouteError('Return arrival is disconnected from the requested origin position.')
                    row[label]=dict(supported=True,actions=len(steps),startPosition=point,arrivalPosition=estimate['arrival'],requiresLiveValidation=True)
                except RouteError as error:row[label]=dict(supported=False,reason=str(error))
            results.append(row)
    return results


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--origin',action='append',required=True,help='MAP or MAP:X:Y; repeat for actual arrival points')
    parser.add_argument('--destination',action='append',type=int,required=True)
    args=parser.parse_args();origins=[]
    for raw in args.origin:
        values=[int(v) for v in raw.split(':')]
        if len(values) not in (1,3) or values[0]<=0 or any(v<0 for v in values[1:]):parser.error('Use MAP or MAP:X:Y.')
        origins.append((values[0],tuple(values[1:]) if len(values)==3 else None))
    print(json.dumps(audit_round_trips(origins,args.destination),indent=2))

if __name__=='__main__':main()
