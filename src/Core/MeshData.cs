using System.Collections.Generic;

namespace SeamlessIVA.Core
{
    /// <summary>A triangle mesh with Unity's vertex channels, independent of Unity. Optional channels are null.</summary>
    public class MeshData
    {
        public List<V3> Positions = new List<V3>();
        public List<V3> Normals;
        public List<V4> Tangents;
        public List<V2> Uv;
        public List<V2> Uv2;
        public List<V4> Colors;
        /// <summary>Triangle index lists, one per submesh (material slot).</summary>
        public List<List<int>> Submeshes = new List<List<int>>();

        public int VertexCount => Positions.Count;

        public int TriangleCount
        {
            get
            {
                int n = 0;
                foreach (var s in Submeshes) n += s.Count / 3;
                return n;
            }
        }

        /// <summary>An empty mesh with the same channels and submesh count.</summary>
        public MeshData EmptyLike()
        {
            var m = new MeshData();
            if (Normals != null) m.Normals = new List<V3>();
            if (Tangents != null) m.Tangents = new List<V4>();
            if (Uv != null) m.Uv = new List<V2>();
            if (Uv2 != null) m.Uv2 = new List<V2>();
            if (Colors != null) m.Colors = new List<V4>();
            for (int i = 0; i < Submeshes.Count; i++) m.Submeshes.Add(new List<int>());
            return m;
        }

        public MeshData Clone()
        {
            var m = new MeshData { Positions = new List<V3>(Positions) };
            if (Normals != null) m.Normals = new List<V3>(Normals);
            if (Tangents != null) m.Tangents = new List<V4>(Tangents);
            if (Uv != null) m.Uv = new List<V2>(Uv);
            if (Uv2 != null) m.Uv2 = new List<V2>(Uv2);
            if (Colors != null) m.Colors = new List<V4>(Colors);
            foreach (var s in Submeshes) m.Submeshes.Add(new List<int>(s));
            return m;
        }

        /// <summary>Appends a vertex that blends three vertices of <paramref name="src"/> by barycentric weights.</summary>
        public int AddBlend(MeshData src, int a, int b, int c, V3 w)
        {
            Positions.Add(src.Positions[a] * w.X + src.Positions[b] * w.Y + src.Positions[c] * w.Z);
            if (Normals != null)
                Normals.Add((src.Normals[a] * w.X + src.Normals[b] * w.Y + src.Normals[c] * w.Z).Normalized(src.Normals[a]));
            if (Tangents != null)
            {
                var t = src.Tangents[a] * w.X + src.Tangents[b] * w.Y + src.Tangents[c] * w.Z;
                var dir = new V3(t.X, t.Y, t.Z).Normalized(new V3(1, 0, 0));
                Tangents.Add(new V4(dir.X, dir.Y, dir.Z, src.Tangents[a].W));
            }
            if (Uv != null) Uv.Add(src.Uv[a] * w.X + src.Uv[b] * w.Y + src.Uv[c] * w.Z);
            if (Uv2 != null) Uv2.Add(src.Uv2[a] * w.X + src.Uv2[b] * w.Y + src.Uv2[c] * w.Z);
            if (Colors != null) Colors.Add(src.Colors[a] * w.X + src.Colors[b] * w.Y + src.Colors[c] * w.Z);
            return Positions.Count - 1;
        }

        /// <summary>Appends a made-up vertex (frame, back faces): given position, normal and uv; other channels
        /// get neutral values.</summary>
        public int AddPlain(V3 position, V3 normal, V3 tangent, V2 uv)
        {
            Positions.Add(position);
            Normals?.Add(normal);
            Tangents?.Add(new V4(tangent.X, tangent.Y, tangent.Z, 1));
            Uv?.Add(uv);
            Uv2?.Add(uv);
            Colors?.Add(new V4(1, 1, 1, 1));
            return Positions.Count - 1;
        }
    }
}
