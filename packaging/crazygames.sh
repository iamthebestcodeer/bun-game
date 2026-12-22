#!/usr/bin/env bash
# Usage: packaging/crazygames.sh published-wwwroot
# The browser build with the CrazyGames SDK in its page, zipped for their developer portal.
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
cp -r "$1"/{index.html,main.js,_framework,assets} "$root/assets/OFL.txt" "$stage"
sed -i 's|^<title>|<script src="https://sdk.crazygames.com/crazygames-sdk-v3.js"></script>\n&|' "$stage/index.html"
grep -q crazygames-sdk "$stage/index.html"
rm -f "$root/BunRun-crazygames.zip"
(cd "$stage" && zip -qr "$root/BunRun-crazygames.zip" .)
