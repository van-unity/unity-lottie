# Workflow State Machine

Read this reference once when starting or resuming a run. The orchestrator owns
state transitions in `implementation-ledger.json`; agents return typed evidence
and never decide that the whole workflow is complete.

## Run Limits

Capture user-supplied limits. When absent, set finite defaults and record them:

- one primary and one blind audit;
- one reconciliation and one initial planning call;
- at most one read-only diagnosis/replan call per task lineage;
- at most three implementation attempts per lineage, across corrective IDs;
- one task review per attempt;
- at most two final-verification cycles;
- serial mutating tasks; primary and blind audits are concurrently eligible by
  default only when separate read-only contexts and resource leases fit the
  recorded host/repository budgets;
- a total call, elapsed-time, and cost/token ceiling derived before execution.

Reserve dedicated strongest-reviewer/final calls, context and elapsed time before dispatch. Diagnosis
uses the same immutable totals; it does not replenish any allowance.

Do not invent a provider token allowance when none is observable. A run without
usage telemetry still uses call, attempt, context-word, context-byte, and
elapsed-time ceilings.

Reuse is off by default. Enable deterministic preparation only through the
authoritative reuse record/key in [artifacts-dashboard.md](artifacts-dashboard.md). Never cache model judgments,
mutable permissions, reviewer approvals, runtime/device observations, or a
verification result whose required state can change. Focused checks may avoid
accidental repetition, but mandatory final and post-merge gates always run;
runtime-state-sensitive checks require fresh execution and an exclusive lease.

## States

```text
initializing
  -> auditing_primary + auditing_blind
  -> reconciling
  -> planning
  -> executing
  -> verifying_final
  -> awaiting_user_confirmation
  -> integrating
  -> cleaning
  -> completed
```

Any active state may become `blocked`, `budget_exhausted`, `cancelled`, or
`failed`. These terminal or paused states retain artifacts and a precise resume
condition. Never infer completion from an agent's prose.

Recovery path: `executing -> planning -> executing`. Enter `planning` only
after rejection with `diagnose_replan` as the next action, the affected task
blocked, and no active mutation. Consume that one read-only call before returning
to a newly validated implementation/review path. No jump to acceptance.
Final rejection may instead enter `verifying_final -> planning` with the failed
final evidence and affected accepted task unchanged. Unresolved diagnosis goes
to `blocked`; insufficient remaining budget goes to `budget_exhausted`.

## Ledger Transition Protocol

Before any call or mutation, read and strictly validate the ledger, its
`runManifestSha256`, current Git evidence, and budget. A transition supplies the
expected ledger revision, consumes exactly one declared `nextAction`, validates
the resulting state and task graph, increments the revision, and writes through
a same-directory temporary file plus atomic rename. Reject stale revisions,
unknown fields, illegal transitions, dependency bypass, more than one active
mutating task, an unchanged retry, or completion without observed evidence.

Update the ledger first, append one factual event second, and regenerate task
and dashboard projections last. The append-only event stream supports audit; it
is never replayed as authority. If publication of a projection fails, preserve
the valid ledger and retry only that projection.

Every stage is a first-class task record in the authoritative `tasks[]`, from
scope and both audits through cleanup. Record dependencies, status, role/agent,
model/capability/effort/reason, context/usage, attempts, timing, evidence,
blockers, and optional commit. Unknown and non-model values are `null`. Only
implementation attempts require commits; no projection owns competing status.
Use `activeTaskIds[]`, including both audit IDs only while they actually run.

## 1. Initialize

1. Resolve the repository root and read its applicable instruction files.
2. Inspect status without changing, stashing, or absorbing existing work.
3. Resolve `requested_scope` against names, paths, symbols, tests, and design
   owners. Preserve both the original phrase and resolved scope.
4. Ask only if materially different plausible scopes remain. Otherwise record
   a bounded assumption and continue.
5. Capture local `main`, repository identity, host capabilities, strongest
   available capability, a validated explicit or host-guaranteed strong-role
   binding, worker model/effort options, budgets, and required verification.
6. Create the run artifact directory, immutable `run.json`, revision-1
   implementation ledger, initial dashboard, workflow branch, and isolated
   worktree under the Git contract.

If there is no local `main`, no Git repository, unsafe pre-existing overlap, or
no supported isolation mechanism, stop without product mutation.

## 2. Independent Audits

Spawn two read-only auditors at the orchestrator's strongest capability with
the same objective and audit rubric. Dispatch them concurrently when their
separate read-only contexts and resource budgets fit; otherwise record the
contention and serialize without weakening either audit:

- The primary auditor inspects the resolved scope and returns evidence-backed
  findings plus explicit areas checked with no finding.
- The blind auditor receives no primary findings, summaries, hypotheses, or
  suspected paths. It independently scopes its search and returns the same
  output shape.

Use a distinct model family for the blind audit only when it preserves the same
strongest capability and fits the recorded resource budget; otherwise use
separate clean contexts and disclose the shared-model limitation. Independence
is about evidence path and context, not merely agent identity. Share only
deterministic preparation bound to exact content, policy, tool, authority, and
revision identities—never judgments, hypotheses, mutable permissions, or audit
conclusions. Stateful resources require exclusive leases.

Each finding needs a stable ID, claim, severity, impact, repository revision,
source locations, reproduction or reasoning evidence, uncertainty, and proposed
verification. Unsupported suspicions are retained as `insufficient`, not
silently promoted.

## 3. Reconcile

Use a strongest-capability reconciler. Give it only the two structured audit outputs, their evidence
manifests, applicable authority, and raw-source addresses needed to resolve
conflicts. Do not send transcripts.

For every candidate, record `accepted`, `corrected`, `rejected`, `duplicate`,
`insufficient`, or `owner_decision`. Preserve disagreements and negative
evidence. The reconciler may add a missed finding only with independently
addressable evidence. Publish the compact human-readable `findings.md` view
from the reconciled JSON; JSON remains authoritative.

Stop for an owner decision when remediation would materially change public
behavior, security/privacy posture, stored data, compatibility, destructive
effects, or a higher-authority repository contract.

## 4. Plan Tasks

Use a strongest-capability planner. Convert only accepted findings into the ledger's dependency graph. One task
owns one observable outcome and must be executable by one worker in one context
window.
Every task contains:

- accepted finding IDs and exact outcome;
- dependency-ready preconditions;
- current behavior and state owner;
- exact permitted write scope and prohibited adjacent work;
- interfaces and invariants to preserve;
- expected failures and caller signals;
- source/test evidence addresses;
- acceptance checks and exact final verification;
- risk, ambiguity, context topology, capability class, and effort floor;
- estimated context words/bytes and output reserve;
- escalation and stop conditions.

Split a task when it has independently releasable outcomes, unrelated owners,
multiple risky boundaries, or cannot fit its evidence and proof inside the
declared context budget. Do not split a cohesive invariant across workers merely
to make tasks smaller.

Reject a task as `not_dispatchable` when evidence, ownership, scope, tests, or
failure semantics are missing. Repair the packet before choosing a model.
The planner owns the complete typed worker packet for each task. Publish each
dispatchable packet as `tasks/<task-id>.md` from the authoritative ledger task
so the worker can load one bounded file rather than the whole plan. The
orchestrator applies only the deterministic compiler gate in
[context-contracts.md](context-contracts.md); it does not semantically review or
rewrite an equally capable planner's work.

### Minimal Preservation Proof

Bind each at-risk invariant to source revision/address, input, expected meaning,
and exact check. Establish the control before mutation; never weaken its oracle.
Multi-representation/authored-data work checks initial intent and repeated
identity; authored distinctions use two distinct inputs and meanings. Shared
helper changes cover each observed caller category. Mechanical edits need only
their relevant behavioral control.

Run `python3 <skill-root>/scripts/validate_skill.py --proof <packet.json>` before
worker dispatch (`stage: plan`) and acceptance (`stage: review`). Failed proof
still permits read-only review/diagnosis within budget. Store the packet as an
evidence record, not a second task authority. Strict proof schema 1 fields:
`schemaVersion, stage, revision, owner, representations[], authoredData,
sharedHelper, categories[], observations[], hypotheses[], checks[]`.
Each check has `kind, source, revision, command, input, expected, actual,
observed`. Plans use null/false; reviews require observed true and actual equal
expected. Kinds are `initial_preservation`, `repeated_identity`, `behavior`,
`authored_distinction`, and `category:<name>` as applicable. The gate checks
declared evidence only; source inspection establishes risk and coverage.

## 5. Execute And Review

Process dependency-ready mutating tasks serially on the workflow branch. Only
workers use cheapest-eligible model/effort routing.

1. Claim the dependency-ready task with a revision-checked ledger transition,
   compile its role-specific ledger slice, and record the context manifest
   before the call.
2. Spawn one implementation agent with only that packet and the task's tools.
3. Require the worker to inspect referenced raw sources, emit the repository's
   pre-change gate, implement only the task, run focused verification, and
   create one provisional task commit.
4. Move the implementation attempt to `pending_review`, then send its packet,
   final diff, commit, and test evidence—not the worker
   transcript—to the one dedicated review-only agent. It uses the
   orchestrator's exact model binding for every attempt and
   correction. Reuse only its governed compact state; rebuild invalidated state
   and never let prior approval prove a changed diff.
5. On rejection classify the failure before retry. Repair missing context or
   proof before model escalation. If diagnosis or boundary repair is needed,
   use the recovery path once per lineage; record its evidence and changed
   contract before dispatch. Otherwise give the worker only actionable review
   and changed evidence to amend its provisional commit. A corrective task has
   the same lineage, retained attempts, authority, and budgets; leave the old
   rejected task/evidence intact. Unknown causes or spent allowances block.
6. Mark the review accepted first, then accept its implementation attempt and
   exact commit. Rejected review/attempt records remain immutable; corrections
   are changed-input attempt records in the same lineage.

The orchestrator may update run artifacts and perform Git coordination but may
not edit product files or supply an implementation patch.

## 6. Final Verification

Spawn a fresh strongest-capability read-only verifier that did not implement or review any task. Give
it the original request, resolved scope, accepted finding set, base and final
revisions, final diff, authoritative contracts, and required commands. Do not
give it implementer rationales or task-completion conclusions.

It must independently determine:

- whether every accepted finding is resolved at the final revision;
- whether any audit finding was incorrectly dismissed;
- whether remediation introduced regressions or scope drift;
- whether all task and cumulative checks actually pass;
- whether commits, context manifests, model/effort choices, budgets, dashboard,
  and cleanup plan match the contract.

A failure uses the same bounded diagnosis/replan path to create evidence-backed
corrective tasks with retained lineage, never another initial planning allowance.
If that allowance is spent, stop. An accepted ancestor cannot clear an
outstanding corrective descendant: the latest obligation in each lineage must
be accepted before final verification; retain rejected ancestors as history.
After two failed final cycles, or when no new evidence can change the result,
stop and preserve the run rather than looping.

## 7. Confirm, Integrate, Clean

When final verification passes, record its exact branch-tip evidence, publish
the review summary and dashboard path, transition to
`awaiting_user_confirmation`, and yield. Do not interpret silence, approval of
an earlier task, or the initial invocation as final confirmation.

After explicit confirmation, follow the integration and cleanup sequence in
[git-lifecycle.md](git-lifecycle.md). Mark `completed` only after the integrated
revision passes required checks and generated artifacts have been removed or
any preserved cleanup exception is reported.

## Resume

On a later invocation, locate resumable runs for the same repository and scope.
Validate the immutable run hash, strict ledger schema and revision,
base/branch/worktree state, referenced context/evidence hashes, accepted commit
reachability, budgets, and the recorded exact next action. Resume from the
implementation ledger; do not reconstruct state from chat history, task
Markdown, events, the dashboard, or model prose. If evidence or Git state
changed, stop or invalidate only the affected stages through a recorded legal
transition.
