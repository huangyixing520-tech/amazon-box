#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
DOTNET="${DOTNET:-dotnet}"
RUNTIME="${RUNTIME:-osx-arm64}"
VERSION="0.2.0"
PUBLISH="$ROOT/artifacts/macos/publish-desktop-$RUNTIME"
API_PUBLISH="$ROOT/artifacts/macos/publish-api-$RUNTIME"
APP="$ROOT/artifacts/macos/Shopick-$VERSION.app"
BUILD_ROOT="${TMPDIR:-/tmp}/shopick-mac-build"
export NUGET_PACKAGES="${NUGET_PACKAGES:-$BUILD_ROOT/nuget}"

"$DOTNET" publish "$ROOT/src/Shopick.Desktop/Shopick.Desktop.csproj" \
  --configuration Release \
  --runtime "$RUNTIME" \
  --self-contained true \
  --output "$PUBLISH" \
  -p:BaseIntermediateOutputPath="$BUILD_ROOT/desktop-obj/" \
  -p:BaseOutputPath="$BUILD_ROOT/desktop-bin/" \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:PublishTrimmed=false \
  -p:DebugType=None

"$DOTNET" publish "$ROOT/src/Shopick.Api/Shopick.Api.csproj" \
  --configuration Release \
  --runtime "$RUNTIME" \
  --self-contained true \
  --output "$API_PUBLISH" \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:PublishTrimmed=false \
  -p:DebugType=None

if [[ -e "$APP" ]]; then
  printf '目标已存在，请先移动或删除：%s\n' "$APP" >&2
  exit 1
fi

mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$ROOT/packaging/macos/Info.plist" "$APP/Contents/Info.plist"
cp -R "$PUBLISH/." "$APP/Contents/MacOS/"
cp -R "$API_PUBLISH/." "$APP/Contents/MacOS/"
chmod +x "$APP/Contents/MacOS/Shopick"
chmod +x "$APP/Contents/MacOS/Shopick.Api"
/usr/bin/codesign --force --deep --sign - "$APP"
/usr/bin/codesign --verify --deep --strict "$APP"

printf '%s\n' "$APP"
