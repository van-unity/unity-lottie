# Coding Standards

The source of truth for how to structure projects and write code: simple, deep, fast where it matters, and hostile to fashionable overengineering.

This document is written for humans and AI agents. AI agents must treat it as an operating contract, not as background advice.

The default design is the smallest direct design that correctly preserves ownership, invariants, and failure behavior.

Overengineering is a defect. It creates false boundaries, hides ownership, increases test surface, spreads behavior across files, and makes later changes harder. Reject it by default.

Follow this document unless a concrete force requires an exception: correctness, security, privacy, accessibility, legal risk, data-loss risk, platform constraints, compatibility, migration constraints, or measured production constraints. If an exception is needed, keep it narrow and state the reason.

Vague reasons do not count:

- "best practice"
- "future-proofing"
- "the tutorial did it"
- "this pattern is standard"
- "it might be useful later"
- "this looks more professional"
- "this is how apps are usually structured"
- "this will make it easier to test" without naming the actual hard-to-test boundary

Priority when rules conflict:

> Correctness > Simplicity > Clarity > Performance where it matters > Brevity > Consistency

Performance moves ahead of clarity only for measured hot paths or structurally obvious constraints: algorithmic complexity, memory layout, latency, throughput, battery, startup time, binary size, or scale.

---

## 1. AI Operating Contract

Before editing code, an AI agent must understand the local design already present. Existing code is evidence. Do not normalize it toward a mainstream architecture unless the current code has a concrete pressure that requires it.

For non-trivial changes, first identify:

1. the behavior being changed;
2. the owner of the relevant state;
3. the boundary being crossed, if any;
4. the expected failure mode;
5. the smallest place where the change can live.

If these are unclear, do not fill the gap with a pattern, layer, interface, dependency, or new folder. Clarify the design by reading more code or asking a focused question.

AI agents must not use training-data defaults as justification. Framework conventions, blog-post architecture, Clean Architecture, MVVM, MVC, repositories, services, dependency injection, DTOs, factories, and mappers are not defaults. They are tools that require proof.

When tempted to add structure, ask:

> What current complexity does this hide, what state does it own, or what boundary does it protect?

If the answer is not concrete, do not add the structure.

When changing an existing project:

- preserve the current architecture unless it is the problem being fixed;
- prefer modifying the owning module over creating a parallel abstraction;
- prefer direct calls over indirection when there is one implementation;
- prefer meaningful types and owned state over coordination objects;
- remove ceremony when touching code that already has it;
- do not create a second architecture beside the first.

An AI-generated change is not ready until it can explain why the design is not overengineered.

Before any non-trivial change, emit this analysis as the Pre-Change Gate block defined in `AGENTS.md`. An unstated analysis is not enforceable.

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

To earn one of these, at least one must be true:

- it hides real complexity behind a smaller public API;
- it owns important state or enforces an invariant;
- it protects a real boundary such as filesystem, network, time, randomness, platform APIs, third-party SDKs, persistence, parsing, rendering, protocols, or security;
- it supports multiple real implementations that exist now or are required by a committed near-term change;
- it separates code that changes for different reasons;
- it removes real duplication after the repeated shape is proven;
- it makes expected failure visible and easier to handle correctly.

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
- pass concrete dependencies until a real boundary needs a contract;
- use a function before a class;
- use a concrete type before an interface;
- use a local helper before a reusable utility;
- use the standard library before a dependency;
- delete unused extension points.

### Worked Example

Request: "Add a `--json` output mode to a command that currently prints text."

Pre-Change Gate:

- Behavior: the command can also print its result as JSON.
- State owner: the existing command owns its output.
- Boundary crossed: none. This is stdout formatting, not a new boundary.
- Failure mode: unchanged; an unknown flag still produces the existing usage error.
- Smallest place: the existing output function.
- New abstraction/dependency: none.
- Rewrite needed: no.

Overengineered, rejected: introduce an `OutputFormatter` interface, a `TextFormatter` and a `JsonFormatter`, and a `FormatterFactory` that selects one by flag. Justification offered: "so more formats are easy later." This is the "one implementation today and maybe another later" and "preparing for unknown future requirements" rejection. Two formats, both known now, chosen at one point, earn nothing: the interface hides no complexity, owns no state, protects no boundary.

Minimal, chosen: one branch at the existing output site — print the text, or print the encoded JSON. Linear, top to bottom, one obvious place to change. If a third format later brings genuinely divergent behavior, extract then, against real pressure.

---

## 3. Rewrite Permission Gate

Do not perform broad rewrites only to comply with these standards.

If a feature, module, subsystem, or significant code path needs to be completely rewritten to comply with these standards, stop and ask for permission first.

The permission request must be short and include:

- what needs rewriting;
- which standard is currently violated;
- why a rewrite is better than a local fix;
- the smallest safe alternative if permission is not granted.

Proceed only after explicit approval.

This gate prevents standards compliance from becoming a license for large unsolicited cleanup.

---

## 4. Thinking Loop

Before designing or editing code, answer these questions:

1. What behavior must exist?
2. What data exists, who owns it, and what states must be impossible?
3. What boundaries exist: UI, storage, network, platform, time, randomness, third-party systems, protocols?
4. Which parts change for the same reason, and which change for different reasons?
5. Which direction should dependencies point?
6. What failures are expected, and how will callers know?
7. What behavior or invariant proves this works?

If these answers are unclear, simplify the problem first. Do not invent architecture to cover uncertainty.

---

## 5. Architecture

Architecture is not the folder tree. Architecture is the set of decisions that are expensive to change later: boundaries, dependency direction, data ownership, persistence meaning, failure contracts, public APIs, and integration points.

Start from forces, not stack:

- What is this system responsible for?
- What data does it own?
- What must remain correct under failure?
- What can be eventually consistent?
- What must be portable, private, offline, fast, small, or scalable?
- What external systems does it touch?
- Which decisions would be expensive to reverse?

Start with the smallest architecture that protects expensive decisions. Grow structure only when pressure appears: a decision leaks into multiple places, two concerns change for different reasons, a boundary needs another implementation, tests require heroic setup, or a public API becomes unsafe.

### Dependency Direction

Dependency direction is about responsibility, not folder shape.

Stable policy should not depend on volatile mechanisms:

- Business rules and invariants should not depend on UI, storage, network, platform APIs, framework glue, or generated code.
- Workflow code should not depend directly on concrete mechanisms when a real boundary exists; define the contract where the need exists.
- Mechanism code may depend on policy contracts and meaningful types. Filesystems, databases, network clients, clocks, randomness, platform APIs, and third-party SDKs are mechanisms.
- Interface code maps input and output. It should not own durable business rules.
- Composition/startup wires the system together. It may know many modules, but should contain little behavior.

Keep dependencies acyclic. If two modules need each other, the boundary is wrong or a shared concept is missing.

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

A general-purpose module usually needs more than one plausible consumer. A single-consumer module is still valid when it hides a hard boundary or mental model: parser, state machine, platform adapter, persistence format, protocol, renderer, security boundary, or lifecycle-heavy resource.

A layer must raise the level of abstraction. If `outer.doX(args)` only calls `inner.doX(args)` with the same meaning, the outer layer has no job.

Before adding a method, class, interface, or file, ask:

> Would inlining this make the caller easier or harder to understand?

If easier, inline it. If harder, keep the abstraction.

Public APIs should:

- expose meaning, not implementation;
- use meaningful types;
- hide storage, transport, retries, cache, platform details, and parsing details;
- make invalid states hard or impossible;
- make expected failure visible.

---

## 7. Patterns

Patterns are tools, not defaults. Use a pattern only when the current problem has the forces the pattern solves.

Valid patterns include MVVM, MVC, Strategy, Observer, Adapter, Factory, Repository, Command, state machines, actors, dependency injection, and others. None are forbidden. None are automatic.

A pattern is justified when it:

- clarifies ownership;
- separates rendering from presentation state or domain policy;
- hides a real boundary;
- manages lifecycle or state;
- supports real variants or multiple implementations;
- removes real duplication;
- matches the grain of the framework without leaking policy into mechanism.

A pattern is not justified because it is familiar, impressive, common in tutorials, popular in the ecosystem, or might be useful later.

Example: MVVM is useful when UI state, validation, async loading, derived display state, or user interaction logic would otherwise clutter the view or leak into the domain. It is ceremony when the ViewModel only forwards calls and renames fields.

Example: A repository is useful when persistence is a real boundary with meaningful query behavior, failure behavior, caching, transactions, or multiple backends. It is ceremony when it only forwards CRUD calls to one local implementation.

Example: Dependency injection is useful when composition must choose between real implementations or isolate real boundaries. It is ceremony when every class receives one concrete collaborator through an interface only because that is common in larger apps.

---

## 8. Data, Types, And Failure

Design data before code. Good data shapes make code obvious. Bad data shapes create conversions, flags, validation, and special cases everywhere.

Make illegal states unrepresentable when the language allows it. Use meaningful types for values with different meanings even when they share a primitive representation.

Avoid generic bags for meaningful state: `Map`, `Object`, `any`, stringly typed data, or unowned global state.

Failure policy:

- Normal absence: use nullable, `Option`, or the language equivalent.
- Expected recoverable failure: use `Result`, typed errors, or the language equivalent.
- Programmer error, corrupted state, or impossible contract violation: fail fast.
- Forgiving UI or text helpers may normalize edge inputs.
- Parsers, protocols, persistence, indexing, and security-sensitive code should not silently repair inputs the caller needs to know were wrong.

Do not throw exceptions for routine outcomes. Do not hide corruption by defaulting.

---

## 9. Implementation Discipline

Pull complexity downward. Edge cases, retries, validation, platform branching, and error mapping belong at the lowest layer that can resolve them. Callers should look simple.

Write concrete code first. Extract only after the repeated shape is real. Two copies may be coincidence; three copies usually reveal a pattern.

Prefer linear code when it reads top to bottom. Split only when the piece is reused, owns an invariant, names a real concept, hides complexity, or reduces what the reader must hold in mind.

Default to immutability. Use mutation when it improves local ergonomics or measured performance. Keep mutation local and owned.

Use dependencies for hard problems: parsing, crypto, compression, networking, rendering, databases, protocols, platform integration. Prefer local code for simple, well-understood behavior. Every dependency is a long-term commitment.

Use async for I/O concurrency, not CPU work. CPU-bound work needs workers, threads, isolates, or the platform equivalent.

Design for performance from the start by choosing good data structures and algorithms. Optimize hard only where measurement or obvious scale constraints justify it.

Names should be precise, consistent, and distinct. Avoid generic names like `Manager`, `Service`, `Helper`, `Util`, `Handler`, `Processor`, `Data`, or `Info` unless the name says a specific responsibility.

Comments explain why, constraints, contracts, and non-obvious invariants. Delete comments that restate the code.

---

## 10. Tests

Tests describe behavior, not implementation choreography.

Test:

- domain rules and invariants;
- application behavior;
- important failure paths;
- boundary adapters where bugs would matter.

Do not pretend to cover generated code, trivial data holders, or glue that only calls a third-party API.

Mock only real boundaries: filesystem, network, time, randomness, platform APIs, third-party services. Do not mock your own code to test your own code.

Do not add interfaces only to mock internal code. If testing requires heroic setup, first inspect ownership and boundaries. The design may be confused, but the fix is not automatically a mockable abstraction.

Tests should be fast, deterministic, and safe to run in parallel. A flaky test is a broken test.

TDD is optional. Tests shipping with the code is not.

---

## 11. Starting Or Evolving A Codebase

For a new project:

1. Define the system boundary.
2. Name the core concepts, state, and invariants.
3. Choose slices, layers, or a hybrid based on axis of change.
4. Set dependency direction.
5. Identify real boundaries and add ports only there.
6. Implement one thin end-to-end behavior.
7. Add tests where the rules live.
8. Compress after reality appears.

For an existing project:

1. Understand the current structure before changing it.
2. Do not create a second architecture beside the first.
3. Remove ceremony abstractions.
4. Deepen modules and clarify ownership.
5. Pull complexity downward.
6. Make failure modes intentional.
7. Improve data structures.
8. Add or fix behavior tests.
9. Do performance work last unless correctness depends on it.

---

## 12. AI Failure Modes To Avoid

Do not produce:

- future-proof abstractions without current pressure;
- one-implementation interfaces unless they protect a real boundary;
- generic `Manager`, `Service`, `Helper`, or `Util` shells;
- dependency-injection containers for projects that do not need them;
- tiny private methods that split clear linear logic;
- defensive `try/catch` around code that cannot fail;
- null checks for values the type system guarantees;
- mocks for internal code;
- DTOs, mappers, factories, repositories, or patterns as decoration;
- dependencies for trivial helpers;
- comments or docstrings that paraphrase the body;
- architecture copied from a tutorial instead of derived from the problem;
- broad rewrites when a small owner-local change solves the behavior;
- new public API surface for private convenience;
- speculative extension points;
- generic naming that hides responsibility;
- code that looks conventional but has weaker ownership.

A change is ready when:

- the state owner is clear;
- dependencies point toward policy, not mechanism;
- public APIs hide real complexity;
- failure modes are intentional;
- abstractions and dependencies have earned their place;
- important behavior is tested;
- the change can pass the overengineering rejection gate;
- broad rewrites, if needed, were explicitly approved.

When summarizing a non-trivial change, explicitly mention any new abstraction, interface, dependency, layer, or pattern. If none were added, say so.

> Version 4.0. Tech-stack agnostic. AI-enforceable. Anti-overengineering by default. Broad rewrites require permission.

