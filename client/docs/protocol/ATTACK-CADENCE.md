# Ordinary attack cadence

November 13, 2026, official 0.4.59 offline comparison.

The Apple client previously imposed a fixed 600 ms minimum between ordinary
attack writes. It now uses 500 ms, allowing up to two attempts per second while
stationary and eligible. Input sampling and the sole session writer share the
same constant. Movement, posture, equipment, verification and other action locks
still gate dispatch. Received attack echoes do not add another local cooldown.

## Official-client evidence

Recovered 0.4.59 functions are retained under ignored
`.local/analysis/recharged-0459/functions/`:

- `004e5aac`: ordinary attack dispatch checks `005b8734`.
- `005b8734`: blocks when actor flags +EC or +ED are set.
- `005b869c`: sending an attack sets +EC.
- `005af1b4`: rendering installs the attack pose and marks actor +16.
- `005ac468`: +EC/+16 transitions to +ED with counter +F4=-1;
  the same update increments it to zero. Later updates advance through 1,2,3;
  the following update clears +ED. This spans four 100 ms intervals after
  installation, with up to one initial update interval depending on timer phase.
- `004071e4`: multimedia timer period is 5 ms; `0040b3fc` calls the player
  updater every 20 ticks, giving 100 ms updates.

Thus the observed client lock spans approximately 400–500 ms, plus scheduling
and rendering delay. A fixed 500 ms dispatch minimum uses the full lock window
without attempting to reproduce the desktop timer's phase. This is evidence of
client eligibility, not an independently measured server maximum or proof of
another player's damage rate. No live attack-rate comparison was performed.

## Regression coverage

AttackEligibilityTests checks readiness at 499 and 500 ms after sending, with
queued-input exclusion, equipment restrictions and immediate server feedback.
AttackMovementTests checks movement handoff and cancellation. Neither suite
changes gameplay data or sends traffic to the live server.
