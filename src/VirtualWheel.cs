// Copyright (C) 2026 Henrique Pereira (Hlcpereira)
// SPDX-License-Identifier: LGPL-3.0-or-later

using System;
using System.Runtime.InteropServices;
using OpenTabletDriver.Plugin;

namespace KamvasStrip
{
    /// <summary>
    /// Minimal uinput mouse used only to emit scroll wheel events.
    /// <para/>
    /// OpenTabletDriver's own Mouse Scroll Binding needs the output mode's pointer, which
    /// Artist Mode (virtual tablet) doesn't provide, so the strip's Scroll mode creates
    /// its own device. REL_X/REL_Y and BTN_LEFT are declared only so that libinput
    /// classifies the device as a pointer; they are never sent.
    /// </summary>
    internal static class VirtualWheel
    {
        private const ushort EV_SYN = 0x00, EV_KEY = 0x01, EV_REL = 0x02;
        private const ushort SYN_REPORT = 0;
        private const ushort REL_X = 0x00, REL_Y = 0x01, REL_WHEEL = 0x08, REL_WHEEL_HI_RES = 0x0b;
        private const ushort BTN_LEFT = 0x110;
        private const ushort BUS_VIRTUAL = 0x06;

        private const uint UI_SET_EVBIT = 0x40045564;
        private const uint UI_SET_KEYBIT = 0x40045565;
        private const uint UI_SET_RELBIT = 0x40045566;
        private const uint UI_DEV_SETUP = 0x405c5503;
        private const uint UI_DEV_CREATE = 0x5501;

        private const int O_WRONLY = 0x1, O_NONBLOCK = 0x800;

        private static readonly object Sync = new();
        private static int _fd = -1;
        private static bool _failed;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct UInputSetup
        {
            public ushort BusType, Vendor, Product, Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string Name;
            public uint FfEffectsMax;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct InputEvent
        {
            public long Seconds, Microseconds;
            public ushort Type, Code;
            public int Value;
        }

        [DllImport("libc", SetLastError = true)]
        private static extern int open(string path, int flags);

        [DllImport("libc", SetLastError = true)]
        private static extern int ioctl(int fd, uint request, int value);

        [DllImport("libc", SetLastError = true)]
        private static extern int ioctl(int fd, uint request, ref UInputSetup setup);

        [DllImport("libc")]
        private static extern int close(int fd);

        [DllImport("libc", SetLastError = true)]
        private static extern nint write(int fd, InputEvent[] events, nint count);

        /// <summary>
        /// Create the device ahead of the first scroll; events sent before the compositor
        /// has opened a new device are lost.
        /// </summary>
        public static void Create()
        {
            lock (Sync)
                EnsureCreated();
        }

        /// <summary>Scroll by whole wheel clicks. Positive is up.</summary>
        public static void Scroll(int clicks)
        {
            lock (Sync)
            {
                if (!EnsureCreated())
                    return;

                var events = new[]
                {
                    new InputEvent { Type = EV_REL, Code = REL_WHEEL, Value = clicks },
                    new InputEvent { Type = EV_REL, Code = REL_WHEEL_HI_RES, Value = clicks * 120 },
                    new InputEvent { Type = EV_SYN, Code = SYN_REPORT, Value = 0 },
                };
                write(_fd, events, Marshal.SizeOf<InputEvent>() * events.Length);
            }
        }

        private static bool EnsureCreated()
        {
            if (_fd >= 0)
                return true;
            if (_failed)
                return false;

            int fd = open("/dev/uinput", O_WRONLY | O_NONBLOCK);
            if (fd < 0)
            {
                Fail($"cannot open /dev/uinput (errno {Marshal.GetLastWin32Error()})");
                return false;
            }

            ioctl(fd, UI_SET_EVBIT, EV_KEY);
            ioctl(fd, UI_SET_KEYBIT, BTN_LEFT);
            ioctl(fd, UI_SET_EVBIT, EV_REL);
            foreach (var rel in new[] { REL_X, REL_Y, REL_WHEEL, REL_WHEEL_HI_RES })
                ioctl(fd, UI_SET_RELBIT, rel);

            var setup = new UInputSetup
            {
                BusType = BUS_VIRTUAL,
                Vendor = 0x256c,
                Product = 0x006d,
                Version = 1,
                Name = "Kamvas Strip Wheel",
            };
            if (ioctl(fd, UI_DEV_SETUP, ref setup) < 0 || ioctl(fd, UI_DEV_CREATE, 0) < 0)
            {
                Fail($"cannot create uinput device (errno {Marshal.GetLastWin32Error()})");
                close(fd);
                return false;
            }

            _fd = fd;
            return true;
        }

        private static void Fail(string message)
        {
            _failed = true;
            Log.Write("Kamvas Strip", $"Scroll unavailable: {message}", LogLevel.Error);
        }
    }
}
