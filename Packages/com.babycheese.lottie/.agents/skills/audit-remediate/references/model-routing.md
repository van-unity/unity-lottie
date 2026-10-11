# Model And Effort Routing

Read this before selecting any agent. Resolve one typed strong-role binding
before dispatch. Prefer explicit provider/model selection when the host exposes
it. A provider-bound host such as Codex or Claude may instead use its documented
exact-model inheritance. Absence of a separate provider selector is not a
blocker when the host itself fixes the provider.

## Objective

Use the strongest available capability for the orchestrator and every
judgment/control role. The dedicated reviewer uses the orchestrator's exact
model binding. Only implementation workers use the cheapest eligible model and
lowest supported effort. Model capability and effort are independent axes.

Do not hardcode commercial model names into task packets. At run start, map the
host's available models to capability profiles from current tool metadata,
organization allowlists, and observed evaluation history. Aliases are
observations, not stable identities.

## Agent Binding

Every model task records `bindingMode`, `providerSource`, `bindingAssurance`,
and `bindingId`:

- `explicit`: select the model; multi-provider hosts also select the provider.
  A provider-bound host records provider `null` and source `host_bound`.
- `inherited`: only when the host guarantees the child's exact parent model;
  record provider/model `null`, source `host_bound`, assurance
  `host_guaranteed`.

The reviewer reuses the orchestrator's binding: inherit again or reselect exact
values. Block only when a multi-provider host lacks provider selection, exact
model selection/inheritance is unavailable, or reviewer binding drifts. Never
infer hidden values from branding, prose, aliases, or model output.

## Capability Profiles

| Profile | Suitable work | Exclusions |
|---|---|---|
| C0 mechanical | exact edits, formatting, inventory, deterministic transforms | design judgment, ambiguous behavior, weak tests |
| C1 bounded | one owner, familiar pattern, explicit failures, discriminating tests | cross-cutting policy, novel architecture, critical risk |
| C2 complex | several interacting concepts, debugging, reconciliation, planning, incomplete local evidence | adversarial or critical decisions beyond measured performance |
| C3 frontier | security/privacy, migrations, concurrency, destructive behavior, broad architecture, final review of critical changes | none within authorized tools, but still requires evidence |

Effort profiles are `low`, `medium`, `high`, and, only when supported and
justified, `xhigh` or `max`.

## Task Classification

Record these features before routing:

- role and mutation permission;
- risk: low, medium, high, critical;
- ambiguity and novelty;
- number of state owners and boundary crossings;
- dependency and control-flow depth;
- context words/bytes and evidence dispersion;
- quality of specifications and discriminating tests;
- reversibility and cost of a wrong result;
- required judgment versus mechanical execution;
- similar-task success evidence for candidate model/effort pairs.

Count semantic boundaries, not just files/owners: authored versus canonical
forms, absence versus explicit defaults, parser/serializer asymmetry, state
transitions, and shared-helper callers can require multi-concept reasoning
inside one module. Record observed source addresses separately from causal
hypotheses. Unresolved ownership or a missing proof oracle is
`not_dispatchable`, even on C3. Multi-representation or authored-data-loss risk
requires at least C2/high as a provisional uncalibrated floor; irreversible
loss remains C3/high. This is a safety policy, not measured model performance.

Hard routing rules:

- orchestrator: the strongest available capability and a valid strong binding;
- primary/blind auditor, reconciler, and task planner: that same strongest
  capability, normally high effort for their judgment work;
- dedicated task reviewer: the orchestrator's exact model binding;
- final verifier: a fresh agent at the strongest available capability;
- bounded implementation: C1 with medium effort unless measurements justify low;
- mechanical implementation with exact transform and proof: C0 with low effort;
- critical worker work: C3 with high effort or stronger.

The blind auditor may use a different model family only at the same strongest
capability and when the host/resource budget permits it. Otherwise use a clean
independent context and disclose correlated-model risk. Never downgrade a
control role to recover spent budget.

## Cheapest Eligible Selection

This selection algorithm applies only to implementation workers.

1. Eliminate candidates below the hard floor, context capacity, tool needs,
   repository/provider policy, or available evidence calibration.
2. For remaining candidates, choose the lowest observed expected total cost,
   including retries—not merely the lowest price or nominal token count.
3. Select the lowest effort with noninferior success evidence for the task
   class. When no calibration exists, use the profile's default floor and label
   the choice provisional.
4. Record rejected cheaper candidates and the specific failed gate. Do not write
   generic reasons such as "stronger is better."
5. Reserve enough remaining run budget for the fixed strongest reviewer and
   fresh final verifier before dispatch.

Never convert model marketing, retrieval scores, or model-authored confidence
into a success probability. "Eligible" means it cleared declared evidence
gates, not that success is guaranteed.

## Escalation

A failed attempt must be classified:

- missing/wrong context: repair the evidence packet; do not change model first;
- insufficient reasoning: increase effort one step on the same eligible model;
- capability failure: move one capability tier;
- malformed output or transient tool/provider failure: retry once only when the
  call is idempotent and total deadline permits;
- invalid task boundary: use the single read-only diagnosis/replan allowance;
- repository or authorization conflict: stop for the owner.

Allow at most three attempts for a task. This limit covers its entire lineage,
including corrective IDs. Each attempt records changed input,
model, effort, token/cost observations, result, review, and escalation reason.
Two equivalent failures with unchanged evidence end the task as blocked.
Before retry, record observed failure, hypothesis, evidence addresses, and the
classification above. Escalate only for demonstrated reasoning/capability
failure, not missing coverage. Unknown causes may use diagnosis; if it remains
unresolved, block. No unchanged call or reset counter is permitted.

Do not downgrade any judgment/control role to recover budget already spent.
If their reserved budget is unavailable, stop as `budget_exhausted` with the
implementation unmerged.

## Learning Without Hidden Memory

Use only explicit, reviewable evaluation records to calibrate future routing.
Key them by task-class features, model identity/version, effort, context policy,
verification outcome, tokens, cost, and latency. Do not learn from self-reported
confidence or retain source content as global memory.

Routing changes require paired representative evaluation. A cheaper route ships
only when quality, safety, authority, and high-risk slices are noninferior and
the token/cost reduction is material.
