# Kamvas Strip Plugin

This is an [OpenTabletDriver](https://opentabletdriver.net) plugin whose goal is to make the touch strip on
Huion Kamvas tablets work on Linux, with the same touch bar functions as Huion's Windows driver.

OpenTabletDriver in some Huion tablets misreads the strip: touching it presses express keys 1–4. This plugin
replaces the tablet's report parser so the strip reports movement instead, and adds:

- **Huion-style strip modes:** Zoom, Rotate canvas, Brush size, Scroll, and a free Custom slot.
  Slide up to zoom in, rotate, enlarge the brush or scroll up; slide down for the opposite.
- **A mode switch on an express key** (button 7 by default). A desktop notification shows the
  new mode.
- **Scrolling in Artist Mode.** OpenTabletDriver's own scroll binding doesn't work in Artist Mode,
  so the plugin creates a small virtual mouse, "Kamvas Strip Wheel", to send wheel scrolls.
- **Presets for Clip Studio Paint and Krita**, written into your OpenTabletDriver profile by a script.

Huion's vendor driver is not needed and should not be installed alongside OpenTabletDriver:
both drivers then fight over the tablet and the cursor.

## How it works

The strip sends 12-byte reports with status byte `0xF0`. The format depends on which
initialization string the tablet received:

```
[0] report id   [1] 0xF0   [2] 0x01   [3] strip index (1-based)
Huion driver init:       [4] 0x0F while touched, 0x00 released   [5] position 0..6
OpenTabletDriver init:   [4] always 0x00   [5] position 1..7, 0 when released
```

Higher positions are toward the top. The parser turns consecutive positions into deltas and
reports them as a relative wheel. One strip step is 60° in OpenTabletDriver's wheel terms
(`RelativeWheelSteps: 6`).

| File | Purpose |
|---|---|
| `src/KamvasStripReportParser.cs` | Report parser: strip, dial, express keys, pen |
| `src/OtdReports.cs` | Dial, express key and pen reports copied from OpenTabletDriver |
| `src/StripModeBindings.cs` | "Cycle Mode" and "Mode Keys" bindings |
| `src/VirtualWheel.cs` | uinput mouse that sends wheel scrolls |
| `configs/Huion Kamvas Pro 16.json` | Tablet configuration that selects the parser |
| `apply-bindings.py` | Writes the strip presets into the OpenTabletDriver settings |
| `install.sh` | Build and install |

## Tested devices

| Tablet | USB ID | Firmware | Status |
|---|---|---|---|
| Huion Kamvas Pro 16 (GT-156) | `256c:006d` | `HUION_M183` | Works: pen, 7 express keys, touch strip |

Test enviroment: Fedora 44 (KDE Plasma, Wayland) with OpenTabletDriver latest (currently 0.6.7) (rpm) in Artist Mode,
running Clip Studio Paint under Wine.

The configuration also matches the `HUION_M20m` firmware string, which other units of this tablet
report. That firmware has not been tested. Other Kamvas Pro models with a touch strip (status byte
`0xF0`) will probably work with their own configuration file, but none have been tested.

## Requirements

- OpenTabletDriver, running as the user service `opentabletdriver.service`
- To build, either:
  - .NET SDK, version 8 or newer (I.e: `sudo dnf install dotnet-sdk-10.0` on Fedora), or
  - podman: without a local SDK, `install.sh` builds in the `mcr.microsoft.com/dotnet/sdk:10.0`
    container.

- The OpenTabletDriver source in `../otd-src`, for the plugin library:
  `git clone --depth 1 https://github.com/OpenTabletDriver/OpenTabletDriver ../otd-src`
- Write access to `/dev/uinput` for scrolling. The OpenTabletDriver packages set this up for
  their own virtual devices.

## Install

```sh
./install.sh
```

This builds the plugin, copies it to `~/.config/OpenTabletDriver/Plugins/KamvasStrip/`, installs
`configs/Huion Kamvas Pro 16.json` (it overrides OpenTabletDriver's built-in configuration of the
same name), and restarts the daemon. With `--bindings`, it then writes the strip modes into your
profile.

`--bindings` options:

| Option | Preset |
|---|---|
| `./install.sh --bindings csp` | Clip Studio Paint |
| `./install.sh --bindings krita` | Krita (untested) |
| `./install.sh` | No preset: your current bindings are kept |

See [Strip bindings](#strip-bindings) for the keys each preset sends.

Close the OpenTabletDriver window before running it. The window keeps its own copy of the settings
and would save the old bindings back.

## Strip bindings

`apply-bindings.py` changes only the mode-switch key and the strip. Your other bindings stay as they
are, and `settings.json` is backed up first.

```sh
./apply-bindings.py --app csp              # Clip Studio Paint (default)
./apply-bindings.py --app krita            # Krita
./apply-bindings.py --button 1             # cycle modes with express key 1 instead of 7
./apply-bindings.py --dry-run              # print the result, change nothing
```

| Mode | Clip Studio Paint (up / down) | Krita (up / down) |
|---|---|---|
| Zoom | `Ctrl+Num+` / `Ctrl+Num-` | `+` / `-` |
| Rotate canvas | `Shift`+wheel up / down | `Ctrl+]` / `Ctrl+[` |
| Brush size | `]` / `[` | `]` / `[` |
| Scroll | wheel up / down | wheel up / down |
| Custom | empty | empty |

The Clip Studio zoom and rotate keys are its documented defaults. The brush size keys come from
third-party shortcut lists. The Krita preset has not been tested. To change a preset, edit `PRESETS`
in `apply-bindings.py` and run it again, or edit the "Kamvas Strip: Mode Keys" bindings under
Wheel 1 in the OpenTabletDriver window. Key names use OpenTabletDriver's Multi-Key Binding format
(`Control+Plus`). The last key may be `WheelUp` or `WheelDown` to scroll.

## Testing

`../otd-kamvas-strip-test` replays strip packets recorded from a real tablet in both formats,
checks the express key 7 packet, and creates the virtual wheel:

```sh
cd ../otd-kamvas-strip-test
dotnet build -c Release -o out && dotnet out/Test.dll
```

Without a local SDK, build in the container instead, then run the test on the host. The scroll
device check needs the host's `/dev/uinput`.

```sh
podman run --rm --security-opt label=disable -v "$PWD/..":/src -w /src/otd-kamvas-strip-test \
    mcr.microsoft.com/dotnet/sdk:10.0 dotnet build -c Release -o out
dotnet out/Test.dll
```

To record packets from another tablet, use `../tools/hidcap.py OUT VID:PID`.

## License

Copyright (C) 2026 Henrique Pereira (Hlcpereira). Licensed under the GNU Lesser General Public
License v3.0 or later (`SPDX-License-Identifier: LGPL-3.0-or-later`), the same license as
OpenTabletDriver. See `COPYING.LESSER`, and `COPYING` for the GNU GPL v3 it builds on.

Code taken from OpenTabletDriver keeps the OpenTabletDriver contributors' copyright:

- `src/OtdReports.cs` is copied from OpenTabletDriver.
- `src/KamvasStripReportParser.cs` and `src/StripModeBindings.cs` are based on OpenTabletDriver files
  (`GianoReportParser`, `MultiKeyBinding`) and carry both copyrights.
- `configs/Huion Kamvas Pro 16.json` is OpenTabletDriver's built-in configuration for this tablet,
  changed to use this plugin's parser and to add the strip and the 7th express key.
