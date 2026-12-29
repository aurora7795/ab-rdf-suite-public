#!/usr/bin/env bash
# Rewrites the stored pictures the visual check compares with (tests/ui-golden).
# Run it after a deliberate change to the look, look at the pictures, and commit them.
# The pictures that count are the ones CI makes on Linux; if CI reports a difference after you update on another system,
# download the "ui-golden-actual" artifact of the failed run into tests/ui-golden instead.
set -euo pipefail
cd "$(dirname "$0")/.."
ABRDF_UPDATE_GOLDEN=1 dotnet test tests/AbRdfSuite.Morse.Tests --filter "FullyQualifiedName~ScreenshotTests"
ABRDF_UPDATE_GOLDEN=1 dotnet test tests/AbRdfSuite.RobinSparql.Tests --filter "FullyQualifiedName~photographed"
git status --short tests/ui-golden
