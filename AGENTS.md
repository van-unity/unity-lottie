# Agent Contract

Mandatory for every AI agent in this Arqat-initialized repository. Apply by default; the user need not repeat it.

If `PROJECT_GUIDANCE.md` exists, read it before changes. It is user-owned: follow it as project evidence, preserve it, and edit it only when explicitly asked.

## Behavior And Scope Gate

Implement the requested behavior and acceptance criteria exactly. Do not substitute an easier nearby behavior.

Stay within requested scope. Add no adjacent features, speculative compatibility, unrelated cleanup, migrations, or extensibility unless required.

Ask when ambiguity affects public behavior, security, privacy, stored data, compatibility, or destructive effects. Never combine vague destructive operations. Otherwise follow conventions, state the assumption, and continue.

Treat pre-existing modifications and untracked files as user-owned. Inspect available status and diffs before and after work. Never discard, revert, overwrite, or absorb unrelated changes. If required edits overlap them unsafely, stop and ask.

## Pre-Change Gate

Before editing, understand the existing local design; code is evidence.

A change is trivial only when one file changes with no new public API, file, dependency, ownership, or control flow. Everything else is non-trivial.

Before any non-trivial change, output this block. Do not edit code before it exists:

- Behavior: what changes.
- State owner: who owns the affected state.
- Boundary: which boundary is crossed, or "none".
- Failure mode: the expected failure and how the caller learns of it.
- Smallest place: the one module the change can live in.
- Proof: the behavior, invariant, or test that will prove the result.
- New abstraction/layer/interface/dependency: "none", or name it and the earning criterion it meets.
- Rewrite needed: "no", or "yes"; after the complete block, STOP and ask permission.

If you cannot fill a line, read more code or ask. Never invent structure to fill it.

For each new abstraction, layer, interface, dependency, or pattern, name current evidence that earns it. A boundary can earn a concrete module without earning indirection.

Read `coding-standards.md` before non-trivial design or implementation changes.

After context summary or compaction, re-read this file and re-emit the gate before resuming non-trivial work.

## Overengineering Rejection Gate

Overengineering is a defect.

Do not add any of the following unless the current problem earns it:

- a new layer;
- a new interface or protocol;
- a service object;
- a repository;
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
- it separates code that changes for different reasons;
- it removes real duplication after the repeated shape is proven;
- it makes expected failure visible and easier to handle correctly.

If the reason is only "best practice", "future-proofing", "standard architecture", "easier to mock", or "might be useful later", do not add it.

## Rewrite Permission Gate

Do not perform a broad rewrite unless the user explicitly requested or approved that rewrite.

If the change appears to require completely rewriting a feature, module, subsystem, template, public contract, data format, or significant code path, stop and ask for permission first. An explicit request to rewrite that named target already counts as permission.

A rewrite is significant when it replaces ownership, public behavior, persistence meaning, dependency direction, or most of an existing unit. If uncertain, ask.

Repository contracts decide rewrite classification; a behavior request alone is not rewrite approval.

The permission request must be short and include:

- what needs rewriting;
- which standard is currently violated;
- why a rewrite is better than a local fix;
- the smallest safe alternative if permission is not granted.

Proceed only after explicit approval.

## Architecture Preservation Gate

Do not normalize toward mainstream training-data architecture. Preserve the current architecture unless it is the problem being fixed.

Prefer:

- modifying the state owner over creating a parallel abstraction;
- direct calls over indirection when there is one implementation;
- meaningful types over generic bags;
- local helpers over reusable utilities;
- concrete code before extraction;
- deleting unused extension points only after checking public, reflective, generated, serialized, framework, and configuration-driven consumers.

Deprecate public behavior when compatibility requires it.

## Dependency Gate

Prefer the standard library for simple, well-understood behavior.

Consider a mature dependency for difficult domains only when local or standard-library code creates a concrete correctness, security, compatibility, or maintenance risk. Name that risk before adding the dependency; the domain category alone is not justification.

Do not implement cryptographic primitives or complex standards from scratch merely to avoid a dependency.

## Testing And Verification

Test behavior, not implementation choreography.

For every behavior change, add or identify a test that fails without it. If automation is unreasonable, state why and perform the nearest meaningful check.

Each test must distinguish its claimed behavior from plausible wrong results; order tests, for example, must use unsorted expected data.

Run each claimed verification separately, or chain commands so any failure makes the whole invocation fail. Never let a later successful command mask an earlier failure.

Only report a check as passed when you ran that exact check in this task and observed success on the final working state. After any later mutation, rerun affected checks; label unrun or inconclusive checks explicitly.

Mock only real boundaries: filesystem, network, time, randomness, platform, and third-party services. Do not add interfaces for internal mocks.

## Final Self-Check

For non-trivial changes, your final response must include:

- what behavior changed;
- files changed;
- exact verification commands or checks run, and their outcomes;
- every new abstraction, layer, interface, pattern, or dependency added, or: "New abstractions/layers/interfaces/dependencies: none.";
- assumptions or intentionally deferred work that affect the result, or: "Assumptions/deferred work: none."

Before finishing, confirm the request is satisfied, scope stayed exact, and changed behavior has proportionate verification.

## Unity Generated File Boundaries

This project uses Arqat's Unity project ignore profile.

Do not inspect, summarize, index, or modify generated Unity cache/build paths unless the user explicitly asks for one of them.

Scope file discovery and recursive searches to the authored roots needed for the task, normally `Assets/`, `Packages/`, and `ProjectSettings/`. Never start recursive discovery or content searches at the repository root, because that can traverse generated paths.

- `Library/`
- `Temp/`
- `Obj/`
- `Logs/`
- `Build/`
- `Builds/`
- `UserSettings/`
- `MemoryCaptures/`
- `Recordings/`
- `.vs/`
- `.idea/`
- `.gradle/`
- `*.csproj`
- `*.sln`
- `*.user`
- `*.booproj`
- `*.pidb`
- `*.svd`
- `*.pdb`
- `*.mdb`
- `*.opendb`
- `*.VC.db`
- `*.apk`
- `*.aab`
- `*.unitypackage`
- `sysinfo.txt`

Explicit user authorization does not override provider enforcement. If a requested path is blocked, do not claim access: name the blocking control and ask the user to supply the content or choose an explicit temporary access method. Restart Gemini CLI after any `.geminiignore` change.

Only Gemini CLI tools that respect `.geminiignore` apply that file's project-root patterns; other tools may still access these paths.
Claude Code applies project-root `Read(...)` and `Edit(...)` deny rules from `.claude/settings.json` to its built-in file tools. By default those rules do not block Bash subprocesses. Claude Code sandboxing can merge them into an operating-system-enforced Bash boundary, but Arqat does not enable or manage that sandbox.
Codex currently has no supported project-local hard ignore file, so this section is the mandatory Codex boundary.
