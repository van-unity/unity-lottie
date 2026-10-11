# Run Artifacts And Live Dashboard

Store each run outside tracked task commits at:

```text
<git-common-dir>/arqat/deliver-change/<run-id>/
```

Canonical files are immutable `run.json`; sole mutable
`implementation-ledger.json`; `evidence.jsonl`; context manifests under
`contexts/`; derived `tasks/<task-id>.md`; `verification/final.json`;
append-only `events.jsonl`; derived `state.json` and `state.js`; and an unchanged
copy of `progress.html`. Persist no transcripts, reasoning, secrets, or source
copies. `plan.json`, `tasks.json`, Markdown, events, dashboard state, chat, and
agent prose are forbidden as parallel execution owners.

Canonicalize the Git common directory and reject symlinks, traversal,
parent-equal roots, and any target outside the recorded descendant. Writes use
same-directory temporary files and atomic rename. Update the ledger first,
append the event, derive views, then publish `state.js` last.

## Authoritative Ledger

Use strict schema version 3; reject unknown fields and incompatible resume. The
top level contains run/schema/hash/revision/time, state/phase/mode,
`activeTaskIds[]`, exact next action, budget, orchestrator/reviewer identities,
current source/policy/tool/task/base identities, accepted contract, complete
`tasks[]`, resource leases, reuse records,
diagnoses, final verification, confirmation, integration, post-merge
verification, cleanup, and blockers.
Budget records calls/context/elapsed use and limits, elapsed reserve, and actual
token/cost/currency values with paired nullable semantics; all counts are
nonnegative, use cannot exceed its limit, and elapsed plus reserve fits its limit.

Every workflow stage is a task: initialization/scope, intent analysis,
independent contract review, planning, deterministic validation, each
implementation attempt and review, final verification, confirmation wait,
integration, post-merge verification, and cleanup. Every record exposes ID,
kind/title/status/dependencies, role/logical and runtime agent IDs,
provider/model/capability/effort/reason, binding mode/source/assurance/ID,
timing, context proxies, actual
usage/cost or `null`, evidence/output, reuse/contention, attempts, verification,
and blocker. Only accepted implementation records contain one commit, a
reachability boolean, proof reference, and post-review commit timestamp.

Implementation attempts additionally own lineage, finding/contract outcome,
owner/write scope/prohibitions, interfaces/invariants/failure behavior,
acceptance/checks, worker route, uncommitted diff hash, and changed-input fields.
A review becomes ready only after `pending_review` has a diff hash and observed
checks. Every ready/active/accepted/rejected review binds the attempt ID/number,
same diff hash, observed checks, and nonempty review evidence. Acceptance is for
that exact uncommitted diff; the commit is recorded only after its accepted
review. Rejection preserves both records without a commit. A correction requires
the immediately prior attempt and review rejected, the same lineage/authority/
budget, and changed input. Limit each lineage to three attempts. Mutations are
serial; read-only work may be concurrent through `activeTaskIds[]`.

The reviewer record separates stable logical identity from runtime instance and
binds the orchestrator's explicit or host-guaranteed exact-model binding plus
the ledger's current source, policy, tool, task, and base identities and a
bounded rebuild limit. Provider-bound hosts keep unexposed provider/model values
null and record their binding provenance. Unknown, stale, unguaranteed, or
drifting bindings block. A fresh final verifier never reuses that state.

Each resource lease binds resource ID/type, owner task/attempt, shared/exclusive
mode, acquire/release/expiry, and deterministic recovery. Overlapping exclusive
leases fail; unenforceable hosts serialize and record the fallback. Reuse is off
(`reuseId: null`) unless an authoritative record binds content, revision,
policy, tool, authority, freshness, producer, and output hash. Never reuse
judgment, runtime observation, approval, final, or post-merge checks.

Every update supplies expected revision and run/source/context/Git hashes,
validates the complete transition, increments once, and preserves the last valid
ledger on stale/unknown/contradictory state.

## Dashboard

`state.json` schema 3 is derived from the same validated ledger plus factual
finding/event owners. Top level is `schemaVersion, run, budget, findings, tasks,
events, blockers`; run includes ledger revision, `activeTaskIds`, and next
action. Task views copy ledger identity, provider/model and binding provenance,
status, dependencies,
timing, context/usage, evidence, commit, contention, and blocker without repair.

Copy `assets/progress.html` once. It renders every value with DOM `textContent`
and cannot approve, execute, merge, or delete. Serialize exact state JSON,
base64 it, validate the alphabet, and atomically publish only:

```text
window.__ARQAT_DELIVERY_LOAD__("<base64-json>");
```

The dashboard reloads `state.js` every two seconds. Malformed refreshes retain
the last good view. Never use `innerHTML`, `document.write`, `eval`, remote
assets, forms, network requests, or a server.

## Cleanup Gate

Cleanup requires exact-tip final verification, explicit user confirmation after
the final summary, successful integration/post-merge checks, containment, and a
closed inventory. Any unknown file, symlink/mount escape, changed asset,
incomplete recovery, unreachable accepted commit, or identity mismatch
preserves the entire run and reports the exact path.
