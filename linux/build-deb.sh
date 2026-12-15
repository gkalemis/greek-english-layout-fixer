#!/bin/sh
set -eu

cd "$(dirname "$0")"
arch=$(dpkg --print-architecture)
case "$arch" in
    amd64) runtime=linux-x64 ;;
    arm64) runtime=linux-arm64 ;;
    *) echo "Unsupported architecture: $arch" >&2; exit 1 ;;
esac

windows_version=$(sed -n 's/^[[:space:]]*internal const string Version = "\([^"]*\)";$/\1/p' ../AboutForm.cs)
ibus_version=$(sed -n 's/^[[:space:]]*<version>\([^<]*\)<\/version>$/\1/p' layoutfix.xml)
if [ -z "$windows_version" ] || [ "$windows_version" != "$ibus_version" ]; then
    echo "The IBus component version must match ProjectInfo.Version in AboutForm.cs." >&2
    exit 1
fi
# Debian revision for packaging updates within the shared application version.
revision=1
version=$(printf '%s' "$windows_version" | sed -E 's/-(alpha|beta|rc)/~\1/')-$revision

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
output="artifacts/layoutfix_${version}_${arch}.deb"

"${LAYOUTFIX_DOTNET:-dotnet}" publish LayoutFix.Linux.csproj -c Release \
    -r "$runtime" --self-contained true -o "$stage/usr/lib/layoutfix/worker"
install -Dm755 layoutfix-ibus "$stage/usr/lib/layoutfix/layoutfix-ibus"
install -Dm755 layoutfix-settings "$stage/usr/lib/layoutfix/layoutfix-settings"
install -Dm644 layoutfix_settings.py "$stage/usr/lib/layoutfix/layoutfix_settings.py"
install -Dm644 org.gkalemis.LayoutFix.Settings.desktop \
    "$stage/usr/share/applications/org.gkalemis.LayoutFix.Settings.desktop"
extension="$stage/usr/share/gnome-shell/extensions/layoutfix@gkalemis.github.com"
install -Dm644 gnome-extension/metadata.json "$extension/metadata.json"
install -Dm644 gnome-extension/extension.js "$extension/extension.js"
install -Dm644 layoutfix.xml "$stage/usr/share/ibus/component/layoutfix.xml"
install -Dm644 ../LICENSE "$stage/usr/share/doc/layoutfix/LICENSE"
install -Dm644 ../NOTICE.md "$stage/usr/share/doc/layoutfix/NOTICE.md"
install -Dm644 README.md "$stage/usr/share/doc/layoutfix/README.md"
mkdir -p "$stage/DEBIAN" artifacts
cat > "$stage/DEBIAN/control" <<CONTROL
Package: layoutfix
Version: $version
Architecture: $arch
Maintainer: LayoutFix contributors
Depends: ibus, python3-gi, gir1.2-ibus-1.0, gir1.2-gtk-3.0, libc6, libgcc-s1, libstdc++6, zlib1g, libgssapi-krb5-2, libssl3t64 | libssl3, libicu78 | libicu77 | libicu76 | libicu74 | libicu72
Section: utils
Priority: optional
Description: Greek–English keyboard layout correction for IBus
 Corrects words typed using the wrong keyboard layout in compatible fields.
CONTROL
dpkg-deb --root-owner-group --build "$stage" "$output"
