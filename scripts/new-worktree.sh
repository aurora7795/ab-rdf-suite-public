#!/usr/bin/env bash
# Starts a parallel piece of work in seconds: a git worktree of one shared, pre-built clone.
#
#   scripts/new-worktree.sh <branch> [folder]     create branch <branch> from origin/main in <folder>
#   scripts/new-worktree.sh --remove <folder>     remove a worktree made by this script
#   scripts/new-worktree.sh --list                list the worktrees of the shared clone
#
# The shared clone lives in $ABRS_WARM_DIR (default ~/.cache/abrs-warm) and is created, restored and built on first use.
# Every worktree has its own working files and its own bin/ and obj/ folders, so parallel builds never overwrite each other,
# and all of them use the one NuGet package cache (~/.nuget/packages, or $NUGET_PACKAGES), so a restore needs no download.
# See docs/dev-worktrees.md.
set -euo pipefail

warm="${ABRS_WARM_DIR:-$HOME/.cache/abrs-warm}"

origin_url() {
  if [ -n "${ABRS_REPO_URL:-}" ]; then echo "$ABRS_REPO_URL"; return; fi
  git -C "$(dirname "$0")" remote get-url origin
}

ensure_warm() {
  if [ ! -d "$warm/.git" ]; then
    echo "Creating the shared clone in $warm (first use only)..."
    git clone --quiet "$(origin_url)" "$warm"
    (cd "$warm" && dotnet restore AbRdfSuite.slnx --verbosity quiet && dotnet build AbRdfSuite.slnx --no-restore -c Release --verbosity quiet)
  else
    git -C "$warm" fetch --quiet origin
  fi
}

case "${1:-}" in
  --list)
    ensure_warm
    git -C "$warm" worktree list
    ;;
  --remove)
    folder="${2:?usage: new-worktree.sh --remove <folder>}"
    ensure_warm
    git -C "$warm" worktree remove --force "$folder"
    git -C "$warm" worktree prune
    echo "Removed $folder (the branch stays in the shared clone; delete it with git branch -D if unwanted)."
    ;;
  ""|-h|--help)
    sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'
    ;;
  *)
    branch="$1"
    folder="${2:-$PWD/../$(echo "$branch" | tr '/' '-')}"
    ensure_warm
    git -C "$warm" worktree add --quiet -b "$branch" "$folder" origin/main
    (cd "$folder" && dotnet restore AbRdfSuite.slnx --verbosity quiet)
    echo "Ready: $folder (branch $branch, from origin/main). Build with: dotnet build AbRdfSuite.slnx --no-restore"
    ;;
esac
