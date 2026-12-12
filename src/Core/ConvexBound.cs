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
        {
            dirs = new V3[directions];
            reach = new double[directions];
            // Fibonacci sphere
            double golden = Math.PI * (3 - Math.Sqrt(5));
            for (int i = 0; i < directions; i++)
            {
                double y = 1 - 2 * (i + 0.5) / directions;
                double r = Math.Sqrt(1 - y * y);
                double a = golden * i;
                dirs[i] = new V3(Math.Cos(a) * r, y, Math.Sin(a) * r);
                reach[i] = double.MinValue;
            }
            bool any = false;
            foreach (var p in points)
            {
                any = true;
                for (int i = 0; i < directions; i++)
                {
                    double d = V3.Dot(p, dirs[i]);
                    if (d > reach[i]) reach[i] = d;
                }
            }
            if (!any) throw new ArgumentException("no points");
            for (int i = 0; i < directions; i++) reach[i] += margin;
        }

        public bool Contains(V3 p)
        {
            for (int i = 0; i < dirs.Length; i++)
                if (V3.Dot(p, dirs[i]) > reach[i]) return false;
            return true;
        }

        /// <summary>The mesh clipped to the shape (<paramref name="meshToBound"/>: the mesh's coordinates into the
        /// shape's). Returns the mesh itself when nothing pokes out, null when nothing is left.</summary>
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
