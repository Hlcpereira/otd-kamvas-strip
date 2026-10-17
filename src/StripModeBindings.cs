// Copyright (C) OpenTabletDriver contributors
// Copyright (C) 2026 Henrique Pereira (Hlcpereira)
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// Based on OpenTabletDriver 0.6.7: OpenTabletDriver.Desktop/Binding/MultiKeyBinding.cs (Mode Keys binding)

using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Attributes;
using OpenTabletDriver.Plugin.DependencyInjection;
using OpenTabletDriver.Plugin.Platform.Keyboard;
using OpenTabletDriver.Plugin.Tablet;

namespace KamvasStrip
{
    /// <summary>
    /// Touch strip mode shared between <see cref="StripModeCycleBinding"/> and
    /// <see cref="StripModeKeysBinding"/>, like the Huion driver's touch bar modes.
    /// </summary>
    internal static class StripMode
    {
        public static int Current;
    }

    [PluginName(PLUGIN_NAME)]
    public class StripModeCycleBinding : IStateBinding
    {
        private const string PLUGIN_NAME = "Kamvas Strip: Cycle Mode";

        private static uint? _notificationId;

        [Property("Modes"),
         DefaultPropertyValue("Zoom, Rotate canvas, Brush size, Scroll"),
         ToolTip("Comma-separated mode names, up to 5. The number of names is the number of modes.\n" +
                 "Keys for each mode are set on the strip's \"Kamvas Strip: Mode Keys\" bindings.")]
        public string Modes { set; get; } = "Zoom, Rotate canvas, Brush size, Scroll";

        [Property("Show Notification"),
         DefaultPropertyValue(true),
         ToolTip("Show a desktop notification with the new mode.")]
        public bool ShowNotification { set; get; } = true;

        public void Press(TabletReference tablet, IDeviceReport report)
        {
            var names = Modes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            int count = Math.Clamp(names.Length, 1, StripModeKeysBinding.MaxModes);

            StripMode.Current = (StripMode.Current + 1) % count;

            string name = StripMode.Current < names.Length ? names[StripMode.Current] : $"Mode {StripMode.Current + 1}";
            Log.Write(PLUGIN_NAME, $"Touch strip mode {StripMode.Current + 1}: {name}");

            if (ShowNotification)
                Notify($"Touch strip: {name}", $"Mode {StripMode.Current + 1} of {count}");
        }

        public void Release(TabletReference tablet, IDeviceReport report)
        {
        }

        // notify-send runs off the input thread so a slow notification daemon can't stall the tablet
        private static void Notify(string summary, string body) => Task.Run(() =>
        {
            try
            {
                var psi = new ProcessStartInfo("notify-send")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                };
                foreach (var arg in new[] { "--app-name=OpenTabletDriver", "--icon=input-tablet", "--expire-time=1500", "--print-id" })
                    psi.ArgumentList.Add(arg);
                if (_notificationId is uint id)
                    psi.ArgumentList.Add($"--replace-id={id}");
                psi.ArgumentList.Add(summary);
                psi.ArgumentList.Add(body);

                using var process = Process.Start(psi);
                if (process == null)
                    return;
                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                if (uint.TryParse(output.Trim(), out uint newId))
                    _notificationId = newId;
            }
            catch (Exception e)
            {
                Log.Write(PLUGIN_NAME, $"Could not show notification: {e.Message}", LogLevel.Warning);
            }
        });

        public override string ToString() => $"{PLUGIN_NAME}: {Modes}";
    }

    [PluginName(PLUGIN_NAME)]
    public class StripModeKeysBinding : IStateBinding
    {
        private const string PLUGIN_NAME = "Kamvas Strip: Mode Keys";
        internal const int MaxModes = 5; // Mode1..Mode5
        private const string KEYS_TOOLTIP =
            "Keys sent in this mode, in Multi-Key Binding format (e.g. Control+Plus). Empty does nothing.\n" +
            "The last key may be WheelUp or WheelDown to scroll, " +
            "optionally with modifiers (e.g. Shift+WheelUp).";

        private static readonly string[] WheelKeys = ["WheelUp", "WheelDown"];

        private string[]? _pressed;

        [Resolved]
        public IVirtualKeyboard? Keyboard { set; get; }

        [Property("Mode 1 Keys"), ToolTip(KEYS_TOOLTIP)]
        public string? Mode1 { set; get; }

        [Property("Mode 2 Keys"), ToolTip(KEYS_TOOLTIP)]
        public string? Mode2 { set; get; }

        [Property("Mode 3 Keys"), ToolTip(KEYS_TOOLTIP)]
        public string? Mode3 { set; get; }

        [Property("Mode 4 Keys"), ToolTip(KEYS_TOOLTIP)]
        public string? Mode4 { set; get; }

        [Property("Mode 5 Keys"), ToolTip(KEYS_TOOLTIP)]
        public string? Mode5 { set; get; }

        [OnDependencyLoad]
        public void VerifyInitialization()
        {
            if (Keyboard == null)
                Log.Write(PLUGIN_NAME, $"{nameof(IVirtualKeyboard)} unavailable. Keyboard buttons will not work", LogLevel.Error);
            VirtualWheel.Create();
        }

        public void Press(TabletReference tablet, IDeviceReport report)
        {
            string? keys = StripMode.Current switch
            {
                0 => Mode1,
                1 => Mode2,
                2 => Mode3,
                3 => Mode4,
                4 => Mode5,
                _ => null,
            };

            _pressed = ParseKeys(keys);
            if (_pressed.Length == 0)
                return;

            string last = _pressed[^1];
            if (!WheelKeys.Contains(last))
            {
                Keyboard?.Press(_pressed);
                return;
            }

            // Scroll: hold the modifiers, emit one wheel click, release the modifiers.
            // The wheel comes from a different virtual device than the keys, so give the
            // compositor a moment to register the modifiers first.
            var modifiers = _pressed[..^1];
            _pressed = null;
            if (modifiers.Length > 0)
            {
                Keyboard?.Press(modifiers);
                Thread.Sleep(5);
            }
            VirtualWheel.Scroll(last == "WheelUp" ? 1 : -1);
            if (modifiers.Length > 0)
            {
                Thread.Sleep(5);
                Keyboard?.Release(modifiers);
            }
        }

        public void Release(TabletReference tablet, IDeviceReport report)
        {
            // release what was pressed, even if the mode changed in between
            if (_pressed is { Length: > 0 })
                Keyboard?.Release(_pressed);
            _pressed = null;
        }

        private string[] ParseKeys(string? str)
        {
            if (string.IsNullOrWhiteSpace(str) || Keyboard == null)
                return [];

            var keys = str.Split('+', StringSplitOptions.TrimEntries);
            bool valid = keys.Select((k, i) => i == keys.Length - 1 && WheelKeys.Contains(k) || Keyboard.SupportedKeys.Contains(k))
                .All(ok => ok);
            if (valid)
                return keys;

            Log.Write(PLUGIN_NAME, $"Ignoring '{str}': unknown key name", LogLevel.Warning);
            return [];
        }

        public override string ToString() =>
            $"{PLUGIN_NAME}: {string.Join(" | ", new[] { Mode1, Mode2, Mode3, Mode4, Mode5 }.Select(m => m ?? "-"))}";
    }
}
