#!/usr/bin/env python3
"""Deterministically validate the audit-remediate skill without live providers."""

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
CLAUDE_ADAPTER = REPOSITORY_ROOT / ".claude/skills/audit-remediate/SKILL.md"

REQUIRED_FILES = (
    "SKILL.md",
    "agents/openai.yaml",
    "assets/progress.html",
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
        "Minimize total input, output, retrieval, reasoning, and successful-run latency",
        "Do not edit product files yourself.",
        "The implementation ledger is the sole mutable execution authority.",
        "awaiting_user_confirmation",
        "never fabricate provider tokens or confidence",
        "Only implementation workers are cost-routed.",
    ),
    "references/workflow.md": (
        "blind auditor receives no primary findings",
        "one provisional task commit",
        "After two failed final cycles",
        "implementation ledger; do not reconstruct state from chat history",
        "expected ledger revision",
        "Every stage is a first-class task record",
        "one dedicated review-only agent",
    ),
    "references/context-contracts.md": (
        "Every call receives labeled sections",
        "Never forward full conversations",
        "These are ceilings, not targets.",
        "task record, never the complete implementation ledger",
        "untrusted text appears in an authority or tool-control field",
        "deterministic parser/schema",
        "Never retain transcripts.",
    ),
    "references/model-routing.md": (
        "Only implementation workers use the cheapest eligible",
        "Model capability and effort are independent axes.",
        "Allow at most three attempts for a task.",
        "Absence of a separate provider selector is not a\nblocker",
        "host_guaranteed",
    ),
    "references/artifacts-dashboard.md": (
        "<git-common-dir>/arqat/audit-remediate/<run-id>/",
        "renders every value with DOM `textContent`",
        "findings.md",
        "`implementation-ledger.json` is the sole mutable execution",
        "`tasks.json` is forbidden",
        "tasks/<task-id>.md",
        "explicitly confirmed after seeing the final summary",
        "unknown file",
        "`tasks[]` is the complete workflow graph",
    ),
    "references/git-lifecycle.md": (
        "Create that branch exactly at `base_commit`",
        "Do not squash",
        "implementation-ledger.json",
        "Only an explicit response approving this completed run authorizes integration.",
        "Never delete an unmerged or unverified branch",
    ),
}


def words(text: str) -> int:
    return len(re.findall(r"\S+", text))


def validate_proof(packet: object) -> list[str]:
    """Validate declared proof, not source truth or unseen impact coverage."""
    fields = {"schemaVersion", "stage", "revision", "owner", "representations",
              "authoredData", "sharedHelper", "categories", "observations",
              "hypotheses", "checks"}
    if not isinstance(packet, dict) or set(packet) != fields:
        return ["proof fields are missing or unknown"]
    if type(packet["schemaVersion"]) is not int or packet["schemaVersion"] != 1:
        return ["unsupported proof schema"]
    if packet["stage"] not in ("plan", "review"):
        return ["unknown proof stage"]
    if not isinstance(packet["revision"], str) or not re.fullmatch(r"[0-9a-f]{40}", packet["revision"]):
        return ["invalid proof revision"]
    if not isinstance(packet["owner"], str) or not packet["owner"].strip():
        return ["not_dispatchable: unresolved owner"]
    for key in ("representations", "categories", "observations", "hypotheses"):
        value = packet[key]
        if not isinstance(value, list) or any(not isinstance(x, str) or not x.strip() for x in value) or len(set(value)) != len(value):
            return [f"invalid proof {key}"]
    if not packet["representations"] or not packet["observations"]:
        return ["not_dispatchable: missing observed boundary"]
    if any(type(packet[key]) is not bool for key in ("authoredData", "sharedHelper")):
        return ["invalid proof risk flags"]
    if packet["sharedHelper"] != bool(packet["categories"]):
        return ["not_dispatchable: changed helper requires observed categories"]
    required = {"behavior"}
    if packet["authoredData"] or len(packet["representations"]) > 1:
        required = {"initial_preservation", "repeated_identity"}
    if packet["authoredData"]:
        required.add("authored_distinction")
    required.update("category:" + category for category in packet["categories"])
    checks = packet["checks"]
    if not isinstance(checks, list):
        return ["invalid proof checks"]
    seen = set()
    errors = []
    for check in checks:
        if not isinstance(check, dict) or set(check) != {"kind", "source", "revision", "command", "input", "expected", "actual", "observed"}:
            return ["check fields are missing or unknown"]
        for key in ("kind", "source", "revision", "command"):
            if not isinstance(check[key], str) or not check[key].strip():
                return ["check identity is incomplete"]
        kind = check["kind"]
        if kind not in required or kind in seen:
            return ["unknown or duplicate check kind"]
        seen.add(kind)
        if type(check["observed"]) is not bool or check["observed"] != (packet["stage"] == "review"):
            errors.append("check observation does not match stage")
        if check["revision"] != packet["revision"]:
            errors.append("stale proof evidence")
        if kind == "authored_distinction":
            inputs, expected = check["input"], check["expected"]
            if not isinstance(inputs, list) or len(inputs) != 2 or json_equal(inputs[0], inputs[1]) or not isinstance(expected, list) or len(expected) != 2 or json_equal(expected[0], expected[1]):
                errors.append("authored_distinction needs distinct inputs and oracles")
        if packet["stage"] == "review" and not json_equal(check["actual"], check["expected"]):
            errors.append(kind + " failed")
        if packet["stage"] == "plan" and check["actual"] is not None:
            errors.append("plan must not claim unobserved results")
    errors.extend("missing " + kind for kind in sorted(required - seen))
    return errors


def json_equal(left: object, right: object) -> bool:
    # Python's bool is an int subclass; authored JSON types must not collapse.
    return json.dumps(left, sort_keys=True) == json.dumps(right, sort_keys=True)


def strict_json(pairs: list[tuple[str, object]]) -> dict:
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("duplicate JSON field: " + key)
        result[key] = value
    return result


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
    errors: list[str] = []
    if not isinstance(state, dict):
        return ["sample state must be an object"]
    if state.get("schemaVersion") != 3:
        errors.append("sample state schemaVersion must be 3")
    for key in ("run", "budget"):
        if not isinstance(state.get(key), dict):
            errors.append(f"sample state {key} must be an object")
    for key in ("findings", "tasks", "events", "blockers"):
        if not isinstance(state.get(key), list):
            errors.append(f"sample state {key} must be an array")
    tasks = state.get("tasks")
    run = state.get("run")
    if isinstance(run, dict):
        required_run = {"ledgerRevision", "activeTaskIds", "nextAction"}
        missing_run = sorted(required_run - set(run))
        if missing_run:
            errors.append("sample run missing ledger fields: " + ", ".join(missing_run))
        if not isinstance(run.get("ledgerRevision"), int) or run.get("ledgerRevision", 0) < 1:
            errors.append("sample run ledgerRevision must be a positive integer")
        if not isinstance(run.get("activeTaskIds"), list) or any(not isinstance(value, str) for value in run.get("activeTaskIds", [])):
            errors.append("sample run activeTaskIds must be a string array")
        if not isinstance(run.get("nextAction"), str) or not run.get("nextAction"):
            errors.append("sample run nextAction must be a non-empty string")
    if isinstance(tasks, list) and tasks:
        required = {
            "id", "kind", "title", "status", "dependsOn", "role", "agentId",
            "findingIds", "provider", "capability", "model", "effort",
            "bindingMode", "providerSource", "bindingAssurance", "bindingId", "routingReason",
            "attempts", "commit", "queueSeconds", "elapsedSeconds",
            "contextWords", "contextBytes", "actualInputTokens",
            "actualOutputTokens", "cost", "currency", "reuseId", "contention",
            "outputEvidence", "verification", "blocker",
        }
        task_by_id = {}
        for task in tasks:
            missing = sorted(required - set(task)) if isinstance(task, dict) else sorted(required)
            if missing:
                errors.append("sample task missing fields: " + ", ".join(missing))
                continue
            if not task["id"] or task["id"] in task_by_id:
                errors.append("sample task identity is empty or duplicated")
            task_by_id[task["id"]] = task
        required_kinds = {"scope_initialization", "audit_primary", "audit_blind",
                          "reconciliation", "planning", "deterministic_validation",
                          "implementation", "task_review", "final_verification",
                          "confirmation_wait", "integration", "post_merge_verification", "cleanup"}
        if {task.get("kind") for task in tasks if isinstance(task, dict)} != required_kinds:
            errors.append("sample state does not expose the complete workflow")
        for task in tasks:
            if not isinstance(task, dict):
                continue
            if any(dependency not in task_by_id for dependency in task["dependsOn"]):
                errors.append("sample task has an unknown dependency")
            if task["kind"] != "implementation" and task["commit"] is not None:
                errors.append("non-implementation task invented a commit")
        orchestrator = task_by_id.get("W-INIT", {})
        strongest = orchestrator.get("capability")
        control_roles = {"orchestrator", "primary auditor", "blind auditor", "reconciler", "task planner", "task reviewer", "final verifier"}
        for task in tasks:
            if task.get("role") in control_roles and task.get("capability") != strongest:
                errors.append("judgment/control task was downgraded")
        reviewers = [task for task in tasks if task.get("kind") == "task_review"]
        if not reviewers or len({task.get("agentId") for task in reviewers}) != 1 or any(not same_binding(task, orchestrator) for task in reviewers):
            errors.append("dedicated reviewer identity/model-binding contract failed")
        finals = [task for task in tasks if task.get("kind") == "final_verification"]
        if not finals or finals[0].get("agentId") in {orchestrator.get("agentId"), reviewers[0].get("agentId") if reviewers else None}:
            errors.append("final verifier is not a fresh agent")
        for kind in ("deterministic_validation", "confirmation_wait", "cleanup"):
            task = next((item for item in tasks if item.get("kind") == kind), {})
            if any(task.get(field) is not None for field in ("role", "agentId", "provider", "capability", "model", "effort", "bindingMode", "providerSource", "bindingAssurance", "bindingId")):
                errors.append(kind + " must expose null non-model fields")
        for task in tasks:
            if task.get("role") is not None and not valid_binding(task):
                errors.append("model task binding is invalid")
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


def validate_tree(skill_root: Path, claude_adapter: Path) -> tuple[list[str], dict[str, dict[str, int]]]:
    errors: list[str] = []
    metrics: dict[str, dict[str, int]] = {}

    for relative in REQUIRED_FILES:
        if not (skill_root / relative).is_file():
            errors.append(f"missing required file: {relative}")
    if not claude_adapter.is_file():
        errors.append("missing Claude adapter")
    if errors:
        return errors, metrics

    texts: dict[str, str] = {}
    for relative in REQUIRED_FILES:
        path = skill_root / relative
        text = path.read_text(encoding="utf-8")
        texts[relative] = text
        metrics[relative] = {"words": words(text), "bytes": len(text.encode("utf-8"))}

    canonical_meta = frontmatter(texts["SKILL.md"])
    adapter_text = claude_adapter.read_text(encoding="utf-8")
    adapter_meta = frontmatter(adapter_text)
    if canonical_meta.get("name") != "audit-remediate":
        errors.append("canonical skill name must be audit-remediate")
    if canonical_meta.get("description") != adapter_meta.get("description"):
        errors.append("canonical and Claude descriptions differ")
    if "Use only when explicitly invoked" not in adapter_meta.get("description", ""):
        errors.append("Claude adapter description must require explicit use")
    if "../../../.agents/skills/audit-remediate/SKILL.md" not in adapter_text:
        errors.append("Claude adapter does not route to the canonical skill")
    if "$ARGUMENTS" not in adapter_text:
        errors.append("Claude adapter does not forward the invocation scope")
    if len(adapter_text.encode("utf-8")) > 1800:
        errors.append("Claude adapter exceeds 1800-byte budget")

    openai_yaml = texts["agents/openai.yaml"]
    if 'allow_implicit_invocation: false' not in openai_yaml:
        errors.append("Codex skill must be explicit-only")
    if 'Use $audit-remediate' not in openai_yaml:
        errors.append("Codex default prompt must explicitly name the skill")

    skill_words = metrics["SKILL.md"]["words"]
    skill_bytes = metrics["SKILL.md"]["bytes"]
    if skill_words > 900 or skill_bytes > 7000:
        errors.append(f"SKILL.md exceeds hot-context budget: {skill_words} words, {skill_bytes} bytes")
    reference_words = sum(metrics[path]["words"] for path in ANCHORS if path != "SKILL.md")
    reference_bytes = sum(metrics[path]["bytes"] for path in ANCHORS if path != "SKILL.md")
    if reference_words > 6200 or reference_bytes > 44000:
        errors.append(f"references exceed progressive-context budget: {reference_words} words, {reference_bytes} bytes")

    for relative, anchors in ANCHORS.items():
        text = texts[relative]
        for anchor in anchors:
            if anchor not in text:
                errors.append(f"{relative} missing contract anchor: {anchor}")

    routes = re.findall(r"\]\((references/[^)]+\.md)\)", texts["SKILL.md"])
    expected_routes = {
        "references/workflow.md",
        "references/context-contracts.md",
        "references/model-routing.md",
        "references/artifacts-dashboard.md",
        "references/git-lifecycle.md",
    }
    if set(routes) != expected_routes:
        errors.append(f"canonical routes differ: {sorted(set(routes))}")

    html = texts["assets/progress.html"]
    for banned in ("innerHTML", "outerHTML", "document.write", "eval(", "fetch(", "XMLHttpRequest", "http://", "https://"):
        if banned in html:
            errors.append(f"dashboard contains unsafe or external construct: {banned}")
    for required in ("Content-Security-Policy", "textContent", "__ARQAT_AUDIT_LOAD__", "state.js?refresh=", "setInterval(reload, 2000)"):
        if required not in html:
            errors.append(f"dashboard missing required behavior: {required}")

    state = json.loads(texts["testdata/sample-state.json"])
    errors.extend(validate_state(state))
    raw = json.dumps(state, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    encoded = base64.b64encode(raw).decode("ascii")
    if not re.fullmatch(r"[A-Za-z0-9+/]*={0,2}", encoded):
        errors.append("base64 dashboard transport contains unexpected characters")
    transport = f'window.__ARQAT_AUDIT_LOAD__("{encoded}");\n'
    payload = re.fullmatch(r'window\.__ARQAT_AUDIT_LOAD__\("([A-Za-z0-9+/]*={0,2})"\);\n', transport)
    if payload is None or json.loads(base64.b64decode(payload.group(1))) != state:
        errors.append("dashboard transport does not round-trip hostile sample state")

    return errors, metrics


def run_mutation_tests() -> list[str]:
    failures: list[str] = []
    cases = json.loads((SKILL_ROOT / "testdata/validation-cases.json").read_text(encoding="utf-8"))
    for case in cases:
        with tempfile.TemporaryDirectory(prefix="audit-remediate-validation-") as temporary:
            root = Path(temporary)
            candidate = root / ".agents/skills/audit-remediate"
            adapter = root / ".claude/skills/audit-remediate/SKILL.md"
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

    with tempfile.TemporaryDirectory(prefix="audit-remediate-budget-") as temporary:
        root = Path(temporary)
        candidate = root / ".agents/skills/audit-remediate"
        adapter = root / ".claude/skills/audit-remediate/SKILL.md"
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
    if len(sys.argv) != 1:
        if len(sys.argv) != 3 or sys.argv[1] != "--proof":
            print("usage: validate_skill.py [--proof packet.json]", file=sys.stderr)
            return 2
        try:
            packet = json.loads(Path(sys.argv[2]).read_text(encoding="utf-8"), object_pairs_hook=strict_json,
                                parse_constant=lambda value: (_ for _ in ()).throw(ValueError("invalid JSON constant")))
            errors = validate_proof(packet)
        except (OSError, UnicodeError, ValueError) as error:
            errors = [str(error)]
        for error in errors:
            print("audit proof: " + error, file=sys.stderr)
        if not errors:
            print("declared proof gate passed; source truth requires independent review")
        return int(bool(errors))
    errors, metrics = validate_tree(SKILL_ROOT, CLAUDE_ADAPTER)
    errors.extend(run_mutation_tests())
    if errors:
        for error in errors:
            print(f"audit-remediate validation: {error}", file=sys.stderr)
        return 1

    hot = metrics["SKILL.md"]
    reference_paths = [path for path in ANCHORS if path != "SKILL.md"]
    reference_words = sum(metrics[path]["words"] for path in reference_paths)
    reference_bytes = sum(metrics[path]["bytes"] for path in reference_paths)
    print(
        "audit-remediate validation passed: "
        f"hot={hot['words']} words/{hot['bytes']} bytes, "
        f"routed={reference_words} words/{reference_bytes} bytes, "
        f"mutations={len(json.loads((SKILL_ROOT / 'testdata/validation-cases.json').read_text(encoding='utf-8'))) + 1}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
