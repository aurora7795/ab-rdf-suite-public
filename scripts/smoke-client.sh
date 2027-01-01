#!/usr/bin/env bash
# Installs a packaged client the way a user would on the machine it runs on, starts it, and checks that it opens a
# window and is still running afterwards. Saves a screenshot. Runs on a CI runner (Windows, Linux or macOS), see #257.
# Usage: scripts/smoke-client.sh <Morse|RobinSparql> <win-x64|linux-x64|osx-arm64|osx-x64> <dist-dir> <shots-dir>
# <dist-dir> holds the files the build produced. Each package kind is tried: the installer or disk image, and the
# plain archive.
set -uo pipefail

app="${1:?usage: smoke-client.sh <app> <rid> <dist-dir> <shots-dir>}"
rid="${2:?missing rid}"
dist="$(cd "${3:?missing dist dir}" && pwd)"
shots="${4:?missing screenshots dir}"
mkdir -p "$shots"
shots="$(cd "$shots" && pwd)"
wait_seconds="${SMOKE_WAIT:-15}"
# How long to keep looking for the window after the start wait. Hosted macOS runners are slow and sometimes take a minute
# to show it (#288), so the check is retried until this runs out instead of failing on the first look.
window_timeout="${SMOKE_WINDOW_TIMEOUT:-60}"

case "$app" in
  Morse) icon=morse ;;
  RobinSparql) icon=robinsparql ;;
  *) echo "Unknown app $app" >&2; exit 1 ;;
esac
exe="AbRdfSuite.$app"
failed=0
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

fail() { echo "FAIL: $*" >&2; failed=1; }

screenshot() { # $1 = output png
  case "$rid" in
    win-*)
      powershell -NoProfile -Command "Add-Type -AssemblyName System.Windows.Forms,System.Drawing; \$b=[System.Windows.Forms.SystemInformation]::VirtualScreen; \$bmp=New-Object System.Drawing.Bitmap \$b.Width,\$b.Height; \$g=[System.Drawing.Graphics]::FromImage(\$bmp); \$g.CopyFromScreen(\$b.Left,\$b.Top,0,0,\$bmp.Size); \$bmp.Save('$(cygpath -w "$1")')" || echo "no screenshot" ;;
    linux-*) import -display "$DISPLAY" -window root "$1" 2>/dev/null || echo "no screenshot" ;;
    osx-*) screencapture -x "$1" || echo "no screenshot" ;;
  esac
}

# Counts the visible top-level windows of the process with this id (Windows and Linux); macOS asks System Events.
window_count() { # $1 = pid, $2 = process name
  case "$rid" in
    win-*)
      powershell -NoProfile -Command "@(Get-Process -Name '$exe' -ErrorAction SilentlyContinue | Where-Object { \$_.MainWindowHandle -ne 0 }).Count" | tr -d '\r' ;;
    linux-*)
      # The AppImage runtime starts the app as a child, so look at every process whose command is the app.
      local n=0 p
      for p in "$1" $(pgrep -f "$exe"); do n=$((n + $(xdotool search --onlyvisible --pid "$p" 2>/dev/null | wc -l))); done
      echo "$n" ;;
    osx-*)
      osascript -e "tell application \"System Events\" to count windows of (first process whose unix id is $1)" 2>/dev/null || echo "unknown" ;;
  esac
}

# Starts a command in the background, waits, checks it is alive and has a window, takes a screenshot, stops it.
# $1 = label, then the command and its arguments.
launch_and_check() {
  local label="$1"; shift
  local log="$work/$label.log"
  echo "::group::$app $rid: $label"
  "$@" >"$log" 2>&1 &
  local pid=$!
  sleep "$wait_seconds"
  if ! kill -0 "$pid" 2>/dev/null; then
    fail "$label: the app exited within $wait_seconds s"
    cat "$log"
  else
    local realpid="$pid"
    local windows waited=0
    windows="$(window_count "$realpid")"
    while { [ "$windows" = 0 ] || [ "$windows" = unknown ] || [ -z "$windows" ]; } \
        && [ "$waited" -lt "$window_timeout" ] && kill -0 "$pid" 2>/dev/null; do
      sleep 3; waited=$((waited + 3))
      windows="$(window_count "$realpid")"
    done
    echo "Windows owned by the app: $windows (after $((wait_seconds + waited)) s)"
    if ! kill -0 "$pid" 2>/dev/null; then
      fail "$label: the app exited while waiting for its window"
    elif [ "$windows" = 0 ] || [ "$windows" = unknown ] || [ -z "$windows" ]; then
      fail "$label: running but no window after $((wait_seconds + waited)) s"
    fi
    screenshot "$shots/$app-$rid-$label.png"
    sleep 3
    kill -0 "$pid" 2>/dev/null || fail "$label: the app stopped after opening"
    echo "OK: $label still running with pid $pid"
  fi
  [ -s "$log" ] && { echo "--- app output"; head -n 40 "$log"; }
  kill "$pid" 2>/dev/null || true
  [[ "$rid" == win-* ]] && taskkill //F //IM "$exe.exe" >/dev/null 2>&1
  [[ "$rid" == osx-* || "$rid" == linux-* ]] && pkill -f "$exe" 2>/dev/null
  sleep 2
  echo "::endgroup::"
}

shopt -s nullglob
case "$rid" in
  win-*)
    setup=("$dist"/AbRdfSuite-$app-*-"$rid"-setup.exe)
    zips=("$dist"/AbRdfSuite-$app-*-"$rid".zip)
    [ ${#setup[@]} = 1 ] || fail "expected one installer, found ${#setup[@]}"
    [ ${#zips[@]} = 1 ] || fail "expected one zip, found ${#zips[@]}"
    if [ ${#setup[@]} = 1 ]; then
      # git bash would turn /S into a path, so argument conversion is switched off for this call.
      MSYS2_ARG_CONV_EXCL='*' timeout 180 "${setup[0]}" /S || fail "the installer returned an error"
      inst="$LOCALAPPDATA/Programs/AbRdfSuite/$icon"
      [ -f "$inst/$exe.exe" ] || fail "the installer did not put $exe.exe in $inst"
      [ -f "$inst/Uninstall.exe" ] || fail "no uninstaller"
      launch_and_check installer "$inst/$exe.exe"
      MSYS2_ARG_CONV_EXCL='*' timeout 60 "$inst/Uninstall.exe" /S; sleep 8
      [ -f "$inst/$exe.exe" ] && fail "the uninstaller left the app behind"
    fi
    if [ ${#zips[@]} = 1 ]; then
      powershell -NoProfile -Command "Expand-Archive -LiteralPath '$(cygpath -w "${zips[0]}")' -DestinationPath '$(cygpath -w "$work/zip")'"
      launch_and_check zip "$work/zip"/*/"$exe.exe"
    fi
    ;;
  linux-*)
    images=("$dist"/AbRdfSuite-$app-*-"$rid".AppImage)
    tars=("$dist"/AbRdfSuite-$app-*-"$rid".tar.gz)
    [ ${#images[@]} = 1 ] || fail "expected one AppImage, found ${#images[@]}"
    [ ${#tars[@]} = 1 ] || fail "expected one tarball, found ${#tars[@]}"
    if [ ${#images[@]} = 1 ]; then
      chmod +x "${images[0]}"
      # Runners have no FUSE, so the image is run by extracting itself; a user's desktop mounts it instead.
      launch_and_check appimage "${images[0]}" --appimage-extract-and-run
    fi
    if [ ${#tars[@]} = 1 ]; then
      tar -C "$work" -xzf "${tars[0]}"
      dir="$(echo "$work"/AbRdfSuite-*)"
      export HOME="$work/home"; mkdir -p "$HOME"
      (cd "$dir" && ./install.sh) || fail "install.sh failed"
      desktop="$HOME/.local/share/applications/abrdfsuite-$icon.desktop"
      [ -f "$desktop" ] || fail "no launcher $desktop"
      grep -q "^Exec=$HOME/.local/share/abrdfsuite/$icon/$exe" "$desktop" || fail "the launcher does not point at the installed app"
      launch_and_check tarball "$HOME/.local/bin/$icon"
      (cd "$dir" && ./install.sh --uninstall)
      [ -e "$HOME/.local/share/abrdfsuite/$icon" ] && fail "the uninstall left the app behind"
    fi
    ;;
  osx-*)
    dmgs=("$dist"/AbRdfSuite-$app-*-"$rid".dmg)
    zips=("$dist"/AbRdfSuite-$app-*-"$rid".zip)
    [ ${#dmgs[@]} = 1 ] || fail "expected one dmg, found ${#dmgs[@]}"
    if [ ${#dmgs[@]} = 1 ]; then
      mnt="$work/mnt"; mkdir -p "$mnt"
      hdiutil attach "${dmgs[0]}" -mountpoint "$mnt" -nobrowse -readonly >/dev/null || fail "the dmg does not mount"
      bundle="$(echo "$mnt"/*.app)"
      mkdir -p "$work/Applications"
      cp -R "$bundle" "$work/Applications/" || fail "cannot copy the app out of the dmg"
      hdiutil detach "$mnt" >/dev/null
      installed="$(echo "$work"/Applications/*.app)"
      echo "Architecture: $(file "$installed"/Contents/MacOS/"$exe" | head -n 1)"
      launch_and_check dmg "$installed/Contents/MacOS/$exe"
    fi
    if [ ${#zips[@]} = 1 ]; then
      mkdir -p "$work/unzip"; ditto -x -k "${zips[0]}" "$work/unzip"
      launch_and_check zip "$(echo "$work"/unzip/*.app)/Contents/MacOS/$exe"
    fi
    ;;
esac

[ "$failed" = 0 ] && echo "Smoke test passed for $app $rid" || { echo "Smoke test FAILED for $app $rid" >&2; exit 1; }
