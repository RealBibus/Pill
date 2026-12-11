#!/usr/bin/env bash
# Publishes a Linux build of Pill with the same signed OTA manifest format
# the Windows release uses, so the in-app updater works on Linux too.
#
#   ./publish-linux.sh --version 1.0.3 --channel beta --rollout 100
#
set -euo pipefail

VERSION="1.0.0"
CHANNEL="beta"
ROLLOUT=100
RUNTIME="linux-x64"
SELF_CONTAINED="true"
PFX_PATH=""
PFX_PASSWORD=""
ROOT="$(cd "$(dirname "$0")" && pwd)"
PROJECT="$ROOT/Pill.Avalonia/Pill.Avalonia.csproj"
RELEASE_DIR="$ROOT/Release"
PAYLOAD="$RELEASE_DIR/payload-linux"
NOTES_FILE="$ROOT/RELEASE_NOTES.md"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version) VERSION="$2"; shift 2 ;;
    --channel) CHANNEL="$2"; shift 2 ;;
    --rollout) ROLLOUT="$2"; shift 2 ;;
    --runtime) RUNTIME="$2"; shift 2 ;;
    --self-contained) SELF_CONTAINED="true"; shift ;;
    --framework-dependent) SELF_CONTAINED="false"; shift ;;
    --pfx) PFX_PATH="$2"; shift 2 ;;
    --pfx-password) PFX_PASSWORD="$2"; shift 2 ;;
    *) echo "Unknown option: $1" >&2; exit 1 ;;
  esac
done

if ! command -v dotnet >/dev/null 2>&1; then
  echo "The .NET 10 SDK is required." >&2
  exit 1
fi

FRAMEWORK="net10.0"
rm -rf "$PAYLOAD"
mkdir -p "$PAYLOAD" "$RELEASE_DIR"

if [[ "$SELF_CONTAINED" == "true" ]]; then
  dotnet publish "$PROJECT" -c Release -f "$FRAMEWORK" -r "$RUNTIME" --self-contained true \
    -p:Version="$VERSION" -p:DebugType=none -p:PublishSingleFile=false -o "$PAYLOAD"
else
  dotnet publish "$PROJECT" -c Release -f "$FRAMEWORK" -r "$RUNTIME" --self-contained false \
    -p:Version="$VERSION" -p:DebugType=none -o "$PAYLOAD"
fi

# The tray icon is embedded in the assembly, but desktop entries need it on disk.
if [[ -f "$ROOT/Pill.Avalonia/Assets/pill-tray.png" ]]; then
  cp "$ROOT/Pill.Avalonia/Assets/pill-tray.png" "$PAYLOAD/pill-tray.png"
fi

if [[ -f "$ROOT/install.sh" ]]; then
  cp "$ROOT/install.sh" "$PAYLOAD/install.sh"
fi

printf '%s' "$VERSION" > "$PAYLOAD/version.txt"

chmod +x "$PAYLOAD/Pill" "$PAYLOAD/install.sh" 2>/dev/null || true

cat > "$PAYLOAD/Pill.desktop" <<'DESKTOP'
[Desktop Entry]
Type=Application
Name=Pill
Comment=Dynamic Island
Exec=pill
Icon=pill-tray
Terminal=false
Categories=Utility;
StartupNotify=false
X-GNOME-Autostart-enabled=true
DESKTOP

RELEASE_NOTES=""
if [[ -f "$NOTES_FILE" ]]; then
  RELEASE_NOTES="$(cat "$NOTES_FILE")"
fi

MANIFEST="$PAYLOAD/manifest.json"
{
  printf '{
'
  printf '  "version": "%s",
' "$VERSION"
  printf '  "channel": "%s",
' "$CHANNEL"
  printf '  "rollout_percent": %s,
' "$ROLLOUT"
  printf '  "release_notes": %s,
' "$(printf '%s' "$RELEASE_NOTES" | python3 -c 'import json,sys; print(json.dumps(sys.stdin.read()))' 2>/dev/null || printf '""')"
  printf '  "entry": "Pill",
'
  printf '  "files": [
'
  first=1
  while IFS= read -r file; do
    name="$(basename "$file")"
    case "$name" in
      manifest.json|manifest.sig|*.zip|*.dl|*.tmp) continue ;;
    esac
    size="$(stat -c%s "$file")"
    hash="$(sha256sum "$file" | cut -d' ' -f1)"
    if [[ $first -eq 0 ]]; then printf ',
'; fi
    first=0
    printf '    { "path": "%s", "sha256": "%s", "size": %s, "asset": "%s" }' "$name" "$hash" "$size" "$name"
  done < <(find "$PAYLOAD" -maxdepth 1 -type f | sort)
  printf '\n  ]\n'
  printf '}\n'
} > "$MANIFEST"

if [[ -n "$PFX_PATH" ]]; then
  if command -v pwsh >/dev/null 2>&1; then
    pwsh -NoProfile -File "$ROOT/sign-update.ps1" -ManifestPath "$MANIFEST" -OutputPath "$PAYLOAD/manifest.sig" \
      -PfxPath "$PFX_PATH" -PfxPassword "$PFX_PASSWORD"
  else
    echo "pwsh is required to sign the manifest." >&2
    exit 1
  fi
fi

ARCHIVE="$RELEASE_DIR/Pill-$VERSION-$CHANNEL-$RUNTIME.tar.gz"
tar -czf "$ARCHIVE" -C "$PAYLOAD" .

echo "Payload: $PAYLOAD"
echo "Archive: $ARCHIVE"
echo "Manifest: $MANIFEST"
if [[ -f "$PAYLOAD/manifest.sig" ]]; then
  echo "Signature: $PAYLOAD/manifest.sig"
else
  echo "Signature missing. Run sign-update.ps1 before publishing the release."
fi
