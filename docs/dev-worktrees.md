# Parallel work with git worktrees

Several people, or several Claude threads, often work on different issues at once. A fresh `git clone` per piece of work
costs a clone, a NuGet restore and a full build before the first edit. `scripts/new-worktree.sh` avoids that with git
worktrees of one shared clone.

## Use

```bash
scripts/new-worktree.sh fix/issue-123-short-name ../abrs-123   # branch from origin/main, folder ../abrs-123
cd ../abrs-123
dotnet build AbRdfSuite.slnx --no-restore
```

When the branch is merged:

```bash
scripts/new-worktree.sh --remove ../abrs-123
scripts/new-worktree.sh --list
```

## How it works

- The first run creates the shared clone in `~/.cache/abrs-warm` (set `ABRS_WARM_DIR` to move it), then restores and builds
  it once. Later runs only fetch.
- Each worktree is a separate folder with its own files, branch, `bin/` and `obj/`, so two builds or test runs never
  overwrite each other.
- All worktrees use the same NuGet package cache (`~/.nuget/packages`, or `$NUGET_PACKAGES`), so the restore in a new
  worktree needs no download. Measured on a development Mac, a second worktree was ready in about a second; the first
  build in it still compiles the solution, because `obj/` is per worktree.
- Work only in the worktree folders, not in the shared clone, and never check out the same branch in two worktrees (git
  refuses). `ABRS_REPO_URL` overrides the origin URL used for the first clone.

## Limits

Worktrees share one git object store, so a `git gc` or a force-push by one is seen by all. Live store tests that use fixed
ports (`ABRDF_LIVE_*`) must not run in two worktrees at once; the default Testcontainers mode uses random ports and is fine.
