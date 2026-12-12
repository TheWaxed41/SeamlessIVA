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
        foreach (var group in new[] { "meshes", "ivaMeshes" })
        {
            if (!job.TryGetProperty(group, out var list)) continue;
            bool iva = group == "ivaMeshes";
            foreach (var m in list.EnumerateArray())
            {
                var mesh = ReadMesh(m);
                var toPart = ReadAffine(m.GetProperty("meshToPart"));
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
        sb.Append("],\"hinge\":").Append(hingeJson).Append('}');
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

    static string Pts(List<V2> pts)
    {
        var parts = new List<string>();
        foreach (var p in pts) parts.Add("[" + F(p.X) + "," + F(p.Y) + "]");
        return "[" + string.Join(",", parts) + "]";
    }

    static string P3(V3 p) => "[" + F(p.X) + "," + F(p.Y) + "," + F(p.Z) + "]";

    static string F(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
}
