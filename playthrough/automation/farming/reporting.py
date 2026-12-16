"""Farming totals and final evidence publication, separate from session ownership."""
import time
from playthrough.automation.farming.outcomes import StopReason
from playthrough.automation.farming.telemetry import sum_activity
from playthrough.automation.farming.runtime_support import ROOT, route, save

COUNTERS = (
    "kills", "killsWithoutExp", "pickups", "recoverySeconds", "waitingSeconds", "unstuckAttempts",
    "deaths", "inactivityRechecks",
)


def accumulated(base, current):
    """Combine one session's totals without losing counters from earlier connections."""
    totals = {key: base.get(key, 0) + current.get(key, 0) for key in COUNTERS}
    totals['activitySeconds'] = sum_activity(base.get('activitySeconds', {}), current.get('activitySeconds', {}))
    materials = {}
    for row in (*base.get("collectedMaterials", ()), *current.get("collectedMaterials", ())):
        item_id = row["itemId"]
        previous = materials.get(item_id, {}).get("collected", 0)
        materials[item_id] = dict(row, collected=previous + row["collected"])
    totals["collectedMaterials"] = list(materials.values())
    enemies = {}
    for row in (*base.get("killsByEnemy", ()), *current.get("killsByEnemy", ())):
        definition = row["definitionId"]
        previous = enemies.get(definition, {}).get("kills", 0)
        enemies[definition] = dict(row, kills=previous + row["kills"])
    totals["killsByEnemy"] = sorted(enemies.values(), key=lambda row: (row["name"], row["definitionId"]))
    return totals


def finish_report(run):
    if run.stop_reason == StopReason.VERIFICATION:
        run.report["status"] = "blocked"
    elif run.report.get("reason") or run.report.get("shutdown"):
        run.report["status"] = "blocked"
        run.stop_reason = StopReason.FAILURE
    elif run.stop_reason in (StopReason.USER, StopReason.GOAL):
        run.report["status"] = "stopped"
        if run.stop_reason == StopReason.GOAL and not run.report.get('routeArrival'):
            run.report['materialGoals'] = list(getattr(run.options, 'stop_item', ()))
    elif run.stop_reason == StopReason.DURATION or run.clock() >= run.deadline:
        run.report["status"] = "duration-complete"
    run.report["stopReason"] = (run.stop_reason or StopReason.FAILURE).value
    run.report.update(
        seconds=round(run.clock() - run.started), finishedAt=time.time()
    )
    if run.dashboard:
        stats = run.dashboard.snapshot()
        run.report.update(expGained=stats["expGained"], mapName=stats["mapName"],
                           recentExpPerHour=stats.get("recentExpPerHour"))
    run.manager.tick(run.profile)
    complete = (
        run.report["status"] in ("stopped", "duration-complete")
        and not run.report.get("reason")
        and not run.report.get("shutdown")
    )
    evidence_path = (
        ROOT / "playthrough/runs" / f"farming-health-{time.time_ns()}.json"
    )
    trials = [
        dict(
            trial,
            status=(
                "completed"
                if complete
                and not trial.get("mixedBuildFights")
                and not trial.get("deaths")
                else "incomplete"
            ),
        )
        for trial in run.manager.trials.values()
    ]
    save(evidence_path, dict(trials=trials))
    run.report.update(
        huntSwitches=run.manager.switches,
        healthEvidence=str(evidence_path.relative_to(ROOT)),
    )
    if run.run_log:
        run.report["diagnosticLog"] = str(run.run_log.path)
        incident = getattr(run.run_log, "incident_path", None)
        if incident is not None and incident.exists():
            run.report["incidentLog"] = str(incident)
        if run.run_log.error:
            run.report["loggingError"] = run.run_log.error
        run.run_log.record("run-end", run.report)
    save(ROOT / "playthrough/runs/farming-last-run.json", run.report)
    route.emit(run.report)
    if run.dashboard:
        run.dashboard.finish_terminal()
    if getattr(run,"compact_status",None):run.compact_status.finish(run.report["status"],run.report.get("reason"))

