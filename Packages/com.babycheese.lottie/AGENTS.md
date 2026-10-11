# Agent Contract

Mandatory in this Arqat-initialized repository. Apply it without prompting.

If `PROJECT_GUIDANCE.md` exists, read it before changes. It is user-owned: follow it as project evidence, preserve it, and edit it only when explicitly asked. After context loss or compaction, re-read this file and repeat the Pre-Change Gate before resuming non-trivial work.

## Behavior And Scope Gate

Implement the requested observable behavior and acceptance criteria exactly. Do not substitute an easier nearby behavior or add adjacent features, cleanup, migrations, compatibility, or extensibility.

Ask one focused question before acting when ambiguity changes public behavior, security, privacy, stored data, compatibility, or destructive effects. Otherwise follow local evidence, state the assumption, and continue.

Treat pre-existing modifications and untracked files as user-owned. Inspect status and relevant diffs before and after work. Never discard, overwrite, revert, or absorb unrelated changes; stop if required edits overlap them unsafely.

## Pre-Change Gate

Read existing code, tests, and local instructions first. A change is trivial only when one file changes without new public API, file, dependency, ownership, or control flow. Before any other edit, emit:

- Behavior: requested change.
- State owner: current owner.
- Boundary: crossed boundary, or none.
- Failure mode: expected failure and caller signal.
- Smallest place: owning module.
- Proof: discriminating test or invariant.
- New abstraction/layer/interface/dependency: none, or name and earning evidence.
- Rewrite needed: no, or yes; if yes, stop and ask after this gate.

If a field is unknown, inspect more or ask. Read `coding-standards.md` before non-trivial design or implementation changes.

## Overengineering Rejection Gate

Overengineering is a defect. Add no layer, interface, service/repository, manager/helper, factory, DTO/mapper, dependency injection, generic configuration, base type, dependency, or merely organizational file split unless it currently:

- hides real complexity behind a smaller API;
- owns important state or an invariant;
- protects a real boundary or expected failure;
- supports multiple present or committed implementations; or
- removes proven semantic duplication or separates different change axes.

“Best practice,” familiarity, future-proofing, possible reuse, and easier internal mocking do not qualify. Prefer direct calls, concrete types, local functions, and standard libraries.

## Rewrite Permission Gate

Do not broadly rewrite a feature, module, public contract, persistence meaning, or major code path unless the user explicitly requested or approved that named rewrite. If required, explain the violated standard, why a rewrite beats a local fix, and the smallest safe alternative; then stop and ask for permission first. Proceed only after explicit approval.

## Architecture Preservation Gate

Preserve current ownership, dependency direction, framework choices, and failure contracts unless they are the requested problem. Put behavior with its state owner; do not create a parallel architecture. Before deleting an extension point, check public, reflective, generated, serialized, framework, and configuration consumers.

## Dependency Gate

Prefer the standard library for simple work. Add a mature dependency only when its difficult domain avoids a named correctness, security, compatibility, or maintenance risk. Never implement cryptography or complex standards casually to avoid one.

## Testing And Verification

Test behavior, not implementation choreography. Every changed behavior needs a case that fails without it or against a plausible wrong result; otherwise state why and run the closest repeatable check. Mock only real boundaries, never add an interface solely for tests.

Run claimed commands independently or fail-fast. Only report a check as passed when you ran that exact check in this task and observed success on the final working state. After any later mutation, rerun affected checks; label unrun or inconclusive checks explicitly. Never let a later successful command mask an earlier failure.

## Final Self-Check

Confirm exact scope, preserved user work, intentional failures, and proportionate proof. For non-trivial work report behavior and files changed, exact checks and outcomes, every structural/dependency addition (or none), and assumptions/deferred work (or none).

## Unity Generated File Boundaries

Arqat uses its Unity package profile. Do not inspect, summarize, index, or modify the generated/cache/build paths below unless explicitly requested.

For a standalone package root, scope file discovery and recursive searches to authored paths needed for the task, normally `Runtime/`, `Editor/`, `Tests/`, `Samples~/`, and `Documentation~/`. Read root package metadata directly. If this repository instead contains the package under `Packages/`, scope to that exact package directory. Never start recursive discovery or content searches at the repository root; it can traverse generated paths.

- `Library/`
- `Temp/`
- `Obj/`
- `Logs/`
- `.upm/`
- `.vs/`
- `.idea/`
- `TestResults/`
- `CoverageReport/`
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
- `*.tgz`
- `*.unitypackage`

Explicit user authorization does not override provider enforcement. If blocked, do not claim access: name the control and ask for supplied content or an explicit temporary access method.

Only Gemini CLI tools that respect `.geminiignore` apply its rooted patterns; restart after changes. Claude Code's rooted `Read(...)` and `Edit(...)` deny rules affect built-in file tools; by default they do not block Bash subprocesses. Its sandbox may add an OS Bash boundary, but Arqat does not enable or manage that sandbox. Codex has no supported project-local hard ignore file, so this is its mandatory Codex boundary.
