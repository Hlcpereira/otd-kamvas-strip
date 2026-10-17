// Copyright (C) OpenTabletDriver contributors
// Copyright (C) 2026 Henrique Pereira (Hlcpereira)
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// Based on OpenTabletDriver 0.6.7: OpenTabletDriver.Configurations/Parsers/Huion/GianoReportParser.cs

using System;
using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Wheel;

namespace KamvasStrip
{
    /// <summary>
    /// Report parser for Huion Kamvas Pro tablets (Giano protocol) with a touch strip.
    /// <para/>
    /// Same as OpenTabletDriver's built-in GianoReportParser, except that touch strip
    /// reports (status byte 0xF0) are decoded as strip movement. The built-in parser
    /// matches 0xF0 as an aux report, so touching the strip "presses" express keys 1-4.
    /// <para/>
    /// Strip report layout (12 bytes). The firmware uses one of two encodings,
    /// depending on which initialization string was sent to the tablet:
    /// <code>
    /// [0] report id   [1] 0xF0   [2] 0x01   [3] strip index (1-based)
    /// Huion driver init:      [4] 0x0F while touched, 0x00 released   [5] position 0..6
    /// OpenTabletDriver init:  [4] always 0x00   [5] position 1..7, 0 when released
    /// </code>
    /// Higher positions are towards the top of the strip. Only deltas are used,
    /// so the different position offsets don't matter.
    /// The strip is linear, so deltas are computed here between consecutive positions
    /// instead of using OpenTabletDriver's absolute wheel handling, which assumes a
    /// circular wheel and would wrap around on fast swipes.
    /// </summary>
    public class KamvasStripReportParser : IReportParser<IDeviceReport>
    {
        private const int MaxStrips = 2;
        private readonly int?[] _lastStripPosition = new int?[MaxStrips];

        public IDeviceReport Parse(byte[] data)
        {
            if (data[1] == 0xF0)
                return ParseStrip(data);
            if (data[1] == 0xF1)
                return new KamvasDialReport(data);
            if (data[1].IsBitSet(5) && data[1].IsBitSet(6))
                return new KamvasAuxReport(data);
            return new KamvasPenReport(data);
        }

        private KamvasStripReport ParseStrip(byte[] data)
        {
            var deltas = new int[MaxStrips];
            int strip = data[3] - 1;

            if (strip is >= 0 and < MaxStrips)
            {
                bool touched = data[4] != 0 || data[5] != 0;
                int position = data[5];

                if (!touched)
                    _lastStripPosition[strip] = null; // delta 0 resets accumulated thresholds
                else
                {
                    if (_lastStripPosition[strip] is int last)
                        deltas[strip] = position - last;
                    _lastStripPosition[strip] = position;
                }
            }

            return new KamvasStripReport(data, deltas);
        }
    }

    /// <summary>Touch strip movement; positive deltas are towards the top of the strip.</summary>
    public struct KamvasStripReport : IRelativeWheelReport
    {
        public KamvasStripReport(byte[] data, int[] deltas)
        {
            Raw = data;
            AnalogDeltas = deltas;
        }

        public byte[] Raw { get; set; }
        public int[] AnalogDeltas { get; set; }
    }
}
