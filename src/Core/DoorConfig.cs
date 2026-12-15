using System;
using System.Collections.Generic;
using System.Globalization;

namespace SeamlessIVA.Core
{
    /// <summary>
    /// One door's settings as written in a ModuleSeamlessDoor config node. Read by the game and by the preview tool,
    /// so both cut the same door.
    /// </summary>
    public class DoorConfig
    {
        public string DoorName = "door";
        /// <summary>Airlock transform (part model) this door belongs to; FreeIVA hatches and EVA use it.</summary>
        public string AirlockName = "";
        /// <summary>Hull mesh transforms (part model) to cut.</summary>
        public List<string> Meshes = new List<string>();
        /// <summary>Expected vertex counts of those meshes (stock models); another model (a replacement part
        /// model) leaves the door off. Empty = no check.</summary>
        public List<int> MeshVertices = new List<int>();
        /// <summary>IVA shell transforms (internal model) to cut the same door into, and the INTERNAL's name they
        /// are expected in.</summary>
        public List<string> IvaMeshes = new List<string>();
        public string IvaInternal = "";
        public DoorShape Shape = new DoorShape();
        /// <summary>Shape settings for the IVA shell cut (same outline and hinge; own depths).</summary>
        public DoorShape IvaShape = new DoorShape();
        public double OpenAngle = 100, OpenSeconds = 1.5;
        /// <summary>What the part menu calls this door ("Open left hatch").</summary>
        public string Title = "hatch";
        /// <summary>Attach node this door is under (an end hatch): while a part is attached there the door stays
        /// shut and FreeIVA's own hatch handles the way through. Empty = never blocked.</summary>
        public string AttachNode = "";
        /// <summary>The inside hatch that swings with the door: an interior prop's name, "auto" (the hatch prop
        /// nearest the door, behind it) or "none".</summary>
        public string IvaHatch = "auto";
        /// <summary>The moving part of that prop (a transform name); empty = FreeIVA's door transform for it.</summary>
        public string IvaHatchDoor = "";
        /// <summary>How the inside hatch turns: "outer" (with the outside door, about its hinge: one thick door) or
        /// left/right/top/bottom (about its own edge on that side).</summary>
        public string IvaHatchHinge = "outer";
        /// <summary>How far the inside hatch turns when the door is open (degrees; negative = into the cabin);
        /// NaN = the door's openAngle.</summary>
        public double IvaHatchAngle = double.NaN;
        /// <summary>Draw the inside hatch's door without what of it stands through the shut outside door (off where
        /// the outside door is only a ring round the hatch, which fills its middle).</summary>
        public bool IvaHatchTrim = true;
        /// <summary>The shape the doorway is carved to: the door's (its frame's volume), or carveOutline straight in
        /// from the hull.</summary>
        public DoorShape CarveShape => CarveOutline != null
            ? new DoorShape { Outline = CarveOutline, Center = Shape.Center, Normal = Shape.Normal, Up = Shape.Up, JambDepth = Shape.JambDepth }
            : Shape;
        public double CarveDepthOrDoorway => double.IsNaN(CarveDepth) ? DoorwayDepth : CarveDepth;
        public double DoorwayDepth => IvaMeshes.Count > 0 ? Math.Min(Shape.JambDepth, IvaShape.DepthIn) : Shape.JambDepth;

        /// <summary>Interior meshes the door's outline is cut out of (to IvaClearDepth into the cabin) and thrown away,
        /// nothing swinging: the interior's own door frame behind FreeIVA's hatch ring (Mk3 Cockpit).</summary>
        public List<string> IvaClear = new List<string>();
        public double IvaClearDepth = 0.15;
        /// <summary>A ring added round an inside hatch made smaller than the interior's opening for it (ivaRingInner,
        /// ivaRingOuter outlines; ivaRingLike, the mesh whose edge it continues: the hatch's frame).</summary>
        public IvaRing.Spec Ring = new IvaRing.Spec();
        /// <summary>Whether the interior is carved out of the doorway in the outside view: carve = false, not at all;
        /// carve = shut, only while the door is shut (the Mk1 Inline's canopy: the interior's sills under the canopy's
        /// frame stand through it when shut, but close the gap round its opening when open). carveOutline, carveDepth:
        /// the outline carved, straight in from the hull ("outline": the door's own, not out to jambInner), and how
        /// deep (the frame's volume by default).</summary>
        public bool Carve = true;
        public bool CarveShut;
        public List<V2> CarveOutline;
        public double CarveDepth = double.NaN;
        /// <summary>How far inside the hull the interior is clipped (boundInset; 3 mm: nothing of it stands on the
        /// surface). Less where the interior's own edge lies on the hull round the opening (the Mk1 Inline's canopy):
        /// clipping 3 mm off it opens a slit round the doorway.</summary>
        public double BoundInset = 0.003;
        public bool AnyIvaWork => IvaMeshes.Count > 0 || IvaClear.Count > 0 || Ring.Any;

        /// <summary>How the door repaints the hull's texture round it (paint* keys); nothing by default.</summary>
        public PaintSpec Paint = new PaintSpec();

        public static DoorConfig Read(Func<string, string> get)
        {
            var c = new DoorConfig();
            string s;
            if ((s = get("doorName")) != null) c.DoorName = s.Trim();
            if ((s = get("airlockName")) != null) c.AirlockName = s.Trim();
            if ((s = get("meshes")) != null) c.Meshes = List(s);
            if ((s = get("meshVertices")) != null)
                foreach (var v in List(s)) c.MeshVertices.Add(int.Parse(v, CultureInfo.InvariantCulture));
            if ((s = get("ivaMeshes")) != null) c.IvaMeshes = List(s);
            if ((s = get("ivaInternal")) != null) c.IvaInternal = s.Trim();
            c.OpenAngle = Num(get, "openAngle", c.OpenAngle);
            c.OpenSeconds = Num(get, "openTime", c.OpenSeconds);
            if ((s = get("title")) != null) c.Title = s.Trim();
            if ((s = get("attachNode")) != null) c.AttachNode = s.Trim();
            if ((s = get("ivaHatch")) != null) c.IvaHatch = s.Trim();
            if ((s = get("ivaHatchDoor")) != null) c.IvaHatchDoor = s.Trim();
            if ((s = get("ivaHatchHinge")) != null) c.IvaHatchHinge = s.Trim().ToLowerInvariant();
            c.IvaHatchAngle = Num(get, "ivaHatchAngle", double.NaN);
            if ((s = get("ivaHatchTrim")) != null) c.IvaHatchTrim = bool.Parse(s.Trim());
            if (!(c.IvaHatchHinge == "outer" || c.IvaHatchHinge == "left" || c.IvaHatchHinge == "right" || c.IvaHatchHinge == "top" || c.IvaHatchHinge == "bottom"))
                throw new FormatException("ivaHatchHinge must be outer, left, right, top or bottom: '" + c.IvaHatchHinge + "'");

            var sh = c.Shape;
            sh.Center = V3.Parse(Required(get, "center"));
            sh.Normal = V3.Parse(Required(get, "normal"));
            if ((s = get("up")) != null) sh.Up = V3.Parse(s);

            if ((s = get("outline")) != null)
            {
                sh.Outline = DoorShape.ParseOutline(s);
            }
            else
            {
                // a rounded trapezoid: width (or bottomWidth/topWidth), height, corner, offset (u, v of its middle)
                double width = Num(get, "width", 0.6);
                double bottom = Num(get, "bottomWidth", width), top = Num(get, "topWidth", width);
                double height = Num(get, "height", 0.8);
                double corner = Num(get, "corner", 0.05);
                V2 offset = (s = get("offset")) != null ? DoorShape.ParseV2(s) : new V2(0, 0);
                sh.Outline = DoorShape.RoundedTrapezoid(offset.X, offset.Y, bottom, top, height, corner, 5);
            }

            string hinge = (get("hinge") ?? "left").Trim().ToLowerInvariant();
            if (hinge == "line")
            {
                sh.HingeA = DoorShape.ParseV2(Required(get, "hingeA"));
                sh.HingeB = DoorShape.ParseV2(Required(get, "hingeB"));
            }
            else
            {
                HingeOnSide(sh.Outline, hinge, out sh.HingeA, out sh.HingeB);
            }
            sh.DepthOut = Num(get, "depthOut", sh.DepthOut);
            sh.DepthIn = Num(get, "depthIn", sh.DepthIn);
            sh.MinFacing = Num(get, "minFacing", sh.MinFacing);
            sh.SearchDepth = Num(get, "searchDepth", sh.SearchDepth);
            sh.IslandDepth = Num(get, "islandDepth", sh.IslandDepth);
            sh.LeafThickness = Num(get, "leafThickness", sh.LeafThickness);
            // with an inside cut, the interior's side of the door is its back; the outer leaf only needs its edge
            sh.LeafBack = (s = get("leafBack")) != null ? bool.Parse(s.Trim()) : c.IvaMeshes.Count == 0;
            sh.JambDepth = Num(get, "jambDepth", sh.JambDepth);
            if ((s = get("jambInner")) != null)
            {
                sh.JambInnerEdge = DoorShape.ParseEdge(s);
                sh.JambInner = new List<V2>();
                foreach (var p in sh.JambInnerEdge ?? new List<V3>()) sh.JambInner.Add(new V2(p.X, p.Y));
                if (sh.JambInnerEdge == null) sh.JambInner = DoorShape.ParseOutline(s);
            }
            sh.JambInnerBelow = Num(get, "jambInnerBelow", sh.JambInnerBelow);
            sh.JambTop = Num(get, "jambTop", sh.JambTop);
            if ((s = get("plug")) != null) sh.Plug = bool.Parse(s.Trim());
            if ((s = get("plugInner")) != null) sh.PlugInner = DoorShape.ParseOutline(s);
            sh.PlugDepth = Num(get, "plugDepth", double.NaN);
            if ((s = get("plainUv")) != null) sh.PlainUv = DoorShape.ParseV2(s);
            if ((s = get("plainAt")) != null) sh.PlainAt = DoorShape.ParseV2(s);
            if ((s = get("leafPlainAt")) != null) sh.LeafPlainAt = DoorShape.ParseV2(s);
            sh.EdgeUvPull = Num(get, "edgeUvPull", sh.EdgeUvPull);
            if ((s = get("leafRim")) != null) sh.LeafRim = DoorShape.ParseOutline(s);
            if ((s = get("leafRimAxis")) != null)
            {
                var n = Numbers.Parse(s);
                if (n.Length != 6) throw new FormatException("leafRimAxis is a point and a direction, x, y, z, dx, dy, dz: '" + s + "'");
                sh.LeafRimAxisPoint = new V3(n[0], n[1], n[2]);
                sh.LeafRimAxisDir = new V3(n[3], n[4], n[5]);
            }

            c.Paint = PaintSpec.Read(get);
            if ((s = get("ivaClear")) != null) c.IvaClear = List(s);
            c.IvaClearDepth = Num(get, "ivaClearDepth", c.IvaClearDepth);
            if ((s = get("carve")) != null)
            {
                c.CarveShut = s.Trim() == "shut";
                c.Carve = c.CarveShut || bool.Parse(s.Trim());
            }
            if ((s = get("carveOutline")) != null) c.CarveOutline = s.Trim() == "outline" ? sh.Outline : DoorShape.ParseOutline(s);
            c.CarveDepth = Num(get, "carveDepth", c.CarveDepth);
            c.BoundInset = Num(get, "boundInset", c.BoundInset);
            if ((s = get("ivaRingInner")) != null) c.Ring.Inner = DoorShape.ParseOutline(s);
            if ((s = get("ivaRingOuter")) != null) c.Ring.Outer = DoorShape.ParseOutline(s);
            if ((s = get("ivaRingLike")) != null) c.Ring.Like = s.Trim();

            var iv = c.IvaShape;
            iv.Center = sh.Center;
            iv.Normal = sh.Normal;
            iv.Up = sh.Up;
            iv.Outline = sh.Outline;
            iv.HingeA = sh.HingeA;
            iv.HingeB = sh.HingeB;
            iv.DepthOut = Num(get, "ivaDepthOut", 0.1);
            iv.DepthIn = Num(get, "ivaDepthIn", 0.15);
            iv.SearchDepth = sh.SearchDepth;
            iv.IslandDepth = Num(get, "ivaIslandDepth", 0);
            iv.MinFacing = Num(get, "ivaMinFacing", sh.MinFacing);
            iv.LeafThickness = Num(get, "ivaLeafThickness", 0);
            iv.JambDepth = Num(get, "ivaJambDepth", 0);
            if ((s = get("ivaPlainUv")) != null) iv.PlainUv = DoorShape.ParseV2(s);
            return c;
        }

        /// <summary>Hinge on a side of the outline ("left", "right", "top", "bottom"), following a slanted side:
        /// the outline's extreme points a quarter of the way in from each end of that side.</summary>
        public static void HingeOnSide(List<V2> outline, string side, out V2 a, out V2 b)
        {
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            foreach (var p in outline)
            {
                minU = Math.Min(minU, p.X); maxU = Math.Max(maxU, p.X);
                minV = Math.Min(minV, p.Y); maxV = Math.Max(maxV, p.Y);
            }
            switch (side)
            {
                case "left":
                case "right":
                {
                    double v0 = minV + (maxV - minV) * 0.25, v1 = maxV - (maxV - minV) * 0.25;
                    Span(outline, v0, false, out double l0, out double r0);
                    Span(outline, v1, false, out double l1, out double r1);
                    double u0 = side == "left" ? l0 : r0, u1 = side == "left" ? l1 : r1;
                    // extend the line through those two points to the outline's full height
                    double du = (u1 - u0) / (v1 - v0);
                    a = new V2(u0 + du * (minV - v0), minV);
                    b = new V2(u0 + du * (maxV - v0), maxV);
                    return;
                }
                case "top":
                case "bottom":
                {
                    double u0 = minU + (maxU - minU) * 0.25, u1 = maxU - (maxU - minU) * 0.25;
                    Span(outline, u0, true, out double lo0, out double hi0);
                    Span(outline, u1, true, out double lo1, out double hi1);
                    double v0 = side == "bottom" ? lo0 : hi0, v1 = side == "bottom" ? lo1 : hi1;
                    double dv = (v1 - v0) / (u1 - u0);
                    a = new V2(minU, v0 + dv * (minU - u0));
                    b = new V2(maxU, v0 + dv * (maxU - u0));
                    return;
                }
                default:
                    throw new FormatException("hinge must be left, right, top, bottom or line: '" + side + "'");
            }
        }

        /// <summary>Where a horizontal line v = at (or vertical u = at) crosses the convex outline.</summary>
        static void Span(List<V2> outline, double at, bool vertical, out double lo, out double hi)
        {
            lo = double.MaxValue;
            hi = double.MinValue;
            int n = outline.Count;
            for (int i = 0; i < n; i++)
            {
                V2 p = outline[i], q = outline[(i + 1) % n];
                double pa = vertical ? p.X : p.Y, qa = vertical ? q.X : q.Y;
                double pb = vertical ? p.Y : p.X, qb = vertical ? q.Y : q.X;
                if ((pa - at) * (qa - at) > 0 || pa == qa) continue;
                double x = pb + (qb - pb) * (at - pa) / (qa - pa);
                lo = Math.Min(lo, x);
                hi = Math.Max(hi, x);
            }
            if (lo > hi) lo = hi = 0;
        }

        static string Required(Func<string, string> get, string key)
        {
            var s = get(key);
            if (s == null) throw new FormatException("missing " + key);
            return s;
        }

        static double Num(Func<string, string> get, string key, double fallback)
        {
            var s = get(key);
            return s == null ? fallback : double.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static List<string> List(string s)
        {
            var r = new List<string>();
            foreach (var p in s.Split(',')) if (p.Trim().Length > 0) r.Add(p.Trim());
            return r;
        }
    }
}
