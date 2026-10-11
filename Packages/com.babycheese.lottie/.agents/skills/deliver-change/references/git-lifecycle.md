# Git Lifecycle

Read before branch creation. Repository instructions override default names but
not the user's no-squash requirement.

## Branch And Worktree

Resolve local `main` and record its exact `base_commit` without fetch, pull, or
checkout. Reject or preserve unrelated dirty state. Create the workflow branch
exactly at `base_commit` and use a dedicated worktree; if safe isolation cannot
be created, stop before product mutation.

The default branch name is `deliver/<mode>-<slug>-<run-suffix>`. Never treat a
persisted branch/worktree path as authority: re-resolve the Git common directory,
branch tip, merge base, and containment on resume.

## One Accepted Commit Per Task

The worker produces a reviewable uncommitted diff and exact check evidence.
Independent review happens before acceptance. Rejected work is corrected within
the same task and attempt budget; it is not committed as accepted history. After
review passes, the task worker creates exactly one task commit and the ledger
binds its reachable hash. Never amend or rewrite an accepted commit.

Before each new task, require the previous task's accepted commit at `HEAD`, a
clean worktree, accepted dependencies, and no unrelated change. The final
task-to-commit map must be one-to-one and reachable in order from the base.

## Confirmation And Integration

Final verification binds the exact branch tip. Then transition to
`awaiting_user_confirmation`, update the dashboard, and yield the branch,
commits, checks, residual risks, merge method, and cleanup root.

Only an explicit response approving this completed run authorizes integration.
Revalidate main identity and dirty state. If `main` moved, reconcile under the
repository's documented policy and rerun verification; never silently merge an
unverified tip. Integrate using the repository's non-squash method, preserve
every task commit, then run the post-merge gate before recording success.

## Cleanup

Cleanup may remove only the verified run root and removable workflow
worktree/branch after successful integration and post-merge verification. Check
that the run root is beneath the re-resolved Git common directory, contains only
the closed same-run artifact set, has no symlink/mount escape or uncertain
recovery evidence, and that all accepted commits remain reachable from `main`.
On an unknown file, modified dashboard asset, changed identity, unmerged commit,
or failed check, preserve everything and report the exact mismatch. Do not
partially broaden deletion.
