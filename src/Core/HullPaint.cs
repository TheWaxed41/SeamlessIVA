using System;
using System.Collections.Generic;
using System.Globalization;

namespace SeamlessIVA.Core
{
    /// <summary>An RGBA image as floats (0..1), 4 per pixel, row 0 at the bottom (uv v = 0), as Unity keeps them.</summary>
    public class RgbaImage
    {
        public readonly int Width, Height;
        public readonly float[] Px;

        public RgbaImage(int width, int height)
        {
            Width = width;
            Height = height;
            Px = new float[width * height * 4];
        }
    }

    /// <summary>
    /// How a door repaints the hull's texture round it (a hatch painted in a different shape from the door the
    /// interior has): art to paint out, a line round the door's outline, a window. All in door coordinates (metres).
    /// </summary>
    public class PaintSpec
    {
        /// <summary>Areas painted out: filled smoothly from the texture round them.</summary>
        public List<List<V2>> Clear = new List<List<V2>>();
        /// <summary>Width of the line drawn round the outline, outside it (0 = none).</summary>
        public double Line;
        public V4 LineColor = new V4(0.106, 0.106, 0.106, 0.149);
        public bool Window;
        public V2 WindowCenter, WindowSize;
        public double WindowCorner = 0.03, WindowFrame = 0.015;
        public V4 GlassColor = new V4(0.322, 0.431, 0.463, 0.976), GlassEdge = new V4(0.192, 0.255, 0.29, 0.557);
        /// <summary>The glass's brightness in the emissive texture.</summary>
        public double Glow = 0.74;
        /// <summary>Areas filled with the texture's own colour at FillLike (paintFill, paintFillLike): a door cut
        /// a little past a painted edge it can't follow (a concave bend) keeps none of the hull's colour.</summary>
        public List<List<V2>> Fill = new List<List<V2>>();
        public V2 FillLike;
        /// <summary>Only pixels brighter than this (0..1, luminance) are filled (paintFillLighter; 0 = all): the
        /// fill may then reach well into a dark painted band and only replace the light hull showing past it.
        /// The emissive texture is left as it is then.</summary>
        public double FillLighter;
        /// <summary>How far from the door's plane the hull's triangles are repainted (paintDepth).</summary>
        public double Depth = 0.15;
        /// <summary>Least facing (cosine to the door's normal) of the triangles repainted: a fill reaches a
        /// canopy's steep sides too.</summary>
        public double MinFacing => Fill.Count > 0 ? 0.01 : 0.3;

        public bool Any => Clear.Count > 0 || Line > 0 || Window || Fill.Count > 0;

        public static PaintSpec Read(Func<string, string> get)
        {
            var p = new PaintSpec();
            string s;
            if ((s = get("paintClear")) != null)
                foreach (var poly in s.Split('|'))
                    if (poly.Trim().Length > 0) p.Clear.Add(DoorShape.ParseOutline(poly));
            if ((s = get("paintLine")) != null) p.Line = Num(s);
            if ((s = get("paintLineColor")) != null) p.LineColor = Color(s);
            if ((s = get("paintWindow")) != null)
            {
                var n = Numbers.Parse(s);
                if (n.Length != 4) throw new FormatException("paintWindow is u, v, width, height: '" + s + "'");
                p.Window = true;
                p.WindowCenter = new V2(n[0], n[1]);
                p.WindowSize = new V2(n[2], n[3]);
            }
            if ((s = get("paintWindowCorner")) != null) p.WindowCorner = Num(s);
            if ((s = get("paintWindowFrame")) != null) p.WindowFrame = Num(s);
            if ((s = get("paintGlass")) != null) p.GlassColor = Color(s);
            if ((s = get("paintGlassEdge")) != null) p.GlassEdge = Color(s);
            if ((s = get("paintGlow")) != null) p.Glow = Num(s);
            if ((s = get("paintFill")) != null)
                foreach (var poly in s.Split('|'))
                    if (poly.Trim().Length > 0) p.Fill.Add(DoorShape.ParseOutline(poly));
            if (p.Fill.Count > 0)
            {
                if ((s = get("paintFillLike")) == null) throw new FormatException("paintFill needs paintFillLike (u, v: where its colour is)");
                p.FillLike = DoorShape.ParseV2(s);
            }
            if ((s = get("paintFillLighter")) != null) p.FillLighter = Num(s);
            if ((s = get("paintDepth")) != null) p.Depth = Num(s);
            return p;
        }

        static double Num(string s) => double.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);

        static V4 Color(string s)
        {
            var n = Numbers.Parse(s);
            if (n.Length < 3) throw new FormatException("a colour is r, g, b[, a]: '" + s + "'");
            return new V4(n[0], n[1], n[2], n.Length > 3 ? n[3] : 1);
        }

        /// <summary>The door-coordinate box everything painted lies in.</summary>
        public void Bounds(List<V2> outline, out double minU, out double maxU, out double minV, out double maxV)
        {
            var b = new double[] { double.MaxValue, double.MinValue, double.MaxValue, double.MinValue };
            void Add(V2 q, double grow)
            {
                b[0] = Math.Min(b[0], q.X - grow); b[1] = Math.Max(b[1], q.X + grow);
                b[2] = Math.Min(b[2], q.Y - grow); b[3] = Math.Max(b[3], q.Y + grow);
            }
            if (Line > 0) foreach (var q in outline) Add(q, Line + 0.01);
            foreach (var poly in Clear) foreach (var q in poly) Add(q, 0.01);
            foreach (var poly in Fill) foreach (var q in poly) Add(q, 0.01);
            if (Fill.Count > 0) Add(FillLike, 0.01);
            if (Window)
            {
                Add(WindowCenter - WindowSize * 0.5, 0.01);
                Add(WindowCenter + WindowSize * 0.5, 0.01);
            }
            minU = b[0]; maxU = b[1]; minV = b[2]; maxV = b[3];
        }
    }

    /// <summary>Which door point each texture pixel shows, through the hull triangles lying in the door's plane.</summary>
    public class PixelMap
    {
        public int Width, Height;
        public readonly Dictionary<int, V2> At = new Dictionary<int, V2>();
        /// <summary>Size of a pixel on the hull (metres), averaged over the triangles used.</summary>
        public double MetresPerPixel = 0.005;

        /// <summary>Maps the pixels of a width x height texture that the mesh's triangles (of one submesh, or all
        /// with submesh -1) put within the door's box (u, v) and within depth of its plane, facing out.</summary>
        public static PixelMap Build(MeshData mesh, Affine toPart, DoorShape shape, int width, int height, int submesh,
                                     double minU, double maxU, double minV, double maxV, double depth = 0.15,
                                     double minFacing = 0.3)
        {
            var map = new PixelMap { Width = width, Height = height };
            if (mesh.Uv == null) return map;
            V3 N = shape.N;
            double area3 = 0, areaPx = 0;
            for (int s = 0; s < mesh.Submeshes.Count; s++)
            {
                if (submesh >= 0 && s != submesh) continue;
                var tris = mesh.Submeshes[s];
                for (int t = 0; t + 2 < tris.Count; t += 3)
                {
                    int ia = tris[t], ib = tris[t + 1], ic = tris[t + 2];
                    V3 a = toPart.Point(mesh.Positions[ia]), b = toPart.Point(mesh.Positions[ib]), c = toPart.Point(mesh.Positions[ic]);
                    var n = V3.Cross(b - a, c - a);
                    double len = n.Length;
                    if (len < 1e-12 || V3.Dot(n, N) / len < minFacing) continue;
                    shape.ToDoor(a, out double ua, out double va, out double wa);
                    shape.ToDoor(b, out double ub, out double vb, out double wb);
                    shape.ToDoor(c, out double uc, out double vc, out double wc);
                    if (Math.Abs(wa) > depth || Math.Abs(wb) > depth || Math.Abs(wc) > depth) continue;
                    if (Math.Max(ua, Math.Max(ub, uc)) < minU || Math.Min(ua, Math.Min(ub, uc)) > maxU ||
                        Math.Max(va, Math.Max(vb, vc)) < minV || Math.Min(va, Math.Min(vb, vc)) > maxV) continue;
                    // pixel (i, j)'s middle is at uv ((i + 0.5) / width, (j + 0.5) / height)
                    double xa = mesh.Uv[ia].X * width - 0.5, ya = mesh.Uv[ia].Y * height - 0.5;
                    double xb = mesh.Uv[ib].X * width - 0.5, yb = mesh.Uv[ib].Y * height - 0.5;
                    double xc = mesh.Uv[ic].X * width - 0.5, yc = mesh.Uv[ic].Y * height - 0.5;
                    double det = (xb - xa) * (yc - ya) - (xc - xa) * (yb - ya);
                    if (Math.Abs(det) < 1e-9) continue;
                    area3 += len * 0.5;
                    areaPx += Math.Abs(det) * 0.5;
                    int x0 = Math.Max(0, (int)Math.Floor(Math.Min(xa, Math.Min(xb, xc))));
                    int x1 = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(xa, Math.Max(xb, xc))));
                    int y0 = Math.Max(0, (int)Math.Floor(Math.Min(ya, Math.Min(yb, yc))));
                    int y1 = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(ya, Math.Max(yb, yc))));
                    for (int j = y0; j <= y1; j++)
                        for (int i = x0; i <= x1; i++)
                        {
                            double l1 = ((i - xa) * (yc - ya) - (xc - xa) * (j - ya)) / det;
                            double l2 = ((xb - xa) * (j - ya) - (i - xa) * (yb - ya)) / det;
                            double l0 = 1 - l1 - l2;
                            if (l0 < -1e-6 || l1 < -1e-6 || l2 < -1e-6) continue;
                            var p = new V2(ua * l0 + ub * l1 + uc * l2, va * l0 + vb * l1 + vc * l2);
                            if (p.X < minU || p.X > maxU || p.Y < minV || p.Y > maxV) continue;
                            map.At[j * width + i] = p;
                        }
                }
            }
            if (areaPx > 0) map.MetresPerPixel = Math.Sqrt(area3 / areaPx);
            return map;
        }
    }

    public static class HullPaint
    {
        public struct Job
        {
            public PixelMap Map;
            public List<V2> Outline;
            public PaintSpec Spec;
        }

        /// <summary>Repaints an image for some doors (a texture two doors share through mirrored uvs gets both:
        /// each layer is drawn once, as the most of any door's). <paramref name="emissive"/>: the emissive
        /// texture, where the line and the window's frame are dark and the glass glows.</summary>
        public static void Paint(RgbaImage img, bool emissive, List<Job> jobs)
        {
            // 0. fill: each area with the colour at its door's FillLike point (read before anything is painted)
            var fills = new List<KeyValuePair<int, float[]>>();
            foreach (var job in jobs)
            {
                if (job.Spec.Fill.Count == 0 || emissive && job.Spec.FillLighter > 0) continue;
                int like = -1;
                double best = double.MaxValue;
                foreach (var kv in job.Map.At)
                {
                    double d = (kv.Value - job.Spec.FillLike).Length;
                    if (d < best) { best = d; like = kv.Key; }
                }
                if (like < 0) continue;
                var c = new float[4];
                Array.Copy(img.Px, like * 4, c, 0, 4);
                foreach (var kv in job.Map.At)
                {
                    int o = kv.Key * 4;
                    if (job.Spec.FillLighter > 0
                        && 0.3 * img.Px[o] + 0.59 * img.Px[o + 1] + 0.11 * img.Px[o + 2] <= job.Spec.FillLighter) continue;
                    foreach (var poly in job.Spec.Fill)
                        if (Inside(poly, kv.Value)) { fills.Add(new KeyValuePair<int, float[]>(kv.Key, c)); break; }
                }
            }
            foreach (var f in fills) Array.Copy(f.Value, 0, img.Px, f.Key * 4, 4);

            // 1. paint the old art out
            var mask = new HashSet<int>();
            foreach (var job in jobs)
                foreach (var kv in job.Map.At)
                    foreach (var poly in job.Spec.Clear)
                        if (Inside(poly, kv.Value)) { mask.Add(kv.Key); break; }
            Inpaint(img, mask);

            // 2. the line and the window
            var line = new Dictionary<int, double>();
            var frame = new Dictionary<int, double>();
            var glass = new Dictionary<int, double>();
            var glassIn = new Dictionary<int, double>();
            var colorOf = new Dictionary<int, PaintSpec>();
            foreach (var job in jobs)
            {
                var sp = job.Spec;
                double s = job.Map.MetresPerPixel * 1.4;   // a soft edge, like the painted art's
                foreach (var kv in job.Map.At)
                {
                    var p = kv.Value;
                    int k = kv.Key;
                    if (sp.Line > 0)
                    {
                        double d = SignedDistance(job.Outline, p);
                        double a = Ramp(d / s + 0.5) * Ramp((sp.Line - d) / s + 0.5);
                        if (a > 0) Max(line, k, a, colorOf, sp);
                    }
                    if (sp.Window)
                    {
                        double d = RoundedBox(p - sp.WindowCenter, sp.WindowSize * 0.5, sp.WindowCorner);
                        double a = Ramp(-d / s + 0.5);
                        if (a > 0) Max(frame, k, a, colorOf, sp);
                        double g = Ramp((-d - sp.WindowFrame) / s + 0.5);
                        if (g > 0)
                        {
                            Max(glass, k, g, null, null);
                            // darker at the glass's edge, lighter in its middle
                            double inner = Ramp((-d - sp.WindowFrame) / 0.012);
                            Max(glassIn, k, inner, null, null);
                        }
                    }
                }
            }
            var keys = new HashSet<int>(line.Keys);
            keys.UnionWith(frame.Keys);
            foreach (int k in keys)
            {
                var sp = colorOf[k];
                int o = k * 4;
                double a = Math.Max(line.TryGetValue(k, out var la) ? la : 0, frame.TryGetValue(k, out var fa) ? fa : 0);
                V4 dark = emissive ? new V4(0, 0, 0, img.Px[o + 3]) : sp.LineColor;
                Blend(img, o, dark, a, emissive);
                if (glass.TryGetValue(k, out var ga))
                {
                    double t = glassIn.TryGetValue(k, out var gi) ? gi : 0;
                    V4 c = emissive
                        ? new V4(sp.Glow * (0.55 + 0.45 * t), sp.Glow * (0.55 + 0.45 * t), sp.Glow * (0.55 + 0.45 * t), img.Px[o + 3])
                        : sp.GlassEdge * (1 - t) + sp.GlassColor * t;
                    Blend(img, o, c, ga, emissive);
                }
            }
        }

        static void Max(Dictionary<int, double> d, int k, double a, Dictionary<int, PaintSpec> colorOf, PaintSpec sp)
        {
            if (d.TryGetValue(k, out var had) && had >= a) return;
            d[k] = a;
            if (colorOf != null) colorOf[k] = sp;
        }

        static void Blend(RgbaImage img, int o, V4 c, double a, bool keepAlpha)
        {
            img.Px[o] = (float)(img.Px[o] * (1 - a) + c.X * a);
            img.Px[o + 1] = (float)(img.Px[o + 1] * (1 - a) + c.Y * a);
            img.Px[o + 2] = (float)(img.Px[o + 2] * (1 - a) + c.Z * a);
            if (!keepAlpha) img.Px[o + 3] = (float)(img.Px[o + 3] * (1 - a) + c.W * a);
        }

        static double Ramp(double x) => x <= 0 ? 0 : x >= 1 ? 1 : x;

        /// <summary>Fills the masked pixels smoothly from the pixels round them (Laplace's equation, by
        /// over-relaxed Gauss-Seidel).</summary>
        public static void Inpaint(RgbaImage img, HashSet<int> mask)
        {
            if (mask.Count == 0) return;
            int w = img.Width, h = img.Height;
            var px = img.Px;
            var list = new List<int>(mask);
            list.Sort();
            // start from the average of the pixels bordering the area
            var sum = new double[4];
            int n = 0;
            foreach (int k in list)
                foreach (int q in Neighbours(k, w, h))
                    if (!mask.Contains(q)) { for (int c = 0; c < 4; c++) sum[c] += px[q * 4 + c]; n++; }
            if (n == 0) return;
            foreach (int k in list)
                for (int c = 0; c < 4; c++) px[k * 4 + c] = (float)(sum[c] / n);
            var nb = new int[list.Count * 4];
            for (int i = 0; i < list.Count; i++)
            {
                int j = 0;
                foreach (int q in Neighbours(list[i], w, h)) nb[i * 4 + j++] = q;
            }
            const double omega = 1.9;
            for (int it = 0; it < 3000; it++)
            {
                double worst = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    int o = list[i] * 4;
                    for (int c = 0; c < 4; c++)
                    {
                        double avg = (px[nb[i * 4] * 4 + c] + px[nb[i * 4 + 1] * 4 + c] + px[nb[i * 4 + 2] * 4 + c] + px[nb[i * 4 + 3] * 4 + c]) * 0.25;
                        double delta = (avg - px[o + c]) * omega;
                        px[o + c] = (float)(px[o + c] + delta);
                        worst = Math.Max(worst, Math.Abs(delta));
                    }
                }
                if (worst < 2e-5) break;
            }
        }

        static IEnumerable<int> Neighbours(int k, int w, int h)
        {
            int x = k % w, y = k / w;
            yield return y * w + Math.Max(0, x - 1);
            yield return y * w + Math.Min(w - 1, x + 1);
            yield return Math.Max(0, y - 1) * w + x;
            yield return Math.Min(h - 1, y + 1) * w + x;
        }

        public static bool Inside(List<V2> poly, V2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                V2 a = poly[i], b = poly[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        /// <summary>Distance from the polygon's edge: positive outside, negative inside.</summary>
        public static double SignedDistance(List<V2> poly, V2 p)
        {
            double best = double.MaxValue;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                V2 a = poly[j], ab = poly[i] - a;
                double t = Math.Max(0, Math.Min(1, V2.Dot(p - a, ab) / Math.Max(1e-18, V2.Dot(ab, ab))));
                best = Math.Min(best, (p - (a + ab * t)).Length);
            }
            return Inside(poly, p) ? -best : best;
        }

        /// <summary>Signed distance from a box of half-size h with corners of radius r, centred on the origin.</summary>
        public static double RoundedBox(V2 p, V2 h, double r)
        {
            double qx = Math.Abs(p.X) - (h.X - r), qy = Math.Abs(p.Y) - (h.Y - r);
            double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
            return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - r;
        }
    }
}
