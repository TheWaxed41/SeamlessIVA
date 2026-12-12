using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SeamlessIVA
{
    /// <summary>
    /// Shows a part's interior from outside while one of its doors is open. Stock KSP keeps interiors in their own
    /// "internal space", drawn only by the IVA camera, so here each interior renderer is drawn again into the flight
    /// camera at the part's position (Graphics.DrawMesh: no copies of the objects, animated props follow). It is lit
    /// by the world (sun through the door) plus an optional soft cabin light. Interior geometry that sticks out
    /// through the hull is trimmed away using the part's colliders.
    /// </summary>
    class InteriorView
    {
        public readonly Part Part;
        InternalModel model;
        int builtVersion = -1;
        readonly List<Item> items = new List<Item>();
        Light light;
        float bakeTimer;
        float hiddenSince = -1;
        /// <summary>An interior made here for a vessel that isn't the active one (stock keeps none for those).</summary>
        InternalModel created;

        /// <summary>Bumped whenever an IVA shell is cut, so views rebuild their lists.</summary>
        public static int ShellVersion;

        class Item
        {
            public Transform T;
            public GameObject Go;
            public Mesh Mesh;
            public Material[] Mats;
            public SkinnedMeshRenderer Skinned;
            public Mesh Baked;
        }

        // trimmed meshes per part type and renderer path: null = draw nothing
        static readonly Dictionary<string, Mesh> trimCache = new Dictionary<string, Mesh>();

        public InteriorView(Part part)
        {
            Part = part;
        }

        public Vessel Vessel => Part != null ? Part.vessel : null;
        public bool MadeInterior => created != null;

        public bool Wanted(Camera cam)
        {
            if (!Settings.ShowInteriors || cam == null || Part == null || Part.vessel == null || !Part.vessel.loaded) return false;
            if (CameraManager.Instance == null || CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.Flight) return false;
            if (MapView.MapIsEnabled) return false;
            bool ajar = false;
            foreach (var d in ModuleSeamlessDoor.All)
                if (d.part == Part && d.IsAjar) { ajar = true; break; }
            if (!ajar) return false;
            return (cam.transform.position - Part.transform.position).sqrMagnitude < Settings.InteriorRange * Settings.InteriorRange;
        }

        /// <summary>Draw this frame (call from LateUpdate). Returns false when the view can be dropped.</summary>
        public bool Tick(Camera cam)
        {
            if (Part == null) { Dispose(); return false; }
            if (!Wanted(cam))
            {
                SetLight(false);
                if (hiddenSince < 0) hiddenSince = Time.time;
                if (Time.time - hiddenSince > 30f)
                {
                    Dispose();
                    return false;
                }
                return true;
            }
            hiddenSince = -1;
            if (!EnsureModel()) return true;
            if (builtVersion != ShellVersion || items.Count == 0) Build();
            Draw(cam);
            SetLight(Settings.CabinLight);
            return true;
        }

        bool EnsureModel()
        {
            if (Part.internalModel == null)
            {
                if (Part.vessel.packed) return false;
                try
                {
                    // stock only keeps interiors for the active vessel; make one (without crew) for this view
                    Part.CreateInternalModel();
                    if (Part.internalModel == null) return false;
                    Part.internalModel.Initialize(Part);
                    Part.internalModel.SetVisible(false);
                    if (Part.vessel != FlightGlobals.ActiveVessel) created = Part.internalModel;
                    Log.Info($"interior '{Part.internalModel.internalName}' made for {Part.partInfo.name} on {Part.vessel.vesselName} to show through its door");
                }
                catch (Exception e)
                {
                    Log.Error($"could not make the interior of {Part.partInfo.name}: {e.Message}");
                    return false;
                }
            }
            if (Part.internalModel != model)
            {
                model = Part.internalModel;
                items.Clear();
            }
            return true;
        }

        void Build()
        {
            items.Clear();
            builtVersion = ShellVersion;
            var colliders = new List<Collider>();
            if (Settings.TrimInteriors)
            {
                foreach (var c in Part.GetComponentsInChildren<Collider>())
                {
                    if (c.isTrigger || !c.enabled) continue;
                    if (c is MeshCollider mc && !mc.convex) continue;
                    if (c is WheelCollider) continue;
                    colliders.Add(c);
                }
            }
            Matrix4x4 toWorld = InternalToWorld();
            int trimmed = 0, dropped = 0;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r is MeshRenderer mr)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null || IsMask(r)) continue;
                    var mesh = mf.sharedMesh;
                    bool ours = r.name.StartsWith("SeamlessDoor_", StringComparison.Ordinal);
                    if (colliders.Count > 0 && !ours && mesh.isReadable)
                    {
                        string key = Part.partInfo.name + "/" + model.internalName + "/" + Path(r.transform) + "/" + mesh.vertexCount;
                        if (!trimCache.TryGetValue(key, out var t))
                        {
                            t = Trim(mesh, toWorld * r.transform.localToWorldMatrix, colliders);
                            trimCache[key] = t;
                        }
                        if (t == null) { dropped++; continue; }
                        if (t != mesh) trimmed++;
                        mesh = t;
                    }
                    items.Add(new Item { T = r.transform, Go = r.gameObject, Mesh = mesh, Mats = r.sharedMaterials });
                }
                else if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    items.Add(new Item { T = r.transform, Go = r.gameObject, Skinned = smr, Mats = r.sharedMaterials, Baked = new Mesh() });
                }
            }
            Log.Info($"interior view of {Part.partInfo.name} ('{model.internalName}'): {items.Count} renderers, {trimmed} trimmed and {dropped} hidden at the hull (colliders: {colliders.Count})");
        }

        static bool IsMask(Renderer r)
        {
            foreach (var m in r.sharedMaterials)
                if (m != null && m.shader != null && m.shader.name.IndexOf("DepthMask", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return r.name.IndexOf("DepthMask", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string Path(Transform t)
        {
            string p = t.name;
            for (var x = t.parent; x != null && x.GetComponent<InternalModel>() == null; x = x.parent) p = x.name + "/" + p;
            return p;
        }

        /// <summary>Removes triangles with a corner outside all the part's colliders (2 cm leeway).
        /// Returns the mesh itself if nothing sticks out, null if everything does.</summary>
        static Mesh Trim(Mesh mesh, Matrix4x4 toWorld, List<Collider> colliders)
        {
            var verts = mesh.vertices;
            var inside = new bool[verts.Length];
            int insideCount = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = toWorld.MultiplyPoint3x4(verts[i]);
                foreach (var c in colliders)
                {
                    if ((c.ClosestPoint(p) - p).sqrMagnitude < 0.0004f) { inside[i] = true; insideCount++; break; }
                }
            }
            if (insideCount == verts.Length) return mesh;
            if (insideCount == 0) return null;
            var copy = UnityEngine.Object.Instantiate(mesh);
            copy.name = mesh.name + " (trimmed)";
            int kept = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s);
                var keep = new List<int>(tris.Length);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    if (inside[tris[t]] && inside[tris[t + 1]] && inside[tris[t + 2]])
                    {
                        keep.Add(tris[t]); keep.Add(tris[t + 1]); keep.Add(tris[t + 2]);
                    }
                }
                kept += keep.Count;
                copy.SetTriangles(keep, s);
            }
            return kept == 0 ? null : copy;
        }

        Matrix4x4 InternalToWorld()
        {
            return Part.transform.localToWorldMatrix * Matrix4x4.Rotate(MeshBridge.InternalToPart) * model.transform.worldToLocalMatrix;
        }

        void Draw(Camera cam)
        {
            Matrix4x4 toWorld = InternalToWorld();
            bakeTimer -= Time.deltaTime;
            bool bake = bakeTimer <= 0;
            if (bake) bakeTimer = 0.1f;
            foreach (var it in items)
            {
                if (it.Go == null || !it.Go.activeInHierarchy) continue;
                Mesh mesh;
                Matrix4x4 m;
                if (it.Skinned != null)
                {
                    if (bake) it.Skinned.BakeMesh(it.Baked);
                    mesh = it.Baked;
                    m = toWorld * Matrix4x4.TRS(it.T.position, it.T.rotation, Vector3.one);
                }
                else
                {
                    mesh = it.Mesh;
                    m = toWorld * it.T.localToWorldMatrix;
                }
                if (mesh == null) continue;
                int subs = mesh.subMeshCount;
                for (int s = 0; s < subs; s++)
                {
                    if (it.Mats == null || it.Mats.Length == 0) break;
                    var mat = it.Mats[Math.Min(s, it.Mats.Length - 1)];
                    if (mat == null) continue;
                    Graphics.DrawMesh(mesh, m, mat, 0, cam, s, null, ShadowCastingMode.Off, true);
                }
            }
        }

        void SetLight(bool on)
        {
            if (!on)
            {
                if (light != null && light.enabled) light.enabled = false;
                return;
            }
            if (light == null)
            {
                var go = new GameObject("SeamlessIVA_cabinLight");
                go.transform.SetParent(Part.transform, false);
                go.transform.localPosition = Vector3.zero;
                light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 2.5f;
                light.intensity = 0.7f;
                light.color = new Color(1f, 0.95f, 0.85f);
                light.shadows = LightShadows.None;
                light.cullingMask = 1; // the interior is drawn on layer 0; never the scaled-space layers
            }
            light.enabled = true;
        }

        public void Dispose()
        {
            if (light != null) UnityEngine.Object.Destroy(light.gameObject);
            light = null;
            foreach (var it in items)
                if (it.Baked != null) UnityEngine.Object.Destroy(it.Baked);
            items.Clear();
            if (created != null)
            {
                // stock builds the interior itself when the vessel becomes active: it must not find this one
                if (Part != null && Part.internalModel == created) Part.internalModel = null;
                UnityEngine.Object.Destroy(created.gameObject);
            }
            created = null;
            model = null;
        }
    }
}
