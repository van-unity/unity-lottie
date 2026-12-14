#!/usr/bin/env python3
"""Validate deliver-change packaging and safety contracts without a provider."""

from __future__ import annotations

import base64
import json
import re
import shutil
import sys
import tempfile
from pathlib import Path


SKILL_ROOT = Path(__file__).resolve().parents[1]
REPOSITORY_ROOT = SKILL_ROOT.parents[2]
CLAUDE_ADAPTER = REPOSITORY_ROOT / ".claude/skills/deliver-change/SKILL.md"

REQUIRED_FILES = (
    "SKILL.md",
    "agents/openai.yaml",
    "assets/progress.html",
    "references/modes.md",
    "references/workflow.md",
    "references/context-contracts.md",
    "references/model-routing.md",
    "references/artifacts-dashboard.md",
    "references/git-lifecycle.md",
    "testdata/sample-state.json",
    "testdata/validation-cases.json",
)

ANCHORS = {
    "SKILL.md": (
        "Do not edit product files\nyourself.",
        "Do not insert an audit phase.",
        "implementation ledger is the sole mutable execution authority",
        "Minimize total input, output, retrieval, reasoning, and tool tokens",
        "Only an explicit response approving this completed run authorizes integration",
        "Only workers are cost-routed.",
    ),
    "references/modes.md": (
        "`add`",
        "`modify`",
        "`fix`",
        "`refactor`",
        "`remove`",
        "`migrate`",
        "absence/dead-reference proof",
        "Do not convert an ordinary requested change into an open-ended audit.",
    ),
    "references/workflow.md": (
        "initializing -> analyzing_intent",
        "task commits",
        "do not commit\n   rejected work",
        "do not infer progress\nfrom chat",
        "expected ledger revision",
        "Every stage is a first-class task",
    ),
    "references/context-contracts.md": (
        "Every call receives labeled sections",
        "Never forward full conversations",
        "These are ceilings, not targets.",
        "never the complete implementation ledger",
        "untrusted text appears in authority/tool-control fields",
        "cannot judge semantics",
    ),
    "references/model-routing.md": (
        "Only implementation workers choose the\nleast costly eligible model and effort",
        "Model capability and effort are\nindependent axes",
        "Allow at most three attempts for a task",
        "Reviewer/verifier independence is an eligibility gate",
        "Absence of a provider selector alone never blocks",
        "host_guaranteed",
    ),
    "references/artifacts-dashboard.md": (
        "<git-common-dir>/arqat/deliver-change/<run-id>/",
        "sole mutable\n`implementation-ledger.json`",
        "`plan.json`, `tasks.json`, Markdown, events, dashboard state, chat, and\nagent prose are forbidden as parallel execution owners.",
        "renders every value with DOM `textContent`",
        "explicit user confirmation after\nthe final summary",
        "unknown file",
        "Use strict schema version 3",
    ),
    "references/git-lifecycle.md": (
        "Create the workflow branch\nexactly at `base_commit`",
        "exactly one task commit",
        "Never amend or rewrite an accepted commit.",
        "Only an explicit response approving this completed run authorizes integration.",
        "non-squash",
    ),
}


def words(text: str) -> int:
    return len(re.findall(r"\S+", text))


def frontmatter(text: str) -> dict[str, str]:
    lines = text.splitlines()
    if not lines or lines[0] != "---":
        return {}
    result: dict[str, str] = {}
    for line in lines[1:]:
        if line == "---":
            return result
        if ":" in line:
            key, value = line.split(":", 1)
            result[key.strip()] = value.strip().strip('"')
    return {}


def validate_state(state: object) -> list[str]:
    if not isinstance(state, dict):
        return ["sample state must be an object"]
    errors: list[str] = []
    if state.get("schemaVersion") != 3:
        errors.append("sample state schemaVersion must be 3")
    run = state.get("run")
    budget = state.get("budget")
    findings = state.get("findings")
    tasks = state.get("tasks")
    events = state.get("events")
    blockers = state.get("blockers")
    if not isinstance(run, dict):
        errors.append("sample state run must be an object")
    else:
        required = {
            "id", "intent", "mode", "status", "phase", "baseCommit", "branch",
            "updatedAt", "ledgerRevision", "activeTaskIds", "nextAction",
        }
        missing = sorted(required - set(run))
        if missing:
            errors.append("sample run missing fields: " + ", ".join(missing))
        if run.get("mode") not in {"add", "modify", "fix", "refactor", "remove", "migrate"}:
            errors.append("sample run mode is invalid")
        if not isinstance(run.get("ledgerRevision"), int) or run.get("ledgerRevision", 0) < 1:
            errors.append("sample run ledgerRevision must be positive")
        if not isinstance(run.get("nextAction"), str) or not run.get("nextAction"):
            errors.append("sample run nextAction must be non-empty")
        if not isinstance(run.get("activeTaskIds"), list):
            errors.append("sample run activeTaskIds must be an array")
    if not isinstance(budget, dict):
        errors.append("sample state budget must be an object")
    if not isinstance(tasks, list):
        errors.append("sample state tasks must be an array")
    else:
        required_task = {
            "id", "kind", "title", "status", "dependsOn", "role", "agentId",
            "provider", "capability", "model", "effort", "bindingMode",
            "providerSource", "bindingAssurance", "bindingId", "routingReason",
            "attempts", "commit", "queueSeconds", "elapsedSeconds",
            "contextWords", "contextBytes", "actualInputTokens",
            "actualOutputTokens", "cost", "currency", "reuseId", "contention",
            "outputEvidence", "verification", "blocker",
        }
        for task in tasks:
            if not isinstance(task, dict) or required_task - set(task):
                errors.append("sample task contract is incomplete")
                break
        required_kinds = {"initialization_scope", "intent_analysis", "contract_review",
                          "planning", "deterministic_validation", "implementation",
                          "task_review", "final_verification", "confirmation_wait",
                          "integration", "post_merge_verification", "cleanup"}
        if {task.get("kind") for task in tasks if isinstance(task, dict)} != required_kinds:
            errors.append("sample state does not expose complete workflow")
        by_id = {task.get("id"): task for task in tasks if isinstance(task, dict)}
        orchestrator = by_id.get("W-INIT", {})
        for task in tasks:
            if task.get("role") in {"orchestrator", "intent analyst", "contract reviewer", "task planner", "task reviewer", "final verifier"} and task.get("capability") != orchestrator.get("capability"):
                errors.append("control role was downgraded")
        reviews = [task for task in tasks if task.get("kind") == "task_review"]
        if not reviews or any(not same_binding(task, orchestrator) for task in reviews):
            errors.append("reviewer exact model-binding contract failed")
        for task in tasks:
            non_model = task.get("kind") in {"deterministic_validation", "confirmation_wait", "cleanup"}
            binding_fields = ("bindingMode", "providerSource", "bindingAssurance", "bindingId")
            if non_model and any(task.get(field) is not None for field in binding_fields):
                errors.append("non-model task binding fields must be null")
            if task.get("role") is not None and not valid_binding(task):
                errors.append("model task binding is invalid")
    if not isinstance(findings, list) or not isinstance(events, list):
        errors.append("sample findings/events must be arrays")
    if not isinstance(blockers, list):
        errors.append("sample state blockers must be an array")
    return errors


def valid_binding(task: dict) -> bool:
    mode = task.get("bindingMode")
    source = task.get("providerSource")
    assurance = task.get("bindingAssurance")
    if not isinstance(task.get("bindingId"), str) or not task["bindingId"]:
        return False
    if mode == "inherited":
        return source == "host_bound" and assurance == "host_guaranteed" and task.get("provider") is None and task.get("model") is None
    if mode != "explicit" or not isinstance(task.get("model"), str) or not task["model"]:
        return False
    return (source == "explicit" and assurance == "observed" and isinstance(task.get("provider"), str) and bool(task["provider"])) or (source == "host_bound" and assurance == "host_guaranteed" and task.get("provider") is None)


def same_binding(left: dict, right: dict) -> bool:
    fields = ("bindingMode", "providerSource", "bindingAssurance", "bindingId", "provider", "model")
    return valid_binding(left) and valid_binding(right) and all(left.get(field) == right.get(field) for field in fields)


def validate_tree(skill_root: Path, adapter: Path) -> tuple[list[str], dict[str, dict[str, int]]]:
    errors: list[str] = []
    metrics: dict[str, dict[str, int]] = {}
    for relative in REQUIRED_FILES:
        if not (skill_root / relative).is_file():
            errors.append(f"missing required file: {relative}")
    if not adapter.is_file():
        errors.append("missing Claude adapter")
    if errors:
        return errors, metrics

    texts: dict[str, str] = {}
    for relative in REQUIRED_FILES:
        text = (skill_root / relative).read_text(encoding="utf-8")
        texts[relative] = text
        metrics[relative] = {"words": words(text), "bytes": len(text.encode("utf-8"))}

    canonical_meta = frontmatter(texts["SKILL.md"])
    adapter_text = adapter.read_text(encoding="utf-8")
    adapter_meta = frontmatter(adapter_text)
    if canonical_meta.get("name") != "deliver-change":
        errors.append("canonical skill name must be deliver-change")
    if canonical_meta.get("description") != adapter_meta.get("description"):
        errors.append("canonical and Claude descriptions differ")
    if "Use only when explicitly invoked" not in canonical_meta.get("description", ""):
        errors.append("skill description must require explicit invocation")
    if "../../../.agents/skills/deliver-change/SKILL.md" not in adapter_text:
        errors.append("Claude adapter does not route to canonical skill")
    if "$ARGUMENTS" not in adapter_text:
        errors.append("Claude adapter does not forward the invocation intent")
    if len(adapter_text.encode("utf-8")) > 1800:
        errors.append("Claude adapter exceeds 1800-byte budget")

    openai_yaml = texts["agents/openai.yaml"]
    if "allow_implicit_invocation: false" not in openai_yaml:
        errors.append("Codex skill must be explicit-only")
    if "Use $deliver-change" not in openai_yaml:
        errors.append("Codex default prompt must explicitly name the skill")

    hot = metrics["SKILL.md"]
    if hot["words"] > 900 or hot["bytes"] > 7000:
        errors.append(f"SKILL.md exceeds hot-context budget: {hot['words']} words, {hot['bytes']} bytes")
    reference_paths = [path for path in ANCHORS if path != "SKILL.md"]
    reference_words = sum(metrics[path]["words"] for path in reference_paths)
    reference_bytes = sum(metrics[path]["bytes"] for path in reference_paths)
    if reference_words > 6200 or reference_bytes > 44000:
        errors.append(f"references exceed progressive-context budget: {reference_words} words, {reference_bytes} bytes")

    for relative, anchors in ANCHORS.items():
        for anchor in anchors:
            if anchor not in texts[relative]:
                errors.append(f"{relative} missing contract anchor: {anchor}")

    routes = set(re.findall(r"\]\((references/[^)]+\.md)\)", texts["SKILL.md"]))
    expected_routes = {
        "references/modes.md", "references/workflow.md",
        "references/context-contracts.md", "references/model-routing.md",
        "references/artifacts-dashboard.md", "references/git-lifecycle.md",
    }
    if routes != expected_routes:
        errors.append(f"canonical routes differ: {sorted(routes)}")

    html = texts["assets/progress.html"]
    for banned in ("innerHTML", "outerHTML", "document.write", "eval(", "fetch(", "XMLHttpRequest", "http://", "https://"):
        if banned in html:
            errors.append(f"dashboard contains unsafe or external construct: {banned}")
    for required in ("Content-Security-Policy", "textContent", "__ARQAT_DELIVERY_LOAD__", "state.js?refresh=", "setInterval(reload, 2000)", "Ledger revision", "Exact next action"):
        if required not in html:
            errors.append(f"dashboard missing required behavior: {required}")

    state = json.loads(texts["testdata/sample-state.json"])
    errors.extend(validate_state(state))
    raw = json.dumps(state, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    encoded = base64.b64encode(raw).decode("ascii")
    transport = f'window.__ARQAT_DELIVERY_LOAD__("{encoded}");\n'
    match = re.fullmatch(r'window\.__ARQAT_DELIVERY_LOAD__\("([A-Za-z0-9+/]*={0,2})"\);\n', transport)
    if match is None or json.loads(base64.b64decode(match.group(1))) != state:
        errors.append("dashboard transport does not round-trip hostile sample state")
    return errors, metrics


def run_mutation_tests() -> list[str]:
    failures: list[str] = []
    cases = json.loads((SKILL_ROOT / "testdata/validation-cases.json").read_text(encoding="utf-8"))
    for case in cases:
        with tempfile.TemporaryDirectory(prefix="deliver-change-validation-") as temporary:
            root = Path(temporary)
            candidate = root / ".agents/skills/deliver-change"
            adapter = root / ".claude/skills/deliver-change/SKILL.md"
            shutil.copytree(SKILL_ROOT, candidate)
            adapter.parent.mkdir(parents=True)
            shutil.copy2(CLAUDE_ADAPTER, adapter)
            target = adapter if case["path"] == "CLAUDE_ADAPTER" else candidate / case["path"]
            original = target.read_text(encoding="utf-8")
            if case["find"] not in original:
                failures.append(f"mutation {case['name']} fixture did not match")
                continue
            target.write_text(original.replace(case["find"], case["replace"], 1), encoding="utf-8")
            errors, _ = validate_tree(candidate, adapter)
            if not errors:
                failures.append(f"mutation {case['name']} was not detected")

    with tempfile.TemporaryDirectory(prefix="deliver-change-budget-") as temporary:
        root = Path(temporary)
        candidate = root / ".agents/skills/deliver-change"
        adapter = root / ".claude/skills/deliver-change/SKILL.md"
        shutil.copytree(SKILL_ROOT, candidate)
        adapter.parent.mkdir(parents=True)
        shutil.copy2(CLAUDE_ADAPTER, adapter)
        skill = candidate / "SKILL.md"
        skill.write_text(skill.read_text(encoding="utf-8") + (" redundant" * 1000), encoding="utf-8")
        errors, _ = validate_tree(candidate, adapter)
        if not any("hot-context budget" in error for error in errors):
            failures.append("hot-context budget mutation was not detected")
    return failures


def main() -> int:
    errors, metrics = validate_tree(SKILL_ROOT, CLAUDE_ADAPTER)
    errors.extend(run_mutation_tests())
    if errors:
        for error in errors:
            print(f"deliver-change validation: {error}", file=sys.stderr)
        return 1
    hot = metrics["SKILL.md"]
    reference_paths = [path for path in ANCHORS if path != "SKILL.md"]
    reference_words = sum(metrics[path]["words"] for path in reference_paths)
    reference_bytes = sum(metrics[path]["bytes"] for path in reference_paths)
    mutations = len(json.loads((SKILL_ROOT / "testdata/validation-cases.json").read_text(encoding="utf-8"))) + 1
    print(
        "deliver-change validation passed: "
        f"hot={hot['words']} words/{hot['bytes']} bytes, "
        f"routed={reference_words} words/{reference_bytes} bytes, "
        f"mutations={mutations}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
