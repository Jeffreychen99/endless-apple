"""Explicit mining tasks and bait phases; mapping access supports existing consumers."""
from __future__ import annotations
from collections.abc import MutableMapping
from dataclasses import dataclass, field, fields, MISSING
from enum import Enum


class GatherState(Enum):
    CHECK = 'check'
    ACT = 'act'


class BaitPhase(str, Enum):
    APPROACH = 'approach'
    DRAW = 'draw'
    CIRCLE = 'circle'
    VERIFY = 'verify'


class TaskView(MutableMapping):
    """A closed field set, rather than an open-ended bag of maneuver flags."""
    def __getitem__(self, key):
        if key == 'kind': return self.kind
        if key not in self.__dataclass_fields__: raise KeyError(key)
        return getattr(self,key)

    def __setitem__(self, key, value):
        if key == 'kind' or key not in self.__dataclass_fields__: raise KeyError(key)
        if key == 'stage': self.set_phase(value)
        else: setattr(self,key,value)

    def __delitem__(self, key):
        self[key]
        f=self.__dataclass_fields__[key]
        if f.default_factory is not MISSING: value=f.default_factory()
        elif f.default is not MISSING: value=f.default
        else: raise KeyError('Required task field: '+key)
        setattr(self,key,value)

    def __contains__(self, key):
        if key=='kind':return True
        if key not in self.__dataclass_fields__:return False
        value=getattr(self,key)
        return value is not None and (key!='followed' or value)

    def __iter__(self):
        yield 'kind'
        yield from (f.name for f in fields(self) if f.name!='kind' and getattr(self,f.name) is not None)

    def __len__(self): return sum(1 for _ in self)


@dataclass
class MineTask(TaskView):
    node: int
    x: int
    y: int
    direction: int
    route_risk: int | None = None

    @property
    def kind(self): return 'mine'


@dataclass
class HandTask(MineTask):
    @property
    def kind(self): return 'hand'


@dataclass
class EquipTask(TaskView):
    key: str

    @property
    def kind(self): return 'equip'


@dataclass
class ClearTask(TaskView):
    target: int
    definition: int

    @property
    def kind(self): return 'clear'


@dataclass
class ReturnTask(TaskView):
    @property
    def kind(self): return 'return'


@dataclass
class RelocateTask(TaskView):
    destination: dict

    @property
    def kind(self): return 'relocate'


@dataclass
class RestTask(TaskView):
    @property
    def kind(self): return 'rest'


@dataclass
class RecoveryTask(TaskView):
    @property
    def kind(self): return 'recover'


@dataclass
class ExploreTask(TaskView):
    node: int
    x: int
    y: int

    @property
    def kind(self): return 'explore'


@dataclass
class GroundTask(ExploreTask):
    key: str

    @property
    def kind(self): return 'ground'


@dataclass
class BaitManeuver(TaskView):
    node: int
    x: int = 0
    y: int = 0
    direction: int = 0
    began: float = 0
    stage: BaitPhase = BaitPhase.APPROACH
    guardian: int | None = None
    guardian_definition: int | None = None
    followed: bool = False
    awaiting_follow: float | None = None
    last_guardian: dict | None = None
    last_player: dict | None = None
    last_destination: dict | None = None
    reacquire: dict | None = None
    failed_draws: list = field(default_factory=list)
    approach_observations: dict = field(default_factory=dict)
    approach_player: tuple | None = None

    @property
    def kind(self): return 'lure'

    def __post_init__(self): self.stage=BaitPhase(self.stage)

    def set_phase(self, phase):
        phase=BaitPhase(phase)
        allowed={BaitPhase.APPROACH:{BaitPhase.DRAW},
                 BaitPhase.DRAW:{BaitPhase.APPROACH,BaitPhase.CIRCLE},
                 BaitPhase.CIRCLE:{BaitPhase.APPROACH,BaitPhase.DRAW,BaitPhase.VERIFY},
                 BaitPhase.VERIFY:{BaitPhase.APPROACH,BaitPhase.DRAW}}
        if phase!=self.stage and phase not in allowed[self.stage]:
            raise ValueError('Invalid bait transition: '+self.stage.value+' -> '+phase.value)
        self.stage=phase

    def select_guardian(self, identity):
        if identity==self.guardian: return
        self.guardian=identity
        self.followed=False
        self.awaiting_follow=self.last_guardian=self.last_player=self.last_destination=self.reacquire=None


@dataclass
class PositionTask(TaskView):
    node: int
    x: int
    y: int
    @property
    def kind(self):return 'position'


TASK_TYPES = {'mine': MineTask, 'hand': HandTask, 'equip': EquipTask, 'return': ReturnTask,
              'clear': ClearTask,
              'recover': RecoveryTask, 'rest': RestTask, 'relocate': RelocateTask, 'ground': GroundTask, 'explore': ExploreTask,
              'lure': BaitManeuver, 'position': PositionTask}


def make_task(kind, **values):
    try:
        task_type = TASK_TYPES[kind]
    except KeyError:
        raise ValueError('Unknown mining task: '+kind) from None
    return task_type(**values)
