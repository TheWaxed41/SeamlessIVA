using System;
using System.Collections.Generic;

namespace SeamlessIVA.Core
{
    /// <summary>A flat ring in the door's plane between two outlines, filling a gap round an inside hatch made
    /// smaller than the opening the interior has for it (ivaRing* keys). Each vertex takes the texture coordinate
    /// and depth of the nearest cabin-side vertex of a mesh beside it (the hatch's frame), so the ring carries on
    /// that mesh's edge: nothing is projected or extrapolated.</summary>
    public static class IvaRing
    {
        /// <summary>How far the ring's inner edge reaches under the mesh it continues, and how far behind its face
        /// (towards the hull) it lies there (metres).</summary>
        public const double Tuck = 0.004, Behind = 0.001;

        /// <summary>The ring's outlines and the mesh it copies (a transform name in the interior).</summary>
        public class Spec
        {
            public List<V2> Inner, Outer;
            public string Like = "";
            public bool Any => Inner != null && Outer != null && Inner.Count >= 3 && Outer.Count >= 3 && Like.Length > 0;
        }

        /// <summary>Points on a closed outline at <paramref name="n"/> even angles round <paramref name="c"/> (the
        /// outline is star-shaped about it: a door's rounded rectangle about its middle).</summary>
        public static List<V2> ByAngle(List<V2> poly, V2 c, int n)
        {
            var o = new List<V2>(n);
            for (int k = 0; k < n; k++)
            {
                double a = 2 * Math.PI * k / n;
                var d = new V2(Math.Cos(a), Math.Sin(a));
                double best = double.NaN;
                for (int i = 0; i < poly.Count; i++)
                {
                    V2 p = poly[i] - c, q = poly[(i + 1) % poly.Count] - c, e = q - p;
                    double den = V2.Cross(d, e);
                    if (Math.Abs(den) < 1e-12) continue;
                    double t = V2.Cross(p, e) / den, s = V2.Cross(p, d) / den;
                    if (t > 0 && s >= -1e-9 && s <= 1 + 1e-9 && (double.IsNaN(best) || t > best)) best = t;
                }
                o.Add(c + d * (double.IsNaN(best) ? 0 : best));
            }
            return o;
        }

        static V2 Centroid(List<V2> p)
        {
            double x = 0, y = 0;
            foreach (var q in p) { x += q.X; y += q.Y; }
            return new V2(x / p.Count, y / p.Count);
        }

        /// <summary>The ring in door coordinates (u, v, w; w negative into the cabin), both faces, with uvs, from
        /// <paramref name="like"/> (door coordinates and uvs of the mesh it continues). Null if that mesh has no
        /// uvs or no vertices.</summary>
        public static MeshData Build(Spec spec, IList<V3> like, IList<V2> likeUv, int n = 96)
        {
            if (!spec.Any || like == null || likeUv == null || like.Count == 0 || likeUv.Count != like.Count) return null;
            var c = Centroid(spec.Inner);
            var inner = ByAngle(spec.Inner, c, n);
            // tucked under the mesh it continues, a little behind its face, so no seam shows between them
            for (int k = 0; k < n; k++)
            {
                var d = inner[k] - c;
                double len = d.Length;
                if (len > Tuck) inner[k] = c + d * ((len - Tuck) / len);
            }
            var outer = ByAngle(spec.Outer, c, n);
            var m = new MeshData { Normals = new List<V3>(), Uv = new List<V2>() };
            m.Submeshes.Add(new List<int>());
            var tris = m.Submeshes[0];
            // per angle: the depth and uv the inner point takes from the mesh beside it, used for the outer point too
            var depth = new double[n];
            var uv = new V2[n];
            for (int k = 0; k < n; k++)
            {
                Nearest(inner[k], like, likeUv, out depth[k], out uv[k]);
                depth[k] += Behind;
            }
            for (int side = 0; side < 2; side++)
            {
                int b = m.Positions.Count;
                var nrm = side == 0 ? new V3(0, 0, -1) : new V3(0, 0, 1);
                for (int k = 0; k < n; k++)
                {
                    m.Positions.Add(new V3(inner[k].X, inner[k].Y, depth[k]));
                    m.Positions.Add(new V3(outer[k].X, outer[k].Y, depth[k]));
                    m.Normals.Add(nrm); m.Normals.Add(nrm);
                    m.Uv.Add(uv[k]); m.Uv.Add(uv[k]);
                }
                for (int k = 0; k < n; k++)
                {
                    int i0 = b + 2 * k, o0 = i0 + 1, i1 = b + 2 * ((k + 1) % n), o1 = i1 + 1;
                    // counter-clockwise in (u, v) seen from +w; Unity's front faces are clockwise from the viewer,
                    // so this winding faces -w (the cabin) and the second set +w
                    if (side == 0) { tris.Add(i0); tris.Add(o0); tris.Add(o1); tris.Add(i0); tris.Add(o1); tris.Add(i1); }
                    else { tris.Add(i0); tris.Add(o1); tris.Add(o0); tris.Add(i0); tris.Add(i1); tris.Add(o1); }
                }
            }
            return m;
        }

        /// <summary>The nearest vertex of the mesh in the door's plane; of those within 5 mm of it, the one furthest
        /// into the cabin (a frame's cabin-side face, not its back).</summary>
        static void Nearest(V2 p, IList<V3> like, IList<V2> likeUv, out double w, out V2 uv)
        {
            double best = double.MaxValue;
            for (int i = 0; i < like.Count; i++)
            {
                double du = like[i].X - p.X, dv = like[i].Y - p.Y, d = du * du + dv * dv;
                if (d < best) best = d;
            }
            double lim = Math.Sqrt(best) + 0.005;
            lim *= lim;
            int pick = -1;
            for (int i = 0; i < like.Count; i++)
            {
                double du = like[i].X - p.X, dv = like[i].Y - p.Y;
                if (du * du + dv * dv > lim) continue;
                if (pick < 0 || like[i].Z < like[pick].Z) pick = i;
            }
            w = like[pick].Z;
            uv = likeUv[pick];
        }
    }
}
