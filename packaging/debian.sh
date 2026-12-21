#!/usr/bin/env bash
set -euo pipefail
version=${1#v}
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || exit 2
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
lib="$stage/usr/lib/bunrun"
install -Dm755 dist/BunRun/BunRun "$lib/BunRun"
install -m644 dist/BunRun/libraylib.so "$lib/"
install -d "$stage/DEBIAN" "$stage/usr/games"
(cd dist/BunRun && find assets -type f -exec install -Dm644 {} "$lib/{}" \;)
printf '%s\n' '#!/bin/sh' 'exec /usr/lib/bunrun/BunRun "$@"' > "$stage/usr/games/bunrun"
chmod 755 "$stage/usr/games/bunrun"
install -Dm644 packaging/bunrun.desktop "$stage/usr/share/applications/bunrun.desktop"
install -Dm644 assets/icon.png "$stage/usr/share/icons/hicolor/256x256/apps/bunrun.png"
install -Dm644 README.md "$stage/usr/share/doc/bunrun/README.md"
cat > "$stage/DEBIAN/control" <<CONTROL
Package: bunrun
Version: $version
Section: games
Priority: optional
Architecture: amd64
Maintainer: iamthebestcodeer <iamthebestcodeer@users.noreply.github.com>
Homepage: https://github.com/iamthebestcodeer/bun-game
Installed-Size: $(du -sk "$stage/usr" | cut -f1)
Depends: libc6 (>= 2.35), libgcc-s1, libgl1, libx11-6, libxcursor1, libxi6, libxinerama1, libxrandr2, libasound2t64 | libasound2, zlib1g
Recommends: libpulse0
Description: Run Bun Bun Run arcade platformer
 Leap up a tower of crumbling ledges through six areas, dodging monsters
 and a giant serpent while outrunning rising lava. Saves are kept locally.
CONTROL
chmod 755 "$stage"
dpkg-deb --root-owner-group -Zxz --build "$stage" BunRun-linux-x64.deb
