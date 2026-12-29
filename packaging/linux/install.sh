#!/usr/bin/env bash
# Installs this app for the current user: copies it to ~/.local/share/abrdfsuite/<id>, adds a launcher to the
# application menu with its icon, and links it into ~/.local/bin. Remove it again with: ./install.sh --uninstall
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
id="@ICON@"
exe="@EXE@"
dest="${XDG_DATA_HOME:-$HOME/.local/share}/abrdfsuite/$id"
apps="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
icons="${XDG_DATA_HOME:-$HOME/.local/share}/icons/hicolor/512x512/apps"
bin="$HOME/.local/bin"

if [ "${1:-}" = "--uninstall" ]; then
  rm -rf "$dest" "$apps/abrdfsuite-$id.desktop" "$icons/$id.png" "$bin/$id"
  command -v update-desktop-database >/dev/null && update-desktop-database "$apps" || true
  echo "Removed $id."
  exit 0
fi

mkdir -p "$dest" "$apps" "$icons" "$bin"
cp -f "$here/$exe" "$dest/$exe"
chmod +x "$dest/$exe"
[ -d "$here/samples" ] && cp -Rf "$here/samples" "$dest/"
cp -f "$here/$id.png" "$icons/$id.png"
sed -e "s|^Exec=.*|Exec=$dest/$exe|" "$here/$id.desktop" > "$apps/abrdfsuite-$id.desktop"
ln -sf "$dest/$exe" "$bin/$id"
command -v update-desktop-database >/dev/null && update-desktop-database "$apps" || true
echo "Installed. Find @DISPLAY@ in your application menu, or run '$id' (make sure ~/.local/bin is on your PATH)."
