"""Private, bounded gameplay diagnostics. Never serialize arbitrary host output."""

from collections import deque
import json
import os
from playthrough.automation.common.diagnostics import BufferedDiagnostics
from pathlib import Path
import threading
import time
import uuid

# Deliberate allowlist: no credentials, argv, raw packets, chat, names or inventory keys.
CORNER_FIELDS = {'emergencyMeleeDefinitions','recoveryMeleeLoadout','recoveryIntent','recovery-combat','emergency-loot','killRevision','drops','holdPosition','attackBatchSize','directStep','travelOnly','defensivePosition','useDash','openings','nearbyThreats','aggressive','walkBlocking','controllerActivity'}
FIELDS = CORNER_FIELDS | {'ownKillingBlow','experienceDelta','killsWithoutExp','selectionNote','candidateCount','rejectedCount','safety','immediateDanger','lootDecision','skips','count','materialProgress','itemId','have','goal','attackRange','kite','items','ItemId','Amount','AppearedMilliseconds','IsQuestItem'} | set(
    "bowShot shotDistance shotDamage shotCritical retreatPlanCount retreatNoRouteCount retreatPlanMilliseconds originX originY pendingMs movementRecoveryPending inferredDeaths threats targetKind attackAgeMs attackTargetIsPlayer followingPlayer direction context incident decisionCode decisionNote activity activitySeconds checking fighting moving looting healing waiting paused inactivityRechecks recentExpPerHour GroundItemIssue NpcCombatIssue CutsceneInputLocked initializationReplyCode responseBytes startupRetryable portRetryable method file deaths lifeKills reasonCode PendingPickup stopReason fromState toState fsmState unstuckAttempts pending issues EquipmentPending harvestPending approachOnly huntContinuation primaryDefinitions grouped movement settled attemptedX attemptedY preferredTarget mode position score currentScore safe alive competitors huntSwitches minFightHp combatReserveHp fightDamage fightLargestHit largestHit id commandId status op section phase map mapId target targetId definitionId DefinitionId Id X Y x y nextX nextY steps Hp MaxHp Sitting Direction HealthPercent dead ready available changes player nearby npcs experience Total Award levelProgress Level Remaining Fraction combat attacks elapsedMs noHealthProgressMs noMovementProgressMs movePending posturePending transitionPending targetDead targetHpPercent targetX targetY playerX playerY hp maxHp lastDamageMs expectedX expectedY controllerAction MovePending TransitionPending PosturePending kills pickups seconds recoverySeconds waitingSeconds reconnects expGained failure source line sessionRetryable networkRetryable networkError attempt delaySeconds finishedAt session cause".split()
)


def filtered(value):
    if isinstance(value, dict):
        return {k: filtered(v) for k, v in value.items() if k in FIELDS}
    if isinstance(value, list):
        return [filtered(v) for v in value[:128]]
    if isinstance(value, str):
        return value[:256]
    if value is None or type(value) in (bool, int, float):
        return value
    return None


class RunLog:
    def __init__(self, directory, max_bytes=2 * 1024 * 1024, backups=2):
        directory = Path(directory)
        directory.mkdir(parents=True, exist_ok=True)
        self.path = directory / (
            "farm-"
            + time.strftime("%Y%m%d-%H%M%S")
            + "-"
            + uuid.uuid4().hex[:8]
            + ".jsonl"
        )
        self.max_bytes, self.backups = max_bytes, backups
        self.lock = threading.Lock()
        self.started = time.monotonic()
        self.error = None
        self.context = deque(maxlen=120)
        self.incident_path = self.path.with_suffix(".incidents.jsonl")
        self.stream = self.open()
        self.writer=BufferedDiagnostics(lambda kind,value:self.record(kind,value),
            passive=('observed','combat-progress','route-dash','mining-observation','movement-requested','retreat-progress'))

    def open(self):
        fd = os.open(self.path, os.O_CREAT | os.O_APPEND | os.O_WRONLY, 0o600)
        return os.fdopen(fd, "a", encoding="utf-8")

    def record(self, kind, value):
        compact=getattr(self,'compact_status',None)
        if compact is not None:compact.consume(kind,value)
        with self.lock:
            if self.error:
                return
            try:
                row = {
                    "time": time.time(),
                    "elapsed": round(time.monotonic() - self.started, 3),
                    "kind": kind,
                    "data": filtered(value),
                }
                # Only controller action replies may include their diagnostic prose.
                if (
                    kind == "event"
                    and type(value.get("id")) is int
                    and value.get("status") != "observed"
                ):
                    row["data"]["detail"] = str(value.get("detail") or "")[:512]
                encoded = json.dumps(row, separators=(",", ":"), allow_nan=False) + "\n"
                if self.stream.tell() + len(encoded.encode()) > self.max_bytes:
                    self.stream.close()
                    for n in range(self.backups, 0, -1):
                        source = (
                            self.path
                            if n == 1
                            else Path(str(self.path) + "." + str(n - 1))
                        )
                        if source.exists():
                            os.replace(source, Path(str(self.path) + "." + str(n)))
                    self.stream = self.open()
                self.stream.write(encoded)
                self.stream.flush()
                # Low-volume safety evidence never rotates with observation spam.
                # Keep only sanitized rows in the bounded context ring.
                if kind == "event" and value.get("status") in (
                    "retreating", "retreat-progress", "retreat-blocked", "safe", "player-dead",
                ):
                    incident = dict(row)
                    if value.get("status") in ("retreating", "player-dead"):
                        incident["context"] = list(self.context)
                    fd = os.open(self.incident_path, os.O_CREAT | os.O_APPEND | os.O_WRONLY, 0o600)
                    with os.fdopen(fd, "a", encoding="utf-8") as out:
                        out.write(json.dumps(incident, separators=(",", ":"), allow_nan=False) + "\n")
                        out.flush()
                self.context.append(row)
            except (OSError, ValueError) as e:
                self.error = type(
                    e
                ).__name__  # Logging must not interrupt an active game action.

    @property
    def coalesced(self):return self.writer.coalesced

    def enqueue(self,kind,value):
        sanitized=filtered(value)
        if kind=='event' and type(value.get('id')) is int and value.get('status')!='observed':
            sanitized['detail']=str(value.get('detail') or '')[:512]
        self.writer.submit(kind,sanitized)

    def close(self):
        self.writer.close()
        with self.lock:self.stream.close()
