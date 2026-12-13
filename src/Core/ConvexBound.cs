using System;
using System.Collections.Generic;

namespace SeamlessIVA.Core
{
    /// <summary>
    /// A convex shape wrapped round a set of points: the intersection of half-spaces facing many evenly spread
    /// directions, each pushed out to the farthest point (and a margin). Interiors drawn from outside are clipped to
    /// it, so pieces that poke through the hull vanish at the hull, while the rest stays exactly as it was.
    /// </summary>
    public class ConvexBound
    {
        readonly V3[] dirs;
        readonly double[] reach;

        public int PlaneCount => dirs.Length;

        public ConvexBound(IEnumerable<V3> points, int directions = 400, double margin = 0.01)
            : this(points, null, directions, margin) { }

        /// <summary>With <paramref name="faces"/> (the surface's own outward face directions) as well: a flat face
        /// then has a plane of its own, where evenly spread directions alone leave a tilted plane standing off it
        /// (by centimetres across a wide face).</summary>
        public ConvexBound(IEnumerable<V3> points, IList<V3> faces, int directions = 400, double margin = 0.01)
        {
            var d = new List<V3>(directions + (faces?.Count ?? 0));
            // Fibonacci sphere
            double golden = Math.PI * (3 - Math.Sqrt(5));
            for (int i = 0; i < directions; i++)
            {
                double y = 1 - 2 * (i + 0.5) / directions;
                double r = Math.Sqrt(1 - y * y);
                double a = golden * i;
                d.Add(new V3(Math.Cos(a) * r, y, Math.Sin(a) * r));
            }
            if (faces != null)
                foreach (var f in faces)
                {
                    var n = f.Normalized(new V3(0, 0, 0));
                    if (n.Length < 0.5) continue;
                    bool near = false;
                    for (int i = directions; i < d.Count && !near; i++) near = V3.Dot(d[i], n) > 0.9995;
                    if (!near) d.Add(n);
                }
            dirs = d.ToArray();
            reach = new double[dirs.Length];
            for (int i = 0; i < dirs.Length; i++) reach[i] = double.MinValue;
            bool any = false;
            foreach (var p in points)
            {
                any = true;
                for (int i = 0; i < dirs.Length; i++)
                {
                    double dd = V3.Dot(p, dirs[i]);
                    if (dd > reach[i]) reach[i] = dd;
                }
            }
            if (!any) throw new ArgumentException("no points");
            for (int i = 0; i < dirs.Length; i++) reach[i] += margin;
        }

        /// <summary>The outward directions of a mesh's faces (part space), biggest first, at most
        /// <paramref name="max"/> of them, one per 2 degrees.</summary>
        public static List<V3> FaceDirections(MeshData mesh, Affine toPart, int max = 300)
        {
            var pts = new V3[mesh.VertexCount];
            V3 mid = new V3(0, 0, 0);
            for (int i = 0; i < pts.Length; i++) { pts[i] = toPart.Point(mesh.Positions[i]); mid = mid + pts[i]; }
            if (pts.Length > 0) mid = mid * (1.0 / pts.Length);
            var faces = new List<KeyValuePair<double, V3>>();
            foreach (var sub in mesh.Submeshes)
                for (int t = 0; t + 2 < sub.Count; t += 3)
                {
                    V3 a = pts[sub[t]], b = pts[sub[t + 1]], c = pts[sub[t + 2]];
                    var n = V3.Cross(b - a, c - a);
                    double area = n.Length / 2;
                    if (area < 1e-5) continue;
                    n = n * (1 / (2 * area));
                    // outward: away from the mesh's middle
                    if (V3.Dot(n, (a + b + c) * (1.0 / 3) - mid) < 0) n = -n;
                    faces.Add(new KeyValuePair<double, V3>(area, n));
                }
            faces.Sort((x, y) => y.Key.CompareTo(x.Key));
            var res = new List<V3>();
            foreach (var f in faces)
            {
                if (res.Count >= max) break;
                bool near = false;
                foreach (var r in res) if (V3.Dot(r, f.Value) > 0.9994) { near = true; break; }
                if (!near) res.Add(f.Value);
            }
            return res;
        }

        public bool Contains(V3 p)
        {
            for (int i = 0; i < dirs.Length; i++)
                if (V3.Dot(p, dirs[i]) > reach[i]) return false;
            return true;
        }

        /// <summary>The mesh clipped to the shape (<paramref name="meshToBound"/>: the mesh's coordinates into the
        /// shape's). Returns the mesh itself when nothing pokes out, null when nothing is left.</summary>
        /// <summary>The bound as half-spaces (inside: n . p &lt;= d).</summary>
        public List<HalfSpace> Planes()
        {
            var res = new List<HalfSpace>(dirs.Length);
            for (int i = 0; i < dirs.Length; i++) res.Add(new HalfSpace(dirs[i], reach[i]));
            return res;
        }

        public MeshData Clip(MeshData mesh, Affine meshToBound, out int trianglesClipped)
        {
            trianglesClipped = 0;
            int nv = mesh.VertexCount;
            var pos = new V3[nv];
            var outside = new bool[nv];
            int outCount = 0;
            for (int i = 0; i < nv; i++)
            {
                pos[i] = meshToBound.Point(mesh.Positions[i]);
                if (!Contains(pos[i])) { outside[i] = true; outCount++; }
            }
            if (outCount == 0) return mesh;

            var res = mesh.Clone();
            foreach (var s in res.Submeshes) s.Clear();
            int kept = 0;
            for (int s = 0; s < mesh.Submeshes.Count; s++)
            {
                var tris = mesh.Submeshes[s];
                var dst = res.Submeshes[s];
                for (int t = 0; t + 2 < tris.Count; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    if (!outside[a] && !outside[b] && !outside[c])
                    {
                        dst.Add(a); dst.Add(b); dst.Add(c);
                        kept++;
                        continue;
                    }
                    trianglesClipped++;
                    // polygon of (position, barycentric weights), clipped plane by plane
                    var poly = new List<KeyValuePair<V3, V3>>
                    {
                        new KeyValuePair<V3, V3>(pos[a], new V3(1, 0, 0)),
                        new KeyValuePair<V3, V3>(pos[b], new V3(0, 1, 0)),
                        new KeyValuePair<V3, V3>(pos[c], new V3(0, 0, 1)),
                    };
                    for (int i = 0; i < dirs.Length && poly.Count >= 3; i++)
                    {
                        bool cuts = false;
                        foreach (var q in poly)
                            if (V3.Dot(q.Key, dirs[i]) > reach[i]) { cuts = true; break; }
                        if (cuts) poly = ClipPlane(poly, dirs[i], reach[i]);
                    }
                    if (poly.Count < 3) continue;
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
                        kept++;
                    }
                }
            }
            return kept == 0 ? null : res;
        }

        static List<KeyValuePair<V3, V3>> ClipPlane(List<KeyValuePair<V3, V3>> poly, V3 n, double d)
        {
            var res = new List<KeyValuePair<V3, V3>>();
            int count = poly.Count;
            for (int i = 0; i < count; i++)
            {
                var cur = poly[i];
                var nxt = poly[(i + 1) % count];
                double sc = d - V3.Dot(cur.Key, n), sn = d - V3.Dot(nxt.Key, n); // >= 0 inside
                if (sc >= 0) res.Add(cur);
                if ((sc >= 0) != (sn >= 0))
                {
                    double t = sc / (sc - sn);
                    res.Add(new KeyValuePair<V3, V3>(V3.Lerp(cur.Key, nxt.Key, t), V3.Lerp(cur.Value, nxt.Value, t)));
                }
            }
            return res;
        }
    }
}
