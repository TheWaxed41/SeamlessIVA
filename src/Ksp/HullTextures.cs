using System;
using System.Collections.Generic;
using SeamlessIVA.Core;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>
    /// Repaints a part's hull textures round its doors (doors with paint* keys: a hatch painted in another shape
    /// than the door the interior has). The stock texture is read back from the GPU, repainted in memory
    /// (<see cref="HullPaint"/>) and put on copies of the hull's materials; no texture file is shipped or changed.
    /// Done once per part type, before the first door is cut (the doors' leaves and frames take the hull's materials).
    /// </summary>
    static class HullTextures
    {
        // part name + mesh name -> the repainted materials
        static readonly Dictionary<string, Material[]> painted = new Dictionary<string, Material[]>();
        static readonly HashSet<Material> ours = new HashSet<Material>();

        public static void Apply(Part part, Transform model)
        {
            var partConfig = part.partInfo?.partConfig;
            if (partConfig == null) return;
            var byMesh = new Dictionary<string, List<DoorConfig>>();
            foreach (var node in partConfig.GetNodes("MODULE"))
            {
                if (node.GetValue("name") != nameof(ModuleSeamlessDoor)) continue;
                bool paints = false;
                foreach (ConfigNode.Value v in node.values) paints |= v.name.StartsWith("paint", StringComparison.Ordinal);
                if (!paints) continue;
                var cfg = DoorConfig.Read(k => node.GetValue(k));
                if (!cfg.Paint.Any) continue;
                for (int i = 0; i < cfg.Meshes.Count; i++)
                {
                    if (!byMesh.TryGetValue(cfg.Meshes[i], out var list)) byMesh[cfg.Meshes[i]] = list = new List<DoorConfig>();
                    list.Add(cfg);
                }
            }
            foreach (var kv in byMesh)
            {
                Transform t = part.FindModelTransform(kv.Key);
                var mf = t != null ? t.GetComponent<MeshFilter>() : null;
                var mr = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (mf == null || mr == null || mf.sharedMesh == null) continue;
                var mats = mr.sharedMaterials;
                bool done = mats.Length > 0;
                foreach (var m in mats) done &= m != null && ours.Contains(m);
                if (done) continue;   // a copy of a part already painted (the editor)
                string key = part.partInfo.name + "/" + kv.Key;
                if (!painted.TryGetValue(key, out var result))
                {
                    result = Paint(part, model, t, mf.sharedMesh, mats, kv.Value);
                    painted[key] = result;
                }
                if (result != null) mr.sharedMaterials = result;
            }
        }

        static Material[] Paint(Part part, Transform model, Transform t, Mesh mesh, Material[] mats, List<DoorConfig> doors)
        {
            string what = part.partInfo.name + " '" + t.name + "'";
            foreach (var cfg in doors)
            {
                int i = cfg.Meshes.IndexOf(t.name);
                if (i >= 0 && i < cfg.MeshVertices.Count && mesh.vertexCount != cfg.MeshVertices[i])
                {
                    Log.Warn($"{what}: {mesh.vertexCount} vertices, not the stock model's {cfg.MeshVertices[i]}; texture left as it is");
                    return null;
                }
            }
            if (!mesh.isReadable)
            {
                Log.Warn($"{what}: mesh not readable; texture left as it is");
                return null;
            }
            var started = DateTime.UtcNow;
            var data = MeshBridge.FromMesh(mesh);
            var root = ModuleSeamlessDoor.RootOf(t, model);
            var toPart = MeshBridge.ToAffine(root.worldToLocalMatrix * t.localToWorldMatrix);
            var result = new Material[mats.Length];
            bool any = false;
            for (int s = 0; s < mats.Length; s++)
            {
                var src = mats[s];
                if (src == null) continue;
                Material copy = null;
                foreach (var prop in new[] { "_MainTex", "_Emissive" })
                {
                    if (!src.HasProperty(prop) || !(src.GetTexture(prop) is Texture2D tex)) continue;
                    var jobs = new List<HullPaint.Job>();
                    foreach (var cfg in doors)
                    {
                        cfg.Paint.Bounds(cfg.Shape.Outline, out double minU, out double maxU, out double minV, out double maxV);
                        var map = PixelMap.Build(data, toPart, cfg.Shape, tex.width, tex.height, mats.Length > 1 ? s : -1, minU, maxU, minV, maxV, cfg.Paint.Depth, cfg.Paint.MinFacing);
                        if (map.At.Count > 0) jobs.Add(new HullPaint.Job { Map = map, Outline = cfg.Shape.Outline, Spec = cfg.Paint });
                    }
                    if (jobs.Count == 0) continue;
                    var img = Read(tex);
                    HullPaint.Paint(img, prop == "_Emissive", jobs);
                    if (copy == null) copy = new Material(src) { name = src.name + " (SeamlessIVA)" };
                    copy.SetTexture(prop, Write(img, tex));
                }
                result[s] = copy ?? src;
                if (copy != null)
                {
                    ours.Add(copy);
                    any = true;
                }
            }
            if (!any) return null;
            foreach (var m in result) ours.Add(m);
            Log.Info($"repainted {what} round its doors in {(DateTime.UtcNow - started).TotalMilliseconds:0} ms");
            return result;
        }

        /// <summary>A texture's pixels, through the GPU (KSP's textures are not readable).</summary>
        static RgbaImage Read(Texture2D tex)
        {
            int w = tex.width, h = tex.height;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            var prev = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels32();
            UnityEngine.Object.Destroy(t);
            var img = new RgbaImage(w, h);
            for (int i = 0; i < px.Length; i++)
            {
                img.Px[i * 4] = px[i].r / 255f;
                img.Px[i * 4 + 1] = px[i].g / 255f;
                img.Px[i * 4 + 2] = px[i].b / 255f;
                img.Px[i * 4 + 3] = px[i].a / 255f;
            }
            return img;
        }

        static Texture2D Write(RgbaImage img, Texture2D like)
        {
            var px = new Color32[img.Width * img.Height];
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color32(B(img.Px[i * 4]), B(img.Px[i * 4 + 1]), B(img.Px[i * 4 + 2]), B(img.Px[i * 4 + 3]));
            var t = new Texture2D(img.Width, img.Height, TextureFormat.RGBA32, true)
            {
                name = like.name + " (SeamlessIVA)",
                wrapMode = like.wrapMode,
                filterMode = like.filterMode,
                anisoLevel = like.anisoLevel,
            };
            t.SetPixels32(px);
            t.Apply(true);
            t.Compress(true);
            t.Apply(false, true);
            return t;
        }

        static byte B(float f) => (byte)Math.Max(0, Math.Min(255, (int)Math.Round(f * 255)));
    }
}
