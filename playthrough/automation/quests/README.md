# Autoquest

`playthrough/scripts/autoquest.command` selects a quest from `quests.json`, then
one cycle or repeat mode. `--quest grotto-cleanup --once` and `--repeat` select
the mode directly. `--quest factory-sos-run --repeat` runs the unlocked Factory terminal loop.
`--port` chooses a preferred spectator port and `--no-open` prints its URL for
reuse in an existing browser tab. `--list` and `--check` read local configuration without
replacing an existing session. Configured assumptions are printed before login.

The high-level flow is **check → accept → hunt → claim → check**. Quest facts
belong in the catalog, not in combat code. Each variant declares eligibility,
prerequisites, kill quota and rewards; the first-time and repeat Grotto quests
are distinct IDs. An active quest may finish outside its acceptance level
window. Repeating ends when there is no eligible next quest or the user stops.
Variants may declare `returnStateIds` for verified return-to-NPC stages. The
server can clear the kill counter when the final kill advances the objective.
These explicit stages finish hunting and establish the reward baseline even
after reconnecting; an arbitrary changed or missing objective is insufficient.

`run.py` uses the existing farmer session supervisor for ownership, safe shutdown,
reconnect backoff and spectator reuse. `job.py` coordinates stages.
`context.py` delegates travel and health preparation to the farmer's relocation
flow without adopting the NPC destination as a new hunt. `conversation.py` is
shared with daily quest routing. Farming remains responsible for target choice,
combat, competition, healing, respawn and uncertain pickup handling.

The farmer's optional objective callback checks the server journal before more
work. After a confirmed kill it refreshes that journal; a kill counter never
substitutes for quest credit. Confirmed kills also persist a credit checkpoint;
if credit does not advance, further hunting waits for journal reconciliation,
including after reconnect. Read-only `quest-journal` refresh uses the existing
shared-engine journal request; it sends no acceptance or reward acknowledgement.

Dialogue replies are written to the durable ledger before dispatch. Unknown
choice text is never guessed. Unconfirmed replies survive reconnect and cannot
be replayed without state evidence. Rewards require both the configured balance
gains and an objective-state change, with one receipt commit per cycle.

State lives in `playthrough/state/autoquest-ledger.json` (pending replies and
receipts), `autoquest.json` (stage/progress), and `automation/quest.json` (owner
heartbeat). Diagnostics and terminal results live in `playthrough/runs/quest-logs`
and `autoquest-last-run.json`. Quests do not overwrite the farmer's last-run
report or publish unmeasured hunts as recommendations.

The dashboard reuses the farming page and adds journal progress and confirmed
quest-cycle totals. Normal recovery, missing NPCs, unsupported choices and
server limits remain visible waiting states inside the owning run. Manual
closing requests safe shutdown; another local launcher uses the same replacement
lifecycle. No scheduled monitor is installed by this launcher.


Route quests use `kind: route` and explicit journal-state stages in the same
catalog. `route_flow.py` dispatches terminal visits and keyed dialogue through
the existing native routing controls, including Dash. It does not create a hunt
or repeat prerequisite boss fights. Local, map-verified travel hints distinguish
same-map rooms; unknown origins use shared destination routing. Unsupported
states wait without guessing. Rewards require the configured EXP increase and
journal advancement, with durable receipts to prevent duplicate hand-ins.
Factory SOS uses main-floor Alpha Terminal, three downloads, the main-floor
return, the basement download, and reactor Alpha. Acceptance at the basement
terminal remains unverified and is not used. Completed waypoint visits persist across recovery/reconnect, and reward confirmation
clears that cursor for the next cycle. Travel closes lingering dialogue and uses
the shared safe retreat/rest routine before proceeding below 70% HP.
The dashboard counts confirmed
cycles; the ledger additionally records cycle duration and EXP baseline.
