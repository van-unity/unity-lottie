# Run Artifacts And Live Dashboard

Read this when creating, updating, resuming, or cleaning a run. Artifacts are
working state, not repository specifications or task commits.

## Location

Canonicalize the active repository's Git common directory, then create:

```text
<git-common-dir>/arqat/audit-remediate/<run-id>/
```

Use lowercase ASCII letters, digits, and hyphens in the run ID. Record repository,
common directory, run root, and base commit in `run.json`. Reject symlinks,
traversal, parent-equal roots, and targets outside the recorded descendant.

If repository policy forbids this Git-metadata location, stop for one approved
alternative; never silently use a tracked or unbounded temporary directory.

## Canonical Files

```text
run.json immutable scope/identities/limits/capabilities
audits/primary.json primary findings/evidence addresses
audits/blind.json independent findings/evidence addresses
findings.json authoritative finding states
findings.md derived findings view
implementation-ledger.json mutable workflow authority
tasks/<task-id>.md derived worker packet
evidence.jsonl source identities/metadata
contexts/<call-id>.json context manifests, never transcripts
verification/final.json final-verification result
events.jsonl append-only factual transitions
state.json derived dashboard state
state.js local-file transport
progress.html unchanged bundled dashboard
```

Persist no reasoning, secrets, transcripts, or copied sources.
Normalize final outputs into their owning artifacts.

Mutable artifacts carry schema/run/time and applicable source revision (ledger
schema 4; dashboard schema 3). Writes use a same-directory temporary file
followed by atomic rename. Update the canonical owner first, append the event,
derive `state.json`, then publish `state.js` last.

`run.json` is immutable after creation. `findings.json` is the sole owner of
finding facts. `implementation-ledger.json` is the sole mutable execution
authority; `tasks.json` is forbidden because it would create a competing owner.
Events, task Markdown, dashboard state, HTML, and agent prose cannot repair or
override these owners. Regenerate `findings.md` and `tasks/<task-id>.md` after
each owning update; never merge facts back from a projection.

## Implementation Ledger

Use strict schema version 4 and reject unknown fields. Version 1, 2, or 3 runs cannot
resume under this policy: preserve them and request explicit recovery, never
silently migrate or restart their budgets. The ledger contains:

```text
schemaVersion, runId, runManifestSha256, ledgerRevision, updatedAt,
state, phase, activeTaskIds[], nextAction, budget, reviewer,
tasks[], resourceLeases[], reuseRecords[], diagnoses[], finalVerification,
confirmation, integration, cleanup, blockers[]
```

`nextAction` identifies its kind, optional task, preconditions, and stop
condition. Immutable limits remain in `run.json`; ledger `budget` records
observed consumption and reservations. Unknown provider values are `null`.
`activeTaskIds[]` names every concurrently active task; it is empty in waiting
or terminal states. `tasks[]` is the complete workflow graph,
not an implementation-only list. Every record has a stable ID, kind, title,
status, dependencies, role, agent identity, model/capability/effort and routing
reason, queue/wall timing, context proxies, actual usage or `null`, cache/reuse
identity, attempts, evidence/output, blockers, and timestamps. Implementation
records additionally own lineage and finding IDs, outcome/owner/write scope,
prohibitions, interface/invariant/failure contracts, acceptance/checks, worker
routing, accepted commit, and verification. Other task kinds never invent
commits. Review records name the one dedicated reviewer; final verification
names a fresh agent.

Task states are `planned`, `ready`, `active`, `pending_review`, `accepted`,
`rejected`, `blocked`, `failed`, or `waiting`; `reviewing` is invalid. Normal
dependencies require accepted predecessors. A review record instead declares
`dependencyCondition: attempt_evidence` and names one `attemptTaskId`; it becomes
ready only after that implementation record is `pending_review` with an exact
commit and observed focused checks. A passing review atomically records review
evidence then accepts the implementation. A rejection makes both records
immutable rejected evidence and permits only a changed-input corrective attempt
in the same lineage. Only the latest accepted attempt satisfies downstream
product dependencies. Keep one active mutation while allowing concurrent
read-only task IDs. Final verification binds the branch tip and accepted map.

`reviewer` records logical/runtime IDs, binding,
nullable provider/model, context limits, and invalidation identities. Reselect
explicit values or use guaranteed inheritance; provider-bound hosts need no
provider selector. Rebuilt instances keep policy and import no transcript.

Each `resourceLeases[]` entry records resource ID/type, owner task and attempt,
mode, acquisition, expiry, release, and deterministic recovery. A live exclusive
lease blocks another owner; expired/uncertain leases require state inspection
and recorded recovery before reuse. Hosts unable to enforce leases serialize the
affected tasks and record that fallback. `reuseRecords[]` is authoritative and
binds content, revision, policy, tool, authority, freshness, producer, and
output hash. Reuse stays disabled (`reuseId: null`) unless such a valid record
exists; judgments, runtime observations, and mandatory checks are never reusable.

`diagnoses[]` is append-only with `lineageId, taskId, callId, cause, action,
evidenceIds[]`. Allow one diagnosis and three implementation attempts per
lineage. Corrective IDs retain lineage, failed records, and spent budget; they
cannot escape limits. Never remove history, reassign lineage, reduce
consumption, widen authority, or mutate accepted commits. Reserve the next
review and final verification; unknown cost is not zero.

Every update supplies `expectedLedgerRevision` and expected source/Git hashes.
Validate the complete candidate before atomic replacement, increment once,
append a factual event, then publish projections. Any stale revision, invalid
transition/data, overflow, hash drift, or contradiction preserves the last
valid ledger and yields one recovery action.

## Dashboard State

`state.json` uses schema version 3 and is derived from the validated ledger plus
finding/event owners. Its top level is exactly `schemaVersion, run, budget,
findings, tasks, events, blockers`; `run` includes the ledger revision,
`activeTaskIds`, and next action. The projection copies task state only from the
same validated ledger revision and cannot synthesize or repair tasks.

Each task view exposes status/dependencies, role/agent, provider/model/capability/
effort/reason, binding provenance/ID, attempts/commit, timing, context/usage,
reuse/contention, evidence, and blockers. Unknowns are `null`; binding fields
render guaranteed hidden values as `host-bound` or `inherited from orchestrator`
without invented names. Non-model identity/binding fields are null.

## Safe Local Refresh

Copy the bundled `assets/progress.html` once. It never contains run data and
renders every value with DOM `textContent`; it must not use `innerHTML`,
`document.write`, `eval`, remote assets, forms, or network requests.

Serialize `state.json`, base64-encode its exact bytes, and publish only:

```text
window.__ARQAT_AUDIT_LOAD__("<base64-json>");
```

Validate the base64 alphabet before atomic `state.js` rename. The dashboard
reloads it every two seconds, validates the decoded shape, and replaces the
view. Malformed updates retain the last good view with an error indicator.

Open the dashboard only through the host's normal user-visible file mechanism.
Do not start a server, install a package, or widen network access.

## Progress Semantics

Update after every transition, call, route, attempt, commit, check, budget or
blocker change, and cleanup decision. Show the complete workflow graph and all
recorded routing, timing, usage, evidence, failure, and required-action data.

The dashboard is observational. It cannot approve, execute, merge, or delete.

## Cleanup Gate

Cleanup is allowed only when all are true:

1. final verification passed for the exact branch tip;
2. the user explicitly confirmed after seeing the final summary;
3. integration and post-merge verification succeeded;
4. the recorded run root resolves under the same recorded Git common directory;
5. every entry is a known canonical file/directory or a recorded same-run
   temporary file;
6. no symlink, mount escape, unknown file, modified dashboard asset, or uncertain
   recovery state exists.

On mismatch, preserve the run, list unexpected paths, and ask. Record completion
in a safe parent-owned log when available; otherwise report observed deletion.
