# Agent Contract

This project is initialized by Arqat. These instructions are mandatory for AI agents working in this repository.

The user should not need to remind you to follow standards. Apply this file by default.

## Pre-Change Gate

Before editing code, understand the local design already present. Existing code is evidence.

A change is trivial only if it touches one file, adds no new public API, no new file, and no new dependency, and changes no ownership or control flow. Everything else is non-trivial.

Before any non-trivial change, output this block. Do not edit code before it exists:

- Behavior: what changes.
- State owner: who owns the affected state.
- Boundary: which boundary is crossed, or "none".
- Failure mode: the expected failure and how the caller learns of it.
- Smallest place: the one module the change can live in.
- New abstraction/layer/interface/dependency: "none", or name it and the earning criterion it meets.
- Rewrite needed: "no", or STOP and ask permission first.

If you cannot fill a line, you do not understand the change yet. Read more code or ask. Do not invent a pattern, layer, interface, or dependency to fill a line.

Read `coding-standards.md` before non-trivial design or implementation changes.

This gate still applies after a context summary or compaction. If you resume non-trivial work and this block is no longer in view, re-read this file and emit the block again before editing.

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

To earn one of these, at least one must be true:

- it hides real complexity behind a smaller public API;
- it owns important state or enforces an invariant;
- it protects a real boundary such as filesystem, network, time, randomness, platform APIs, third-party SDKs, persistence, parsing, rendering, protocols, or security;
- it supports multiple real implementations that exist now or are required by a committed near-term change;
- it separates code that changes for different reasons;
- it removes real duplication after the repeated shape is proven;
- it makes expected failure visible and easier to handle correctly.

If the reason is only "best practice", "future-proofing", "standard architecture", "easier to mock", or "might be useful later", do not add it.

## Rewrite Permission Gate

Do not perform broad rewrites only to comply with standards.

If a feature, module, subsystem, or significant code path needs to be completely rewritten to comply with `coding-standards.md`, stop and ask for permission first.

The permission request must be short and include:

- what needs rewriting;
- which standard is currently violated;
- why a rewrite is better than a local fix;
- the smallest safe alternative if permission is not granted.

Proceed only after explicit approval.

## Architecture Preservation Gate

Do not normalize this codebase toward mainstream training-data architecture.

Preserve the current architecture unless it is the problem being fixed.

Prefer:

- modifying the state owner over creating a parallel abstraction;
- direct calls over indirection when there is one implementation;
- meaningful types over generic bags;
- local helpers over reusable utilities;
- concrete code before extraction;
- deleting unused extension points.

## Dependency Gate

Do not add a dependency for trivial behavior.

Use dependencies for hard problems: parsing, crypto, compression, networking, rendering, databases, protocols, platform integration, or other genuinely expensive domains.

If adding a dependency, state why local code is worse.

## Testing

Test behavior, not implementation choreography.

Mock only real boundaries: filesystem, network, time, randomness, platform APIs, and third-party services.

Do not add interfaces only to mock internal code.

## Final Self-Check

For non-trivial changes, your final response must include:

- what behavior changed;
- verification performed;
- any new abstraction, layer, interface, pattern, or dependency added;
- if none were added, say: "New abstractions/layers/interfaces/dependencies: none."

## Unity Generated File Boundaries

This project uses Arqat's Unity project ignore profile.

Do not inspect, summarize, index, or modify generated Unity cache/build paths unless the user explicitly asks for one of them.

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
- `*.apk`
- `*.aab`
- `*.unitypackage`

Gemini CLI receives hard ignore patterns in `.geminiignore`.
Claude Code receives read-deny rules in `.claude/settings.json`.
Codex currently has no supported project-local hard ignore file, so this section is the mandatory Codex boundary.
