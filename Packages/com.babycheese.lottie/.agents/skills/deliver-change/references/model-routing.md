# Capability And Effort Routing

Use the strongest available capability for the orchestrator, intent analyst,
independent contract reviewer, task planner, dedicated task reviewer, and fresh
final verifier, normally at high effort. Only implementation workers choose the
least costly eligible model and effort. Model capability and effort are
independent axes.

## Abstract Capability Floors

- `C0 mechanical`: deterministic formatting, generated updates, exact renames,
  or narrow edits with complete instructions and strong checks.
- `C1 bounded`: one-owner implementation with explicit behavior, nearby tests,
  and no unresolved interface or migration judgment.
- `C2 cross-boundary`: multiple owners, interface changes, nonlocal invariants,
  unfamiliar architecture, or substantial planning/review judgment.
- `C3 critical`: security/privacy, destructive data behavior, irreversible
  migration, critical compatibility, or subtle independent final verification.

Classify risk, ambiguity, topology, tools, context size, output complexity, and
required independence before viewing candidate price. Map the host's currently
available models to these abstract capabilities using observed configuration or
calibration, not a permanent provider-name table.

## Effort Floors

- `low`: exact mechanical or calibrated bounded work;
- `medium`: ordinary implementation and review with limited alternatives;
- `high`: cross-boundary reasoning, ambiguity resolution, migrations, subtle
  equivalence/removal review, or consequential verification;
- higher host settings only when high is ineligible and evidence names why.

Resolve strongest capability from observed host configuration, independent of
candidate price. For a worker only, choose lowest expected total cost after
capability, context, tool, effort, and authority gates.

## Agent Binding

Before any model call, create a strong-role binding with `bindingMode`,
`providerSource`, `bindingAssurance`, and `bindingId`:

- Use `explicit` when the exact model can be selected. Multi-provider hosts must
  also select and record the exact provider. Provider-bound hosts record a null
  provider with `providerSource: host_bound` instead of inventing a value.
- Use `inherited` only when the host guarantees that children inherit the
  orchestrator's exact model. Record hidden provider/model as null and use
  `bindingAssurance: host_guaranteed`.

The reviewer reuses the same binding ID. Explicit bindings reselect their exact
values; inherited bindings use the same guaranteed inheritance mechanism.
Absence of a provider selector alone never blocks a provider-bound Codex or
Claude host. Block when provider selection is required on a multi-provider host,
model selection/inheritance is unguaranteed, or the reviewer binding drifts.

## Role Rules

- Intent analysis and independent contract review use strongest capability. The
  latter checks mode, behavior, compatibility, data, rollback, and destruction.
- Planning uses strongest capability once; deterministic validation is not a
  model call and cannot approve or rewrite task semantics.
- A worker uses the floor derived from its single task, never the whole feature.
- Every task review uses one logical review-only identity on the orchestrator's
  exact model binding, even when its runtime instance is rebuilt.
- Final verification uses a fresh agent at strongest capability.
- Reviewer/verifier independence is an eligibility gate, not an optional bonus.

## Retry And Stop

Allow at most three attempts for a task and two final-verification cycles.
Classify failure before retry: missing context repairs context; insufficient
reasoning raises effort; capability failure raises capability; an invalid task
returns to planning; authorization conflict stops for the owner; one transient
tool/provider failure may retry. Two equivalent failures or an unchanged input
stop instead of spending again.

Reserve worst-case budget before dispatch. If no eligible candidate fits the
remaining call, context, output, time, or cost budget, transition to
`budget_exhausted` or `blocked`; never silently downgrade a risk gate. Record
actual model identity and usage when exposed, otherwise `null`. Capability
labels and model confidence are not probabilities or guarantees of success.
