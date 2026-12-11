#!/usr/bin/env bash
# Installs Pill from an extracted release folder into the XDG user directories.
#
#   ./install.sh            install and enable autostart
#   ./install.sh --uninstall remove the installation
#
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
APP_NAME="Pill"
DATA_HOME="${XDG_DATA_HOME:-$HOME/.local/share}"
PREFIX="$DATA_HOME/$APP_NAME"
APPDIR="$PREFIX/app"
BINDIR="$HOME/.local/bin"
MENU_DIR="$DATA_HOME/applications"
AUTOSTART_DIR="$HOME/.config/autostart"
VERSION_FILE="$HERE/version.txt"

uninstall() {
  rm -f "$AUTOSTART_DIR/$APP_NAME.desktop" "$MENU_DIR/$APP_NAME.desktop" "$BINDIR/$APP_NAME"
  rm -rf "$APPDIR"
  rm -f "$PREFIX/current.json" "$PREFIX/device.json" "$PREFIX/healthy.ok"
  echo "Pill removed."
}

if [[ "${1:-}" == "--uninstall" ]]; then
  uninstall
  exit 0
fi

mkdir -p "$APPDIR" "$BINDIR" "$MENU_DIR" "$AUTOSTART_DIR"

for file in "$HERE"/*; do
  name="$(basename "$file")"
  case "$name" in
    settings.json|current.json|device.json|healthy.ok|staged.ok|manifest.json|manifest.sig|install.sh|*.desktop) continue ;;
  esac
  [ -f "$file" ] || continue
  cp -f "$file" "$APPDIR/$name"
done

chmod +x "$APPDIR/$APP_NAME" 2>/dev/null || true

VERSION="1.0.0"
if [[ -f "$VERSION_FILE" ]]; then
  read -r VERSION < "$VERSION_FILE"
fi

cat > "$PREFIX/current.json" <<JSON
{
  "version": "$VERSION",
  "dir": "app",
  "previous": null
}
JSON

ln -sf "$APPDIR/$APP_NAME" "$PREFIX/$APP_NAME"
ln -sf "$APPDIR/$APP_NAME" "$BINDIR/$APP_NAME"

cat > "$MENU_DIR/$APP_NAME.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=Pill
Comment=Dynamic Island
Exec=$BINDIR/$APP_NAME
Icon=$APPDIR/pill-tray.png
Terminal=false
Categories=Utility;
StartupNotify=false
X-GNOME-Autostart-enabled=true
DESKTOP

cp "$MENU_DIR/$APP_NAME.desktop" "$AUTOSTART_DIR/$APP_NAME.desktop"

echo "Pill installed to $APPDIR"
echo "Run it with: $BINDIR/$APP_NAME"
