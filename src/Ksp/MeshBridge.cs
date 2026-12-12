using System.Collections.Generic;
using SeamlessIVA.Core;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>Unity meshes and matrices to and from the pure-logic types in SeamlessIVA.Core.</summary>
    static class MeshBridge
    {
        public static MeshData FromMesh(Mesh mesh)
        {
            var d = new MeshData();
            var verts = mesh.vertices;
            foreach (var v in verts) d.Positions.Add(new V3(v.x, v.y, v.z));
            var normals = mesh.normals;
            if (normals != null && normals.Length == verts.Length)
            {
                d.Normals = new List<V3>(normals.Length);
                foreach (var n in normals) d.Normals.Add(new V3(n.x, n.y, n.z));
            }
            var tangents = mesh.tangents;
            if (tangents != null && tangents.Length == verts.Length)
            {
                d.Tangents = new List<V4>(tangents.Length);
                foreach (var t in tangents) d.Tangents.Add(new V4(t.x, t.y, t.z, t.w));
            }
            d.Uv = Uvs(mesh.uv, verts.Length);
            d.Uv2 = Uvs(mesh.uv2, verts.Length);
            var colors = mesh.colors;
            if (colors != null && colors.Length == verts.Length)
            {
                d.Colors = new List<V4>(colors.Length);
                foreach (var c in colors) d.Colors.Add(new V4(c.r, c.g, c.b, c.a));
            }
            for (int s = 0; s < mesh.subMeshCount; s++) d.Submeshes.Add(new List<int>(mesh.GetTriangles(s)));
            return d;
        }

        static List<V2> Uvs(Vector2[] uv, int count)
        {
            if (uv == null || uv.Length != count) return null;
            var l = new List<V2>(uv.Length);
            foreach (var u in uv) l.Add(new V2(u.x, u.y));
            return l;
        }

        public static Mesh ToMesh(MeshData d, string name)
        {
            var m = new Mesh { name = name };
            if (d.VertexCount > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            var verts = new Vector3[d.VertexCount];
            for (int i = 0; i < verts.Length; i++) verts[i] = V(d.Positions[i]);
            m.vertices = verts;
            if (d.Normals != null)
            {
                var n = new Vector3[verts.Length];
                for (int i = 0; i < n.Length; i++) n[i] = V(d.Normals[i]);
                m.normals = n;
            }
            if (d.Tangents != null)
            {
                var t = new Vector4[verts.Length];
                for (int i = 0; i < t.Length; i++) t[i] = new Vector4((float)d.Tangents[i].X, (float)d.Tangents[i].Y, (float)d.Tangents[i].Z, (float)d.Tangents[i].W);
                m.tangents = t;
            }
            if (d.Uv != null) m.uv = ToUnity(d.Uv);
            if (d.Uv2 != null) m.uv2 = ToUnity(d.Uv2);
            if (d.Colors != null)
            {
                var c = new Color[verts.Length];
                for (int i = 0; i < c.Length; i++) c[i] = new Color((float)d.Colors[i].X, (float)d.Colors[i].Y, (float)d.Colors[i].Z, (float)d.Colors[i].W);
                m.colors = c;
            }
            m.subMeshCount = d.Submeshes.Count;
            for (int s = 0; s < d.Submeshes.Count; s++) m.SetTriangles(d.Submeshes[s], s);
            if (d.Normals == null) m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        static Vector2[] ToUnity(List<V2> uv)
        {
            var a = new Vector2[uv.Count];
            for (int i = 0; i < a.Length; i++) a[i] = new Vector2((float)uv[i].X, (float)uv[i].Y);
            return a;
        }

        public static Vector3 V(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
        public static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);

        public static Affine ToAffine(Matrix4x4 m)
        {
            return new Affine
            {
                R0 = new V3(m.m00, m.m01, m.m02),
                R1 = new V3(m.m10, m.m11, m.m12),
                R2 = new V3(m.m20, m.m21, m.m22),
                T = new V3(m.m03, m.m13, m.m23),
            };
        }

        /// <summary>The internal model's placement relative to its part: KSP turns internals by Euler(90, 180, 0).</summary>
        public static readonly Quaternion InternalToPart = Quaternion.Euler(90f, 180f, 0f);
    }
}
