#!/usr/bin/env python3
"""Repository checks that do not need Unity. Run from anywhere in the repo.

1. Every Unity-visible file and folder under the package and Assets has a
   .meta file, and no .meta file is left without its target.
2. The packed package contains the required files and nothing internal.
3. Relative Markdown links resolve.
4. No personal filesystem paths are committed.
"""
import json
import os
import re
import subprocess
import sys

REPO = subprocess.check_output(
    ["git", "rev-parse", "--show-toplevel"], text=True).strip()
PACKAGE = "Packages/com.babycheese.lottie"
UNITY_ROOTS = (PACKAGE, "Assets")

# Third-party text and tool-managed agent files are not ours to lint.
FOREIGN = (
    PACKAGE + "/.agents/",
    PACKAGE + "/.claude/",
    PACKAGE + "/Editor/ThirdParty/",
    PACKAGE + "/Plugins/build-scripts/clipper2~/",
    PACKAGE + "/Runtime/Tessellation/LibTessDotNet/",
    PACKAGE + "/Tests/Fixtures/",
    PACKAGE + "/THIRD_PARTY_NOTICES.md",
)

errors = []


def repo_files():
    out = subprocess.check_output(
        ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"],
        cwd=REPO)
    paths = [p for p in out.decode("utf-8").split("\0") if p]
    return [p for p in paths if os.path.lexists(os.path.join(REPO, p))]


def hidden_from_unity(path, root):
    parts = path[len(root) + 1:].split("/")
    return any(part.startswith(".") or part.endswith("~") for part in parts)


BUNDLE = re.compile(r"^(.*?\.(?:xcframework|framework|bundle))/")


def bundle_root(path):
    """Unity imports a native bundle folder as one asset with one .meta."""
    match = BUNDLE.match(path)
    return match.group(1) if match else path


def check_metas(files):
    present = set(files)
    for root in UNITY_ROOTS:
        visible = [f for f in files
                   if f.startswith(root + "/") and not hidden_from_unity(f, root)]
        needs_meta = set()
        for path in visible:
            if path.endswith(".meta"):
                continue
            path = bundle_root(path)
            needs_meta.add(path)
            folder = os.path.dirname(path)
            while folder != root:
                needs_meta.add(folder)
                folder = os.path.dirname(folder)
        for path in sorted(needs_meta):
            if path + ".meta" not in present:
                errors.append("missing .meta: " + path)
        for path in visible:
            if path.endswith(".meta") and path[:-5] not in needs_meta:
                errors.append("orphan .meta: " + path)


def check_pack():
    out = subprocess.check_output(
        ["npm", "pack", "--dry-run", "--json"],
        cwd=os.path.join(REPO, PACKAGE), stderr=subprocess.DEVNULL, text=True)
    packed = {entry["path"] for entry in json.loads(out)[0]["files"]}
    for required in ("package.json", "README.md", "CHANGELOG.md", "LICENSE.md",
                     "THIRD_PARTY_NOTICES.md"):
        if required not in packed:
            errors.append("packed package lacks " + required)
    internal = re.compile(
        r"^(\.|AGENTS\.md|CLAUDE\.md|GEMINI\.md|coding-standards\.md)"
        r"|(^|/)__pycache__/|\.pyc$|\.tgz$")
    for path in sorted(packed):
        if internal.search(path):
            errors.append("packed package contains internal file: " + path)


LINK = re.compile(r"\[[^\]]*\]\(([^)\s]+)(?:\s+\"[^\"]*\")?\)")


def check_links(files):
    for path in files:
        if not path.endswith(".md") or path.startswith(FOREIGN):
            continue
        with open(os.path.join(REPO, path), encoding="utf-8") as handle:
            text = handle.read()
        text = re.sub(r"```.*?```", "", text, flags=re.S)
        for target in LINK.findall(text):
            if re.match(r"^[a-z][a-z0-9+.-]*:", target) or target.startswith("#"):
                continue
            target = target.split("#", 1)[0].strip("<>")
            resolved = os.path.normpath(
                os.path.join(REPO, os.path.dirname(path), target))
            if not os.path.exists(resolved):
                errors.append("broken link in %s: %s" % (path, target))


PERSONAL_PATH = re.compile(r"/Users/(?!Shared/)[^/\s\"'`$<{]+/|/home/[^/\s\"'`$<{]+/|[A-Za-z]:\\Users\\")


def check_personal_paths(files):
    for path in files:
        if path.startswith(FOREIGN) or path == ".github/scripts/check_repo.py":
            continue
        full = os.path.join(REPO, path)
        if os.path.getsize(full) > 2_000_000:
            continue
        try:
            with open(full, encoding="utf-8") as handle:
                text = handle.read()
        except UnicodeDecodeError:
            continue
        match = PERSONAL_PATH.search(text)
        if match:
            line = text.count("\n", 0, match.start()) + 1
            errors.append("personal path in %s:%d: %s" % (path, line, match.group(0)))


def main():
    files = repo_files()
    check_metas(files)
    check_pack()
    check_links(files)
    check_personal_paths(files)
    for error in errors:
        print("error: " + error, file=sys.stderr)
    if errors:
        print("%d problem(s) found" % len(errors), file=sys.stderr)
        return 1
    print("repository checks passed (%d files)" % len(files))
    return 0


if __name__ == "__main__":
    sys.exit(main())
