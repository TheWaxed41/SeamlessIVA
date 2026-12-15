using System;
using System.Collections.Generic;

namespace SeamlessIVA.Core
{
    /// <summary>Which side of a surface the cut keeps: the part's outer hull faces outwards, an IVA shell inwards.</summary>
    public enum CutFacing { Outward, Inward }

    /// <summary>
    /// A door as drawn on a hull, in part coordinates (metres). The door plane passes through <see cref="Center"/>
    /// facing <see cref="Normal"/> (outwards). Looking at the door from outside, u runs right and v up
    /// (<see cref="Up"/>); w is the height above the plane, outwards.
    /// </summary>
    public class DoorShape
    {
        public V3 Center;
        public V3 Normal = new V3(0, 0, -1);
        public V3 Up = new V3(0, 1, 0);
        /// <summary>The door's outline in (u, v): a convex polygon, either winding.</summary>
        public List<V2> Outline = new List<V2>();
        /// <summary>Two points on the hinge line in (u, v); usually on one side of the outline.</summary>
        public V2 HingeA, HingeB;
        /// <summary>Only surfaces between DepthIn below and DepthOut above the reference surface are cut (the hull's
        /// outer surface, followed over its curve; for the inside, the outside's).</summary>
        public double DepthOut = 0.15, DepthIn = 0.1;
        /// <summary>How far below the door plane to look for the hull's outer surface (a curved hull falls away
        /// from the plane towards the door's edges).</summary>
        public double SearchDepth = 0.4;
        /// <summary>Separate pieces of the mesh lying wholly inside the outline and no deeper than this below the
        /// reference surface go with the door too (a window's ring standing deeper than DepthIn); 0 = off.</summary>
        public double IslandDepth = 0;
        /// <summary>Triangles facing the door's normal less than this (cosine) are left alone.</summary>
        public double MinFacing = -2;
        /// <summary>Thickness of the door leaf (back face and edge); 0 = no back or edge.</summary>
        public double LeafThickness = 0.03;
        /// <summary>Give the leaf a back face (off when the interior's side of the door is the back: a flat back
        /// would cover the door's window from inside).</summary>
        public bool LeafBack = true;
        /// <summary>Depth of the frame lining the hole, inwards from the surface; 0 = no frame.</summary>
        public double JambDepth = 0.12;
        /// <summary>The frame's inner end, if not the outline itself: another convex outline (u, v), JambDepth below
        /// the door plane (the opening of an inside hatch that is not quite where the outside one is).</summary>
        public List<V2> JambInner;
        /// <summary>With JambInner: the frame's inner end is at least this far under the hull there (jambInnerBelow;
        /// small where the interior's edge lies on the hull, as the Mk1 Inline canopy's does).</summary>
        public double JambInnerBelow = 0.015;
        /// <summary>With JambInner given as u, v, w points (jambInner = u,v,w; ...): the edge the frame ends on, depth
        /// and all (an interior's opening whose straight edges dip under a curved hull): the frame's inner end is
        /// JambInnerBelow under it, not under the hull.</summary>
        public List<V3> JambInnerEdge;
        /// <summary>How far under the hull's cut edge the frame's top edge is (jambTop; negative: above it). Where the
        /// interior's rim lies on the hull the slit under that edge shows through to the hull's inside.</summary>
        public double JambTop = 0.001;
        /// <summary>The door carries a copy of the frame (just inside it) as a skirt: a plug that reaches down to the
        /// inside hatch and swings out whole (the Cupola's floor hatch).</summary>
        public bool Plug;
        /// <summary>Where the plug ends, if not where the frame does: an outline (u, v) PlugDepth below the door
        /// plane (the inside hatch's door, which is smaller than its frame).</summary>
        public List<V2> PlugInner;
        public double PlugDepth = double.NaN;
        /// <summary>Longest frame segment, so the frame follows a curved hull.</summary>
        public double Segment = 0.03;
        /// <summary>Texture coordinate used for the made-up faces (frame, back, edge); null = sampled from the
        /// hull at PlainAt.</summary>
        public V2? PlainUv;
        /// <summary>Door-plane point (u, v) whose look the made-up faces take; null = 4 cm in from the hinge's
        /// middle.</summary>
        public V2? PlainAt;
        /// <summary>Door-plane point whose look the leaf's own made-up faces (edge, back) take; null = PlainAt's.</summary>
        public V2? LeafPlainAt;
        /// <summary>How far (metres) the texture is pulled away from the cut on each side (0 = not).</summary>
        public double EdgeUvPull;
        /// <summary>The inner edge of a rim on the leaf's inside (u, v; star-shaped from the outline's middle), in
        /// place of the plain edge; null = none.</summary>
        public List<V2> LeafRim;
        /// <summary>The rim is moved towards this axis (part coordinates), each point by the same share of its
        /// distance from it (LeafThickness on average), instead of along the surface's normal; null = normal.</summary>
        public V3 LeafRimAxisPoint;
        public V3? LeafRimAxisDir;

        public V3 N => Normal.Normalized(new V3(0, 0, -1));

        public V3 U
        {
            get
            {
                var n = N;
                var u = Up - n * V3.Dot(Up, n);
                return u.Normalized(Math.Abs(n.Y) < 0.9 ? new V3(0, 1, 0) : new V3(0, 0, 1));
            }
        }

        public V3 R => V3.Cross(N, U).Normalized(new V3(1, 0, 0));

        public V3 ToPart(double u, double v, double w) => Center + R * u + U * v + N * w;

        public void ToDoor(V3 p, out double u, out double v, out double w)
        {
            var d = p - Center;
            u = V3.Dot(d, R);
            v = V3.Dot(d, U);
            w = V3.Dot(d, N);
        }

        public V2 OutlineCentroid
        {
            get
            {
                double area = 0, cx = 0, cy = 0;
                int n = Outline.Count;
                for (int i = 0; i < n; i++)
                {
                    var a = Outline[i];
                    var b = Outline[(i + 1) % n];
                    double cr = V2.Cross(a, b);
                    area += cr;
                    cx += (a.X + b.X) * cr;
                    cy += (a.Y + b.Y) * cr;
                }
                if (Math.Abs(area) < 1e-12)
                {
                    var s = new V2(0, 0);
                    foreach (var p in Outline) s += p;
                    return n > 0 ? s * (1.0 / n) : s;
                }
                return new V2(cx / (3 * area), cy / (3 * area));
            }
        }

        /// <summary>The outline wound counter-clockwise in (u, v), or null if it isn't a convex polygon.</summary>
        public List<V2> ConvexCcwOutline(out string problem)
        {
            problem = null;
            var pts = new List<V2>(Outline);
            if (pts.Count < 3)
            {
                problem = "outline needs at least 3 points";
                return null;
            }
            double area = 0;
            for (int i = 0; i < pts.Count; i++) area += V2.Cross(pts[i], pts[(i + 1) % pts.Count]);
            if (Math.Abs(area) < 1e-8)
            {
                problem = "outline has no area";
                return null;
            }
            if (area < 0) pts.Reverse();
            for (int i = 0; i < pts.Count; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Count];
                var c = pts[(i + 2) % pts.Count];
                if (V2.Cross(b - a, c - b) < -1e-9)
                {
                    problem = "outline is not convex at point " + ((i + 1) % pts.Count + 1);
                    return null;
                }
            }
            return pts;
        }

        /// <summary>Reads "u,v; u,v; ..." (semicolons between points).</summary>
        public static List<V2> ParseOutline(string text)
        {
            var list = new List<V2>();
            foreach (var part in (text ?? "").Split(';'))
            {
                if (part.Trim().Length == 0) continue;
                var p = Numbers.Parse(part);
                if (p.Length != 2) throw new FormatException("outline point needs u, v: '" + part + "'");
                list.Add(new V2(p[0], p[1]));
            }
            return list;
        }

        /// <summary>u, v, w points ("u,v,w; ..."), or null when they are u, v only.</summary>
        public static List<V3> ParseEdge(string text)
        {
            var list = new List<V3>();
            foreach (var part in (text ?? "").Split(';'))
            {
                if (part.Trim().Length == 0) continue;
                var p = Numbers.Parse(part);
                if (p.Length == 2) return null;
                if (p.Length != 3) throw new FormatException("edge point needs u, v, w: '" + part + "'");
                list.Add(new V3(p[0], p[1], p[2]));
            }
            return list;
        }

        public static V2 ParseV2(string text)
        {
            var p = Numbers.Parse(text);
            if (p.Length != 2) throw new FormatException("expected u, v: '" + text + "'");
            return new V2(p[0], p[1]);
        }

        /// <summary>A rounded rectangle (or trapezoid when the top and bottom widths differ) as an outline:
        /// <paramref name="corner"/> radius, <paramref name="steps"/> points per corner. Centred on (cu, cv).</summary>
        public static List<V2> RoundedTrapezoid(double cu, double cv, double bottomWidth, double topWidth, double height,
                                                double corner, int steps)
        {
            // corners of the trapezoid, counter-clockwise from bottom left
            var c = new[]
            {
                new V2(cu - bottomWidth / 2, cv - height / 2), new V2(cu + bottomWidth / 2, cv - height / 2),
                new V2(cu + topWidth / 2, cv + height / 2), new V2(cu - topWidth / 2, cv + height / 2),
            };
            var pts = new List<V2>();
            if (corner <= 0 || steps < 1)
            {
                pts.AddRange(c);
                return pts;
            }
            for (int i = 0; i < 4; i++)
            {
                V2 prev = c[(i + 3) % 4], cur = c[i], next = c[(i + 1) % 4];
                V2 d0 = (prev - cur) * (1 / (prev - cur).Length), d1 = (next - cur) * (1 / (next - cur).Length);
                // fillet: tangent points at distance t along both edges
                double cosA = d0.X * d1.X + d0.Y * d1.Y;
                double half = Math.Acos(Math.Max(-1, Math.Min(1, cosA))) / 2;
                double t = corner / Math.Tan(half);
                V2 p0 = cur + d0 * t, p1 = cur + d1 * t;
                var bis = d0 + d1;
                bis = bis * (1 / bis.Length);
                V2 centre = cur + bis * (corner / Math.Sin(half));
                double a0 = Math.Atan2(p0.Y - centre.Y, p0.X - centre.X);
                double a1 = Math.Atan2(p1.Y - centre.Y, p1.X - centre.X);
                double da = a1 - a0;
                while (da > Math.PI) da -= 2 * Math.PI;
                while (da < -Math.PI) da += 2 * Math.PI;
                for (int k = 0; k <= steps; k++)
                {
                    double a = a0 + da * k / steps;
                    pts.Add(new V2(centre.X + corner * Math.Cos(a), centre.Y + corner * Math.Sin(a)));
                }
            }
            return pts;
        }
    }
}
