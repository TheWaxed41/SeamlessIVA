// Door preview: runs the mod's own door cutting (src/Core) on meshes exported from a .mu model by
// tools/doorpreview.py and writes the results, in part coordinates, for Blender to render.
//   dotnet run --project tools/preview -- job.json result.json
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using SeamlessIVA.Core;

static class Program
{
    static int Main(string[] args)
    {
        var job = JsonDocument.Parse(File.ReadAllText(args[0])).RootElement;
        var door = new Dictionary<string, string>();
        foreach (var p in job.GetProperty("door").EnumerateObject()) door[p.Name] = p.Value.GetString();
        var cfg = DoorConfig.Read(k => door.TryGetValue(k, out var v) ? v : null);
        double angle = job.GetProperty("angle").GetDouble();
        var sb = new StringBuilder();
        // the outline as the game makes it (rounded corners and all), the frame's inner outline, the door's frame
        sb.Append("{\"outline\":").Append(Pts(cfg.Shape.Outline));
        sb.Append(",\"jambInner\":").Append(cfg.Shape.JambInner != null ? Pts(cfg.Shape.JambInner) : "null");
        sb.Append(",\"frame\":{\"c\":").Append(P3(cfg.Shape.Center)).Append(",\"r\":").Append(P3(cfg.Shape.R))
          .Append(",\"u\":").Append(P3(cfg.Shape.U)).Append(",\"n\":").Append(P3(cfg.Shape.N)).Append('}');
        string hingeJson = "null";
        sb.Append(",\"pieces\":[");
        bool first = true;
        V3? hingeA = null, hingeB = null;
        int status = 0;
        SurfaceMap skin = null;
        string trimJson = "null";
        foreach (var group in new[] { "meshes", "ivaMeshes" })
        {
            if (!job.TryGetProperty(group, out var list)) continue;
            bool iva = group == "ivaMeshes";
            foreach (var m in list.EnumerateArray())
            {
                var mesh = ReadMesh(m);
                var toPart = ReadAffine(m.GetProperty("meshToPart"));
                if (!iva && hingeA == null && cfg.Paint.Any && job.TryGetProperty("paint", out var paint))
                {
                    // repaint the hull's textures round the door, as the game does (HullTextures)
                    cfg.Paint.Bounds(cfg.Shape.Outline, out double minU, out double maxU, out double minV, out double maxV);
                    foreach (var tex in paint.EnumerateArray())
                    {
                        var img = ReadRaw(tex.GetProperty("in").GetString());
                        var map = PixelMap.Build(mesh, toPart, cfg.Shape, img.Width, img.Height, -1, minU, maxU, minV, maxV, cfg.Paint.Depth, cfg.Paint.MinFacing);
                        if (Environment.GetEnvironmentVariable("SIVA_PAINT_DEBUG") != null)
                            foreach (var kv in map.At)
                            {
                                bool clear = false;
                                foreach (var poly in cfg.Paint.Clear) clear |= HullPaint.Inside(poly, kv.Value);
                                img.Px[kv.Key * 4] = clear ? 1f : 0f;
                                img.Px[kv.Key * 4 + 1] = clear ? 0f : 1f;
                            }
                        else
                        HullPaint.Paint(img, tex.GetProperty("emissive").GetBoolean(),
                                        new List<HullPaint.Job> { new HullPaint.Job { Map = map, Outline = cfg.Shape.Outline, Spec = cfg.Paint } });
                        WriteRaw(tex.GetProperty("out").GetString(), img);
                        Console.WriteLine($"painted {Path.GetFileName(tex.GetProperty("in").GetString())}: {map.At.Count} pixels mapped, {map.MetresPerPixel * 1000:0.0} mm a pixel");
                    }
                }
                var r = HullCutter.Cut(mesh, toPart, iva ? cfg.IvaShape : cfg.Shape, iva ? CutFacing.Inward : CutFacing.Outward,
                                       iva ? hingeA : null, iva ? hingeB : null, iva ? skin : null);
                string name = m.GetProperty("name").GetString();
                if (!r.Ok)
                {
                    Console.WriteLine($"{(iva ? "IVA " : "")}{name}: {r.Problem}");
                    status = 1;
                    continue;
                }
                if (!iva && hingeA == null)
                {
                    // what the game trims the interior with (InteriorView): the hull's bound, the doorway, the space
                    // the shut door takes (for the inside hatch's door)
                    var pts = new List<V3>();
                    foreach (var p in mesh.Positions) pts.Add(toPart.Point(p));
                    var bound = new ConvexBound(pts, ConvexBound.FaceDirections(mesh, toPart), 400, -cfg.BoundInset);
                    var sk = r.Skin;
                    Func<double, double, double> top = (u, v) => sk != null ? sk.W(u, v) : 0;
                    var shape = cfg.Shape;
                    var doorway = Carve.Lining(cfg.CarveShape, top, cfg.CarveDepthOrDoorway, 0.003);
                    var plain = new DoorShape { Outline = shape.Outline, Center = shape.Center, Normal = shape.Normal, Up = shape.Up };
                    var leafSpace = cfg.IvaHatchTrim
                        ? Carve.Lining(shape.JambInner == null ? shape : plain, top, Math.Max(shape.LeafThickness, 0.005) + 0.002, 0, 4) : null;
                    trimJson = "{\"bound\":" + Planes(bound.Planes()) + ",\"doorway\":" + (cfg.Carve && !(cfg.CarveShut && angle != 0) ? RegionJson(doorway) : "null") + ",\"leaf\":" +
                               (leafSpace != null ? RegionJson(leafSpace) : "null") + "}";
                    hingeA = r.HingePartA; hingeB = r.HingePartB; skin = r.Skin;
                    hingeJson = "{\"point\":" + P3(toPart.Point(r.HingePoint)) + ",\"axis\":" + P3(toPart.Vector(r.HingeAxis).Normalized()) + "}";
                }
                Console.WriteLine($"{(iva ? "IVA " : "")}{name}: {mesh.TriangleCount} triangles, {r.TrianglesCut} cut, door front {r.LeafTriangles}, " +
                                  $"door total {r.Leaf.TriangleCount}, frame {r.Jamb?.TriangleCount ?? 0}, hull now {r.Hull.TriangleCount}; " +
                                  $"surface at w {r.CenterW:0.###}, left in the hole {r.Residue}, edge off the hinge {r.HingeError * 100:0.0} cm, whole pieces {r.IslandTriangles}, hinge {toPart.Point(r.HingePoint)} axis {toPart.Vector(r.HingeAxis).Normalized()}");
                var rot = RotationAbout(r.HingePoint, r.HingeAxis, angle * Math.PI / 180);
                Piece(sb, ref first, name + "_hull", iva, r.Hull, toPart);
                Piece(sb, ref first, name + "_door", iva, r.Leaf, toPart * rot);
                if (r.Jamb != null) Piece(sb, ref first, name + "_frame", iva, r.Jamb, toPart);
            }
        }
        // as ModuleSeamlessDoor.ClearShell and FitPanel do to the interior
        if (job.TryGetProperty("ivaClear", out var clearList) && hingeA != null)
            foreach (var m in clearList.EnumerateArray())
            {
                var mesh = ReadMesh(m);
                var toPart = ReadAffine(m.GetProperty("meshToPart"));
                var iv = cfg.IvaShape;
                var shape = new DoorShape
                {
                    Center = iv.Center, Normal = iv.Normal, Up = iv.Up, Outline = iv.Outline, HingeA = iv.HingeA, HingeB = iv.HingeB,
                    DepthOut = iv.DepthOut, DepthIn = cfg.IvaClearDepth, SearchDepth = iv.SearchDepth, MinFacing = iv.MinFacing,
                    IslandDepth = 0, LeafThickness = 0, JambDepth = 0, LeafBack = false,
                };
                var r = HullCutter.Cut(mesh, toPart, shape, CutFacing.Inward, hingeA, hingeB, skin);
                string name = m.GetProperty("name").GetString();
                Console.WriteLine(r.Ok ? $"cleared IVA {name}: {r.TrianglesCut} triangles cut, {r.Leaf.TriangleCount} dropped" : $"IVA {name} (clear): {r.Problem}");
                if (r.Ok) Piece(sb, ref first, name + "_hull", true, r.Hull, toPart);
            }
        // as ModuleSeamlessDoor.AddRing does to the interior
        if (cfg.Ring.Any && job.TryGetProperty("ivaRingLike", out var likeEl))
        {
            var like = ReadMesh(likeEl);
            var likeToPart = ReadAffine(likeEl.GetProperty("meshToPart"));
            var sh = cfg.Shape;
            var pts = new List<V3>();
            for (int i = 0; i < like.VertexCount; i++)
            {
                sh.ToDoor(likeToPart.Point(like.Positions[i]), out double u, out double v, out double w);
                pts.Add(new V3(u, v, w));
            }
            var ring = IvaRing.Build(cfg.Ring, pts, like.Uv);
            if (ring != null)
            {
                V3 R = sh.R, U = sh.U, N = sh.N;
                var doorToPart = new Affine { R0 = new V3(R.X, U.X, N.X), R1 = new V3(R.Y, U.Y, N.Y), R2 = new V3(R.Z, U.Z, N.Z), T = sh.Center };
                Console.WriteLine($"ring round the inside hatch: {ring.TriangleCount} triangles, like {cfg.Ring.Like}");
                Piece(sb, ref first, cfg.Ring.Like + "_ring", true, ring, doorToPart);
            }
        }
        sb.Append("],\"hinge\":").Append(hingeJson).Append(",\"trim\":").Append(trimJson).Append('}');
        File.WriteAllText(args[1], sb.ToString());
        return status;
    }

    static Affine RotationAbout(V3 point, V3 axis, double angle)
    {
        // p' = point + Rot(p - point)
        V3 ex = V3.Rotate(new V3(1, 0, 0), axis, angle), ey = V3.Rotate(new V3(0, 1, 0), axis, angle), ez = V3.Rotate(new V3(0, 0, 1), axis, angle);
        var a = new Affine { R0 = new V3(ex.X, ey.X, ez.X), R1 = new V3(ex.Y, ey.Y, ez.Y), R2 = new V3(ex.Z, ey.Z, ez.Z) };
        a.T = point - a.Vector(point);
        return a;
    }

    static MeshData ReadMesh(JsonElement m)
    {
        var d = new MeshData { Uv = new List<V2>(), Normals = new List<V3>() };
        foreach (var v in m.GetProperty("positions").EnumerateArray()) d.Positions.Add(V(v));
        foreach (var v in m.GetProperty("normals").EnumerateArray()) d.Normals.Add(V(v));
        foreach (var v in m.GetProperty("uv").EnumerateArray()) d.Uv.Add(new V2(v[0].GetDouble(), v[1].GetDouble()));
        if (d.Normals.Count != d.Positions.Count) d.Normals = null;
        if (d.Uv.Count != d.Positions.Count) d.Uv = null;
        foreach (var s in m.GetProperty("submeshes").EnumerateArray())
        {
            var list = new List<int>();
            foreach (var i in s.EnumerateArray()) list.Add(i.GetInt32());
            d.Submeshes.Add(list);
        }
        return d;
    }

    /// <summary>Raw RGBA floats: width, height (int32), then 4 float32 a pixel, row 0 at the bottom.</summary>
    static RgbaImage ReadRaw(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        var img = new RgbaImage(r.ReadInt32(), r.ReadInt32());
        for (int i = 0; i < img.Px.Length; i++) img.Px[i] = r.ReadSingle();
        return img;
    }

    static void WriteRaw(string path, RgbaImage img)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write(img.Width);
        w.Write(img.Height);
        foreach (var f in img.Px) w.Write(f);
    }

    static V3 V(JsonElement v) => new V3(v[0].GetDouble(), v[1].GetDouble(), v[2].GetDouble());

    /// <summary>A chain of local transforms, outermost first: [part placement, child, grandchild, ...].</summary>
    static Affine ReadAffine(JsonElement chain)
    {
        var a = Affine.Identity;
        foreach (var x in chain.EnumerateArray())
        {
            var t = x.GetProperty("t"); var q = x.GetProperty("q"); var s = x.GetProperty("s");
            a = a * Affine.TRS(V(t), new V4(q[0].GetDouble(), q[1].GetDouble(), q[2].GetDouble(), q[3].GetDouble()), V(s));
        }
        return a;
    }

    static void Piece(StringBuilder sb, ref bool first, string name, bool iva, MeshData m, Affine toPart)
    {
        if (!first) sb.Append(',');
        first = false;
        sb.Append("{\"name\":\"").Append(name).Append("\",\"iva\":").Append(iva ? "true" : "false").Append(",\"verts\":[");
        for (int i = 0; i < m.VertexCount; i++)
        {
            var p = toPart.Point(m.Positions[i]);
            if (i > 0) sb.Append(',');
            sb.Append('[').Append(F(p.X)).Append(',').Append(F(p.Y)).Append(',').Append(F(p.Z)).Append(']');
        }
        sb.Append("],\"uv\":[");
        for (int i = 0; m.Uv != null && i < m.Uv.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append('[').Append(F(m.Uv[i].X)).Append(',').Append(F(m.Uv[i].Y)).Append(']');
        }
        sb.Append("],\"submeshes\":[");
        for (int s = 0; s < m.Submeshes.Count; s++)
        {
            if (s > 0) sb.Append(',');
            sb.Append('[').Append(string.Join(",", m.Submeshes[s])).Append(']');
        }
        sb.Append("]}");
    }

    static string Planes(IEnumerable<HalfSpace> planes)
    {
        var parts = new List<string>();
        foreach (var h in planes) parts.Add(Plane(h));
        return "[" + string.Join(",", parts) + "]";
    }

    static string RegionJson(Region r)
    {
        var cells = new List<string>();
        foreach (var c in r.Cells)
            cells.Add("{\"sides\":" + Planes(c.Sides) + ",\"floor\":" + (c.Floor.HasValue ? Plane(c.Floor.Value) : "null") + "}");
        return "{\"column\":" + Planes(r.Column) + ",\"cells\":[" + string.Join(",", cells) + "]}";
    }

    static string Plane(HalfSpace h) => "[" + F6(h.N.X) + "," + F6(h.N.Y) + "," + F6(h.N.Z) + "," + F6(h.D) + "]";

    static string F6(double v) => v.ToString("0.#######", CultureInfo.InvariantCulture);

    static string Pts(List<V2> pts)
    {
        var parts = new List<string>();
        foreach (var p in pts) parts.Add("[" + F(p.X) + "," + F(p.Y) + "]");
        return "[" + string.Join(",", parts) + "]";
    }

    static string P3(V3 p) => "[" + F(p.X) + "," + F(p.Y) + "," + F(p.Z) + "]";

    static string F(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
}
