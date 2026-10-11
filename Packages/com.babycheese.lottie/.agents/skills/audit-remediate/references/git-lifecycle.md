# Git Lifecycle

Read this before the first Git mutation and again before integration or cleanup.
Repository-specific Git instructions take precedence.

## Begin From Main

1. Confirm the active target is a Git repository and resolve its canonical root.
2. Inspect current branch, status, existing worktrees, and local `main` without
   fetching, pulling, stashing, resetting, or changing user work.
3. Record the exact local `main` commit as `base_commit`.
4. Choose the repository-required branch convention; otherwise use
   `audit/<scope-slug>-<run-id>`.
5. Create that branch exactly at `base_commit` and create a dedicated worktree.
6. Resolve and record branch/worktree identities. Reject a path inside the main
   checkout, an existing unknown directory, symlink traversal, or a branch that
   does not point to `base_commit`.

The main checkout remains untouched until user-confirmed integration. Existing
dirty files there remain user-owned and are neither copied nor adopted.

## Task Commits

- Process mutating tasks serially unless repository rules explicitly authorize
  disjoint parallel branches and integration order.
- One task owns exactly one accepted commit containing its implementation and
  discriminating tests. Stage explicit paths; never absorb unrelated changes.
- A worker may amend its provisional task commit after review while it remains
  private and unaccepted. Record only the final accepted hash.
- If review reveals a distinct outcome or owner, create a corrective task and a
  separate commit instead of hiding it in the prior task.
- Every accepted commit should leave the branch buildable when practical and
  maps to its task and finding IDs in `implementation-ledger.json`.
- Do not squash, rebase, or amend accepted commits. Do not force-push.

The orchestrator may validate status, stage the exact worker-owned paths, and
coordinate commits. It may not alter product content to make a commit pass.

## Moved Main

Immediately before requesting confirmation and again before integration,
compare local `main` with `base_commit`.

- If unchanged, proceed under repository rules.
- If moved, inspect the intervening commits and affected ownership. Reconcile in
  the workflow branch using the repository's permitted merge/rebase policy
  before accepted hashes become immutable; otherwise use explicit additional
  commits. Rerun affected task reviews and the complete final verification.
- Never resolve a conflict by discarding either side or weakening a check.

Update the dashboard with the old/new main identities and renewed verification.

## Confirmation And Integration

Final verification changes state to `awaiting_user_confirmation` and yields.
The final report names:

- original scope and accepted findings;
- workflow branch and ordered task commits;
- verification commands and outcomes;
- remaining uncertainty and deferred work;
- exact merge method and cleanup directory.

Only an explicit response approving this completed run authorizes integration.
An earlier approval, initial invocation, generic "continue", timeout, or silence
does not.

After approval:

1. recheck branch tip, main identity, worktree status, and final-verification
   evidence;
2. integrate with the repository-required non-squash method; default to a
   no-fast-forward merge that preserves every task commit;
3. rerun the required cumulative verification on integrated `main`;
4. if verification fails, preserve the branch/run and return to corrective work;
5. when it passes, remove the workflow worktree and branch only if repository
   policy permits and Git proves they are integrated;
6. execute the exact cleanup gate in
   [artifacts-dashboard.md](artifacts-dashboard.md).

Never push, publish, tag, deploy, delete user data, or perform another external
action unless the user separately authorized it and repository policy permits
it.

## Interruption And Recovery

Never delete an unmerged or unverified branch, worktree, commit, or run artifact.
On cancellation or failure, record the last good state and exact resume command
or condition. A resumed orchestrator validates Git and artifact identities
before trusting prior results.
