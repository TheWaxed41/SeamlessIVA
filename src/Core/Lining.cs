using System;
using System.Collections.Generic;

namespace SeamlessIVA.Core
{
    /// <summary>The hull's inside, where an interior bigger than its part was clipped at the hull: only there, so
    /// the hull's inside never covers what the interior's own windows look out at.</summary>
    public static class Lining
    {
        /// <summary>Adds points on the parts of <paramref name="mesh"/> outside <paramref name="bound"/> (in the
        /// bound's coordinates), about <paramref name="step"/> apart, at most <paramref name="max"/> in all.</summary>
        public static void AddOutside(ConvexBound bound, MeshData mesh, Affine meshToBound, List<V3> into, double step = 0.04, int max = 20000)
        {
            int nv = mesh.VertexCount;
            var pos = new V3[nv];
            var outside = new bool[nv];
            bool any = false;
            for (int i = 0; i < nv; i++)
            {
                pos[i] = meshToBound.Point(mesh.Positions[i]);
                outside[i] = !bound.Contains(pos[i]);
                any |= outside[i];
            }
            if (!any) return;   // the bound is convex: a triangle with its corners inside is inside
            foreach (var tris in mesh.Submeshes)
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    if (!outside[a] && !outside[b] && !outside[c]) continue;
                    V3 pa = pos[a], pb = pos[b], pc = pos[c];
                    double edge = Math.Max((pb - pa).Length, Math.Max((pc - pb).Length, (pa - pc).Length));
                    int n = (int)Math.Min(30, Math.Max(1, Math.Ceiling(edge / step)));
                    for (int x = 0; x <= n; x++)
                        for (int y = 0; x + y <= n; y++)
                        {
                            var p = pa + (pb - pa) * ((double)x / n) + (pc - pa) * ((double)y / n);
                            if (bound.Contains(p)) continue;
                            if (into.Count >= max) return;
                            into.Add(p);
                        }
                }
        }

        /// <summary>The triangles of <paramref name="hull"/> within <paramref name="reach"/> of any of
        /// <paramref name="points"/> (both in the bound's coordinates through <paramref name="hullToBound"/>), turned
        /// inside out (winding reversed, normals negated). Null when none is near.</summary>
        public static MeshData Near(MeshData hull, Affine hullToBound, List<V3> points, double reach = 0.15)
        {
            if (points.Count == 0) return null;
            var grid = new Dictionary<long, List<V3>>();
            foreach (var p in points)
            {
                long k = Key(Cell(p.X, reach), Cell(p.Y, reach), Cell(p.Z, reach));
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<V3>();
                l.Add(p);
            }
            int nv = hull.VertexCount;
            var pos = new V3[nv];
            for (int i = 0; i < nv; i++) pos[i] = hullToBound.Point(hull.Positions[i]);
            var res = hull.Clone();
            int kept = 0;
            double r2 = reach * reach;
            for (int s = 0; s < hull.Submeshes.Count; s++)
            {
                var src = hull.Submeshes[s];
                var dst = res.Submeshes[s];
                dst.Clear();
                for (int i = 0; i + 2 < src.Count; i += 3)
                {
                    V3 a = pos[src[i]], b = pos[src[i + 1]], c = pos[src[i + 2]];
                    if (!AnyNear(grid, a, b, c, reach, r2)) continue;
                    dst.Add(src[i]); dst.Add(src[i + 2]); dst.Add(src[i + 1]);
                    kept++;
                }
            }
            if (kept == 0) return null;
            if (res.Normals != null)
                for (int i = 0; i < res.Normals.Count; i++) res.Normals[i] = -res.Normals[i];
            return res;
        }

        static bool AnyNear(Dictionary<long, List<V3>> grid, V3 a, V3 b, V3 c, double reach, double r2)
        {
            int x0 = Cell(Math.Min(a.X, Math.Min(b.X, c.X)) - reach, reach), x1 = Cell(Math.Max(a.X, Math.Max(b.X, c.X)) + reach, reach);
            int y0 = Cell(Math.Min(a.Y, Math.Min(b.Y, c.Y)) - reach, reach), y1 = Cell(Math.Max(a.Y, Math.Max(b.Y, c.Y)) + reach, reach);
            int z0 = Cell(Math.Min(a.Z, Math.Min(b.Z, c.Z)) - reach, reach), z1 = Cell(Math.Max(a.Z, Math.Max(b.Z, c.Z)) + reach, reach);
            if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1) > 4096) return true;   // a huge triangle: keep it
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                    for (int z = z0; z <= z1; z++)
                        if (grid.TryGetValue(Key(x, y, z), out var l))
                            foreach (var p in l)
                            {
                                var d = Closest(p, a, b, c) - p;
                                if (V3.Dot(d, d) <= r2) return true;
                            }
            return false;
        }

        static int Cell(double v, double size) => (int)Math.Floor(v / size);
        static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);

        /// <summary>The point of triangle abc closest to p (Ericson, Real-Time Collision Detection 5.1.5).</summary>
        public static V3 Closest(V3 p, V3 a, V3 b, V3 c)
        {
            V3 ab = b - a, ac = c - a, ap = p - a;
            double d1 = V3.Dot(ab, ap), d2 = V3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            V3 bp = p - b;
            double d3 = V3.Dot(ab, bp), d4 = V3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            V3 cp = p - c;
            double d5 = V3.Dot(ab, cp), d6 = V3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            double va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            double denom = 1 / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }
    }
}
