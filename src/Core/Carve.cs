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
    /// A space to take out of a mesh: within a convex column, the union of cells that split the column side by side
    /// (each its own sides, and a floor: the space above it; without a floor, all of the cell). Cells that only
    /// partition the column, never overlap, keep a mesh's pieces from multiplying as each cell is taken out.
    /// </summary>
    public class Region
    {
        public List<HalfSpace> Column = new List<HalfSpace>();
        public List<Cell> Cells = new List<Cell>();

        public class Cell
        {
            public List<HalfSpace> Sides = new List<HalfSpace>();
            public HalfSpace? Floor;
        }

        /// <summary>A convex space, whole.</summary>
        public static Region Convex(List<HalfSpace> planes)
        {
            if (planes == null) return null;
            var r = new Region { Column = planes };
            r.Cells.Add(new Cell());
            return r;
        }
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

        /// <summary>The mesh without the region (see <see cref="Region"/>). Returns the mesh itself when nothing is in
        /// it, null when nothing is left.</summary>
        public static MeshData Without(MeshData mesh, Affine meshToSpace, Region region, out int trianglesCut)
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
                    if (Clear(region.Column, pos[a], pos[b], pos[c]))
                    {
                        dst.Add(a); dst.Add(b); dst.Add(c);
                        kept++;
                        continue;
                    }
                    var poly = new List<KeyValuePair<V3, V3>>
                    {
                        new KeyValuePair<V3, V3>(pos[a], new V3(1, 0, 0)),
                        new KeyValuePair<V3, V3>(pos[b], new V3(0, 1, 0)),
                        new KeyValuePair<V3, V3>(pos[c], new V3(0, 0, 1)),
                    };
                    var pieces = new List<List<KeyValuePair<V3, V3>>>();
                    bool touched = false; // something of it is in the region
                    // outside the column: kept
                    foreach (var h in region.Column)
                    {
                        if (poly.Count < 3) break;
                        if (!Crosses(poly, h)) continue;
                        var outside = ClipPlane(poly, -h.N, -h.D);
                        if (outside.Count >= 3) pieces.Add(outside);
                        poly = ClipPlane(poly, h.N, h.D);
                    }
                    if (poly.Count >= 3)
                        foreach (var cell in region.Cells)
                        {
                            var q = poly;
                            bool clear = false;
                            foreach (var h in cell.Sides)
                            {
                                if (q.Count < 3) { clear = true; break; }
                                if (Outside(q, h)) { clear = true; break; }
                                if (!Crosses(q, h)) continue;
                                q = ClipPlane(q, h.N, h.D);
                            }
                            if (clear || q.Count < 3) continue;
                            // below the floor: kept; the rest is in the region
                            if (cell.Floor.HasValue)
                            {
                                var f = cell.Floor.Value;
                                if (Outside(q, f)) { pieces.Add(q); continue; }
                                var below = ClipPlane(q, -f.N, -f.D);
                                if (below.Count >= 3) pieces.Add(below);
                            }
                            touched = true;
                        }
                    if (!touched)
                    {
                        dst.Add(a); dst.Add(b); dst.Add(c);
                        kept++;
                        continue;
                    }
                    changed = true;
                    trianglesCut++;
                    foreach (var pc in pieces) kept += Emit(res, dst, mesh, a, b, c, pc);
                }
            }
            if (!changed) return mesh;
            return kept == 0 ? null : res;
        }

        static bool Clear(List<HalfSpace> planes, V3 a, V3 b, V3 c)
        {
            foreach (var h in planes)
                if (!h.Inside(a) && !h.Inside(b) && !h.Inside(c)) return true;
            return false;
        }

        static bool Outside(List<KeyValuePair<V3, V3>> poly, HalfSpace h)
        {
            foreach (var p in poly) if (h.Inside(p.Key)) return false;
            return true;
        }

        static bool Crosses(List<KeyValuePair<V3, V3>> poly, HalfSpace h)
        {
            foreach (var p in poly) if (!h.Inside(p.Key)) return true;
            return false;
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
        /// A space over a fan of rays from <paramref name="centre"/> (door coordinates), from a floor upwards (outwards
        /// along the door's normal) without end, as convex pieces. Ray k (counter-clockwise) carries points
        /// (u, v, w) outwards from the centre; the floor runs through them (and the centre's at
        /// <paramref name="centreW"/>), flat between neighbours, and the space ends at the chord through the rays' last
        /// points. Exact where a column of cells would have to take each cell's lowest floor (deeper than the door's
        /// frame goes on a curved hull or a sloping frame).
        /// </summary>
        public static Region Fan(DoorShape shape, V2 centre, double centreW, IList<V3[]> rays)
        {
            V3 n3 = shape.N;
            var res = new Region();
            int K = rays.Count;
            V3 P(V3 q) => shape.ToPart(q.X, q.Y, q.Z);
            V3 Flat(V3 q) => shape.ToPart(q.X, q.Y, 0);
            // a plane along the normal through two points (u, v), keeping the side of a third
            HalfSpace? Side(V3 a, V3 b, V3 keep)
            {
                V3 pa = Flat(a), pb = Flat(b);
                if ((pb - pa).Length < 1e-7) return null;
                V3 n = V3.Cross(pb - pa, n3).Normalized(new V3(1, 0, 0));
                double d = V3.Dot(n, pa);
                if (V3.Dot(n, Flat(keep)) > d) { n = -n; d = -d; }
                return new HalfSpace(n, d);
            }
            var c = new V3(centre.X, centre.Y, centreW);
            var mid = new V3(0, 0, 0);
            foreach (var r in rays) mid = mid + r[r.Length - 1];
            mid = mid * (1.0 / Math.Max(1, K));
            // the column: the chords through the rays' last points
            for (int k = 0; k < K; k++)
            {
                var h = Side(rays[k][rays[k].Length - 1], rays[(k + 1) % K][rays[(k + 1) % K].Length - 1], mid);
                if (h.HasValue) res.Column.Add(h.Value);
            }
            for (int k = 0; k < K; k++)
            {
                var r0 = rays[k];
                var r1 = rays[(k + 1) % K];
                int m = Math.Min(r0.Length, r1.Length);
                for (int j = 0; j < m; j++)
                {
                    // the cell between the rays, from the points before (or the centre) to these: its sides are
                    // the neighbours' sides, so the cells meet without gaps
                    V3 a = j == 0 ? c : r0[j - 1], b = r0[j], cc = r1[j], d = j == 0 ? c : r1[j - 1];
                    var cell = new Region.Cell();
                    void Add(HalfSpace? h) { if (h.HasValue) cell.Sides.Add(h.Value); }
                    Add(Side(b, cc, j == 0 ? c : (a + d) * 0.5));   // outer chord
                    Add(Side(a, b, cc));                            // along ray k
                    Add(Side(d, cc, b));                            // along ray k+1
                    if (j > 0) Add(Side(a, d, (b + cc) * 0.5));     // inner chord
                    V3 pa = P(a), pb = P(b), pc = P(cc), pd = P(d);
                    V3 fn = j == 0 ? V3.Cross(pb - pa, pc - pa) : V3.Cross(pc - pa, pb - pd);
                    if (fn.Length < 1e-12) continue;
                    fn = fn.Normalized(n3);
                    if (V3.Dot(fn, n3) < 0) fn = -fn;
                    double fd = j == 0 ? V3.Dot(fn, pa) : V3.Dot(fn, (pa + pb + pc + pd) * 0.25);
                    cell.Floor = new HalfSpace(-fn, -fd);           // fn . p >= fd: above the floor
                    res.Cells.Add(cell);
                }
            }
            return res;
        }

        /// <summary>The space a door's frame lines, from its inner end outwards (door coordinates, convex pieces):
        /// <paramref name="top"/>(u, v) is the hull's surface (0 without one). Without an inner outline the frame
        /// goes straight in <paramref name="depth"/> below the surface; with one it runs from the outline on the surface
        /// to the inner outline at -depth (never less than 1.5 cm below the surface where it starts), as the frame is
        /// made. <paramref name="lift"/> raises the floor (a margin).</summary>
        public static Region Lining(DoorShape shape, Func<double, double, double> top, double depth, double lift, int rings = 3)
        {
            var outer = shape.ConvexCcwOutline(out _);
            if (outer == null) outer = ConvexHull(new List<V2>(shape.Outline));
            outer = Dense(outer, 48);
            V2 mid = new V2(0, 0);
            foreach (var p in outer) mid = mid + p;
            mid = mid * (1.0 / outer.Count);
            var rays = new List<V3[]>();
            if (shape.JambInner != null && shape.JambInner.Count >= 3)
            {
                var tmp = new DoorShape { Outline = shape.JambInner };
                var inner = tmp.ConvexCcwOutline(out _) ?? ConvexHull(new List<V2>(shape.JambInner));
                V2 im = tmp.OutlineCentroid;
                double lowest = double.MaxValue;
                foreach (var o in outer)
                {
                    double t = top(o.X, o.Y);
                    V2 i = HullCutter.RayHit(inner, im, o - mid);
                    double bw = Math.Min(-depth, Math.Min(t, top(i.X, i.Y)) - 0.015);
                    // an inner outline beyond the hole (the frame going in under the hull): the space taken stops at
                    // the hole's edge there (the cells must stay within the column)
                    double ri = (i - im).Length, ro = (o - im).Length;
                    if (ri > ro * 0.999 && ri > 1e-9) i = im + (i - im) * (ro * 0.999 / ri);
                    rays.Add(new[] { new V3(i.X, i.Y, bw + lift), new V3(o.X, o.Y, t + lift) });
                    lowest = Math.Min(lowest, bw);
                }
                return Fan(shape, im, lowest + lift, rays);
            }
            foreach (var o in outer)
            {
                var r = new V3[rings];
                for (int j = 1; j <= rings; j++)
                {
                    V2 q = mid + (o - mid) * ((double)j / rings);
                    r[j - 1] = new V3(q.X, q.Y, top(q.X, q.Y) - depth + lift);
                }
                rays.Add(r);
            }
            return Fan(shape, mid, top(mid.X, mid.Y) - depth + lift, rays);
        }

        /// <summary>A convex outline with no edge longer than its perimeter / <paramref name="count"/> (more rays where
        /// the outline is long and straight).</summary>
        static List<V2> Dense(List<V2> ccw, int count)
        {
            double per = 0;
            for (int i = 0; i < ccw.Count; i++) per += (ccw[(i + 1) % ccw.Count] - ccw[i]).Length;
            double step = per / count;
            var res = new List<V2>();
            for (int i = 0; i < ccw.Count; i++)
            {
                V2 a = ccw[i], b = ccw[(i + 1) % ccw.Count];
                int n = Math.Max(1, (int)Math.Ceiling((b - a).Length / step - 1e-9));
                for (int k = 0; k < n; k++) res.Add(a + (b - a) * ((double)k / n));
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

        internal static List<V2> ConvexHull(List<V2> input)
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
