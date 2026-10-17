// Copyright (C) OpenTabletDriver contributors
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// Copied from OpenTabletDriver 0.6.7 (OpenTabletDriver.Configurations/Parsers),
// because plugins can only use the OpenTabletDriver.Plugin assembly.

using System.Numerics;
using System.Runtime.CompilerServices;
using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Wheel;

namespace KamvasStrip
{
    /// <summary>Copy of OpenTabletDriver's KamvasRelWheelReport (0xF1 dial reports).</summary>
    public struct KamvasDialReport : IRelativeWheelReport
    {
        public KamvasDialReport(byte[] data)
        {
            Raw = data;
            AnalogDeltas =
            [
                data[3] == 1 ? GetWheelDelta(data[5]) : 0,
                data[3] == 2 ? GetWheelDelta(data[5]) : 0,
            ];
        }

        private static int GetWheelDelta(byte wheelData) =>
            wheelData switch
            {
                0x1 => 1,
                0x2 => -1,
                _ => 0,
            };

        public byte[] Raw { get; set; }
        public int[] AnalogDeltas { get; set; }
    }

    /// <summary>Copy of OpenTabletDriver's UCLogicAuxReport (express keys).</summary>
    public struct KamvasAuxReport : IAuxReport
    {
        public KamvasAuxReport(byte[] report)
        {
            Raw = report;
            AuxButtons = new bool[20];
            for (int i = 0; i < 8; i++)
            {
                AuxButtons[i] = report[4].IsBitSet(i);
                AuxButtons[i + 8] = report[5].IsBitSet(i);
            }
            for (int i = 0; i < 4; i++)
                AuxButtons[i + 16] = report[6].IsBitSet(i);
        }

        public bool[] AuxButtons { set; get; }
        public byte[] Raw { set; get; }
    }

    /// <summary>Copy of OpenTabletDriver's GianoReport (pen).</summary>
    public struct KamvasPenReport : ITabletReport, ITiltReport
    {
        public KamvasPenReport(byte[] report)
        {
            Raw = report;

            Position = new Vector2
            {
                X = Unsafe.ReadUnaligned<ushort>(ref report[2]) | ((report[8] & 1) << 16),
                Y = Unsafe.ReadUnaligned<ushort>(ref report[4]) | ((report[9] & 1) << 16)
            };
            Tilt = new Vector2
            {
                X = (sbyte)report[10] * -1,
                Y = (sbyte)report[11] * -1
            };
            Pressure = Unsafe.ReadUnaligned<ushort>(ref report[6]);

            PenButtons =
            [
                report[1].IsBitSet(1),
                report[1].IsBitSet(2),
                report[1].IsBitSet(3),
            ];
        }

        public byte[] Raw { set; get; }
        public Vector2 Position { set; get; }
        public Vector2 Tilt { set; get; }
        public uint Pressure { set; get; }
        public bool[] PenButtons { set; get; }
    }
}
