using System;
using System.Collections.Generic;

namespace SeamlessIVA.Core
{
    /// <summary>What <see cref="HullCutter.Cut"/> made. Meshes and points are in the source mesh's own coordinates.</summary>
    public class CutResult
    {
        /// <summary>The surface with the door cut out.</summary>
        public MeshData Hull;
        /// <summary>The door: the cut-out surface, plus a back face and an edge when the shape has a thickness.</summary>
        public MeshData Leaf;
        /// <summary>The frame lining the hole (null when the shape has no frame depth).</summary>
        public MeshData Jamb;
        /// <summary>A point on the hinge line and its direction, signed so a positive angle (Unity's
        /// Quaternion.AngleAxis) swings the door outwards.</summary>
        public V3 HingePoint, HingeAxis;
        /// <summary>The hinge line in part coordinates (unsigned direction), to give a second cut the same hinge.</summary>
        public V3 HingePartA, HingePartB;
        /// <summary>Material slot the made-up faces use.</summary>
        public int PlainSubmesh;
        public int TrianglesCut, LeafTriangles;
        /// <summary>Height of the surface above the door plane at the outline's middle (should be near 0).</summary>
        public double CenterW;
        /// <summary>The surface the cut followed (this cut's own outer surface, or the reference it was given).
        /// Pass an outside cut's to the inside cut.</summary>
        public SurfaceMap Skin;
        /// <summary>Triangles left in the hull inside the outline near the surface (should be 0: anything here stays
        /// in the hole when the door opens).</summary>
        public int Residue;
        /// <summary>Triangles that went with the door as whole pieces inside the outline (IslandDepth).</summary>
        public int IslandTriangles;
        /// <summary>How far the door's edge on the hinge side strays from the fitted hinge line (metres).</summary>
        public double HingeError;
        /// <summary>Set when the cut could not be made; the other fields are then null.</summary>
        public string Problem;
        public bool Ok => Problem == null;
    }

    /// <summary>
    /// Cuts a door out of a triangle mesh: triangles near the door plane are clipped against the door's outline
    /// (projected along the door normal); the pieces inside become the door leaf, the rest stay in the hull.
    /// Vertex channels are interpolated, so the closed door looks exactly like the uncut surface.
    /// </summary>
    public static class HullCutter
    {
        struct PolyVert
        {
            public V3 Bary; // weights of the source triangle's three vertices
            public double U, V, W;
        }

        /// <param name="hingeOverrideA">With <paramref name="hingeOverrideB"/>: use this hinge line (part coordinates)
        /// instead of the shape's, so the inside of a door turns about the same line as the outside.</param>
        public static CutResult Cut(MeshData mesh, Affine meshToPart, DoorShape shape, CutFacing facing,
                                    V3? hingeOverrideA = null, V3? hingeOverrideB = null, SurfaceMap reference = null)
        {
            var result = new CutResult();
            var outline = shape.ConvexCcwOutline(out string problem);
            if (outline == null)
            {
                result.Problem = problem;
                return result;
            }

            bool mirrored = meshToPart.Determinant < 0;
            V3 faceDir = facing == CutFacing.Outward ? shape.N : -shape.N;
            int nv = mesh.VertexCount;
            var uu = new double[nv];
            var vv = new double[nv];
            var ww = new double[nv];
            var partPos = new V3[nv];
            for (int i = 0; i < nv; i++)
            {
                partPos[i] = meshToPart.Point(mesh.Positions[i]);
                shape.ToDoor(partPos[i], out uu[i], out vv[i], out ww[i]);
            }

            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            foreach (var p in outline)
            {
                minU = Math.Min(minU, p.X); maxU = Math.Max(maxU, p.X);
                minV = Math.Min(minV, p.Y); maxV = Math.Max(maxV, p.Y);
            }

            // ---- the surface to follow: the outermost surface facing the right way at each (u, v) ----
            var skinTris = new List<int[]>();
            for (int s = 0; s < mesh.Submeshes.Count; s++)
            {
                var tris = mesh.Submeshes[s];
                for (int t = 0; t + 2 < tris.Count; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    if (!InBox(a, b, c, 0.03)) continue;
                    double wMin = Math.Min(ww[a], Math.Min(ww[b], ww[c])), wMax = Math.Max(ww[a], Math.Max(ww[b], ww[c]));
                    if (reference == null)
                    {
                        if (wMax < -shape.SearchDepth || wMin > shape.DepthOut) continue;
                    }
                    else
                    {
                        double rw = reference.W((uu[a] + uu[b] + uu[c]) / 3, (vv[a] + vv[b] + vv[c]) / 3);
                        double cw = (ww[a] + ww[b] + ww[c]) / 3;
                        if (cw < rw - shape.DepthIn || cw > rw + shape.DepthOut) continue;
                    }
                    if (Facing(a, b, c) <= 0.1) continue;
                    skinTris.Add(new[] { a, b, c, s });
                }
            }
            double SkinAt(double u, double v)
            {
                double best = double.NaN;
                foreach (var t in skinTris)
                {
                    int a = t[0], b = t[1], c = t[2];
                    if (!Barycentric(new V2(u, v), new V2(uu[a], vv[a]), new V2(uu[b], vv[b]), new V2(uu[c], vv[c]), out V3 bc))
                        continue;
                    double wi = ww[a] * bc.X + ww[b] * bc.Y + ww[c] * bc.Z;
                    if (double.IsNaN(best) || wi > best) best = wi;
                }
                return best;
            }
            var ownSkin = new SurfaceMap(minU - 0.02, minV - 0.02, maxU + 0.02, maxV + 0.02, 0.02, SkinAt);
            if (ownSkin.Sampled == 0)
            {
                result.Problem = "no surface found inside the door outline";
                return result;
            }
            var refSkin = reference ?? ownSkin;
            result.Skin = refSkin;

            var forced = shape.IslandDepth > 0 ? Islands(mesh, uu, vv, ww, outline, refSkin, shape.IslandDepth, shape.DepthOut)
                                               : new HashSet<long>();
            result.IslandTriangles = forced.Count;

            var hull = mesh.Clone();
            foreach (var s in hull.Submeshes) s.Clear();
            var leaf = mesh.EmptyLike();
            var candidates = new List<int[]>(); // a, b, c, submesh: surfaces the door's points are sampled from
            int cut = 0;

            for (int s = 0; s < mesh.Submeshes.Count; s++)
            {
                var tris = mesh.Submeshes[s];
                for (int t = 0; t + 2 < tris.Count; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    if (!IsCandidate(a, b, c) && !forced.Contains(((long)s << 32) | (uint)t))
                    {
                        hull.Submeshes[s].Add(a); hull.Submeshes[s].Add(b); hull.Submeshes[s].Add(c);
                        continue;
                    }

                    var poly = new List<PolyVert>
                    {
                        new PolyVert { Bary = new V3(1, 0, 0), U = uu[a], V = vv[a], W = ww[a] },
                        new PolyVert { Bary = new V3(0, 1, 0), U = uu[b], V = vv[b], W = ww[b] },
                        new PolyVert { Bary = new V3(0, 0, 1), U = uu[c], V = vv[c], W = ww[c] },
                    };
                    if (Math.Abs(Area(poly)) < 1e-9)
                    {
                        // side-on to the door (the side of a ridge or a handle): it has no area to clip, so it goes
                        // whole with the door if its middle is inside the outline
                        var mid = new V2((uu[a] + uu[b] + uu[c]) / 3, (vv[a] + vv[b] + vv[c]) / 3);
                        if (Inside(outline, mid))
                        {
                            candidates.Add(new[] { a, b, c, s });
                            cut++;
                            Emit(leaf, mesh, a, b, c, poly, s, reuse: false);
                        }
                        else
                        {
                            hull.Submeshes[s].Add(a); hull.Submeshes[s].Add(b); hull.Submeshes[s].Add(c);
                        }
                        continue;
                    }
                    var outside = new List<List<PolyVert>>();
                    var rest = poly;
                    for (int e = 0; e < outline.Count && rest.Count >= 3; e++)
                    {
                        V2 p0 = outline[e], p1 = outline[(e + 1) % outline.Count];
                        var o = Clip(rest, p0, p1, keepLeft: false);
                        if (o.Count >= 3 && Area(o) > 1e-12) outside.Add(o);
                        rest = Clip(rest, p0, p1, keepLeft: true);
                    }
                    bool hasInside = rest.Count >= 3 && Area(rest) > 1e-12;
                    if (!hasInside)
                    {
                        hull.Submeshes[s].Add(a); hull.Submeshes[s].Add(b); hull.Submeshes[s].Add(c);
                        continue;
                    }
                    candidates.Add(new[] { a, b, c, s });
                    cut++;
                    foreach (var o in outside) Emit(hull, mesh, a, b, c, o, s, reuse: true);
                    Emit(leaf, mesh, a, b, c, rest, s, reuse: false);
                }
            }

            if (cut == 0)
            {
                result.Problem = "no surface found inside the door outline";
                return result;
            }

            bool InBox(int a, int b, int c, double pad)
            {
                if (Math.Max(uu[a], Math.Max(uu[b], uu[c])) < minU - pad || Math.Min(uu[a], Math.Min(uu[b], uu[c])) > maxU + pad) return false;
                if (Math.Max(vv[a], Math.Max(vv[b], vv[c])) < minV - pad || Math.Min(vv[a], Math.Min(vv[b], vv[c])) > maxV + pad) return false;
                return true;
            }

            double Facing(int a, int b, int c)
            {
                var n = V3.Cross(partPos[b] - partPos[a], partPos[c] - partPos[a]);
                if (mirrored) n = -n;
                double len = n.Length;
                return len < 1e-14 ? -2 : V3.Dot(n * (1 / len), faceDir);
            }

            // near the followed surface (by the triangle's middle), within the outline's box, facing well enough
            bool IsCandidate(int a, int b, int c)
            {
                if (!InBox(a, b, c, 0)) return false;
                double cu = (uu[a] + uu[b] + uu[c]) / 3, cv = (vv[a] + vv[b] + vv[c]) / 3, cw = (ww[a] + ww[b] + ww[c]) / 3;
                double rw = refSkin.W(cu, cv);
                if (cw < rw - shape.DepthIn || cw > rw + shape.DepthOut) return false;
                return Facing(a, b, c) >= shape.MinFacing;
            }

            // ---- sampling the surface (w and texture) at a door-plane point ----
            bool Sample(double u, double v, out double w, out int[] tri, out V3 bary)
            {
                w = double.NaN;
                tri = null;
                bary = default(V3);
                double best = double.MinValue;
                foreach (var cnd in candidates)
                {
                    int a = cnd[0], b = cnd[1], c = cnd[2];
                    var n = V3.Cross(partPos[b] - partPos[a], partPos[c] - partPos[a]);
                    if (mirrored) n = -n;
                    if (V3.Dot(n, faceDir) <= 0) continue;
                    if (!Barycentric(new V2(u, v), new V2(uu[a], vv[a]), new V2(uu[b], vv[b]), new V2(uu[c], vv[c]), out V3 bc))
                        continue;
                    double wi = ww[a] * bc.X + ww[b] * bc.Y + ww[c] * bc.Z;
                    double score = wi; // the outermost hull / the shell nearest the hull
                    if (score > best)
                    {
                        best = score;
                        w = wi;
                        tri = cnd;
                        bary = bc;
                    }
                }
                return tri != null;
            }

            // ---- texture seam along the cut (EdgeUvPull): the leaf and the hull share the texels on the outline,
            // so a painted edge that the cut follows bleeds across it. The leaf's cut vertices take the texture a
            // little inside the outline, the hull's a little outside (the mirror of inside). ----
            if (shape.EdgeUvPull > 0 && mesh.Uv != null)
            {
                int origVerts = mesh.VertexCount;
                void Pull(MeshData m, int from, double sign)
                {
                    for (int i = from; i < m.VertexCount; i++)
                    {
                        shape.ToDoor(meshToPart.Point(m.Positions[i]), out double pu, out double pv, out _);
                        var p = new V2(pu, pv);
                        // inward: the normals of the edges it lies on, summed (a corner's bisector), as far in as
                        // EdgeUvPull from each
                        V2 inward = new V2(0, 0), one = default(V2);
                        int on = 0;
                        for (int e = 0; e < outline.Count; e++)
                        {
                            V2 a = outline[e], b = outline[(e + 1) % outline.Count], ab = b - a;
                            double l2 = ab.X * ab.X + ab.Y * ab.Y;
                            if (l2 < 1e-18) continue;
                            double t = Math.Max(0, Math.Min(1, ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / l2));
                            if ((p - (a + ab * t)).Length > 1e-4) continue;
                            one = new V2(-ab.Y, ab.X) * (1 / Math.Sqrt(l2));
                            inward = inward + one;
                            on++;
                        }
                        if (on == 0 || inward.Length < 1e-9) continue;
                        inward = inward * (1 / inward.Length);
                        double along = inward.X * one.X + inward.Y * one.Y;
                        V2 q = p + inward * (shape.EdgeUvPull / Math.Max(0.3, along));
                        if (!Sample(q.X, q.Y, out _, out int[] st, out V3 sb)) continue;
                        V2 uvIn = mesh.Uv[st[0]] * sb.X + mesh.Uv[st[1]] * sb.Y + mesh.Uv[st[2]] * sb.Z;
                        V2 uv = m.Uv[i];
                        m.Uv[i] = sign > 0 ? uvIn : uv * 2 - uvIn;
                    }
                }
                Pull(leaf, 0, 1);
                Pull(hull, origVerts, -1);
            }

            V2 centre = shape.OutlineCentroid;
            V2 plainUv = new V2(0.5, 0.5);
            int plainSubmesh = 0;
            result.CenterW = double.NaN;
            if (Sample(centre.X, centre.Y, out double centreW, out int[] ctri, out V3 cbary))
            {
                result.CenterW = centreW;
                plainSubmesh = ctri[3];
                if (mesh.Uv != null)
                    plainUv = mesh.Uv[ctri[0]] * cbary.X + mesh.Uv[ctri[1]] * cbary.Y + mesh.Uv[ctri[2]] * cbary.Z;
            }
            else if (candidates.Count > 0)
            {
                plainSubmesh = candidates[0][3];
            }
            // the made-up faces (edge, back, frame) take the surface's look a little in from the hinge's middle,
            // away from windows and handles that are usually in the door's middle
            {
                V2 hm = (shape.HingeA + shape.HingeB) * 0.5;
                V2 toward = centre - hm;
                double len = toward.Length;
                V2 q = len > 0.06 ? hm + toward * (0.04 / len) : centre;
                if (shape.PlainAt.HasValue) q = shape.PlainAt.Value;
                if (Sample(q.X, q.Y, out _, out int[] ptri, out V3 pbary))
                {
                    plainSubmesh = ptri[3];
                    if (mesh.Uv != null)
                        plainUv = mesh.Uv[ptri[0]] * pbary.X + mesh.Uv[ptri[1]] * pbary.Y + mesh.Uv[ptri[2]] * pbary.Z;
                }
            }
            if (shape.PlainUv.HasValue) plainUv = shape.PlainUv.Value;
            // the leaf's own made-up faces (edge, back) may take another look (LeafPlainAt): a canopy whose edge
            // is painted dark in a white hull
            V2 leafPlainUv = plainUv;
            if (shape.LeafPlainAt.HasValue && mesh.Uv != null
                && Sample(shape.LeafPlainAt.Value.X, shape.LeafPlainAt.Value.Y, out _, out int[] ltri, out V3 lbary))
                leafPlainUv = mesh.Uv[ltri[0]] * lbary.X + mesh.Uv[ltri[1]] * lbary.Y + mesh.Uv[ltri[2]] * lbary.Z;

            // ---- the outline, subdivided, at the surface's height ----
            var ring = new List<V2>();
            for (int e = 0; e < outline.Count; e++)
            {
                V2 p0 = outline[e], p1 = outline[(e + 1) % outline.Count];
                int steps = Math.Max(1, (int)Math.Ceiling((p1 - p0).Length / Math.Max(0.005, shape.Segment)));
                for (int k = 0; k < steps; k++) ring.Add(p0 + (p1 - p0) * ((double)k / steps));
            }
            var ringW = new double[ring.Count];
            for (int k = 0; k < ring.Count; k++)
            {
                // a hair inside the outline, so the point falls on the cut surface
                var toward = centre - ring[k];
                double len = toward.Length;
                var q = len > 1e-9 ? ring[k] + toward * (0.001 / len) : ring[k];
                ringW[k] = Sample(q.X, q.Y, out double w, out _, out _) ? w : double.NaN;
            }
            FillGaps(ringW);

            Affine partToMesh = meshToPart.Inverse();
            V3 N = shape.N, R = shape.R, U = shape.U;
            double outSign = facing == CutFacing.Outward ? 1 : -1; // "away from the cabin" along N, as seen by this surface
            int ringN = ring.Count;

            V3 InwardAt(int k)
            {
                V2 d = ring[(k + 1) % ringN] - ring[(k + ringN - 1) % ringN];
                // counter-clockwise outline: the hole's middle is on the left of the direction of travel
                return (R * (-d.Y) + U * d.X).Normalized(N);
            }

            void Quad(MeshData m, int sub, V3 p0, V3 p1, V3 p2, V3 p3, V3 n0, V3 n1, V3 want)
            {
                // p0-p1 one edge, p3-p2 the other; normals n0 at p0/p3, n1 at p1/p2 (part space)
                var tan = (p1 - p0).Normalized(R);
                int i0 = m.AddPlain(partToMesh.Point(p0), partToMesh.Normal(n0).Normalized(), partToMesh.Vector(tan).Normalized(), m == leaf ? leafPlainUv : plainUv);
                int i1 = m.AddPlain(partToMesh.Point(p1), partToMesh.Normal(n1).Normalized(), partToMesh.Vector(tan).Normalized(), m == leaf ? leafPlainUv : plainUv);
                int i2 = m.AddPlain(partToMesh.Point(p2), partToMesh.Normal(n1).Normalized(), partToMesh.Vector(tan).Normalized(), m == leaf ? leafPlainUv : plainUv);
                int i3 = m.AddPlain(partToMesh.Point(p3), partToMesh.Normal(n0).Normalized(), partToMesh.Vector(tan).Normalized(), m == leaf ? leafPlainUv : plainUv);
                AddTri(m, sub, i0, i1, i2, p0, p1, p2, want);
                AddTri(m, sub, i0, i2, i3, p0, p2, p3, want);
            }

            void AddTri(MeshData m, int sub, int i0, int i1, int i2, V3 p0, V3 p1, V3 p2, V3 want)
            {
                var n = V3.Cross(p1 - p0, p2 - p0);
                bool flip = V3.Dot(n, want) < 0;
                if (mirrored) flip = !flip;
                var list = m.Submeshes[sub];
                if (flip) { list.Add(i0); list.Add(i2); list.Add(i1); }
                else { list.Add(i0); list.Add(i1); list.Add(i2); }
            }

            // ---- frame lining the hole ----
            MeshData jamb = null;
            Action addPlug = null; // after the door's back face is made from its front
            if (shape.JambDepth > 0)
            {
                jamb = mesh.EmptyLike();
                // the frame's inner end: the same outline JambDepth further in, or (JambInner) another outline at
                // that depth below the door plane (an inside hatch that isn't where the outside one is), met point
                // for point by direction from each outline's middle
                List<V2> inner = null;
                V2 innerMid = new V2(0, 0);
                if (shape.JambInner != null && shape.JambInner.Count >= 3)
                {
                    var tmp = new DoorShape { Outline = shape.JambInner };
                    inner = tmp.ConvexCcwOutline(out string innerProblem);
                    if (inner == null) { result.Problem = "jambInner: " + innerProblem; return result; }
                    innerMid = tmp.OutlineCentroid;
                }
                var bottom = new V2[ringN];
                for (int k = 0; k < ringN; k++)
                    bottom[k] = inner == null ? ring[k] : RayHit(inner, innerMid, ring[k] - centre);
                // never above the hull where it starts (on a hull curving away from the door plane, a flat inner
                // end can lie above the hull at the door's sides, and the frame would stand out of the part)
                // and below the hull over the inner end too (an inner outline wider than the hole goes in under a
                // hull that may fall away faster than the frame does)
                var surfAtBottom = new double[ringN];
                for (int k = 0; k < ringN; k++)
                {
                    double sw = ringW[k];
                    if (inner != null && Sample(bottom[k].X, bottom[k].Y, out double bw, out _, out _) && (bw - sw) * outSign < 0) sw = bw;
                    surfAtBottom[k] = sw;
                }
                double minBelow = shape.JambInnerBelow;
                double jambTop = shape.JambTop;
                double Below(int k, double w) => (w - surfAtBottom[k]) * outSign > -minBelow ? surfAtBottom[k] - minBelow * outSign : w;
                // the edge's own depth under each inner-end point (jambInner as u, v, w): along its nearest side
                double[] edgeW = null;
                var edge = shape.JambInnerEdge;
                if (inner != null && edge != null && edge.Count >= 3)
                {
                    edgeW = new double[ringN];
                    for (int k = 0; k < ringN; k++)
                    {
                        double best = double.MaxValue, w = 0;
                        for (int e = 0; e < edge.Count; e++)
                        {
                            V3 a = edge[e], b = edge[(e + 1) % edge.Count];
                            V2 a2 = new V2(a.X, a.Y), ab = new V2(b.X - a.X, b.Y - a.Y);
                            double len2 = ab.X * ab.X + ab.Y * ab.Y;
                            double t = len2 > 1e-12 ? Math.Max(0, Math.Min(1, ((bottom[k].X - a.X) * ab.X + (bottom[k].Y - a.Y) * ab.Y) / len2)) : 0;
                            V2 q = a2 + ab * t;
                            double d = (bottom[k] - q).Length;
                            if (d < best) { best = d; w = a.Z + (b.Z - a.Z) * t; }
                        }
                        edgeW[k] = w;
                    }
                }
                double BottomW(int k) => inner == null ? ringW[k] - shape.JambDepth * outSign
                    : edgeW != null ? UnderHull(k, edgeW[k] - minBelow * outSign, 0.0005) : Below(k, -shape.JambDepth * outSign);
                // at least `under` below the hull (an edge standing a hair proud of the hull must not take the frame
                // out through the shut door)
                // (the hull right over the end: surfAtBottom is the deeper of that and the hull at the cut)
                double UnderHull(int k, double w, double under)
                {
                    double sw = Sample(bottom[k].X, bottom[k].Y, out double bw, out _, out _) ? bw : surfAtBottom[k];
                    return (w - sw) * outSign > -under ? sw - under * outSign : w;
                }
                // a frame running out to an inner outline wider than the hole, under a hull that falls away (FreeIVA's
                // hatch wider than the door, on a rounded hull), would come out through the hull: it bends at a knee
                // straight in under the hole's edge, deep enough that the run from there to the inner end stays under
                // the hull. The inner end stays on FreeIVA's hatch.
                var kneeT = new double[ringN];
                if (inner != null)
                {
                    const int steps = 20;
                    var need = new int[ringN];
                    for (int k = 0; k < ringN; k++)
                    {
                        if (double.IsNaN(ringW[k])) continue;
                        double topW = ringW[k] - jambTop * outSign, botW = BottomW(k);
                        for (int s = 0; s <= steps; s++)
                        {
                            double kw = topW + (botW - topW) * s / steps;
                            bool ok = true;
                            for (int f = 1; ok && f < 8; f++)
                            {
                                double t = f / 8.0;
                                V2 q = ring[k] + (bottom[k] - ring[k]) * t;
                                double qw = kw + (botW - kw) * t;
                                if (Sample(q.X, q.Y, out double sq, out _, out _) && (qw - (sq - 0.002 * outSign)) * outSign > 0) ok = false;
                            }
                            need[k] = s;
                            if (ok) break;
                        }
                    }
                    // the deepest knee nearby, so the crease runs smoothly round the frame
                    for (int k = 0; k < ringN; k++)
                    {
                        int m = 0;
                        for (int j = -4; j <= 4; j++) m = Math.Max(m, need[((k + j) % ringN + ringN) % ringN]);
                        kneeT[k] = (double)m / steps;
                    }
                }
                for (int k = 0; k < ringN; k++)
                {
                    int k1 = (k + 1) % ringN;
                    V3 top0 = shape.ToPart(ring[k].X, ring[k].Y, ringW[k] - jambTop * outSign);
                    V3 top1 = shape.ToPart(ring[k1].X, ring[k1].Y, ringW[k1] - jambTop * outSign);
                    V3 bot0 = shape.ToPart(bottom[k].X, bottom[k].Y, BottomW(k));
                    V3 bot1 = shape.ToPart(bottom[k1].X, bottom[k1].Y, BottomW(k1));
                    V3 n0 = InwardAt(k), n1 = InwardAt(k1);
                    if (edgeW == null && (kneeT[k] > 0 || kneeT[k1] > 0))
                    {
                        V3 knee0 = shape.ToPart(ring[k].X, ring[k].Y, ringW[k] - jambTop * outSign + (BottomW(k) - ringW[k] + jambTop * outSign) * kneeT[k]);
                        V3 knee1 = shape.ToPart(ring[k1].X, ring[k1].Y, ringW[k1] - jambTop * outSign + (BottomW(k1) - ringW[k1] + jambTop * outSign) * kneeT[k1]);
                        Quad(jamb, plainSubmesh, top0, top1, knee1, knee0, n0, n1, (n0 + n1) * 0.5);
                        Quad(jamb, plainSubmesh, top0, top1, knee1, knee0, -n0, -n1, -(n0 + n1) * 0.5);
                        top0 = knee0; top1 = knee1;
                    }
                    if (edgeW != null)
                    {
                        // ending on the interior's edge, close under a hull that may be concave between: in steps,
                        // each kept minBelow under the hull (a straight run would come up through the shut door)
                        const int strips = 8;
                        V3 Along(int kk, int st)
                        {
                            double f = (double)st / strips;
                            V2 q = ring[kk] + (bottom[kk] - ring[kk]) * f;
                            double tw = ringW[kk] - jambTop * outSign;
                            double w = tw + (BottomW(kk) - tw) * f;
                            if (st > 0 && st < strips && Sample(q.X, q.Y, out double sw, out _, out _)
                                && (w - (sw - minBelow * outSign)) * outSign > 0)
                                w = sw - minBelow * outSign;
                            return shape.ToPart(q.X, q.Y, w);
                        }
                        for (int st = 0; st < strips; st++)
                        {
                            V3 a0 = Along(k, st), a1 = Along(k1, st), b0 = Along(k, st + 1), b1 = Along(k1, st + 1);
                            Quad(jamb, plainSubmesh, a0, a1, b1, b0, n0, n1, (n0 + n1) * 0.5);
                            Quad(jamb, plainSubmesh, a0, a1, b1, b0, -n0, -n1, -(n0 + n1) * 0.5);
                        }
                        continue;
                    }
                    Quad(jamb, plainSubmesh, top0, top1, bot1, bot0, n0, n1, (n0 + n1) * 0.5);
                    // and its back: the interior is cut away behind the frame (out of the doorway), and from the
                    // cabin the frame closes that off
                    Quad(jamb, plainSubmesh, top0, top1, bot1, bot0, -n0, -n1, -(n0 + n1) * 0.5);
                }
                // past FreeIVA's hatch frame: its edges sit deeper than the face the frame is fitted to, and from a slant
                // the frame's end shows a slit before them. The frame goes on straight in behind them (not carved: the
                // doorway stops at the face).
                double past = inner != null ? 0.045 : 0;
                double EndW(int k) => BottomW(k) - past * outSign;
                if (past > 0)
                    for (int k = 0; k < ringN; k++)
                    {
                        int k1 = (k + 1) % ringN;
                        V3 b0 = shape.ToPart(bottom[k].X, bottom[k].Y, BottomW(k));
                        V3 b1 = shape.ToPart(bottom[k1].X, bottom[k1].Y, BottomW(k1));
                        V3 e0 = shape.ToPart(bottom[k].X, bottom[k].Y, EndW(k));
                        V3 e1 = shape.ToPart(bottom[k1].X, bottom[k1].Y, EndW(k1));
                        V3 n0 = InwardAt(k), n1 = InwardAt(k1);
                        Quad(jamb, plainSubmesh, b0, b1, e1, e0, n0, n1, (n0 + n1) * 0.5);
                        Quad(jamb, plainSubmesh, b0, b1, e1, e0, -n0, -n1, -(n0 + n1) * 0.5);
                    }
                if (shape.Plug) addPlug = () =>
                {
                    // the skirt: the frame again, 3 mm inside it, facing out (towards the frame), on the door
                    const double inset = 0.003;
                    var plugBottom = bottom;
                    Func<int, double> plugW = BottomW;
                    if (shape.PlugInner != null && shape.PlugInner.Count >= 3)
                    {
                        var tmp = new DoorShape { Outline = shape.PlugInner };
                        var pin = tmp.ConvexCcwOutline(out _);
                        if (pin != null)
                        {
                            var pmid = tmp.OutlineCentroid;
                            plugBottom = new V2[ringN];
                            for (int k = 0; k < ringN; k++) plugBottom[k] = RayHit(pin, pmid, ring[k] - centre);
                        }
                    }
                    if (!double.IsNaN(shape.PlugDepth))
                    {
                        double pd = shape.PlugDepth;
                        plugW = k => Below(k, -pd * outSign);
                    }
                    for (int k = 0; k < ringN; k++)
                    {
                        int k1 = (k + 1) % ringN;
                        V3 n0 = InwardAt(k), n1 = InwardAt(k1);
                        V3 top0 = shape.ToPart(ring[k].X, ring[k].Y, ringW[k] - 0.001 * outSign) + n0 * inset;
                        V3 top1 = shape.ToPart(ring[k1].X, ring[k1].Y, ringW[k1] - 0.001 * outSign) + n1 * inset;
                        V3 bot0 = shape.ToPart(plugBottom[k].X, plugBottom[k].Y, plugW(k)) + n0 * inset;
                        V3 bot1 = shape.ToPart(plugBottom[k1].X, plugBottom[k1].Y, plugW(k1)) + n1 * inset;
                        Quad(leaf, plainSubmesh, top0, top1, bot1, bot0, -n0, -n1, -(n0 + n1) * 0.5);
                        Quad(leaf, plainSubmesh, top0, top1, bot1, bot0, n0, n1, (n0 + n1) * 0.5);
                    }
                };
            }

            // ---- door thickness: back face and edge ----
            int leafFront = leaf.TriangleCount;
            if (shape.LeafThickness > 0)
            {
                V3 back = -N * (shape.LeafThickness * outSign);
                V3 backNormal = -faceDir;
                int frontVerts = shape.LeafBack ? leaf.VertexCount : 0;
                var map = new int[frontVerts];
                for (int i = 0; i < frontVerts; i++)
                {
                    var p = meshToPart.Point(leaf.Positions[i]) + back;
                    map[i] = leaf.AddPlain(partToMesh.Point(p), partToMesh.Normal(backNormal).Normalized(),
                                           partToMesh.Vector(R).Normalized(), leafPlainUv);
                }
                for (int s = 0; s < leaf.Submeshes.Count && shape.LeafBack; s++)
                {
                    var src = leaf.Submeshes[s];
                    int count = src.Count;
                    for (int t = 0; t + 2 < count; t += 3)
                    {
                        int a = map[src[t]], b = map[src[t + 1]], c = map[src[t + 2]];
                        V3 pa = meshToPart.Point(leaf.Positions[a]), pb = meshToPart.Point(leaf.Positions[b]),
                           pc = meshToPart.Point(leaf.Positions[c]);
                        AddTri(leaf, plainSubmesh, a, b, c, pa, pb, pc, backNormal);
                    }
                }
                bool rim = shape.LeafRim != null && shape.LeafRim.Count >= 3 && mesh.Uv != null && LeafRim();
                for (int k = 0; k < ringN && !rim; k++)
                {
                    int k1 = (k + 1) % ringN;
                    V3 f0 = shape.ToPart(ring[k].X, ring[k].Y, ringW[k]);
                    V3 f1 = shape.ToPart(ring[k1].X, ring[k1].Y, ringW[k1]);
                    V3 n0 = -InwardAt(k), n1 = -InwardAt(k1);
                    Quad(leaf, plainSubmesh, f0, f1, f1 + back, f0 + back, n0, n1, (n0 + n1) * 0.5);
                }
            }

            // ---- a rim on the leaf's inside (LeafRim: the inner edge, u, v, star-shaped from the outline's middle):
            // the leaf's own front, clipped to between the cut and that edge, moved LeafThickness in along its
            // normals and turned to face in (so it has the front's texture exactly: a painted band is often several
            // uv islands), with walls on both its edges, seen from either side. In place of the plain edge. ----
            bool LeafRim()
            {
                var rim = shape.LeafRim;
                int rn = rim.Count;
                double th = shape.LeafThickness;
                // the region outside the edge, as convex wedges from the middle out past each of its segments
                var pieces = new List<List<V2>>();
                for (int i = 0; i < rn; i++)
                {
                    V2 p0 = rim[i], p1 = rim[(i + 1) % rn];
                    var q = new List<V2> { p0, centre + (p0 - centre) * 20, centre + (p1 - centre) * 20, p1 };
                    double area = 0;
                    for (int j = 0; j < 4; j++) area += V2.Cross(q[j], q[(j + 1) % 4]);
                    if (Math.Abs(area) < 1e-12) continue;
                    if (area < 0) q.Reverse();
                    pieces.Add(q);
                }
                int vStart = leaf.VertexCount;
                var newTris = new List<(int sub, int from)>();
                for (int s = 0; s < leaf.Submeshes.Count; s++)
                {
                    var tris = leaf.Submeshes[s];
                    int count = tris.Count, from = count;
                    for (int t = 0; t + 2 < count; t += 3)
                    {
                        int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                        if (a >= vStart || b >= vStart || c >= vStart) continue;
                        var poly = new List<PolyVert>();
                        int vi = 0;
                        foreach (int x in new[] { a, b, c })
                        {
                            shape.ToDoor(meshToPart.Point(leaf.Positions[x]), out double pu, out double pv, out double pw);
                            poly.Add(new PolyVert { Bary = new V3(vi == 0 ? 1 : 0, vi == 1 ? 1 : 0, vi == 2 ? 1 : 0), U = pu, V = pv, W = pw });
                            vi++;
                        }
                        foreach (var piece in pieces)
                        {
                            var r = poly;
                            for (int e = 0; e < 4 && r.Count >= 3; e++) r = Clip(r, piece[e], piece[(e + 1) % 4], keepLeft: true);
                            if (r.Count >= 3 && Area(r) > 1e-12) Emit(leaf, leaf, a, b, c, r, s, reuse: false);
                        }
                    }
                    newTris.Add((s, from));
                }
                if (leaf.VertexCount == vStart) return false;
                // moved in along the surface's normal, the same for all the copies of a point (a crease in the
                // surface has a vertex for each side, with its own normal: moved apart, they would open a crack).
                // The normal is sampled from the hull at the point, so copies the weld misses still agree.
                long Key(V3 p) => ((long)Math.Round(p.X * 1e6) * 73856093L) ^ ((long)Math.Round(p.Y * 1e6) * 19349663L) ^ ((long)Math.Round(p.Z * 1e6) * 83492791L);
                int nNew = leaf.VertexCount - vStart;
                var front = new V3[nNew];
                var keys = new long[nNew];
                var sum = new Dictionary<long, V3>();
                for (int i = 0; i < nNew; i++)
                {
                    front[i] = meshToPart.Point(leaf.Positions[vStart + i]);
                    keys[i] = Key(front[i]);
                    // the surface's normal at the point, as the mesh's (the same for every copy of the point)
                    shape.ToDoor(front[i], out double pu, out double pv, out _);
                    V3 n = leaf.Normals != null ? meshToPart.Normal(leaf.Normals[vStart + i]).Normalized(faceDir) : faceDir;
                    if (mesh.Normals != null && Sample(pu, pv, out _, out int[] st, out V3 sb))
                        n = meshToPart.Normal(mesh.Normals[st[0]] * sb.X + mesh.Normals[st[1]] * sb.Y + mesh.Normals[st[2]] * sb.Z).Normalized(faceDir);
                    sum[keys[i]] = sum.TryGetValue(keys[i], out var had) ? had + n : n;
                }
                // or (LeafRimAxis) towards an axis, by the same share of each point's distance from it: a linear
                // map, so no crack opens where a triangle's corner lies on another's edge
                bool toAxis = shape.LeafRimAxisDir.HasValue;
                V3 ax = shape.LeafRimAxisPoint, ad = toAxis ? shape.LeafRimAxisDir.Value.Normalized(new V3(0, 1, 0)) : default(V3);
                V3 Perp(V3 p) { var d = p - ax; return d - ad * V3.Dot(d, ad); }
                double share = 0;
                if (toAxis)
                {
                    double r = 0;
                    for (int i = 0; i < nNew; i++) r += Perp(front[i]).Length;
                    share = th / Math.Max(1e-6, r / nNew);
                }
                V3 Back(V3 p, V3 n) => toAxis ? p - Perp(p) * share : p - n * th;
                var back = new V3[nNew];
                for (int i = 0; i < nNew; i++)
                {
                    V3 n = sum[keys[i]].Normalized(faceDir);
                    back[i] = Back(front[i], n);
                    leaf.Positions[vStart + i] = partToMesh.Point(back[i]);
                    if (leaf.Normals != null)
                        leaf.Normals[vStart + i] = partToMesh.Normal(-meshToPart.Normal(leaf.Normals[vStart + i])).Normalized();
                }
                // turned to face in; and the edges only one of its triangles has (the cut and the inner edge)
                var edges = new Dictionary<(long, long), (int count, int a, int b)>();
                void Edge(int a, int b)
                {
                    long ka = keys[a - vStart], kb = keys[b - vStart];
                    var key = ka < kb ? (ka, kb) : (kb, ka);
                    edges[key] = edges.TryGetValue(key, out var e) ? (e.count + 1, e.a, e.b) : (1, a, b);
                }
                foreach (var (sub, from) in newTris)
                {
                    var tris = leaf.Submeshes[sub];
                    for (int t = from; t + 2 < tris.Count; t += 3)
                    {
                        int x = tris[t + 1]; tris[t + 1] = tris[t + 2]; tris[t + 2] = x;
                        Edge(tris[t], tris[t + 1]); Edge(tris[t + 1], tris[t + 2]); Edge(tris[t + 2], tris[t]);
                    }
                }
                // walls along them, from the surface to the rim's back, seen from either side
                foreach (var e in edges.Values)
                {
                    if (e.count != 1) continue;
                    int a = e.a - vStart, b = e.b - vStart;
                    if ((front[a] - front[b]).Length < 1e-6) continue;
                    V3 side = V3.Cross(front[b] - front[a], back[a] - front[a]);
                    if (side.Length < 1e-12) continue;
                    Quad(leaf, plainSubmesh, front[a], front[b], back[b], back[a], side, side, side);
                    Quad(leaf, plainSubmesh, front[a], front[b], back[b], back[a], -side, -side, -side);
                }
                return true;
            }

            addPlug?.Invoke();

            // ---- hinge ----
            // A straight line through the door's real edge on the hinge side: the cut edge's points (on the surface)
            // within 1.5 cm of the hinge line in the door plane, fitted in 3D. On a curved hull the edge is a curve,
            // and its ends can lie well below the door plane, so sampling the surface at the line's ends won't do.
            V3 ha, hb;
            if (hingeOverrideA.HasValue && hingeOverrideB.HasValue)
            {
                ha = hingeOverrideA.Value;
                hb = hingeOverrideB.Value;
            }
            else
            {
                V2 h0 = shape.HingeA, h1 = shape.HingeB, hd = h1 - h0;
                double hlen = hd.Length;
                var edge = new List<V3>();
                if (hlen > 1e-9)
                {
                    V2 hn = hd * (1 / hlen);
                    for (int k = 0; k < ringN; k++)
                    {
                        V2 rel = ring[k] - h0;
                        double off = Math.Abs(V2.Cross(hn, rel));
                        double along = V2.Dot(rel, hn);
                        if (off < 0.015 && along > -0.02 && along < hlen + 0.02)
                            edge.Add(shape.ToPart(ring[k].X, ring[k].Y, ringW[k]));
                    }
                }
                if (edge.Count >= 2 && FitLine(edge, out V3 c, out V3 dir, out double lo, out double hi))
                {
                    if (V3.Dot(dir, shape.ToPart(h1.X, h1.Y, 0) - shape.ToPart(h0.X, h0.Y, 0)) < 0) dir = -dir;
                    ha = c + dir * Math.Min(lo, -0.01);
                    hb = c + dir * Math.Max(hi, 0.01);
                    double worst = 0;
                    foreach (var p in edge) worst = Math.Max(worst, (p - c - dir * V3.Dot(p - c, dir)).Length);
                    result.HingeError = worst;
                }
                else
                {
                    // no edge along that line (a hinge set by hand away from the outline): sample the surface
                    V3 HingeAt(V2 h)
                    {
                        var toward = centre - h;
                        double len = toward.Length;
                        var q = len > 1e-9 ? h + toward * (0.001 / len) : h;
                        return shape.ToPart(h.X, h.Y, refSkin.W(q.X, q.Y));
                    }
                    ha = HingeAt(h0);
                    hb = HingeAt(h1);
                }
            }
            if ((hb - ha).Length < 1e-6)
            {
                result.Problem = "hinge points are the same";
                return result;
            }
            V3 hingeLocal = partToMesh.Point(ha);
            V3 axisLocal = partToMesh.Vector(hb - ha).Normalized();
            // which way is "open"? Turn the door's middle a little and see if it moves away from the cabin.
            V3 midLocal = partToMesh.Point(shape.ToPart(centre.X, centre.Y, 0));
            V3 awayLocal = partToMesh.Normal(N).Normalized(); // doors open outwards, whichever surface this is
            V3 turned = hingeLocal + V3.Rotate(midLocal - hingeLocal, axisLocal, 0.3);
            if (V3.Dot(turned - midLocal, awayLocal) < 0) axisLocal = -axisLocal;

            int residue = 0;
            for (int s = 0; s < hull.Submeshes.Count; s++)
            {
                var tris = hull.Submeshes[s];
                for (int t = 0; t + 2 < tris.Count; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    if (a >= nv || b >= nv || c >= nv) continue; // pieces made by the cut lie outside the outline
                    double cu = (uu[a] + uu[b] + uu[c]) / 3, cv = (vv[a] + vv[b] + vv[c]) / 3, cw = (ww[a] + ww[b] + ww[c]) / 3;
                    if (!Inside(outline, new V2(cu, cv))) continue;
                    double rw = refSkin.W(cu, cv);
                    if (cw > rw - 0.3 && cw < rw + 0.3) residue++;
                }
            }
            result.Residue = residue;

            result.Hull = hull;
            result.Leaf = leaf;
            result.Jamb = jamb;
            result.HingePoint = hingeLocal;
            result.HingePartA = ha;
            result.HingePartB = hb;
            result.HingeAxis = axisLocal;
            result.PlainSubmesh = plainSubmesh;
            result.TrianglesCut = cut;
            result.LeafTriangles = leafFront;
            return result;
        }

        /// <summary>Triangles (submesh &lt;&lt; 32 | index) of the mesh's separate pieces (vertices joined by position)
        /// that lie wholly inside the outline and within depth below / depthOut above the reference surface.</summary>
        static HashSet<long> Islands(MeshData mesh, double[] uu, double[] vv, double[] ww, List<V2> outline,
                                     SurfaceMap reference, double depth, double depthOut)
        {
            int nv = mesh.VertexCount;
            var parent = new int[nv];
            for (int i = 0; i < nv; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            // vertices at the same place (split for normals or UVs) belong together
            var at = new Dictionary<(long, long, long), int>();
            for (int i = 0; i < nv; i++)
            {
                var p = mesh.Positions[i];
                var key = ((long)Math.Round(p.X * 1e4), (long)Math.Round(p.Y * 1e4), (long)Math.Round(p.Z * 1e4));
                if (at.TryGetValue(key, out int j)) Join(i, j); else at[key] = i;
            }
            foreach (var tris in mesh.Submeshes)
                for (int t = 0; t + 2 < tris.Count; t += 3) { Join(tris[t], tris[t + 1]); Join(tris[t], tris[t + 2]); }
            var bad = new HashSet<int>();
            for (int i = 0; i < nv; i++)
            {
                double rw = reference.W(uu[i], vv[i]);
                if (!Inside(outline, new V2(uu[i], vv[i])) || ww[i] < rw - depth || ww[i] > rw + depthOut) bad.Add(Find(i));
            }
            var res = new HashSet<long>();
            for (int s = 0; s < mesh.Submeshes.Count; s++)
            {
                var tris = mesh.Submeshes[s];
                for (int t = 0; t + 2 < tris.Count; t += 3)
                    if (!bad.Contains(Find(tris[t]))) res.Add(((long)s << 32) | (uint)t);
            }
            return res;
        }

        /// <summary>Least-squares line through points: middle, unit direction, and the points' extent along it.</summary>
        static bool FitLine(List<V3> pts, out V3 c, out V3 dir, out double lo, out double hi)
        {
            c = V3.Zero;
            foreach (var p in pts) c = c + p;
            c = c * (1.0 / pts.Count);
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var p in pts)
            {
                var d = p - c;
                xx += d.X * d.X; xy += d.X * d.Y; xz += d.X * d.Z; yy += d.Y * d.Y; yz += d.Y * d.Z; zz += d.Z * d.Z;
            }
            // power iteration from the two farthest-apart points' direction
            dir = (pts[pts.Count - 1] - pts[0]).Normalized(new V3(0, 1, 0));
            for (int i = 0; i < 50; i++)
            {
                var n = new V3(xx * dir.X + xy * dir.Y + xz * dir.Z, xy * dir.X + yy * dir.Y + yz * dir.Z, xz * dir.X + yz * dir.Y + zz * dir.Z);
                if (n.Length < 1e-15) break;
                dir = n.Normalized();
            }
            lo = double.MaxValue; hi = double.MinValue;
            foreach (var p in pts)
            {
                double t = V3.Dot(p - c, dir);
                lo = Math.Min(lo, t); hi = Math.Max(hi, t);
            }
            return hi - lo > 1e-6;
        }

        /// <summary>Where the ray from <paramref name="from"/> along <paramref name="dir"/> leaves a convex outline.</summary>
        internal static V2 RayHit(List<V2> ccw, V2 from, V2 dir)
        {
            double best = double.MaxValue;
            if (dir.Length < 1e-12) return from;
            for (int i = 0; i < ccw.Count; i++)
            {
                V2 a = ccw[i], b = ccw[(i + 1) % ccw.Count], e = b - a;
                double den = V2.Cross(dir, e);
                if (Math.Abs(den) < 1e-15) continue;
                double t = V2.Cross(a - from, e) / den, s = V2.Cross(a - from, dir) / den;
                if (t >= 0 && s >= -1e-9 && s <= 1 + 1e-9 && t < best) best = t;
            }
            return best == double.MaxValue ? from : from + dir * best;
        }

        static bool Inside(List<V2> ccw, V2 p)
        {
            for (int i = 0; i < ccw.Count; i++)
                if (V2.Cross(ccw[(i + 1) % ccw.Count] - ccw[i], p - ccw[i]) < 0) return false;
            return true;
        }

        static void FillGaps(double[] w)
        {
            int n = w.Length;
            int known = -1;
            for (int i = 0; i < n; i++) if (!double.IsNaN(w[i])) { known = i; break; }
            if (known < 0)
            {
                for (int i = 0; i < n; i++) w[i] = 0;
                return;
            }
            // walk round from a known value, filling each gap by interpolating between its two ends
            for (int step = 0; step < n; step++)
            {
                int i = (known + step) % n;
                if (!double.IsNaN(w[i])) continue;
                int start = (i + n - 1) % n;
                int end = i;
                int len = 0;
                while (double.IsNaN(w[end])) { end = (end + 1) % n; len++; }
                for (int k = 1; k <= len; k++)
                    w[(start + k) % n] = w[start] + (w[end] - w[start]) * k / (len + 1);
            }
        }

        static void Emit(MeshData dst, MeshData src, int a, int b, int c, List<PolyVert> poly, int submesh, bool reuse)
        {
            var idx = new int[poly.Count];
            for (int i = 0; i < poly.Count; i++)
            {
                var w = poly[i].Bary;
                if (reuse && w.X > 1 - 1e-9) idx[i] = a;
                else if (reuse && w.Y > 1 - 1e-9) idx[i] = b;
                else if (reuse && w.Z > 1 - 1e-9) idx[i] = c;
                else idx[i] = dst.AddBlend(src, a, b, c, w);
            }
            // the pieces keep the source triangle's winding (clipping preserves vertex order)
            var list = dst.Submeshes[submesh];
            for (int i = 1; i + 1 < poly.Count; i++)
            {
                list.Add(idx[0]); list.Add(idx[i]); list.Add(idx[i + 1]);
            }
        }

        static double Area(List<PolyVert> p)
        {
            double a = 0;
            for (int i = 0; i < p.Count; i++)
            {
                var q = p[(i + 1) % p.Count];
                a += p[i].U * q.V - q.U * p[i].V;
            }
            return Math.Abs(a) / 2;
        }

        /// <summary>Sutherland-Hodgman against one edge's line; keeps the left (inside for a CCW outline) or right side.</summary>
        static List<PolyVert> Clip(List<PolyVert> poly, V2 p0, V2 p1, bool keepLeft)
        {
            var res = new List<PolyVert>();
            int n = poly.Count;
            if (n == 0) return res;
            V2 d = p1 - p0;
            double Side(PolyVert q)
            {
                double s = V2.Cross(d, new V2(q.U - p0.X, q.V - p0.Y));
                return keepLeft ? s : -s;
            }
            for (int i = 0; i < n; i++)
            {
                var cur = poly[i];
                var nxt = poly[(i + 1) % n];
                double sc = Side(cur), sn = Side(nxt);
                bool inC = sc >= 0, inN = sn >= 0;
                if (inC) res.Add(cur);
                if (inC != inN)
                {
                    double t = sc / (sc - sn);
                    res.Add(new PolyVert
                    {
                        Bary = V3.Lerp(cur.Bary, nxt.Bary, t),
                        U = cur.U + (nxt.U - cur.U) * t,
                        V = cur.V + (nxt.V - cur.V) * t,
                        W = cur.W + (nxt.W - cur.W) * t,
                    });
                }
            }
            return res;
        }

        static bool Barycentric(V2 p, V2 a, V2 b, V2 c, out V3 bary)
        {
            double det = V2.Cross(b - a, c - a);
            bary = default(V3);
            if (Math.Abs(det) < 1e-14) return false;
            double l1 = V2.Cross(p - a, c - a) / det;
            double l2 = V2.Cross(b - a, p - a) / det;
            double l0 = 1 - l1 - l2;
            const double eps = -1e-6;
            if (l0 < eps || l1 < eps || l2 < eps) return false;
            bary = new V3(l0, l1, l2);
            return true;
        }
    }
}
