#!/usr/bin/env python3
# Copyright (C) 2026 Henrique Pereira (Hlcpereira)
# SPDX-License-Identifier: LGPL-3.0-or-later
"""Write Huion-style touch strip bindings into an OpenTabletDriver profile.

The Huion driver offers four touch bar functions on its Kamvas Pro models:
Zoom, Rotate Canvas, Brush Size and Scroll (plus Custom). This script
recreates them for OpenTabletDriver with the KamvasStrip plugin:

  - one express key (default: the 7th) cycles through the modes, like the
    Huion touch bar mode switch, with a desktop notification
  - the touch strip sends the current mode's keys; slide up = zoom in /
    rotate / bigger brush / scroll up, slide down = the opposite
  - mode 5 is a free "Custom" slot (empty by default)

Only that express key and the strip are changed; other bindings are kept.
settings.json is backed up first, and the OpenTabletDriver daemon is
stopped while the file is written so it can't overwrite the change.
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
import time

TABLET = "Huion Kamvas Pro 16"
MODE_NAMES = ["Zoom", "Rotate canvas", "Brush size", "Scroll", "Custom"]

# (slide up, slide down) per mode, in OpenTabletDriver Multi-Key Binding syntax.
# Key names: "Plus"/"Subtract" are the numpad keys, "Minus"/"Equal" the main-row keys.
PRESETS = {
    # Clip Studio Paint defaults (official manual, View menu / canvas operations):
    #   zoom Ctrl+Num+ / Ctrl+Num-, rotate Shift+mouse wheel.
    # Brush size [ / ] is from third-party shortcut lists; set it in
    # File > Shortcut Settings if it doesn't respond.
    "csp": [
        ("Control+Plus", "Control+Subtract"),
        ("Shift+WheelUp", "Shift+WheelDown"),
        ("RightBracket", "LeftBracket"),
        ("WheelUp", "WheelDown"),
        ("", ""),
    ],
    # Krita defaults (community documentation, not verified on this machine):
    #   zoom + / -, rotate Ctrl+] / Ctrl+[, brush size ] / [.
    "krita": [
        ("Plus", "Minus"),
        ("Control+RightBracket", "Control+LeftBracket"),
        ("RightBracket", "LeftBracket"),
        ("WheelUp", "WheelDown"),
        ("", ""),
    ],
}

KEYS_BINDING = "KamvasStrip.StripModeKeysBinding"
CYCLE_BINDING = "KamvasStrip.StripModeCycleBinding"
SERVICE = "opentabletdriver.service"
DEGREES_PER_STEP = 60.0  # matches RelativeWheelSteps: 6 in the tablet configuration


def store(path, **props):
    return {"Path": path, "Settings": [{"Property": k, "Value": v} for k, v in props.items()], "Enable": True}


def keys_binding(preset, direction):
    return store(KEYS_BINDING, **{f"Mode{i + 1}": mode[direction] for i, mode in enumerate(preset)})


def apply(settings, app, button):
    preset = PRESETS[app]
    profiles = [p for p in settings.get("Profiles", []) if p.get("Tablet") == TABLET]
    if not profiles:
        sys.exit(f"error: no '{TABLET}' profile in settings; connect the tablet with OpenTabletDriver running first")

    for profile in profiles:
        bindings = profile["Bindings"]
        aux = bindings.setdefault("AuxButtons", [])
        while len(aux) < button:
            aux.append(None)
        aux[button - 1] = store(CYCLE_BINDING, Modes=", ".join(MODE_NAMES), ShowNotification=True)

        bindings["WheelBindings"] = [{
            "WheelButtons": [],
            "ClockwiseRotation": keys_binding(preset, 0),          # slide up
            "ClockwiseActivationThreshold": DEGREES_PER_STEP,
            "CounterClockwiseRotation": keys_binding(preset, 1),   # slide down
            "CounterClockwiseActivationThreshold": DEGREES_PER_STEP,
            "StepSize": DEGREES_PER_STEP,
        }]


def service_active():
    return subprocess.run(["systemctl", "--user", "is-active", "--quiet", SERVICE]).returncode == 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--app", choices=sorted(PRESETS), default="csp", help="shortcut preset (default: csp)")
    parser.add_argument("--button", type=int, default=7, help="express key that cycles modes, 1-7 (default: 7)")
    parser.add_argument("--settings", default=os.path.join(
        os.environ.get("XDG_CONFIG_HOME", os.path.expanduser("~/.config")), "OpenTabletDriver", "settings.json"))
    parser.add_argument("--dry-run", action="store_true", help="print the resulting profile bindings, write nothing")
    args = parser.parse_args()

    if not 1 <= args.button <= 7:
        parser.error("--button must be between 1 and 7")

    with open(args.settings) as f:
        settings = json.load(f)
    apply(settings, args.app, args.button)

    if args.dry_run:
        for p in settings["Profiles"]:
            if p.get("Tablet") == TABLET:
                b = p["Bindings"]
                print(json.dumps({"AuxButtons": b["AuxButtons"], "WheelBindings": b["WheelBindings"]}, indent=2))
        return

    # the settings window keeps its own copy and would save the old bindings back
    if subprocess.run(["pgrep", "-f", r"^\S*/OpenTabletDriver\.UX"], capture_output=True).returncode == 0:
        sys.exit("error: close the OpenTabletDriver window first")

    restart = service_active()
    if restart:
        subprocess.run(["systemctl", "--user", "stop", SERVICE], check=True)
    try:
        backup = f"{args.settings}.bak-{time.strftime('%Y%m%d%H%M%S')}"
        shutil.copy2(args.settings, backup)
        tmp = args.settings + ".tmp"
        with open(tmp, "w") as f:
            json.dump(settings, f, indent=2)
        os.replace(tmp, args.settings)
    finally:
        if restart:
            subprocess.run(["systemctl", "--user", "start", SERVICE], check=True)

    print(f"Applied '{args.app}' touch strip preset; express key {args.button} cycles: {', '.join(MODE_NAMES)}")
    print(f"Backup: {backup}")


if __name__ == "__main__":
    main()
