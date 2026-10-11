# Deliver-Change Workflow

This is the normative state-machine procedure. The orchestrator owns control
flow and run metadata, never product implementation.

## States

```text
initializing -> analyzing_intent -> reviewing_contract -> planning
-> validating_plan -> executing -> verifying_final
-> awaiting_user_confirmation -> integrating -> cleaning -> completed
```

`verifying_final` may return to `executing` only through a new corrective task.
Every nonterminal state may transition to `blocked`, `budget_exhausted`,
`cancelled`, or `failed`; `completed` is terminal. The implementation ledger
enumerates the exact next action and expected ledger revision.

## Initialization

1. Resolve repository instructions, Git common directory, local `main`, current
   branch/status, requested intent, host capabilities, and immutable budgets.
2. Create the run root outside the task worktree, then write `run.json` with
   run ID, requested intent, repository identity, base commit, host capability
   inventory, limits, and source hashes. It is immutable after creation.
3. Initialize `implementation-ledger.json` revision 1 with state, mode pending,
   change contract pending, one next action, zero usage, no task, and no later
   verification/integration/cleanup evidence.
4. Validate both files, publish derived dashboard state, then dispatch work.

## Analyze And Review The Contract

Use deterministic repository lookup first. Dispatch a strongest-capability intent analyst with the
original intent, applicable instructions, compact repository map, exact evidence
addresses, and the mode obligations. It produces the typed change contract, not
code. Even for a trivial exact request, intent analysis remains a distinct
strongest-capability task; do not skip required fields.

Dispatch one independent strongest contract reviewer with the requested intent,
proposed contract, governing instructions, and evidence addresses. It receives
no analyst rationale or conversation and checks mode, behavior, compatibility,
data, rollback, and destructive boundaries. On rejection, return changed
evidence to `analyzing_intent`; an equivalent retry is forbidden.

## Plan Tasks

The planner receives only the accepted contract, owners/dependency edges,
verification inventory, structural constraints, remaining budget, and planning
output schema. Split tasks so each has one coherent owner and can be completed
by the weakest calibrated eligible route without guessing across an interface.

Each task records outcome, write scope, prohibited work, dependencies, affected
interfaces, invariants, failure behavior, evidence IDs, acceptance checks, exact
verification, risk/ambiguity/topology, capability and effort floors, context
manifest identity, attempt limit, and output contract. Dependencies form an
acyclic graph. At most one product-mutating task is active; reviews are read-only.

The strongest planner owns complete worker packets. The orchestrator applies a
deterministic schema/authority/dependency/budget/freshness/mode/proof gate. It
rejects invalid structure with exact errors but cannot review or rewrite
semantics or trigger a second semantic planning call. Regenerate task Markdown
only after ledger update.

## Execute And Review Each Task

For the next dependency-ready task:

1. validate ledger revision, run/source hashes, clean task worktree precondition,
   active task identity, remaining budgets, and declared next action;
2. compile one worker packet and route the least costly eligible model/effort;
3. let the worker modify only its write scope and run exact checks; record the
   uncommitted diff hash and observed evidence, then mark `pending_review`;
4. give that evidence—not a transcript—to one logical review-only identity on
   the orchestrator's exact explicit or host-guaranteed model binding;
5. on rejection, preserve immutable attempt/review evidence, restore a clean
   base, and create a changed-input correction in the same lineage; do not commit
   rejected work;
6. only after review passes, instruct the worker to create exactly one task
   commit and bind its reachable hash to the accepted implementation record.

No accepted task has zero or multiple task commits. Never rewrite an accepted
commit. A dependency task's prose is excluded unless its interface output
changes the current task.

## Final Verification And Resume

After all tasks are accepted, dispatch a fresh strongest final verifier with the
original intent, accepted contract, base/final diff, task-to-commit map,
governing instructions, and exact checks. It may independently retrieve source
but rejects worker/reviewer conclusions, reviewer memory, prior approvals, and
transcripts. Bind results to the exact branch tip. A failure creates a bounded corrective task or stops; after two
failed final cycles, stop for owner direction.

After interruption or context loss, read and strictly validate `run.json`, the
implementation ledger, referenced context/evidence identities, and current Git
evidence. Consume only the ledger's legal `nextAction`; do not infer progress
from chat, events, Markdown, dashboard state, or agent claims. Stale revision,
changed run hash, moved accepted commit, dirty conflict, invalid schema, or
contradictory evidence preserves the last valid state and yields one recovery
action.

## Transition Protocol

Every transition supplies the expected ledger revision and expected run,
evidence, context, and Git hashes; validates the complete candidate; atomically
replaces the ledger; increments revision once; appends a factual event; and
publishes projections last. Reserve worst-case call/context/output budgets before
dispatch and reconcile them from observed usage afterward. Unknown token or cost
fields remain `null`.

Every stage is a first-class task in schema-3 `tasks[]`: initialization/scope,
intent analysis, independent contract review, planning, deterministic
validation, each implementation attempt and review, final verification,
confirmation, integration, post-merge verification, and cleanup. Use
`activeTaskIds[]`; allow concurrent read-only work but one mutation. Resource
leases bind resource, owner task/attempt, mode, acquire/release/expiry, and
recovery. Reuse is disabled unless an authoritative record binds content,
revision, policy, tool, authority, freshness, producer, and output.
