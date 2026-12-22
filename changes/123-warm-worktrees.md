---
type: Added
issue: 123
---
`scripts/new-worktree.sh` creates a git worktree from one shared, pre-built clone with a shared NuGet cache, so a new piece of parallel work starts in about a second instead of after a fresh clone and restore; see `docs/dev-worktrees.md` (#123).
