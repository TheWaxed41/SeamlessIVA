using System;
using System.Collections.Generic;
using SeamlessIVA.Core;

namespace SeamlessIVA.Tests
{
    static class Program
    {
        static int passed, failed;

        static void Check(bool ok, string what)
        {
            if (ok) passed++;
            else
            {
                failed++;
                Console.WriteLine("FAIL: " + what);
            }
        }

        static void Near(double a, double b, double tol, string what) => Check(Math.Abs(a - b) <= tol, what + " (" + a + " vs " + b + ")");

        static int Main()
        {
            AffineTests();
            OutlineTests();
            FlatPanelCut();
            CurvedCut();
            MirroredCut();
            ShellCut();
            MotionTests();
            ConfigTests();
            DeepCurveCut();
            EdgeFrame();
            EdgeUvPull();
            LeafRimCut();
            IslandCut();
            SideOnFaces();
            LoftedFrame();
            HullLining();
            TwoDoorsInOneHull();
            LiningCarve();
            BoundFlatFaces();
            ShellNearHullOnly();
            BoundTests();
            HullPaintTests();
            IvaRingTests();
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }

        static void IvaRingTests()
        {
            // a frame's edge: a square ring of points 0.2 out, its cabin side at w -0.05 (uv 0.9, 0.1) and its back
            // at w -0.02 (uv 0.1, 0.9)
            var like = new List<V3>();
            var uv = new List<V2>();
            for (int k = 0; k < 16; k++)
            {
                double a = 2 * Math.PI * k / 16;
                var p = new V2(Math.Cos(a) * 0.2, Math.Sin(a) * 0.2);
                like.Add(new V3(p.X, p.Y, -0.05)); uv.Add(new V2(0.9, 0.1));
                like.Add(new V3(p.X, p.Y, -0.02)); uv.Add(new V2(0.1, 0.9));
            }
            var spec = new IvaRing.Spec
            {
                Inner = DoorShape.ParseOutline("-0.2,-0.2; 0.2,-0.2; 0.2,0.2; -0.2,0.2"),
                Outer = DoorShape.ParseOutline("-0.25,-0.25; 0.25,-0.25; 0.25,0.25; -0.25,0.25"),
                Like = "frame",
            };
            var m = IvaRing.Build(spec, like, uv, 32);
            Check(m != null && m.TriangleCount == 32 * 4, "ring: two faces of 32 quads (" + (m == null ? 0 : m.TriangleCount) + ")");
            if (m == null) return;
            bool cabin = true, uvs = true, tucked = true;
            for (int i = 0; i < m.VertexCount; i++)
            {
                cabin &= Math.Abs(m.Positions[i].Z - (-0.05 + IvaRing.Behind)) < 1e-9;
                uvs &= Math.Abs(m.Uv[i].X - 0.9) < 1e-9 && Math.Abs(m.Uv[i].Y - 0.1) < 1e-9;
            }
            // inner points (even) sit Tuck inside the inner outline; outer (odd) on the outer one
            for (int k = 0; k < 32; k++)
            {
                var pi = m.Positions[2 * k]; var po = m.Positions[2 * k + 1];
                double ri = Math.Max(Math.Abs(pi.X), Math.Abs(pi.Y)), ro = Math.Max(Math.Abs(po.X), Math.Abs(po.Y));
                tucked &= ri < 0.2 && ri > 0.2 - IvaRing.Tuck - 0.001 && Math.Abs(ro - 0.25) < 1e-6;
            }
            Check(cabin, "ring at the frame's cabin side, just behind it");
            Check(uvs, "ring takes the cabin side's uv");
            Check(tucked, "ring from just under the inner outline to the outer");
            var values = new Dictionary<string, string>
            {
                ["doorName"] = "hatch", ["meshes"] = "Hull", ["center"] = "0, 0, 0", ["normal"] = "0, 0, -1", ["up"] = "0, 1, 0",
                ["outline"] = "-0.2,-0.2; 0.2,-0.2; 0.2,0.2; -0.2,0.2", ["hinge"] = "left",
                ["ivaRingInner"] = "-0.2,-0.2; 0.2,-0.2; 0.2,0.2; -0.2,0.2", ["ivaRingOuter"] = "-0.25,-0.25; 0.25,-0.25; 0.25,0.25; -0.25,0.25",
                ["ivaRingLike"] = "Hatch_Plane_Frame", ["carve"] = "shut", ["carveOutline"] = "outline", ["carveDepth"] = "0.03",
                ["jambInner"] = "-0.3,-0.3; 0.3,-0.3; 0.3,0.3; -0.3,0.3", ["jambInnerBelow"] = "0.003",
            };
            var c = DoorConfig.Read(k => values.TryGetValue(k, out var v) ? v : null);
            Check(Math.Abs(c.Shape.JambInnerBelow - 0.003) < 1e-12, "jambInnerBelow read");
            Check(Math.Abs(c.BoundInset - 0.003) < 1e-12 && c.Shape.JambInnerEdge == null && Math.Abs(c.Shape.JambTop - 0.001) < 1e-12,
                  "boundInset, jambTop defaults; a u, v jambInner has no edge depths");
            values["boundInset"] = "0";
            values["jambTop"] = "-0.0005";
            values["jambInner"] = "-0.3,-0.3,-0.01; 0.3,-0.3,-0.02; 0.3,0.3,-0.03; -0.3,0.3,-0.04";
            var ce = DoorConfig.Read(k => values.TryGetValue(k, out var v) ? v : null);
            Check(ce.BoundInset == 0 && Math.Abs(ce.Shape.JambTop + 0.0005) < 1e-12, "boundInset, jambTop read");
            Check(ce.Shape.JambInnerEdge != null && ce.Shape.JambInnerEdge.Count == 4 && Math.Abs(ce.Shape.JambInnerEdge[2].Z + 0.03) < 1e-12
                  && ce.Shape.JambInner.Count == 4 && Math.Abs(ce.Shape.JambInner[1].X - 0.3) < 1e-12, "jambInner as u, v, w: edge depths kept");
            values.Remove("boundInset"); values.Remove("jambTop");
            values["jambInner"] = "-0.3,-0.3; 0.3,-0.3; 0.3,0.3; -0.3,0.3";
            Check(c.Ring.Any && c.AnyIvaWork, "ivaRing keys read");
            Check(c.Carve && c.CarveShut && c.CarveOutline == c.Shape.Outline && Math.Abs(c.CarveDepthOrDoorway - 0.03) < 1e-12,
                  "carve = shut, carveOutline = outline, carveDepth read");
            Check(c.CarveShape.JambInner == null, "carving to the outline ignores jambInner");
            values["carve"] = "false";
            var off = DoorConfig.Read(k => values.TryGetValue(k, out var v) ? v : null);
            Check(!off.Carve && !off.CarveShut, "carve = false read");
        }

        static void HullPaintTests()
        {
            // a 1 m panel facing -z with uv == (x, y), a door in its middle (u = x - 0.5, v = y - 0.5)
            var m = new MeshData { Uv = new List<V2>() };
            foreach (var p in new[] { new V3(0, 0, 0), new V3(1, 0, 0), new V3(1, 1, 0), new V3(0, 1, 0) })
            {
                m.Positions.Add(p);
                m.Uv.Add(new V2(p.X, p.Y));
            }
            m.Submeshes.Add(new List<int> { 0, 2, 1, 0, 3, 2 });
            var shape = new DoorShape { Center = new V3(0.5, 0.5, 0), Normal = new V3(0, 0, -1), Up = new V3(0, 1, 0) };
            Check(V3.Dot(V3.Cross(m.Positions[2] - m.Positions[0], m.Positions[1] - m.Positions[0]), shape.N) > 0, "test panel faces out");
            shape.Outline = DoorShape.ParseOutline("-0.2,-0.2; 0.2,-0.2; 0.2,0.2; -0.2,0.2");
            var spec = PaintSpec.Read(k => k switch
            {
                "paintClear" => "-0.45,0.25; -0.25,0.25; -0.25,0.45; -0.45,0.45",
                "paintLine" => "0.04",
                "paintWindow" => "0, 0, 0.2, 0.1",
                _ => null,
            });
            Check(spec.Any && spec.Clear.Count == 1 && spec.Window, "paint keys read");
            const int n = 200;   // 5 mm pixels
            var img = new RgbaImage(n, n);
            for (int i = 0; i < img.Px.Length; i++) img.Px[i] = 0.6f;
            // a dark blob to paint out, centred on (u, v) = (-0.35, 0.35)
            int Px(double u, double v) => (int)((v + 0.5) * n) * n + (int)((u + 0.5) * n);
            for (int y = 160; y < 180; y++)
                for (int x = 20; x < 40; x++)
                    img.Px[(y * n + x) * 4] = img.Px[(y * n + x) * 4 + 1] = 0.1f;
            spec.Bounds(shape.Outline, out double minU, out double maxU, out double minV, out double maxV);
            var map = PixelMap.Build(m, Affine.Identity, shape, n, n, -1, -0.5, 0.5, -0.5, 0.5);
            Near(map.MetresPerPixel, 0.005, 1e-9, "pixel size on the hull");
            Check(map.At.Count == n * n, "every pixel of the panel mapped (" + map.At.Count + ")");
            Near(map.At[Px(0.1, -0.3)].X, 0.1, 0.006, "pixel maps to its u");
            Near(map.At[Px(0.1, -0.3)].Y, -0.3, 0.006, "pixel maps to its v");
            HullPaint.Paint(img, false, new List<HullPaint.Job> { new HullPaint.Job { Map = map, Outline = shape.Outline, Spec = spec } });
            Near(img.Px[Px(-0.35, 0.35) * 4], 0.6, 0.01, "blob painted out");
            Near(img.Px[Px(0.22, 0) * 4], spec.LineColor.X, 0.01, "line just outside the outline");
            Near(img.Px[Px(0.18, 0) * 4], 0.6, 0.01, "inside the outline untouched");
            Near(img.Px[Px(0.3, 0) * 4], 0.6, 0.01, "past the line untouched");
            Near(img.Px[Px(0, 0) * 4 + 2], spec.GlassColor.Z, 0.01, "glass in the window's middle");
            Near(img.Px[Px(0.09, 0) * 4], spec.LineColor.X, 0.02, "window frame");
            var glow = new RgbaImage(n, n);
            HullPaint.Paint(glow, true, new List<HullPaint.Job> { new HullPaint.Job { Map = map, Outline = shape.Outline, Spec = spec } });
            Near(glow.Px[Px(0, 0) * 4], spec.Glow, 0.01, "glass glows");
            Near(glow.Px[Px(0.22, 0) * 4], 0, 1e-6, "line dark in the glow");
            Near(HullPaint.RoundedBox(new V2(0.3, 0), new V2(0.2, 0.1), 0.03), 0.1, 1e-9, "rounded box distance");
            Near(HullPaint.SignedDistance(shape.Outline, new V2(0, 0)), -0.2, 1e-9, "signed distance inside");

            // paintFill: a ring inside the outline painted the colour at paintFillLike, only where it is lighter
            // than paintFillLighter; the emissive texture then left alone
            var fs = PaintSpec.Read(k => k switch
            {
                "paintFill" => "-0.2,-0.2; 0.2,-0.2; 0.2,0.2; -0.2,0.2; -0.2,-0.2; -0.1,-0.1; -0.1,0.1; 0.1,0.1; 0.1,-0.1; -0.1,-0.1",
                "paintFillLike" => "0.3, 0.3",
                "paintFillLighter" => "0.4",
                _ => null,
            });
            Check(fs.Any && fs.Fill.Count == 1 && Math.Abs(fs.FillLighter - 0.4) < 1e-12 && fs.MinFacing < 0.3, "paintFill keys read");
            var fi = new RgbaImage(n, n);
            for (int i = 0; i < fi.Px.Length; i++) fi.Px[i] = 0.8f;
            for (int dy = -2; dy <= 2; dy++)                                       // the colour to copy
                for (int c = 0; c < 3; c++) fi.Px[(Px(0.3, 0.3) + dy * n + dy) * 4 + c] = fi.Px[(Px(0.3, 0.3) + dy * n) * 4 + c] = fi.Px[(Px(0.3, 0.3) + dy) * 4 + c] = 0.2f;
            for (int c = 0; c < 3; c++) fi.Px[Px(0.15, 0.15) * 4 + c] = 0.3f;   // darker than the limit: kept
            HullPaint.Paint(fi, false, new List<HullPaint.Job> { new HullPaint.Job { Map = map, Outline = shape.Outline, Spec = fs } });
            Near(fi.Px[Px(-0.15, 0) * 4], 0.2, 1e-6, "ring filled");
            Near(fi.Px[Px(0.15, 0.15) * 4], 0.3, 1e-6, "dark pixel in the ring kept");
            Near(fi.Px[Px(0, 0) * 4], 0.8, 1e-6, "inside the ring untouched");
            Near(fi.Px[Px(0.3, 0) * 4], 0.8, 1e-6, "outside the ring untouched");
            var fg = new RgbaImage(n, n);
            for (int i = 0; i < fg.Px.Length; i++) fg.Px[i] = 0.8f;
            HullPaint.Paint(fg, true, new List<HullPaint.Job> { new HullPaint.Job { Map = map, Outline = shape.Outline, Spec = fs } });
            Near(fg.Px[Px(-0.15, 0) * 4], 0.8, 1e-6, "lighter-only fill leaves the glow alone");
        }

        static void EdgeUvPull()
        {
            // a flat grid with uv == (x, y): with edgeUvPull the leaf's cut vertices take the texture 4 mm inside
            // the outline and the hull's 4 mm outside; leafPlainAt colours the leaf's edge from its own point
            var grid = Grid(2, 20);
            for (int i = 0; i < grid.VertexCount; i++) grid.Uv[i] = new V2(grid.Positions[i].X, grid.Positions[i].Y);
            var shape = Square(0.25);
            shape.EdgeUvPull = 0.004;
            shape.LeafThickness = 0.01;
            shape.PlainAt = new V2(0.2, 0);
            shape.LeafPlainAt = new V2(-0.2, 0.1);
            var r = HullCutter.Cut(grid, Affine.Identity, shape, CutFacing.Outward);
            Check(r.Ok, "pulled cut ok: " + r.Problem);
            if (!r.Ok) return;
            double leafWorst = 0, hullWorst = 0;
            int leafN = 0, hullN = 0;
            bool edgeColour = false;
            for (int i = 0; i < r.Leaf.VertexCount; i++)
            {
                var p = r.Leaf.Positions[i];
                var uv = r.Leaf.Uv[i];
                if (Math.Abs(uv.X + 0.2) < 1e-9 && Math.Abs(uv.Y - 0.1) < 1e-9) { edgeColour = true; continue; }
                if (Math.Abs(p.Z) > 1e-6 || Math.Abs(Math.Max(Math.Abs(p.X), Math.Abs(p.Y)) - 0.25) > 1e-6) continue;
                leafN++;
                leafWorst = Math.Max(leafWorst, Math.Abs(Math.Max(Math.Abs(uv.X), Math.Abs(uv.Y)) - 0.246));
            }
            for (int i = grid.VertexCount; i < r.Hull.VertexCount; i++)
            {
                var p = r.Hull.Positions[i];
                if (Math.Abs(p.Z) > 1e-6 || Math.Abs(Math.Max(Math.Abs(p.X), Math.Abs(p.Y)) - 0.25) > 1e-6) continue;
                var uv = r.Hull.Uv[i];
                hullN++;
                hullWorst = Math.Max(hullWorst, Math.Abs(Math.Max(Math.Abs(uv.X), Math.Abs(uv.Y)) - 0.254));
            }
            Check(leafN > 0 && leafWorst < 1e-6, "leaf's cut texture 4 mm in (" + leafN + ", " + leafWorst + ")");
            Check(hullN > 0 && hullWorst < 1e-6, "hull's cut texture 4 mm out (" + hullN + ", " + hullWorst + ")");
            Check(edgeColour, "leaf's edge takes leafPlainAt's texture");
        }

        static MeshData Merge(MeshData a, MeshData b)
        {
            var m = a.Clone();
            int off = m.VertexCount;
            m.Positions.AddRange(b.Positions);
            m.Normals?.AddRange(b.Normals);
            m.Uv?.AddRange(b.Uv);
            m.Tangents?.AddRange(b.Tangents);
            foreach (var i in b.Submeshes[0]) m.Submeshes[0].Add(i + off);
            return m;
        }

        static MeshData Shifted(MeshData g, double dz)
        {
            var m = g.Clone();
            for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] = m.Positions[i] + new V3(0, 0, dz);
            return m;
        }

        static void DeepCurveCut()
        {
            // a hull curving away from the door plane by 20 cm at the door's sides (more than DepthIn below the
            // plane), as the Mk1 pod's does: the whole door must still come out, following the surface
            var grid = Grid(2, 40, (x, y) => -0.3 + x * x);
            var shape = Square(0.45);
            shape.Center = new V3(0, 0, -0.3);
            var r = HullCutter.Cut(grid, Affine.Identity, shape, CutFacing.Outward);
            Check(r.Ok, "deep curve cut ok: " + r.Problem);
            if (!r.Ok) return;
            Check(r.Residue == 0, "nothing of the curved door left in the hole (" + r.Residue + ")");
            Near(r.Skin.W(0.45, 0), -0.2025, 0.01, "surface map follows the curve");
            // the jamb's outer edge sits on the surface at the door's sides too
            double worst = 0;
            foreach (var p in r.Jamb.Positions)
            {
                double d = p.Z - (-0.3 + p.X * p.X);
                if (d < 0.01) worst = Math.Max(worst, Math.Abs(d));
            }
            Check(worst < 0.006, "deep jamb follows the curve (" + worst + ")");
            // the hinge runs along the door's real edge (x = -0.45, on the surface), not out at the door plane
            Near(r.HingePoint.X, -0.45, 0.002, "curved hinge on the edge (x)");
            Near(r.HingePoint.Z, -0.3 + 0.2025, 0.003, "curved hinge on the surface (z)");
            Near(Math.Abs(r.HingeAxis.Y), 1, 1e-3, "curved hinge along the edge");
            Check(r.HingeError < 0.003, "edge on the hinge line (" + r.HingeError + ")");
        }

        static void EdgeFrame()
        {
            // a hull curving up towards the door's sides (w = 0.3 x^2, door facing -z): a frame from the cut to an
            // inner edge given with its depth (on the hull at its corners) must end 1.5 mm under that edge and stay
            // under the hull between (a straight run would stand above this hull)
            var grid = Grid(2, 40, (x, y) => -0.3 * x * x);
            var shape = Square(0.2);
            shape.JambDepth = 0.04;
            shape.JambInnerBelow = 0.0015;
            shape.JambInnerEdge = new List<V3>();
            shape.JambInner = new List<V2>();
            foreach (var (x, y) in new[] { (-0.15, -0.15), (0.15, -0.15), (0.15, 0.15), (-0.15, 0.15) })
            {
                shape.JambInnerEdge.Add(new V3(x, y, 0.3 * x * x));
                shape.JambInner.Add(new V2(x, y));
            }
            var r = HullCutter.Cut(grid, Affine.Identity, shape, CutFacing.Outward);
            Check(r.Ok, "edge frame cut ok: " + r.Problem);
            if (!r.Ok) return;
            double above = double.MinValue, endErr = 0;
            int ends = 0;
            foreach (var p in r.Jamb.Positions)
            {
                double w = -p.Z, hull = 0.3 * p.X * p.X;
                bool atTop = Math.Abs(Math.Max(Math.Abs(p.X), Math.Abs(p.Y)) - 0.2) < 1e-6;
                if (!atTop) above = Math.Max(above, w - hull);
                // the corners of the frame's end (not the run on straight in behind it)
                if (Math.Abs(Math.Abs(p.X) - 0.15) < 1e-6 && Math.Abs(Math.Abs(p.Y) - 0.15) < 1e-6 && w > 0.3 * 0.0225 - 0.01)
                {
                    ends++;
                    endErr = Math.Max(endErr, Math.Abs(w - (0.3 * 0.0225 - 0.0015)));
                }
            }
            // (the grid's flat cells sit up to 0.2 mm under the curve)
            Check(above <= -0.0005 + 0.00025, "edge frame stays under the hull (" + above + ")");
            Check(endErr < 0.0003 || ends == 0, "edge frame ends 1.5 mm under the edge's corners (" + endErr + ")");
            Check(ends > 0, "edge frame reaches the edge");
        }

        static void LeafRimCut()
        {
            // a flat panel, a 0.5 m door, a rim from its edge in to a 0.3 m square: the rim's back lies 2 cm in,
            // facing in, only outside the inner square, with walls at both edges and no open edge left
            var grid = Grid(2, 20);
            for (int i = 0; i < grid.VertexCount; i++) grid.Uv[i] = new V2(grid.Positions[i].X, grid.Positions[i].Y);
            var shape = Square(0.25);
            shape.LeafBack = false;
            shape.LeafThickness = 0.02;
            shape.LeafRim = DoorShape.ParseOutline("-0.15,-0.15; 0.15,-0.15; 0.15,0.15; -0.15,0.15");
            var r = HullCutter.Cut(grid, Affine.Identity, shape, CutFacing.Outward);
            Check(r.Ok, "rim cut ok: " + r.Problem);
            if (!r.Ok) return;
            int backTris = 0, inside = 0;
            var tris = r.Leaf.Submeshes[0];
            // the front's winding (towards its outside, -z), from a triangle of the leaf's front in its middle
            double frontSign = 0;
            for (int t = 0; t + 2 < tris.Count && frontSign == 0; t += 3)
            {
                V3 a = r.Leaf.Positions[tris[t]], b = r.Leaf.Positions[tris[t + 1]], c = r.Leaf.Positions[tris[t + 2]];
                if (Math.Abs(a.Z) + Math.Abs(b.Z) + Math.Abs(c.Z) < 1e-9 && Math.Abs(a.X) < 0.1 && Math.Abs(a.Y) < 0.1)
                    frontSign = Math.Sign(V3.Cross(b - a, c - a).Z);
            }
            Check(frontSign != 0, "rim test: front found");
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                V3 a = r.Leaf.Positions[tris[t]], b = r.Leaf.Positions[tris[t + 1]], c = r.Leaf.Positions[tris[t + 2]];
                if (Math.Abs(a.Z - 0.02) > 1e-9 || Math.Abs(b.Z - 0.02) > 1e-9 || Math.Abs(c.Z - 0.02) > 1e-9) continue;
                if (V3.Cross(b - a, c - a).Length < 1e-12) continue;   // a sliver from the clipping: no area
                backTris++;
                var mid = (a + b + c) * (1.0 / 3);
                if (Math.Abs(mid.X) < 0.15 - 1e-6 && Math.Abs(mid.Y) < 0.15 - 1e-6) inside++;
                // wound the other way from the front: it faces in
                if (Math.Sign(V3.Cross(b - a, c - a).Z) != -frontSign) { Check(false, "rim back faces in: " + a + " " + b + " " + c); return; }
            }
            Check(backTris > 0 && inside == 0, "rim back only between the cut and its edge (" + backTris + ", " + inside + " inside)");
            // every edge of the leaf's rim and walls is shared (nothing open to see through), other than the front's
            var count = new Dictionary<(long, long), int>();
            long K(V3 p) => (long)Math.Round(p.X * 1e5) * 1000003L + (long)Math.Round(p.Y * 1e5) * 7919L + (long)Math.Round(p.Z * 1e5);
            for (int t = 0; t + 2 < tris.Count; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    long ka = K(r.Leaf.Positions[tris[t + e]]), kb = K(r.Leaf.Positions[tris[t + (e + 1) % 3]]);
                    if (ka == kb) continue;   // a sliver's zero-length edge
                    var key = ka < kb ? (ka, kb) : (kb, ka);
                    count[key] = count.TryGetValue(key, out var n) ? n + 1 : 1;
                }
            // every edge is shared: the front's and the back's open edges are the walls' (the walls are two-sided,
            // so theirs are shared too)
            int open = 0;
            foreach (var kv in count) if (kv.Value == 1) open++;
            Check(open == 0, "rim closed: " + open + " open edges");
        }

        static void IslandCut()
        {
            // a hull, a window ring standing 15 cm in (its own piece, inside the outline) and a strut 15 cm in that
            // runs past the outline: with IslandDepth the ring goes with the door and the strut stays
            var hull = Grid(2, 10);
            var ring = Shifted(Grid(0.1, 2), 0.14);
            var strut = Shifted(Grid(1.6, 2), 0.15);
            for (int i = 0; i < strut.Positions.Count; i++) strut.Positions[i] = new V3(strut.Positions[i].X * 0.05, strut.Positions[i].Y, strut.Positions[i].Z);
            var m = Merge(Merge(hull, ring), strut);
            var shape = Square(0.35);
            var plain = HullCutter.Cut(m, Affine.Identity, shape, CutFacing.Outward);
            Check(plain.Ok && plain.IslandTriangles == 0, "no pieces without IslandDepth");
            shape.IslandDepth = 0.25;
            var r = HullCutter.Cut(m, Affine.Identity, shape, CutFacing.Outward);
            Check(r.Ok, "island cut ok: " + r.Problem);
            if (!r.Ok) return;
            Check(r.IslandTriangles == ring.TriangleCount, "the ring goes with the door (" + r.IslandTriangles + ")");
            int strutStart = hull.VertexCount + ring.VertexCount, left = 0;
            var tris = r.Hull.Submeshes[0];
            for (int i = 0; i + 2 < tris.Count; i += 3) if (tris[i] >= strutStart && tris[i] < strutStart + strut.VertexCount) left++;
            Check(left == strut.TriangleCount, "the strut stays (" + left + " of " + strut.TriangleCount + ")");
            shape.LeafBack = false;
            var nb = HullCutter.Cut(m, Affine.Identity, shape, CutFacing.Outward);
            Near(Area3(r.Leaf) - Area3(nb.Leaf), 0.49 + 0.01, 1e-6, "no back face when LeafBack is off");
        }

        static void SideOnFaces()
        {
            // a ridge's side standing straight out of the hull (edge-on to the door, so it has no area in the door's
            // plane): inside the outline it goes with the door, outside it stays with the hull
            var hull = Grid(2, 10);
            var m = Merge(hull, Wall(0.1, 0.03));
            m = Merge(m, Wall(0.6, 0.03));
            var r = HullCutter.Cut(m, Affine.Identity, Square(0.35), CutFacing.Outward);
            Check(r.Ok, "side-on cut ok: " + r.Problem);
            if (!r.Ok) return;
            Check(r.Residue == 0, "nothing side-on left in the hole (" + r.Residue + ")");
            int wallStart = hull.VertexCount, inHull = 0;
            var tris = r.Hull.Submeshes[0];
            for (int i = 0; i + 2 < tris.Count; i += 3)
                if (tris[i] >= wallStart && tris[i] < wallStart + 8 && tris[i + 1] >= wallStart && tris[i + 1] < wallStart + 8) inHull++;
            Check(inHull == 2, "the wall outside the outline stays with the hull (" + inHull + " triangles)");
        }

        // a 0.2 m wide wall at y, in the x-z plane, from the hull (z = 0) out to z = -height
        static MeshData Wall(double y, double height)
        {
            var m = new MeshData { Normals = new List<V3>(), Uv = new List<V2>(), Tangents = new List<V4>() };
            m.Submeshes.Add(new List<int>());
            foreach (var p in new[] { new V3(-0.1, y, 0), new V3(0.1, y, 0), new V3(-0.1, y, -height), new V3(0.1, y, -height) })
            {
                m.Positions.Add(p); m.Normals.Add(new V3(0, 1, 0)); m.Uv.Add(new V2(p.X, p.Y)); m.Tangents.Add(new V4(1, 0, 0, 1));
            }
            m.Submeshes[0].AddRange(new[] { 0, 1, 2, 1, 3, 2 });
            return m;
        }

        static void ShellNearHullOnly()
        {
            // outside hull at z = 0 (facing -z); inside: a shell wall 1 cm in (facing +z, the cabin) and a dashboard
            // plate 20 cm in, partly inside the door's outline: the inside cut takes the wall and leaves the plate
            var hull = Grid(2, 10);
            var outside = HullCutter.Cut(hull, Affine.Identity, Square(0.35), CutFacing.Outward);
            Check(outside.Ok, "outside cut for the shell test: " + outside.Problem);
            if (!outside.Ok) return;
            var wall = Shifted(Grid(2, 10), 0.01);
            foreach (var t in wall.Submeshes)
                for (int i = 0; i + 2 < t.Count; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
            var dash = Shifted(Grid(0.4, 4), 0.2);
            var iva = Merge(wall, dash);
            int dashTris = dash.TriangleCount;
            var shape = Square(0.35);
            shape.LeafThickness = 0;
            shape.DepthIn = 0.06;
            var r = HullCutter.Cut(iva, Affine.Identity, shape, CutFacing.Inward, outside.HingePartA, outside.HingePartB, outside.Skin);
            Check(r.Ok, "shell cut near the hull ok: " + r.Problem);
            if (!r.Ok) return;
            Near(Area3(r.Leaf), 0.49, 1e-9, "the inner door is the wall's piece only");
            // all the dashboard's triangles are still in the "hull" (untouched)
            int off = wall.VertexCount, left = 0;
            var tris = r.Hull.Submeshes[0];
            for (int i = 0; i + 2 < tris.Count; i += 3)
                if (tris[i] >= off && tris[i] < off + dash.VertexCount) left++;
            Check(left == dashTris, "the dashboard is left alone (" + left + " of " + dashTris + ")");
        }

        static void BoundTests()
        {
            var cube = new List<V3>();
            for (int i = 0; i < 8; i++) cube.Add(new V3((i & 1) - 0.5, ((i >> 1) & 1) - 0.5, ((i >> 2) & 1) - 0.5));
            var bound = new ConvexBound(cube);
            Check(bound.Contains(new V3(0.49, 0.49, 0.49)), "bound holds the cube");
            Check(!bound.Contains(new V3(0.7, 0, 0)), "bound is tight enough");
            var inside = Shifted(Grid(0.6, 3), 0);
            Check(bound.Clip(inside, Affine.Identity, out _) == inside, "a mesh inside comes back as it is");
            Check(bound.Clip(Shifted(Grid(0.4, 2), 2), Affine.Identity, out _) == null, "a mesh outside goes");
            // a plate from x = -0.4 to 0.9: clipped near the cube's face, the rest untouched
            var plate = Grid(1.3, 13);
            for (int i = 0; i < plate.Positions.Count; i++) plate.Positions[i] = plate.Positions[i] + new V3(0.25, 0, 0);
            var c = bound.Clip(plate, Affine.Identity, out int n);
            Check(c != null && n > 0, "plate clipped");
            if (c == null) return;
            double maxX = double.MinValue, minX = double.MaxValue;
            foreach (var t in c.Submeshes[0]) { maxX = Math.Max(maxX, c.Positions[t].X); minX = Math.Min(minX, c.Positions[t].X); }
            Check(maxX > 0.5 && maxX < 0.62, "clipped at the cube's face (" + maxX + ")");
            Near(minX, -0.4, 1e-9, "the inside part untouched");
        }

        static void ConfigTests()
        {
            var values = new Dictionary<string, string>
            {
                ["doorName"] = "hatch", ["airlockName"] = "airlock", ["meshes"] = "Hull, Hull2", ["meshVertices"] = "1235, 40",
                ["ivaMeshes"] = "shell", ["center"] = "0, 0.124, -0.447", ["normal"] = "0, 0.33, -0.95", ["up"] = "0, 0.95, 0.33",
                ["offset"] = "0, 0.01", ["bottomWidth"] = "0.27", ["topWidth"] = "0.19", ["height"] = "0.456", ["corner"] = "0.015",
                ["hinge"] = "left", ["openAngle"] = "105", ["ivaDepthIn"] = "0.12",
            };
            var c = DoorConfig.Read(k => values.TryGetValue(k, out var v) ? v : null);
            Check(c.Meshes.Count == 2 && c.Meshes[1] == "Hull2", "mesh list");
            Check(c.MeshVertices.Count == 2 && c.MeshVertices[0] == 1235, "vertex counts");
            Near(c.OpenAngle, 105, 1e-9, "open angle");
            Near(c.IvaShape.DepthIn, 0.12, 1e-9, "iva depth in");
            Check(c.IvaShape.Outline.Count == c.Shape.Outline.Count, "iva outline copied");
            Check(c.Shape.ConvexCcwOutline(out var problem) != null, "trapezoid outline usable: " + problem);
            // left hinge on a slanted side: the hinge runs from the bottom-left towards the top-left corner
            Check(c.Shape.HingeA.X < 0 && c.Shape.HingeB.X < 0 && c.Shape.HingeB.Y > c.Shape.HingeA.Y, "left hinge on the left side");
            Check(c.Shape.HingeA.X < c.Shape.HingeB.X, "hinge follows the slant");

            values.Remove("bottomWidth"); values.Remove("topWidth"); values.Remove("height");
            values["outline"] = "-0.4,-0.1; 0,-0.17; 0.4,-0.1; 0.3,0.5; -0.3,0.5";
            c = DoorConfig.Read(k => values.TryGetValue(k, out var v) ? v : null);
            Check(c.Shape.Outline.Count == 5, "explicit outline");
            values["hinge"] = "sideways";
            bool threw = false;
            try { DoorConfig.Read(k => values.TryGetValue(k, out var v) ? v : null); } catch (FormatException) { threw = true; }
            Check(threw, "bad hinge refused");
            values["hinge"] = "left";

            values["title"] = "left hatch"; values["attachNode"] = "top"; values["ivaHatchHinge"] = "Right"; values["ivaHatchAngle"] = "-90";
            values["jambInner"] = "-0.2,-0.2; 0.2,-0.2; 0.2,0.2; -0.2,0.2";
            c = DoorConfig.Read(k => values.TryGetValue(k, out var v) ? v : null);
            Check(c.Title == "left hatch" && c.AttachNode == "top", "title and attach node");
            Check(c.IvaHatch == "auto" && c.IvaHatchHinge == "right", "inside hatch defaults and hinge");
            Near(c.IvaHatchAngle, -90, 1e-9, "inside hatch angle");
            Check(c.Shape.JambInner != null && c.Shape.JambInner.Count == 4, "frame's inner outline");
            values["ivaHatchHinge"] = "middle";
            threw = false;
            try { DoorConfig.Read(k => values.TryGetValue(k, out var v) ? v : null); } catch (FormatException) { threw = true; }
            Check(threw, "bad inside hatch hinge refused");
        }

        static void TwoDoorsInOneHull()
        {
            // a part's doors cut its hull one after another: the second cuts the hull the first left
            var a = Square(0.2); a.Center = new V3(-0.5, 0, 0);
            var b = Square(0.2); b.Center = new V3(0.5, 0, 0);
            var first = HullCutter.Cut(Grid(2, 20), Affine.Identity, a, CutFacing.Outward);
            Check(first.Ok, "first door: " + first.Problem);
            if (!first.Ok) return;
            var second = HullCutter.Cut(first.Hull, Affine.Identity, b, CutFacing.Outward);
            Check(second.Ok, "second door in the cut hull: " + second.Problem);
            if (!second.Ok) return;
            bool InHole(V3 p, V3 c) => Math.Abs(p.X - c.X) < 0.199 && Math.Abs(p.Y - c.Y) < 0.199;
            int inA = 0, inB = 0;
            var pos = second.Hull.Positions;
            foreach (var sub in second.Hull.Submeshes)
            for (int k = 0; k + 2 < sub.Count; k += 3)
            {
                var m = (pos[sub[k]] + pos[sub[k + 1]] + pos[sub[k + 2]]) * (1.0 / 3);
                if (InHole(m, a.Center)) inA++;
                if (InHole(m, b.Center)) inB++;
            }
            Check(inA == 0 && inB == 0, $"both holes stay open ({inA}, {inB} triangles in them)");
            Check(second.Residue == 0, "nothing left in the second hole");
        }

        static double MeshArea(MeshData m)
        {
            double area = 0;
            foreach (var sub in m.Submeshes)
                for (int k = 0; k + 2 < sub.Count; k += 3)
                    area += V3.Cross(m.Positions[sub[k + 1]] - m.Positions[sub[k]], m.Positions[sub[k + 2]] - m.Positions[sub[k]]).Length / 2;
            return area;
        }

        static void BoundFlatFaces()
        {
            // a box 1.0 x 1.0 x 0.4, turned 7 degrees about y so no spread direction lines up with its faces
            var pts = new List<V3>();
            double ang = 7 * Math.PI / 180, ca = Math.Cos(ang), sa = Math.Sin(ang);
            for (int i = 0; i < 8; i++)
            {
                double x = (i & 1) == 0 ? -0.5 : 0.5, y = (i & 2) == 0 ? -0.2 : 0.2, z = (i & 4) == 0 ? -0.5 : 0.5;
                pts.Add(new V3(x * ca + z * sa, y, -x * sa + z * ca));
            }
            V3 faceN = new V3(sa, 0, ca); // the +z face's normal, turned
            var probe = faceN * 0.51;     // 1 cm off the face's middle
            var spread = new ConvexBound(pts, 400, 0);
            var faces = new ConvexBound(pts, new List<V3> { faceN, -faceN, new V3(ca, 0, -sa), new V3(-ca, 0, sa), new V3(0, 1, 0), new V3(0, -1, 0) }, 400, 0);
            Check(faces.Contains(faceN * 0.49), "just inside a face: inside");
            Check(!faces.Contains(probe), "1 cm off a face: outside with the face's own plane");
            Check(spread.PlaneCount == 400 && faces.PlaneCount > 400, "face directions added");
        }

        static void LiningCarve()
        {
            // a frame from a 0.4 m square hole to a 0.2 m square 0.2 m in (door facing -z, so w = -z)
            var shape = Square(0.2);
            shape.JambInner = new List<V2> { new V2(-0.1, -0.1), new V2(0.1, -0.1), new V2(0.1, 0.1), new V2(-0.1, 0.1) };
            var region = Carve.Lining(shape, (u, v) => 0, 0.2, 0);
            int tris = 0;
            MeshData Carved(double z)
            {
                var sheet = Grid(2, 7); // cells not lined up with the doorway, so triangles are cut
                for (int i = 0; i < sheet.Positions.Count; i++) sheet.Positions[i] = sheet.Positions[i] + new V3(0, 0, z);
                var r = Carve.Without(sheet, Affine.Identity, region, out _);
                tris = r?.TriangleCount ?? 0;
                return r;
            }
            double full = MeshArea(Grid(2, 7));
            // half way in, the frame is 0.3 m across: only that is taken (a column over the hole took 0.4 m)
            Near(MeshArea(Carved(0.1)), full - 0.09, 1e-6, "lining: half way in");
            Check(tris < 2000, "lining: pieces don't multiply (" + tris + " triangles)");
            Near(MeshArea(Carved(0.19)), full - 0.21 * 0.21, 1e-6, "lining: near its inner end");
            var past = Grid(2, 7);
            for (int i = 0; i < past.Positions.Count; i++) past.Positions[i] = past.Positions[i] + new V3(0, 0, 0.25);
            Check(ReferenceEquals(Carve.Without(past, Affine.Identity, region, out int pc), past) && pc == 0, "lining: past its inner end untouched");
            // straight in: the hole's own square, to its depth
            shape.JambInner = null;
            region = Carve.Lining(shape, (u, v) => 0, 0.2, 0);
            Near(MeshArea(Carved(0.15)), full - 0.16, 1e-6, "straight lining");
            Near(MeshArea(Carved(-0.05)), full - 0.16, 1e-6, "straight lining: outside the surface too");
            // following a hull that falls away to the sides (w = -u^2), 5 cm deep: a sheet at w = -0.1 is below the
            // floor everywhere in the 0.4 m door (u^2 + 0.05 < 0.1 for |u| <= 0.2)
            region = Carve.Lining(shape, (u, v) => -u * u, 0.05, 0);
            Near(MeshArea(Carved(0.1)), full, 1e-9, "curved hull: nothing below the floor taken");
            // at w = -0.06, the floor is deeper only where u^2 > 0.01: |u| > 0.1, two strips 0.1 x 0.4 (to the floor
            // pieces' error)
            Near(MeshArea(Carved(0.06)), full - 0.08, 4e-3, "curved hull: only where the floor is deeper");
            // a convex prism: all of it
            var box = Region.Convex(Carve.Prism(Square(0.2), new List<V2> { new V2(-0.2, -0.2), new V2(0.2, -0.2), new V2(0.2, 0.2), new V2(-0.2, 0.2) }, -0.3, 0.3));
            region = box;
            Near(MeshArea(Carved(0)), full - 0.16, 1e-6, "prism region");
        }

        static void LoftedFrame()
        {
            // a frame from a 0.7 m square hole to a 0.2 m square 0.3 m in, offset 5 cm to the right
            var shape = Square(0.35);
            shape.JambDepth = 0.3;
            shape.JambInner = new List<V2> { new V2(-0.05, -0.1), new V2(0.15, -0.1), new V2(0.15, 0.1), new V2(-0.05, 0.1) };
            var r = HullCutter.Cut(Grid(2, 10), Affine.Identity, shape, CutFacing.Outward);
            Check(r.Ok && r.Jamb != null, "lofted frame cut: " + r.Problem);
            if (!r.Ok || r.Jamb == null) return;
            int deep = 0, onInner = 0, onOuter = 0;
            foreach (var p in r.Jamb.Positions)
            {
                // hull at z = 0 facing -z: inside is +z
                if (p.Z > 0.2)
                {
                    deep++;
                    // the frame's end, and its run on straight in past FreeIVA's hatch face (4.5 cm)
                    Check(Math.Abs(p.Z - 0.3) < 1e-6 || Math.Abs(p.Z - 0.345) < 1e-6, "inner end at the frame's depth (" + p.Z + ")");
                    if (Math.Abs(Math.Max(Math.Abs(p.X - 0.05), Math.Abs(p.Y)) - 0.1) < 1e-6) onInner++;
                }
                else if (Math.Abs(Math.Max(Math.Abs(p.X), Math.Abs(p.Y)) - 0.35) < 1e-6) onOuter++;
            }
            Check(deep > 0 && onInner == deep, "inner end on the inner outline (" + onInner + " of " + deep + ")");
            Check(onOuter > 0, "outer end on the hole");
        }

        static void HullLining()
        {
            // a bound: the box |x|,|y| <= 1, z in [-1, 0]; an interior wall 1 m across standing 0.3 m out of it (z > 0)
            var bound = new ConvexBound(new[] { new V3(-1, -1, -1), new V3(1, -1, -1), new V3(1, 1, -1), new V3(-1, 1, -1),
                new V3(-1, -1, 0), new V3(1, -1, 0), new V3(1, 1, 0), new V3(-1, 1, 0) }, 400, 0);
            var wall = new MeshData { Normals = null };
            wall.Positions.AddRange(new[] { new V3(-0.5, 0, -0.5), new V3(0.5, 0, -0.5), new V3(0.5, 0, 0.3), new V3(-0.5, 0, 0.3) });
            wall.Submeshes.Add(new List<int> { 0, 1, 2, 0, 2, 3 });
            var pts = new List<V3>();
            Lining.AddOutside(bound, wall, Affine.Identity, pts);
            Check(pts.Count > 0, "points where the interior stands out of the hull");
            bool allOut = true;
            foreach (var p in pts) if (p.Z <= 0) allOut = false;
            Check(allOut, "only outside points");
            var inside = new List<V3>();
            wall.Positions[2] = new V3(0.5, 0, -0.1); wall.Positions[3] = new V3(-0.5, 0, -0.1);
            Lining.AddOutside(bound, wall, Affine.Identity, inside);
            Check(inside.Count == 0, "nothing for an interior inside the hull");
            // the hull's top (z = 0, 2 x 2 m, 20 x 20 cells): lined near the wall only, inside out
            var hull = Grid(2, 20);
            var lin = Lining.Near(hull, Affine.Identity, pts, 0.15);
            Check(lin != null, "hull lined near the wall");
            if (lin == null) return;
            double far = 0;
            foreach (var t in lin.Submeshes)
                for (int i = 0; i < t.Count; i++)
                {
                    var p = lin.Positions[t[i]];
                    far = Math.Max(far, Math.Max(Math.Abs(p.Y) - 0.1, Math.Abs(p.X) - 0.5));
                }
            // (a kept triangle reaches at most one 0.1 m cell farther)
            Check(far <= 0.25 + 1e-9, "lining only near the wall (" + far + ")");
            Check(lin.TriangleCount < hull.TriangleCount / 4, "lining a small part of the hull");
            // inside out: the grid faces -z, its lining +z
            Check(FacingArea(lin, new V3(0, 0, -1), int.MaxValue) < 1e-12, "lining faces inward");
            Check(Lining.Near(hull, Affine.Identity, new List<V3>(), 0.15) == null, "no lining without cut-away points");
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>A flat grid in the z = 0 plane facing -z (Unity front face: Cross(b-a, c-a) points to -z),
        /// with UVs = (x, y) and normals -z.</summary>
        static MeshData Grid(double size, int cells, Func<double, double, double> z = null)
        {
            var m = new MeshData { Normals = new List<V3>(), Uv = new List<V2>(), Tangents = new List<V4>() };
            m.Submeshes.Add(new List<int>());
            for (int j = 0; j <= cells; j++)
                for (int i = 0; i <= cells; i++)
                {
                    double x = -size / 2 + size * i / cells, y = -size / 2 + size * j / cells;
                    m.Positions.Add(new V3(x, y, z == null ? 0 : z(x, y)));
                    m.Normals.Add(new V3(0, 0, -1));
                    m.Uv.Add(new V2(x, y));
                    m.Tangents.Add(new V4(1, 0, 0, 1));
                }
            int W = cells + 1;
            for (int j = 0; j < cells; j++)
                for (int i = 0; i < cells; i++)
                {
                    int a = j * W + i, b = a + 1, c = a + W, d = c + 1;
                    // Cross(b-a, c-a) for a=(0,0), b=(1,0), c=(0,1) is +z; we want -z, so wind a, c, b
                    m.Submeshes[0].AddRange(new[] { a, c, b, b, c, d });
                }
            return m;
        }

        static double Area3(MeshData m, int submesh = -1)
        {
            double area = 0;
            for (int s = 0; s < m.Submeshes.Count; s++)
            {
                if (submesh >= 0 && s != submesh) continue;
                var t = m.Submeshes[s];
                for (int i = 0; i + 2 < t.Count; i += 3)
                    area += V3.Cross(m.Positions[t[i + 1]] - m.Positions[t[i]], m.Positions[t[i + 2]] - m.Positions[t[i]]).Length / 2;
            }
            return area;
        }

        static double FacingArea(MeshData m, V3 dir, int firstTriangles)
        {
            // area of the first N triangles (in submesh order) whose normal points along dir
            double area = 0;
            int seen = 0;
            foreach (var t in m.Submeshes)
                for (int i = 0; i + 2 < t.Count && seen < firstTriangles; i += 3, seen++)
                {
                    var n = V3.Cross(m.Positions[t[i + 1]] - m.Positions[t[i]], m.Positions[t[i + 2]] - m.Positions[t[i]]);
                    if (V3.Dot(n, dir) > 0) area += n.Length / 2;
                }
            return area;
        }

        static DoorShape Square(double half)
        {
            return new DoorShape
            {
                Center = new V3(0, 0, 0),
                Normal = new V3(0, 0, -1),
                Up = new V3(0, 1, 0),
                Outline = new List<V2> { new V2(-half, -half), new V2(half, -half), new V2(half, half), new V2(-half, half) },
                HingeA = new V2(-half, -half),
                HingeB = new V2(-half, half),
            };
        }

        // ---------------------------------------------------------------- tests

        static void AffineTests()
        {
            var q = new V4(0, 0.70710678, -0.70710678, 0); // Unity Euler(90, 180, 0)
            var m = Affine.TRS(new V3(1, 2, 3), q, new V3(1, 1, 1));
            var p = m.Point(new V3(0, 1, 0));
            Near(p.X, 1, 1e-6, "TRS x"); Near(p.Y, 2, 1e-6, "TRS y"); Near(p.Z, 2, 1e-6, "TRS z (up -> -z)");
            var back = m.Inverse().Point(p);
            Near(back.Y, 1, 1e-9, "inverse round trip");
            var s = Affine.TRS(V3.Zero, new V4(0, 0, 0, 1), new V3(2, 1, 1));
            var n = s.Normal(new V3(1, 1, 0)).Normalized();
            Near(n.X, 1 / Math.Sqrt(5), 1e-9, "normal under scale x");
            var both = m * s;
            var pb = both.Point(new V3(1, 0, 0));
            var pm = m.Point(s.Point(new V3(1, 0, 0)));
            Near((pb - pm).Length, 0, 1e-9, "composition");
        }

        static void OutlineTests()
        {
            var shape = Square(0.5);
            shape.Outline.Reverse();
            var ccw = shape.ConvexCcwOutline(out string problem);
            Check(ccw != null && problem == null, "clockwise outline accepted");
            double area = 0;
            for (int i = 0; i < ccw.Count; i++) area += V2.Cross(ccw[i], ccw[(i + 1) % ccw.Count]);
            Check(area > 0, "outline turned counter-clockwise");
            shape.Outline = new List<V2> { new V2(0, 0), new V2(1, 0), new V2(0.2, 0.2), new V2(0, 1) };
            Check(shape.ConvexCcwOutline(out problem) == null && problem.Contains("convex"), "concave outline refused");
            var r = DoorShape.RoundedTrapezoid(0, 0, 0.6, 0.4, 0.8, 0.05, 4);
            Check(r.Count == 20, "rounded trapezoid point count");
            shape.Outline = r;
            Check(shape.ConvexCcwOutline(out problem) != null, "rounded trapezoid is convex: " + problem);
            double maxV = double.MinValue, maxU = double.MinValue;
            foreach (var p in r) { maxV = Math.Max(maxV, p.Y); maxU = Math.Max(maxU, p.X); }
            Near(maxV, 0.4, 1e-9, "rounded trapezoid height");
            Check(maxU < 0.3 && maxU > 0.28, "rounded trapezoid width");
        }

        static void FlatPanelCut()
        {
            var grid = Grid(2, 10);
            double before = Area3(grid);
            var shape = Square(0.35); // not aligned with the 0.2 m grid: every edge cuts triangles
            var r = HullCutter.Cut(grid, Affine.Identity, shape, CutFacing.Outward);
            Check(r.Ok, "flat cut ok: " + r.Problem);
            if (!r.Ok) return;
            double hullArea = Area3(r.Hull);
            double leafFront = FacingArea(r.Leaf, new V3(0, 0, -1), r.LeafTriangles);
            Near(leafFront, 0.49, 1e-9, "leaf front is the outline's area");
            Near(hullArea, before - 0.49, 1e-9, "hull lost exactly the door");
            // the leaf's front keeps texture coordinates: uv == (x, y) everywhere
            bool uvOk = true;
            foreach (var t in r.Leaf.Submeshes)
                for (int i = 0; i < r.LeafTriangles * 3 && i < t.Count; i++)
                {
                    var p = r.Leaf.Positions[t[i]];
                    var uv = r.Leaf.Uv[t[i]];
                    if (Math.Abs(uv.X - p.X) > 1e-9 || Math.Abs(uv.Y - p.Y) > 1e-9) uvOk = false;
                }
            Check(uvOk, "leaf uvs interpolated");
            // hull front faces still face -z
            Check(FacingArea(r.Hull, new V3(0, 0, 1), int.MaxValue) < 1e-12, "hull winding kept");
            // back face: same area, facing +z, 3 cm behind
            Near(Area3(r.Leaf) - leafFront, 0.49 + 4 * 0.7 * 0.03, 1e-6, "leaf back + edge area");
            // frame: 4 walls 0.7 x (0.12 + 0.002), two-sided
            Near(Area3(r.Jamb), 2 * 4 * 0.7 * 0.119, 1e-6, "jamb area");
            Check(JambFacesInward(r.Jamb), "jamb faces the hole's middle");
            // hinge along the left edge (x = -0.35), and turning by +angle moves the door to -z (outwards)
            Near(r.HingePoint.X, -0.35, 1e-6, "hinge x");
            var mid = new V3(0, 0, 0);
            var turned = r.HingePoint + V3.Rotate(mid - r.HingePoint, r.HingeAxis, Math.PI / 2);
            Check(turned.Z < -0.3, "positive angle opens outwards: " + turned);
            Check(r.TrianglesCut > 0, "triangles were cut");
        }

        // the frame is two-sided: each quad (two triangles) facing the hole's middle, then its back facing away
        static bool JambFacesInward(MeshData jamb)
        {
            foreach (var t in jamb.Submeshes)
                for (int i = 0; i + 2 < t.Count; i += 3)
                {
                    V3 a = jamb.Positions[t[i]], b = jamb.Positions[t[i + 1]], c = jamb.Positions[t[i + 2]];
                    var n = V3.Cross(b - a, c - a);
                    var centre = (a + b + c) * (1.0 / 3);
                    var toMiddle = new V3(-centre.X, -centre.Y, 0);
                    bool front = (i / 3) % 4 < 2;
                    if ((V3.Dot(n, toMiddle) > 0) != front) return false;
                }
            return true;
        }

        static void CurvedCut()
        {
            // a bulging surface: z = -0.3 (1 - x^2) toward the viewer (the "outside" is -z)
            var grid = Grid(2, 20, (x, y) => -0.3 * (1 - x * x));
            var shape = Square(0.3);
            shape.Center = new V3(0, 0, -0.3);
            var r = HullCutter.Cut(grid, Affine.Identity, shape, CutFacing.Outward);
            Check(r.Ok, "curved cut ok: " + r.Problem);
            if (!r.Ok) return;
            // jamb top edge follows the surface: the top vertices' z should match the surface within 3 mm
            double worst = 0;
            foreach (var p in r.Jamb.Positions)
            {
                double surf = -0.3 * (1 - p.X * p.X);
                double d = p.Z - surf;
                if (d < 0.01) worst = Math.Max(worst, Math.Abs(d));
            }
            Check(worst < 0.004, "jamb follows the curve (" + worst + ")");
        }

        static void MirroredCut()
        {
            var grid = Grid(2, 10);
            var shape = Square(0.35);
            // the mesh is mirrored in x on its way into the part: door winding must still come out right
            var mirror = Affine.TRS(V3.Zero, new V4(0, 0, 0, 1), new V3(-1, 1, 1));
            var r = HullCutter.Cut(grid, mirror, shape, CutFacing.Outward);
            Check(r.Ok, "mirrored cut ok: " + r.Problem);
            if (!r.Ok) return;
            Near(Area3(r.Hull), 4 - 0.49, 1e-9, "mirrored hull area");
            // in mesh space the jamb (made in part space) must face the hole's middle once mirrored back
            Check(JambFacesInward(r.Jamb), "mirrored jamb faces inward");
        }

        static void ShellCut()
        {
            // an IVA shell wall: faces +z (towards the cabin, which is at +z), door normal still -z (out)
            var grid = Grid(2, 10);
            foreach (var t in grid.Submeshes)
                for (int i = 0; i + 2 < t.Count; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
            var shape = Square(0.35);
            shape.LeafThickness = 0;
            var outside = HullCutter.Cut(grid, Affine.Identity, shape, CutFacing.Outward);
            Check(!outside.Ok, "an inward wall is not cut as a hull");
            var r = HullCutter.Cut(grid, Affine.Identity, shape, CutFacing.Inward,
                                   new V3(-0.35, -0.35, -0.05), new V3(-0.35, 0.35, -0.05));
            Check(r.Ok, "shell cut ok: " + r.Problem);
            if (!r.Ok) return;
            Near(r.HingePoint.Z, -0.05, 1e-9, "shell uses the given hinge");
            var turned = r.HingePoint + V3.Rotate(new V3(0, 0, 0) - r.HingePoint, r.HingeAxis, Math.PI / 2);
            Check(turned.Z < -0.2, "shell door opens outwards too: " + turned);
            Near(Area3(r.Leaf), 0.49, 1e-9, "no back on a zero-thickness leaf");
        }

        static void MotionTests()
        {
            var m = new DoorMotion { OpenSeconds = 2, OpenAngle = 90 };
            Check(m.IsShut, "starts shut");
            Check(m.Request(true) == DoorEvent.StartedOpening, "open starts");
            Check(m.Request(true) == DoorEvent.None, "asking twice does nothing");
            m.Step(1);
            Near(m.Angle, 45, 1e-9, "halfway angle");
            Check(m.Request(false) == DoorEvent.StartedClosing, "reverse midway");
            m.Step(0.5);
            Near(m.Position, 0.25, 1e-9, "closing");
            m.Request(true);
            Check(m.Step(10) == DoorEvent.FinishedOpening, "finished opening");
            Check(m.IsFullyOpen, "fully open");
            m.Request(false);
            Check(m.Step(10) == DoorEvent.FinishedClosing, "finished closing");
            m.Set(true);
            Near(m.Angle, 90, 1e-9, "set open");
        }
    }
}
