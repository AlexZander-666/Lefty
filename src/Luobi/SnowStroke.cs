// Adapted from snow-draw-engine-core/src/stroke.rs (bc38fa1).
// Copyright (C) 2026 mg-chao. Apache-2.0, see docs/licenses/Apache-2.0.txt.
// Zephyr adaptation: bounded WPF point batches, fixed 1 px spacing and 6 px response.
using System;
using System.Collections.Generic;
using System.Windows;

namespace Luobi;

internal static class SnowStroke
{
    internal static Point[] Filter(Point[] input)
    {
        if (input.Length < 2) return input;
        Point filtered = input[0], smooth = input[0];
        var output = new List<Point> { smooth };
        double remaining = 1;
        for (int i = 1; i < input.Length; i++)
        {
            var delta = input[i] - input[i-1];
            var distance = delta.Length;
            if (distance <= 1e-12) continue;
            for (; remaining <= distance; remaining++)
            {
                var sample = input[i-1] + delta * (remaining / distance);
                var error = Math.Min(1, (sample - filtered).Length / 6);
                var response = .18 + .64 * error * error * (3 - 2 * error);
                filtered += (sample - filtered) * response;
                smooth += (filtered - smooth) * .5;
                output.Add(smooth);
                if (output.Count >= 65536) return input;
            }
            remaining -= distance;
        }
        if (smooth != input[^1]) output.Add(input[^1]);
        return output.ToArray();
    }
}
