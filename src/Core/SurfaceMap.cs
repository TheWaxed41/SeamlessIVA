using System;
using System.Collections.Generic;

namespace SeamlessIVA.Core
{
    /// <summary>
    /// The height (w, along the door normal) of a surface over the door plane, sampled on a grid over a rectangle of
    /// (u, v). Gaps (holes, windows) are filled from the nearest sampled cell and points off the grid take the
    /// nearest edge, so <see cref="W"/> always answers. Used to cut "near the hull" on a curved hull, and to cut the
    /// inside at the same depth as the outside.
    /// </summary>
    public class SurfaceMap
    {
        public readonly double MinU, MinV, Cell;
        public readonly int Nu, Nv;
        readonly double[] w;
        /// <summary>How many cells were sampled (the rest were filled).</summary>
        public readonly int Sampled;

        public SurfaceMap(double minU, double minV, double maxU, double maxV, double cell, Func<double, double, double> sample)
        {
            MinU = minU; MinV = minV; Cell = cell;
            Nu = Math.Max(2, (int)Math.Ceiling((maxU - minU) / cell) + 1);
            Nv = Math.Max(2, (int)Math.Ceiling((maxV - minV) / cell) + 1);
            w = new double[Nu * Nv];
            var queue = new Queue<int>();
            for (int j = 0; j < Nv; j++)
                for (int i = 0; i < Nu; i++)
                {
                    double s = sample(minU + i * cell, minV + j * cell);
                    w[j * Nu + i] = s;
                    if (!double.IsNaN(s)) { queue.Enqueue(j * Nu + i); Sampled++; }
                }
            if (Sampled == 0)
            {
                for (int k = 0; k < w.Length; k++) w[k] = 0;
                return;
            }
            // nearest fill (breadth first from the sampled cells)
            while (queue.Count > 0)
            {
                int k = queue.Dequeue();
                int i = k % Nu, j = k / Nu;
                for (int d = 0; d < 4; d++)
                {
                    int ii = i + (d == 0 ? 1 : d == 1 ? -1 : 0), jj = j + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (ii < 0 || jj < 0 || ii >= Nu || jj >= Nv) continue;
                    int kk = jj * Nu + ii;
                    if (!double.IsNaN(w[kk])) continue;
                    w[kk] = w[k];
                    queue.Enqueue(kk);
                }
            }
        }

        /// <summary>The surface height at (u, v), bilinear between cells.</summary>
        public double W(double u, double v)
        {
            double x = Math.Max(0, Math.Min(Nu - 1.000001, (u - MinU) / Cell));
            double y = Math.Max(0, Math.Min(Nv - 1.000001, (v - MinV) / Cell));
            int i = (int)x, j = (int)y;
            double fx = x - i, fy = y - j;
            double a = w[j * Nu + i], b = w[j * Nu + i + 1], c = w[(j + 1) * Nu + i], d = w[(j + 1) * Nu + i + 1];
            return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy;
        }
    }
}
