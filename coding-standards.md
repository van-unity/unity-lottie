# Coding Standards

This document is an operating contract for humans and AI agents.

Implement the requested behavior exactly. Use the smallest direct design that preserves ownership, invariants, failure behavior, and the project’s existing contracts.

Overengineering is a defect. It creates false boundaries, hides ownership, increases test surface, spreads behavior across files, and makes later changes harder. Reject it by default.

Follow this document unless a concrete force requires an exception: correctness, security, privacy, accessibility, legal risk, data-loss risk, framework or platform contracts, compatibility, migration constraints, or measured production constraints. If an exception is needed, keep it narrow and state the reason.

“Best practice,” familiarity, convention, appearance, future-proofing, and speculative reuse are not concrete reasons. Testability counts only when the actual hard-to-test boundary is named.

Priority when rules conflict:

> Correctness and safety > Explicit user requirements > Project constraints > Simplicity > Clarity > Measured performance > Brevity > Consistency

Simplicity constrains how required behavior is implemented. It never authorizes dropping, weakening, or silently changing that behavior.

Performance moves ahead of clarity only for measured hot paths or structurally obvious constraints: algorithmic complexity, memory layout, latency, throughput, battery, startup time, binary size, or scale.

---

## 1. AI Operating Contract

Start from the requested observable behavior and acceptance criteria. Do not substitute a nearby behavior that is easier to implement.

Stay inside the requested scope. Do not add adjacent features, speculative compatibility, unrelated cleanup, migrations, or extensibility unless the requested behavior requires them.

Treat pre-existing modifications and untracked files as user-owned. Inspect available status and diffs before and after work. Never discard, revert, overwrite, or absorb unrelated changes. If required edits overlap them unsafely, stop and ask.

If an ambiguity would materially change public behavior, security, privacy, stored data, compatibility, or destructive effects, ask a focused question. For minor reversible details, follow the project’s local conventions and state the assumption.

When a vague action could mean one of several existing operations, do not infer that it combines them—especially when their destructive scope differs. Ask which operation or scope the user intends.

Before editing code, understand the local design already present. Existing code and tests are evidence. Do not normalize the project toward mainstream architecture unless the current code has a concrete pressure that requires it.

For every non-trivial change, complete and emit the Pre-Change Gate defined in `AGENTS.md` before editing. If any field is unclear, read more code or ask a focused question; do not invent a pattern, layer, interface, dependency, or folder to cover uncertainty.

AI agents must not use training-data defaults as justification. Blog-post architecture, Clean Architecture, MVVM, MVC, repositories, services, dependency injection, DTOs, factories, and mappers are not defaults. They are tools that require proof.

Required framework conventions are constraints when they control discovery, lifecycle, generated code, registration, compatibility, or runtime behavior. Optional framework architecture still requires proof from the current project.

When tempted to add structure, ask:

> What current complexity does this hide, what state does it own, or what boundary does it protect?

If the answer is not concrete, do not add the structure.

When changing an existing project:

- preserve the current architecture unless it is the problem being fixed;
- prefer modifying the owning module over creating a parallel abstraction;
- prefer direct calls over indirection when there is one implementation;
- prefer meaningful types and owned state over coordination objects;
- remove ceremony only when it blocks the requested change or the user explicitly requested cleanup;
- do not create a second architecture beside the first.

An AI-generated change is not ready until it provides concrete evidence for every new abstraction, layer, interface, dependency, or pattern. Restating a criterion with persuasive labels is not evidence. The Pre-Change Gate is a concise decision summary, not private chain-of-thought.

---

## 2. Overengineering Rejection Gate

Overengineering must be rejected before code is written.

Do not add any of the following unless the current problem earns it:

- a new layer;
- a new interface or protocol;
- a repository;
- a service object;
- a manager, helper, util, handler, processor, data, or info object;
- a factory;
- a DTO or mapper;
- a dependency-injection container;
- a generic configuration system;
- a base class;
- a general-purpose module;
- a new dependency;
- a file split that only moves code without hiding meaning.

To earn one of these, at least one must be true and supported by current evidence:

- it hides real complexity behind a smaller public API;
- it owns important state or enforces an invariant;
- it protects a real boundary such as filesystem, network, time, randomness, platform APIs, third-party SDKs, persistence, parsing, rendering, protocols, or security;
- it supports multiple real implementations that exist now or are required by a committed near-term change;
- it separates code that demonstrably changes for different reasons;
- it removes duplication of the same concept or invariant after the shared shape is proven;
- it makes expected failure visible and easier to handle correctly.

Name the evidence: the invariant, boundary behavior, current callers, repeated concept, measured constraint, or committed variant. “This criterion applies” is not enough.

The evidence must justify the specific structure being added, not merely the change in general. A boundary may earn a concrete module without earning an interface, layer, factory, or dependency-injection system. State may earn an owner without earning a service object.

The following do not earn abstraction:

- one implementation today and maybe another later;
- easier mocking of internal code;
- matching a tutorial;
- making the folder tree look professional;
- making every class smaller;
- hiding simple code behind a name;
- avoiding a direct dependency that is not actually volatile;
- preparing for unknown future requirements.

Default moves:

- inline shallow wrappers;
- keep linear code together when it reads top to bottom;
- put behavior with the state owner;
- pass concrete dependencies until a separate contract is specifically earned;
- use a function before a class;
- use a concrete type before an interface;
- use a local helper before a reusable utility;
- use the standard library before a dependency;
- delete unused extension points.

Before deleting an extension point, check for public consumers, reflection, generated code, serialization, framework discovery, and configuration-driven use. Deprecate public behavior when compatibility requires it.

### Worked Example

Request: "Add a `--json` output mode to a command that currently prints text."

Pre-Change Gate:

- Behavior: the command can also print its result as JSON.
- State owner: the existing command owns its output.
- Boundary: the existing CLI output/stdout boundary. No new architectural layer is needed.
- Failure mode: an unknown flag still produces the existing usage error; JSON encoding or stdout-write failures use the command’s existing error and non-zero exit path, and diagnostics do not contaminate JSON stdout.
- Smallest place: the existing output function.
- Proof: existing command tests distinguish text and JSON output, usage errors, failure exit paths, and uncontaminated JSON stdout.
- New abstraction/layer/interface/dependency: none.
- Rewrite needed: no.

Overengineered, rejected: introduce an `OutputFormatter` interface, a `TextFormatter` and a `JsonFormatter`, and a `FormatterFactory` that selects one by flag. Justification offered: "so more formats are easy later." The stdout boundary is real, but one local branch can protect it. The hierarchy hides no current complexity, owns no state, and is justified only by possible future formats.

Minimal, chosen: one branch at the existing output site — print the text, or encode and write JSON. Keep diagnostics on stderr and propagate encoding or write failures through the command’s existing error path. Extract only if the formats later acquire independently changing behavior.

---

## 3. Rewrite Permission Gate

Do not perform a broad rewrite unless the user explicitly requested or approved that rewrite.

If the requested change appears to require completely rewriting a feature, module, subsystem, template, public contract, data format, or significant code path, stop and ask for permission first. An explicit request to rewrite that named target already counts as permission.

A rewrite is significant when it replaces ownership, public behavior, persistence meaning, dependency direction, or most of an existing unit instead of making an owner-local change. If the classification is uncertain, ask before proceeding.

Repository contracts and design documents are authoritative evidence. If one identifies the requested change as a broad rewrite, do not overrule it by arguing that the implementation can remain owner-local or fit in one file. A request for new behavior is not rewrite approval unless the user explicitly asks to rewrite or replace the named target.

When stopping for rewrite approval, still emit every Pre-Change Gate field, set `Rewrite needed: yes`, and then ask for permission.

The permission request must be short and include:

- what needs rewriting;
- which standard is currently violated;
- why a rewrite is better than a local fix;
- the smallest safe alternative if permission is not granted.

Proceed only after explicit approval.

This gate prevents standards compliance from becoming a license for large unsolicited cleanup.

---

## 4. Design Evidence

While completing the Pre-Change Gate, also identify impossible states, dependency direction, and the behavior, invariant, or test that will prove the result. If any answer is unclear, read the relevant code, tests, and project instructions. Ask only when the answer would materially change behavior, safety, stored data, compatibility, destructive effects, or the public contract; otherwise follow local convention, state the assumption, and continue.

---

## 5. Architecture

Architecture is not the folder tree. Architecture is the set of decisions that are expensive to change later: boundaries, dependency direction, data ownership, persistence meaning, failure contracts, public APIs, and integration points.

Start from named current forces: system responsibility, data ownership, failure correctness, external integrations, privacy, portability, offline behavior, measured performance constraints, and decisions that would be expensive to reverse.

Start with the smallest architecture that protects expensive decisions. Grow structure only when pressure appears: a decision leaks into multiple places, two concerns demonstrably change for different reasons, a boundary needs another current implementation, test setup is difficult because of confused ownership or a named hard boundary, or a public API is demonstrably unsafe.

### Dependency Direction

Dependency direction is about responsibility, not folder shape.

Keep stable policy independent of volatile mechanisms when that separation protects a real decision. Do not introduce a port or interface solely because an I/O call exists.

- Business rules and invariants should not inherit UI, storage, network, platform, framework, or generated-code details.
- Workflow code may call a concrete mechanism directly when the interaction is simple and local. Define a separate contract only when evidence under Section 2 specifically earns that contract, and define it where the need exists.
- Mechanism code may depend on policy contracts and meaningful types. Filesystems, databases, network clients, clocks, randomness, platform APIs, and third-party SDKs are mechanisms.
- Interface code maps input and output. It should not own durable business rules.
- Composition/startup wires the system together. It may know many modules, but should contain little behavior.

Avoid dependency cycles between modules that should change independently. Mutual recursion inside one cohesive model, parser, schema, or framework composition is not automatically an architecture defect.

### Structure

Use vertical slices when product behavior changes feature by feature. A slice may contain its own rules, workflows, interface code, and mechanism adapters.

Use horizontal layers when building a cohesive library, engine, compiler, protocol implementation, shared runtime, or small app where feature slices would be artificial.

Use any other structure when the project forces justify it. The rule is not slices or layers. The rule is: keep common changes local, keep ownership clear, and keep dependencies flowing from volatile mechanisms toward stable decisions.

### Ownership

Every important piece of state has one owner.

The owner defines the type, invariants, mutation rules, and persistence meaning. Other modules ask the owner through an API; they do not duplicate its rules.

Persistence schemas, wire DTOs, and UI view models are not automatically domain models. They may match only when the meaning truly matches.

---

## 6. Modules And APIs

Prefer deep modules: small public API, real behavior hidden behind it.

Avoid shallow modules: wrappers that expose almost the same surface as the implementation and hide no decision.

Create or extract a module when it hides real complexity, protects a real boundary, owns important state, enforces an invariant, or separates code that changes for different reasons.

A general-purpose module usually needs more than one current consumer or a committed requirement. A hypothetical future consumer does not count. A single-consumer module is still valid when it hides a hard boundary or mental model: parser, state machine, platform adapter, persistence format, protocol, renderer, security boundary, or lifecycle-heavy resource.

A layer must raise the level of abstraction. If `outer.doX(args)` only calls `inner.doX(args)` with the same meaning, the outer layer has no job.

Before adding or retaining a method, class, interface, or file, ask:

> Would inlining this make the caller easier to understand without duplicating an invariant, exposing a boundary, hiding ownership, or coupling code that changes for different reasons?

If yes, inline it. If no, keep the abstraction and name the reason.

Public APIs should:

- expose meaning, not implementation;
- use meaningful types;
- hide storage, transport, retry implementation, cache implementation, platform details, and parsing details;
- expose observable semantics such as freshness, idempotency, deadlines, cancellation, consistency, and failure when callers need them;
- make invalid states hard or impossible;
- make expected failure visible.

---

## 7. Patterns

Patterns are tools, not defaults. Use a pattern only when the current problem has the forces the pattern solves.

Valid patterns include MVVM, MVC, Strategy, Observer, Adapter, Factory, Repository, Command, state machines, actors, dependency injection, and others. None are forbidden. None are automatic.

A pattern must satisfy at least one earning criterion in Section 2 for that specific pattern. Name the current force: ownership, lifecycle, a real boundary, current variants, a required framework constraint, or proven semantic duplication. Familiarity, popularity, convention, and possible future use do not count.

Example: MVVM is useful when UI state, validation, async loading, derived display state, or user interaction logic would otherwise clutter the view or leak into the domain. It is ceremony when the ViewModel only forwards calls and renames fields.

Example: A repository is useful when persistence is a real boundary with meaningful query behavior, failure behavior, caching, transactions, or multiple backends. It is ceremony when it only forwards CRUD calls to one local implementation.

Example: Dependency injection is useful when composition must choose between current implementations or supply a boundary dependency from outside for lifecycle or configuration. It is ceremony when every class receives one concrete collaborator through an interface only because that is common in larger apps.

---

## 8. Data, Types, And Failure

Design data before code. Good data shapes make code obvious. Bad data shapes create conversions, flags, validation, and special cases everywhere.

Make illegal states unrepresentable when the language allows it. Use meaningful types for values with different meanings even when they share a primitive representation.

Avoid generic bags for meaningful state: `Map`, `Object`, `any`, stringly typed data, or unowned global state.

Choose a failure representation that follows the language and framework while preserving these semantics:

- Normal absence: use the language’s conventional explicit representation.
- Expected recoverable failure: use a result, typed error, idiomatic exception, or equivalent mechanism that callers can distinguish without parsing an error message.
- Impossible internal invariant or programmer error: stop the current operation immediately. Terminate the process only when continuing would be unsafe.
- Corrupt external or persisted data: return or report a boundary error, prevent unsafe mutation, and preserve diagnostic evidence when appropriate.
- Forgiving UI or text helpers may normalize edge inputs only when the caller does not need to know they were invalid.
- Parsers, protocols, persistence, indexing, and security-sensitive code must not silently repair inputs the caller needs to know were wrong.

Do not use exceptions as ordinary branching when the language has a clearer idiom. Do not invent a custom `Result` or `Option` abstraction solely to avoid an idiomatic exception. Do not hide corruption by defaulting.

---

## 9. Implementation Discipline

Place complexity at the lowest level that has enough context to resolve it correctly:

- validate at the trust boundary or with the owner of the invariant;
- retry only where idempotency, deadlines, cancellation, transaction state, and retry budget are known;
- map errors at the abstraction boundary whose callers need a different meaning;
- keep platform branching in narrow platform-owned code.

Do not push behavior into a lower layer that lacks the policy context needed to make a correct decision. Callers should look simple because the right owner resolved the complexity, not because correctness was hidden.

Never stack independent retry loops. Never retry a non-idempotent operation without explicit protection against duplicate effects.

Write concrete code first. Extract when a named invariant, boundary, concept, reuse case, or change axis earns it. Repetition count alone neither requires nor forbids extraction: two copies may share one invariant, and three similar blocks may still be unrelated.

Prefer linear code when it reads top to bottom. Split only when the piece is reused, owns an invariant, names a real concept, hides complexity, or reduces what the reader must hold in mind.

Default to immutability. Use mutation when it improves local ergonomics or measured performance. Keep mutation local and owned.

Prefer the standard library for simple, well-understood behavior. Consider a mature dependency for difficult domains such as crypto, compression, complex parsing, protocols, rendering, databases, or platform integration when local or standard-library code creates a concrete correctness, security, compatibility, or maintenance risk. Name that risk before adding the dependency. The category alone is not justification.

Do not implement cryptographic primitives or complex standards from scratch merely to avoid a dependency.

Use async for I/O concurrency. Offload CPU-bound work to workers, threads, isolates, or the platform equivalent only when it can materially block the runtime or violate a measured latency constraint. Small bounded CPU work may remain inline.

Choose appropriate data structures and algorithms early when constraints are obvious. Optimize measured bottlenecks or explicit scale constraints; do not add speculative performance machinery.

Names should be precise, consistent, and distinct. Avoid generic names like `Manager`, `Service`, `Helper`, `Util`, `Handler`, `Processor`, `Data`, or `Info` unless the name says a specific responsibility.

Comments explain why, constraints, contracts, and non-obvious invariants. Delete comments that restate the code.

---

## 10. Tests

Tests describe behavior, not implementation choreography.

For every behavior change, add or update a test that would fail without the change, or identify the existing test that already proves it. If an automated test is not reasonable, state why and perform the nearest meaningful verification.

Each claimed behavior needs a discriminating case: choose inputs and assertions that fail for plausible wrong implementations, not only for the previous implementation. When several properties interact, prove them independently or choose one case that distinguishes each property. For example, an order-preservation test must use data whose required order differs from sorted order.

Run each claimed verification separately, or chain commands so any failure makes the whole invocation fail. Never let a later successful command mask an earlier failure.

Only report a check as passed when you ran that exact check in this task and observed success on the final working state. After any later mutation, rerun affected checks; label unrun or inconclusive checks explicitly.

Test:

- domain rules and invariants;
- application behavior;
- important failure paths;
- boundary adapters where mapping, authentication, serialization, configuration, or integration bugs would matter.

Do not test generated internals or trivial data holders merely to increase line coverage. Test the observable owned behavior around generated code and third-party glue when that behavior can fail.

Use test doubles only at real boundaries such as filesystem, persistence, network, time, randomness, process, platform APIs, and third-party services. A boundary contract may be owned by the project. Prefer small fakes or stubs over mocks of call choreography. Do not mock internal calls merely to test that the same calls occurred.

Do not add interfaces only to mock internal code. If testing requires heroic setup, first inspect ownership and boundaries. The design may be confused, but the fix is not automatically a mockable abstraction.

Tests should be fast and deterministic. Make them safe to run in parallel when practical; explicitly serialize tests that inherently own process-wide, hardware, migration, or shared integration state. A flaky test is a broken test.

TDD is optional. Documentation-only changes, generated internals, and behavior guaranteed by the toolchain may use a more appropriate verification than a new automated test.

---

## 11. Starting Or Evolving A Codebase

For a new project:

1. Define the system boundary.
2. Name the core concepts, state, and invariants.
3. Choose slices, layers, or a hybrid based on axis of change.
4. Set dependency direction.
5. Identify real boundaries. Add a port only when a separate contract is specifically earned under Section 2.
6. Implement one thin end-to-end behavior.
7. Add tests where the rules live.

For an existing project:

1. Understand the current structure before changing it.
2. Make the smallest owner-local change that satisfies the request.
3. Update the affected failure behavior and tests.
4. Defer unrelated architecture, cleanup, data-shape, and performance work.

---

## 12. AI Failure Modes To Avoid

Do not produce:

- an easier nearby behavior instead of the requested behavior;
- future-proof abstractions without current pressure;
- one-implementation interfaces without specific evidence that a separate contract is required;
- generic `Manager`, `Service`, `Helper`, or `Util` shells, decorative DTOs, mappers, factories, repositories, or dependency-injection containers;
- tiny private methods that split clear linear logic;
- defensive `try/catch` around code that cannot fail or null checks for states the type system excludes;
- mocks for internal code;
- dependencies for trivial helpers;
- comments or docstrings that paraphrase the body;
- tutorial architecture or broad rewrites when a small owner-local change solves the behavior;
- public API or extension points for private or speculative convenience;
- deletion of extension points without checking public, reflective, generated, serialized, framework, and configuration-driven consumers;
- generic naming that hides responsibility;
- code that looks conventional but has weaker ownership.

A change is ready when:

- the requested behavior and acceptance criteria are satisfied;
- no unrelated feature or cleanup was added;
- the state owner is clear;
- mechanism details do not leak into stable policy without a named justification;
- public APIs expose meaning without unnecessary mechanism details;
- failure modes are intentional;
- abstractions and dependencies have earned their place;
- important changed behavior has proportionate verification;
- the change can pass the overengineering rejection gate;
- broad rewrites, if needed, were explicitly approved.

When summarizing a non-trivial change, state:

- the behavior changed;
- the files changed;
- the exact verification commands or checks run, and their outcomes;
- every new abstraction, interface, dependency, layer, or pattern, or explicitly say that none were added;
- any assumption or intentionally deferred work that affects the result, or explicitly say: "Assumptions/deferred work: none."
