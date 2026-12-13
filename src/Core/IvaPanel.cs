using System;
using System.Collections.Generic;

namespace SeamlessIVA.Core
{
    /// <summary>
    /// Fits a flat panel of an interior (FreeIVA's plate filling the wall round a hatch it moved) into the wall it
    /// covers: moved along the door's normal, and given the wall's texture coordinates, so the wall's own texture
    /// runs on over it (the panel then takes the wall's material).
    /// </summary>
    public static class IvaPanel
    {
        /// <param name="panelToPart">The panel mesh's space to door (part model) space.</param>
        /// <param name="like">The wall mesh, in <paramref name="likeToPart"/>'s space.</param>
        /// <param name="shift">How far to move the panel along the door's normal (outward, towards the hull).</param>
        public static MeshData Fit(MeshData panel, Affine panelToPart, MeshData like, Affine likeToPart, DoorShape shape,
                                   double shift, out int matched)
        {
            var m = panel.Clone();
            V3 move = panelToPart.Inverse().Vector(shape.N * shift);
            for (int i = 0; i < m.VertexCount; i++) m.Positions[i] = m.Positions[i] + move;
            matched = 0;
            if (like.Uv == null) return m;
            if (m.Uv == null)
            {
                m.Uv = new List<V2>();
                for (int i = 0; i < m.VertexCount; i++) m.Uv.Add(new V2(0, 0));
            }
            // the panel's vertices (door space) and their faces' normals
            var pos = new V3[m.VertexCount];
            var nrm = new V3[m.VertexCount];
            for (int i = 0; i < m.VertexCount; i++) pos[i] = panelToPart.Point(m.Positions[i]);
            foreach (var s in m.Submeshes)
                for (int t = 0; t + 2 < s.Count; t += 3)
                {
                    var n = V3.Cross(pos[s[t + 1]] - pos[s[t]], pos[s[t + 2]] - pos[s[t]]).Normalized(V3.Zero);
                    nrm[s[t]] = nrm[s[t]] + n; nrm[s[t + 1]] = nrm[s[t + 1]] + n; nrm[s[t + 2]] = nrm[s[t + 2]] + n;
                }
            // the wall's triangles (door space)
            var tris = new List<(V3 a, V3 b, V3 c, V3 n, V2 ua, V2 ub, V2 uc)>();
            foreach (var s in like.Submeshes)
                for (int t = 0; t + 2 < s.Count; t += 3)
                {
                    V3 a = likeToPart.Point(like.Positions[s[t]]), b = likeToPart.Point(like.Positions[s[t + 1]]), c = likeToPart.Point(like.Positions[s[t + 2]]);
                    var n = V3.Cross(b - a, c - a);
                    if (n.Length < 1e-10) continue;
                    tris.Add((a, b, c, n.Normalized(), like.Uv[s[t]], like.Uv[s[t + 1]], like.Uv[s[t + 2]]));
                }
            for (int i = 0; i < m.VertexCount; i++)
            {
                var n = nrm[i].Normalized(V3.Zero);
                if (n.Length < 0.5) continue;
                double best = double.MaxValue;
                V2 uv = m.Uv[i];
                bool found = false;
                foreach (var tr in tris)
                {
                    if (V3.Dot(tr.n, n) < 0.9) continue;
                    double plane = V3.Dot(pos[i] - tr.a, tr.n);
                    if (Math.Abs(plane) > 0.02) continue;
                    var p = pos[i] - tr.n * plane;
                    Bary(p, tr.a, tr.b, tr.c, tr.n, out double l0, out double l1, out double l2);
                    // how far outside the triangle (0 inside), then how far off its plane
                    double outside = Math.Max(0, -Math.Min(l0, Math.Min(l1, l2))) * Math.Max((tr.b - tr.a).Length, (tr.c - tr.a).Length);
                    double score = outside + Math.Abs(plane) * 0.1;
                    if (score >= best) continue;
                    best = score;
                    // extrapolated past the triangle's edge where the wall was cut away under the panel
                    uv = tr.ua * l0 + tr.ub * l1 + tr.uc * l2;
                    found = true;
                }
                if (found)
                {
                    m.Uv[i] = uv;
                    matched++;
                }
            }
            return m;
        }

        static void Bary(V3 p, V3 a, V3 b, V3 c, V3 n, out double l0, out double l1, out double l2)
        {
            double area = V3.Dot(V3.Cross(b - a, c - a), n);
            l0 = V3.Dot(V3.Cross(c - b, p - b), n) / area;
            l1 = V3.Dot(V3.Cross(a - c, p - c), n) / area;
            l2 = 1 - l0 - l1;
        }
    }
}
