#!/bin/bash
# Copyright (C) 2026 Henrique Pereira (Hlcpereira)
# SPDX-License-Identifier: LGPL-3.0-or-later
# Build and install the Kamvas Pro 16 touch strip plugin and tablet
# configuration into the current user's OpenTabletDriver.
# Requires: a .NET SDK 8 or newer, or podman to build in the .NET 10 SDK
# container; OpenTabletDriver 0.6.7 source cloned in ../otd-src.
#
# Usage: ./install.sh [--bindings csp|krita]
#   --bindings APP   also write the Huion-style strip modes for APP into the
#                    OpenTabletDriver profile (see apply-bindings.py)
set -euo pipefail
cd "$(dirname "$0")"

BINDINGS=""
if [ "${1:-}" = "--bindings" ]; then
	BINDINGS="${2:?--bindings needs an app: csp or krita}"
fi
if dotnet --list-sdks 2>/dev/null | grep -qE '^([89]|[1-9][0-9])\.'; then
	dotnet build -c Release -o out
elif command -v podman >/dev/null; then
	podman run --rm --security-opt label=disable -v "$PWD/..":/src -w /src/otd-kamvas-strip \
		mcr.microsoft.com/dotnet/sdk:10.0 dotnet build -c Release -o out
else
	echo "error: install the .NET SDK (sudo dnf install dotnet-sdk-10.0) or podman" >&2
	exit 1
fi
OTD="${XDG_CONFIG_HOME:-$HOME/.config}/OpenTabletDriver"
mkdir -p "$OTD/Plugins/KamvasStrip" "$OTD/Configurations"
install -m644 out/KamvasStrip.dll "$OTD/Plugins/KamvasStrip/"
install -m644 "configs/Huion Kamvas Pro 16.json" "$OTD/Configurations/"
systemctl --user restart opentabletdriver.service

if [ -n "$BINDINGS" ]; then
	# retry while the daemon detects the tablet and creates its profile
	for i in {1..10}; do
		sleep 1
		python3 -I ./apply-bindings.py --app "$BINDINGS" && break
		[ "$i" -lt 10 ] || exit 1
	done
else
	echo "Installed. Run ./apply-bindings.py --app csp (or krita) for Huion-style strip modes,"
	echo "or bind the strip under Wheel 1 in the OpenTabletDriver GUI."
fi
