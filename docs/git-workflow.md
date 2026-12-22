# Git workflow

- One brief is one branch and one PR. Branch from an up-to-date `main`.
- PRs are squash-merged, and the PR title becomes the commit message. Write the title as a Conventional Commit.
- `ci-gate` must pass before merging. It depends on every other CI job.
- The owner pushes branches, opens PRs and merges them. Coding agents only commit locally.
- `docs/decisions.md` only grows at the end, so two branches that both add decisions will conflict. Run those branches
  one at a time.

After the PR shows as merged:

```powershell
git switch main
git pull --ff-only
git branch -D <branch>
```

`-D` is needed because a squash merge leaves the branch unmerged for Git.
