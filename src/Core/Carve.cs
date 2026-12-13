using System;
using System.Collections.Generic;

namespace SeamlessIVA.Core
{
    /// <summary>A half-space n · p &lt;= d.</summary>
    public struct HalfSpace
    {
        public V3 N;
        public double D;
        public HalfSpace(V3 n, double d) { N = n; D = d; }
        public bool Inside(V3 p) => V3.Dot(p, N) <= D;
    }

    /// <summary>
    /// Takes a convex region (the intersection of half-spaces) out of a mesh: what lies in it is removed, triangles
    /// crossing its sides are cut exactly. Used to keep an interior out of a doorway (between the hull and the frame's
    /// inner end), where it would otherwise stand in the opening.
    /// </summary>
    public static class Carve
    {
        /// <summary>The mesh without the region (<paramref name="meshToSpace"/>: the mesh's coordinates into the
        /// region's). Returns the mesh itself when nothing is in the region, null when nothing is left.</summary>
        public static MeshData Without(MeshData mesh, Affine meshToSpace, IList<HalfSpace> region, out int trianglesCut)
        {
            trianglesCut = 0;
            int nv = mesh.VertexCount;
            var pos = new V3[nv];
            for (int i = 0; i < nv; i++) pos[i] = meshToSpace.Point(mesh.Positions[i]);

            var res = mesh.Clone();
            foreach (var s in res.Submeshes) s.Clear();
            int kept = 0;
            bool changed = false;
            for (int s = 0; s < mesh.Submeshes.Count; s++)
            {
                var tris = mesh.Submeshes[s];
                var dst = res.Submeshes[s];
                for (int t = 0; t + 2 < tris.Count; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    // wholly outside one of the planes: untouched
                    bool clear = false;
                    foreach (var h in region)
                        if (!h.Inside(pos[a]) && !h.Inside(pos[b]) && !h.Inside(pos[c])) { clear = true; break; }
                    if (clear)
                    {
                        dst.Add(a); dst.Add(b); dst.Add(c);
                        kept++;
                        continue;
                    }
                    changed = true;
                    trianglesCut++;
                    // the parts outside each plane in turn, of what is inside the planes before it
                    var poly = new List<KeyValuePair<V3, V3>>
                    {
                        new KeyValuePair<V3, V3>(pos[a], new V3(1, 0, 0)),
                        new KeyValuePair<V3, V3>(pos[b], new V3(0, 1, 0)),
                        new KeyValuePair<V3, V3>(pos[c], new V3(0, 0, 1)),
                    };
                    foreach (var h in region)
                    {
                        if (poly.Count < 3) break;
                        var outside = ClipPlane(poly, -h.N, -h.D);
                        if (outside.Count >= 3) kept += Emit(res, dst, mesh, a, b, c, outside);
                        poly = ClipPlane(poly, h.N, h.D);
                    }
                    // what is left is in the region: dropped
                }
            }
            if (!changed) return mesh;
            return kept == 0 ? null : res;
        }

        static int Emit(MeshData res, List<int> dst, MeshData mesh, int a, int b, int c, List<KeyValuePair<V3, V3>> poly)
        {
            var idx = new int[poly.Count];
            for (int i = 0; i < poly.Count; i++)
            {
                var w = poly[i].Value;
                if (w.X > 1 - 1e-9) idx[i] = a;
                else if (w.Y > 1 - 1e-9) idx[i] = b;
                else if (w.Z > 1 - 1e-9) idx[i] = c;
                else idx[i] = res.AddBlend(mesh, a, b, c, w);
            }
            for (int i = 1; i + 1 < poly.Count; i++)
            {
                dst.Add(idx[0]); dst.Add(idx[i]); dst.Add(idx[i + 1]);
            }
            return poly.Count - 2;
        }

        /// <summary>The part of a polygon (position, barycentric weights) with n · p &lt;= d.</summary>
        internal static List<KeyValuePair<V3, V3>> ClipPlane(List<KeyValuePair<V3, V3>> poly, V3 n, double d)
        {
            var res = new List<KeyValuePair<V3, V3>>();
            int count = poly.Count;
            for (int i = 0; i < count; i++)
            {
                var cur = poly[i];
                var nxt = poly[(i + 1) % count];
                double sc = d - V3.Dot(cur.Key, n), sn = d - V3.Dot(nxt.Key, n);
                if (sc >= 0) res.Add(cur);
                if ((sc >= 0) != (sn >= 0))
                {
                    double t = sc / (sc - sn);
                    res.Add(new KeyValuePair<V3, V3>(V3.Lerp(cur.Key, nxt.Key, t), V3.Lerp(cur.Value, nxt.Value, t)));
                }
            }
            return res;
        }

        /// <summary>
        /// A door's doorway, in the door's (model root) coordinates, as convex pieces: the prism along the door's
        /// normal over its outline (and the frame's inner outline, if any), cut into cells x cells columns, each
        /// from the lowest <paramref name="floor"/>(u, v) in it outwards without end. A floor that follows a curved
        /// hull keeps the carve from reaching deeper into the interior than the doorway goes.
        /// </summary>
        public static List<List<HalfSpace>> Doorway(DoorShape shape, Func<double, double, double> floor, int cells = 4)
        {
            var pts = new List<V2>(shape.ConvexCcwOutline(out _) ?? shape.Outline);
            if (shape.JambInner != null) pts.AddRange(shape.JambInner);
            var hull = ConvexHull(pts);
            V3 n3 = shape.N, r3 = shape.R, u3 = shape.U;
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            V2 mid = new V2(0, 0);
            foreach (var p in hull)
            {
                mid = mid + p;
                minU = Math.Min(minU, p.X); maxU = Math.Max(maxU, p.X); minV = Math.Min(minV, p.Y); maxV = Math.Max(maxV, p.Y);
            }
            mid = mid * (1.0 / hull.Count);
            var sides = new List<HalfSpace>();
            V3 inside = shape.ToPart(mid.X, mid.Y, 0);
            for (int i = 0; i < hull.Count; i++)
            {
                var q = hull[(i + 1) % hull.Count];
                V3 p1 = shape.ToPart(hull[i].X, hull[i].Y, 0), p2 = shape.ToPart(q.X, q.Y, 0);
                V3 n = V3.Cross(p2 - p1, n3).Normalized(new V3(1, 0, 0));
                double d = V3.Dot(n, p1);
                if (V3.Dot(n, inside) > d) { n = -n; d = -d; }
                sides.Add(new HalfSpace(n, d));
            }
            double c0 = V3.Dot(n3, shape.Center), cr = V3.Dot(r3, shape.Center), cu = V3.Dot(u3, shape.Center);
            var res = new List<List<HalfSpace>>();
            double du = (maxU - minU) / cells, dv = (maxV - minV) / cells;
            for (int i = 0; i < cells; i++)
                for (int j = 0; j < cells; j++)
                {
                    double u0 = minU + i * du, v0 = minV + j * dv;
                    double low = double.MaxValue;
                    for (int a = 0; a <= 4; a++)
                        for (int b = 0; b <= 4; b++)
                            low = Math.Min(low, floor(u0 + a * du / 4, v0 + b * dv / 4));
                    var cell = new List<HalfSpace>(sides);
                    // the cell's column (the outer ones open-ended, so nothing slips between the cells and the sides)
                    if (i > 0) cell.Add(new HalfSpace(-r3, -(u0 + cr)));
                    if (i < cells - 1) cell.Add(new HalfSpace(r3, u0 + du + cr));
                    if (j > 0) cell.Add(new HalfSpace(-u3, -(v0 + cu)));
                    if (j < cells - 1) cell.Add(new HalfSpace(u3, v0 + dv + cu));
                    cell.Add(new HalfSpace(-n3, -(c0 + low)));
                    res.Add(cell);
                }
            return res;
        }

        /// <summary>A prism in the door's coordinates: over the convex hull of <paramref name="pts"/> (u, v), from
        /// <paramref name="wMin"/> to <paramref name="wMax"/> along the door's normal. Null with fewer than 3 points.</summary>
        public static List<HalfSpace> Prism(DoorShape shape, List<V2> pts, double wMin, double wMax)
        {
            var hull = ConvexHull(pts);
            if (hull.Count < 3) return null;
            V3 n3 = shape.N;
            V2 mid = new V2(0, 0);
            foreach (var p in hull) mid = mid + p;
            mid = mid * (1.0 / hull.Count);
            V3 inside = shape.ToPart(mid.X, mid.Y, 0);
            var res = new List<HalfSpace>();
            for (int i = 0; i < hull.Count; i++)
            {
                var q = hull[(i + 1) % hull.Count];
                V3 p1 = shape.ToPart(hull[i].X, hull[i].Y, 0), p2 = shape.ToPart(q.X, q.Y, 0);
                V3 n = V3.Cross(p2 - p1, n3).Normalized(new V3(1, 0, 0));
                double d = V3.Dot(n, p1);
                if (V3.Dot(n, inside) > d) { n = -n; d = -d; }
                res.Add(new HalfSpace(n, d));
            }
            double c0 = V3.Dot(n3, shape.Center);
            res.Add(new HalfSpace(n3, c0 + wMax));
            res.Add(new HalfSpace(-n3, -(c0 + wMin)));
            return res;
        }

        static List<V2> ConvexHull(List<V2> input)
        {
            var pts = new List<V2>(input);
            pts.Sort((x, y) => x.X != y.X ? x.X.CompareTo(y.X) : x.Y.CompareTo(y.Y));
            if (pts.Count < 3) return pts;
            var lo = new List<V2>();
            var up = new List<V2>();
            foreach (var p in pts)
            {
                while (lo.Count >= 2 && V2.Cross(lo[lo.Count - 1] - lo[lo.Count - 2], p - lo[lo.Count - 2]) <= 0) lo.RemoveAt(lo.Count - 1);
                lo.Add(p);
            }
            for (int i = pts.Count - 1; i >= 0; i--)
            {
                var p = pts[i];
                while (up.Count >= 2 && V2.Cross(up[up.Count - 1] - up[up.Count - 2], p - up[up.Count - 2]) <= 0) up.RemoveAt(up.Count - 1);
                up.Add(p);
            }
            lo.RemoveAt(lo.Count - 1);
            up.RemoveAt(up.Count - 1);
            lo.AddRange(up);
            return lo;
        }
    }
}
