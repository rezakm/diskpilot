#!/bin/bash
# Builds the Linux packages of DiskPilot:
#   out/DiskPilot-x86_64.AppImage   portable, runs without installation
#   out/diskpilot_<version>_amd64.deb
#
# Needs the .NET SDK 10, dpkg-deb and appimagetool (https://github.com/AppImage/appimagetool/releases).
# Set APPIMAGETOOL to its path when it is not in PATH; without it only the .deb is built.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
cd "$here"

version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' DiskPilot.Linux.csproj)"
case "$(uname -m)" in
    x86_64)  rid=linux-x64;   deb=amd64; arch=x86_64 ;;
    aarch64) rid=linux-arm64; deb=arm64; arch=aarch64 ;;
    *) echo "unsupported processor: $(uname -m)" >&2; exit 1 ;;
esac

out="${OUT:-$here/out}"
mkdir -p "$out"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# self-contained: people do not need to install .NET
dotnet publish DiskPilot.Linux.csproj -c Release -r "$rid" --self-contained true -p:PublishReadyToRun=true -o "$work/app" -v quiet -nologo

# license files of the NuGet packages that end up in the program
mkdir -p "$work/licenses"
packages="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
for dir in "$packages"/{avalonia*,skiasharp*,harfbuzzsharp*,tmds.dbus*,microcom*,microsoft.netcore.app.runtime."$rid"}/*/; do
    [ -d "$dir" ] || continue
    name="$(basename "$(dirname "$dir")")"
    find "$dir" -maxdepth 1 -type f \( -iname 'license*' -o -iname 'third-party*' -o -iname 'notice*' \) -exec install -Dm644 -t "$work/licenses/$name" {} +
done

# everything except the program folder is the same in both packages
tree() { # $1 = root of the package
    install -d "$1/usr/lib" "$1/usr/bin"
    cp -a "$work/app" "$1/usr/lib/diskpilot"
    find "$1/usr/lib/diskpilot" -type f -exec chmod 644 {} +
    chmod 755 "$1/usr/lib/diskpilot/diskpilot"
    ln -s ../lib/diskpilot/diskpilot "$1/usr/bin/diskpilot"
    install -Dm644 packaging/diskpilot.desktop "$1/usr/share/applications/diskpilot.desktop"
    install -Dm644 Assets/icon.png "$1/usr/share/icons/hicolor/256x256/apps/diskpilot.png"
    install -Dm644 ../LICENSE "$1/usr/share/doc/diskpilot/copyright"
    install -Dm644 packaging/THIRD-PARTY.txt "$1/usr/share/doc/diskpilot/THIRD-PARTY.txt"
    cp -a "$work/licenses" "$1/usr/share/doc/diskpilot/licenses"
    install -Dm644 Assets/Vazirmatn-OFL.txt "$1/usr/share/doc/diskpilot/Vazirmatn-OFL.txt"
}

# ---------- .deb ----------
tree "$work/deb"
install -d "$work/deb/DEBIAN"
cat > "$work/deb/DEBIAN/control" <<EOF
Package: diskpilot
Version: $version
Architecture: $deb
Maintainer: Reza Kane <rezakm@users.noreply.github.com>
Installed-Size: $(du -sk "$work/deb/usr" | cut -f1)
Section: utils
Priority: optional
Homepage: https://github.com/rezakm/diskpilot
Depends: libc6 (>= 2.31), libstdc++6, libfontconfig1, libx11-6, libice6, libsm6, libxext6, libxi6, libxrandr2, libxcursor1, libssl3t64 | libssl3 | libssl1.1
Recommends: pkexec | policykit-1, udisks2, xdg-utils, libnotify-bin, libglib2.0-bin, ca-certificates
Suggests: power-profiles-daemon
Description: disk space analyzer and cleaner
 DiskPilot shows what takes up space, cleans caches and other junk files,
 finds duplicate files and forgotten build folders, and moves large caches
 to another drive.
EOF
dpkg-deb --root-owner-group -Zxz --build "$work/deb" "$out/diskpilot_${version}_${deb}.deb" >/dev/null

# ---------- AppImage ----------
tool="${APPIMAGETOOL:-$(command -v appimagetool || true)}"
if [ -n "$tool" ]; then
    tree "$work/DiskPilot.AppDir"
    ln -s usr/share/applications/diskpilot.desktop "$work/DiskPilot.AppDir/diskpilot.desktop"
    cp Assets/icon.png "$work/DiskPilot.AppDir/diskpilot.png"
    ln -s diskpilot.png "$work/DiskPilot.AppDir/.DirIcon"
    ln -s usr/lib/diskpilot/diskpilot "$work/DiskPilot.AppDir/AppRun"
    # extract-and-run: building must not depend on FUSE
    ARCH="$arch" APPIMAGE_EXTRACT_AND_RUN=1 "$tool" --no-appstream "$work/DiskPilot.AppDir" "$out/DiskPilot-$arch.AppImage"
else
    echo "appimagetool was not found: the AppImage was skipped" >&2
fi
ls -l "$out"
