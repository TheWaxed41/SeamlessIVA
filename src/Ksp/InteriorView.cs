using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using SeamlessIVA.Core;

namespace SeamlessIVA
{
    /// <summary>
    /// Shows a part's interior from outside while one of its doors is open. Stock KSP keeps interiors in their own
    /// "internal space", drawn only by the IVA camera, so here each interior renderer is drawn again into the flight
    /// camera at the part's position (Graphics.DrawMesh: no copies of the objects, animated props follow). It is lit
    /// by the world (sun through the door) plus an optional soft cabin light. Interior geometry that sticks out
    /// through the hull is clipped off at a convex shape wrapped round the part's outside.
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
            /// <summary>Drawn where it is in the world (the hull's lining), not moved from the interior's space.</summary>
            public bool World;
        }

        // the hulls' insides: their meshes turned inside out, per hull mesh
        static readonly Dictionary<string, Mesh> liningCache = new Dictionary<string, Mesh>();
        // per trimmed renderer: points on what the hull clip took away (where the interior stood out of the hull)
        static readonly Dictionary<string, List<V3>> outsideCache = new Dictionary<string, List<V3>>();

        // trimmed meshes per part type and renderer path: null = draw nothing
        static readonly Dictionary<string, Mesh> trimCache = new Dictionary<string, Mesh>();

        /// <summary>In the editor: the interior is one of <see cref="EditorInteriors"/> (inactive, only drawn).</summary>
        readonly bool editor;

        public InteriorView(Part part, bool editor = false)
        {
            Part = part;
            this.editor = editor;
        }

        public Vessel Vessel => Part != null ? Part.vessel : null;
        public bool MadeInterior => created != null;

        public bool Wanted(Camera cam)
        {
            if (editor)
            {
                if (Part == null || !(Settings.EditorInteriors || Settings.EditorHideHulls)) return false;
                if (Settings.AlwaysShowInteriors || (Settings.EditorHideHulls && Part.CrewCapacity > 0)) return true;
                foreach (var d in ModuleSeamlessDoor.All)
                    if (d.part == Part && d.IsAjar) return true;
                return false;
            }
            if (!Settings.ShowInteriors || cam == null || Part == null || Part.vessel == null || !Part.vessel.loaded) return false;
            if (CameraManager.Instance == null || CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.Flight) return false;
            if (MapView.MapIsEnabled) return false;
            bool ajar = Settings.AlwaysShowInteriors;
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
            if (builtVersion != ShellVersion || items.Count == 0 || builtKeep != Settings.KeepInsideHull || builtHide != Settings.EditorHideHulls
                || builtCarve != CarveState()) Build();
            Draw(cam);
            if (!editor) SetLight(Settings.CabinLight);
            return true;
        }

        bool EnsureModel()
        {
            if (editor)
            {
                var m = EditorInteriors.Make(Part);
                if (m == null) return false;
                if (m != model) { model = m; items.Clear(); }
                return true;
            }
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

        bool builtKeep, builtHide;
        string builtCarve = "";

        /// <summary>Which carve = shut doors are shut now (their doorways carved only then): a key for the trims.</summary>
        string CarveState()
        {
            string s = "";
            foreach (var d in ModuleSeamlessDoor.All)
                if (d.part == Part && d.Config != null && d.Config.CarveShut && !d.IsAjar) s += "/shut " + d.doorName;
            return s;
        }

        void Build()
        {
            items.Clear();
            builtVersion = ShellVersion;
            builtKeep = Settings.KeepInsideHull;
            builtHide = Settings.EditorHideHulls;
            builtCarve = CarveState();
            // the part's outside, as a convex shape in its door's coordinates
            ModuleSeamlessDoor door = null;
            foreach (var d in ModuleSeamlessDoor.All)
                if (d.part == Part && d.Bound != null && d.ModelRoot != null) { door = d; break; }
            bool keep = Settings.KeepInsideHull && door != null;
            bool trim = (Settings.TrimInteriors || keep) && door != null;
            Matrix4x4 toWorld = InternalToWorld();
            // keeping the interior inside: each door's doorway is taken out of it, but never the doors' own pieces
            // (the hatches that swing with them), which open out through it
            var doorways = new List<KeyValuePair<ModuleSeamlessDoor, Region>>();
            var hatches = new HashSet<Transform>();   // the hatches' doors: clipped to the hull only, at rest
            var hatchOwner = new Dictionary<Transform, ModuleSeamlessDoor>();
            // the inside hatches' whole props (their frames round the way in): clipped to the hull, never carved out
            // of the doorway, which they line
            var hatchProps = new HashSet<Transform>();
            foreach (var d in ModuleSeamlessDoor.All)
            {
                if (d.part != Part || d.ModelRoot == null || d.Config == null) continue;
                var h = d.InsideHatch(model);
                if (h != null)
                {
                    hatches.Add(h);
                    hatchOwner[h] = d;
                    var prop = h.GetComponentInParent<InternalProp>();
                    if (prop != null) hatchProps.Add(prop.transform);
                }
                if (keep && d.Config.Carve && !(d.Config.CarveShut && d.IsAjar))
                {
                    // (FreeIVA's own hatch openings are cut into the shell's prefab as the game loads, editor
                    // interiors included: nothing more to take out behind the inside hatches)
                    doorways.Add(new KeyValuePair<ModuleSeamlessDoor, Region>(d, d.Doorway()));
                }
            }
            int carved = 0;
            int trimmed = 0, dropped = 0;
            var outside = new List<V3>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                // an editor interior never starts: FreeIVA hasn't put away its tools (the meshes that cut the shell
                // for hatches, the shell's collider)
                if (editor && (!r.enabled || EditorTool(r.name))) continue;
                if (r is MeshRenderer)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null || IsMask(r)) continue;
                    var mesh = mf.sharedMesh;
                    bool ours = r.name.StartsWith("SeamlessDoor_", StringComparison.Ordinal);
                    Transform hatch = HatchOf(r.transform, hatches);
                    if (hatch != null)
                    {
                        // a hatch's door swings with its door, so it is clipped where it rests (to the hull only: it
                        // stood out through its closed outside door), and the clipped door swings
                        if (trim && mesh.isReadable)
                        {
                            string hk = Part.partInfo.name + "/" + model.internalName + "/" + Path(r.transform) + "/" + mesh.vertexCount + "/hatch at rest";
                            if (!trimCache.TryGetValue(hk, out var ht))
                            {
                                Matrix4x4 rest = model.transform.localToWorldMatrix * hatchOwner[hatch].HatchRest
                                                 * hatch.worldToLocalMatrix * r.transform.localToWorldMatrix;
                                var clippedHatch = door.Bound.Clip(MeshBridge.FromMesh(mesh), MeshBridge.ToAffine(door.ModelRoot.worldToLocalMatrix * toWorld * rest), out int hn);
                                // and out of its own outside door (it swings with it as one thick door)
                                var owner = hatchOwner[hatch];
                                var toOwner = MeshBridge.ToAffine(owner.ModelRoot.worldToLocalMatrix * toWorld * rest);
                                if (owner.Config.IvaHatchTrim && clippedHatch != null)
                                {
                                    clippedHatch = Carve.Without(clippedHatch, toOwner, owner.LeafSpace(), out int lc);
                                    hn += lc;
                                }
                                ht = clippedHatch == null ? null : hn == 0 ? mesh : MeshBridge.ToMesh(clippedHatch, mesh.name + " (inside the hull)");
                                trimCache[hk] = ht;
                            }
                            if (ht == null) { dropped++; continue; }
                            if (ht != mesh) trimmed++;
                            mesh = ht;
                        }
                        ours = true;
                    }
                    if (trim && !ours && mesh.isReadable)
                    {
                        string key = Part.partInfo.name + "/" + model.internalName + "/" + Path(r.transform) + "/" + mesh.vertexCount + (keep ? "/kept" + builtCarve : "")
                                     + "@" + At(model.transform.InverseTransformPoint(r.transform.position)) + At((Quaternion.Inverse(model.transform.rotation) * r.transform.rotation).eulerAngles);
                        bool hatchFrame = HatchOf(r.transform, hatchProps) != null;
                        if (hatchFrame) key += "/hatch frame";
                        if (!trimCache.TryGetValue(key, out var t))
                        {
                            var toBound = MeshBridge.ToAffine(door.ModelRoot.worldToLocalMatrix * toWorld * r.transform.localToWorldMatrix);
                            var data = MeshBridge.FromMesh(mesh);
                            var clipped = door.Bound.Clip(data, toBound, out int n);
                            var cut = new List<V3>();
                            if (n > 0) Lining.AddOutside(door.Bound, data, toBound, cut);
                            outsideCache[key] = cut;
                            foreach (var dw in doorways)
                            {
                                if (clipped == null || hatchFrame) break;
                                var toDoor = MeshBridge.ToAffine(dw.Key.ModelRoot.worldToLocalMatrix * toWorld * r.transform.localToWorldMatrix);
                                clipped = Carve.Without(clipped, toDoor, dw.Value, out int c);
                                n += c;
                                if (c > 0) carved++;
                            }
                            t = clipped == null ? null : n == 0 ? mesh : MeshBridge.ToMesh(clipped, mesh.name + " (inside the hull)");
                            trimCache[key] = t;
                        }
                        if (outsideCache.TryGetValue(key, out var cutAway)) outside.AddRange(cutAway);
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
            // the hull's inside, behind the interior: where the interior is clipped at the hull (an interior bigger
            // than its part) the hull's inside shows through the door, not the world beyond it; only there (the hull
            // elsewhere would cover what the interior's windows look out at)
            int lined = 0;
            if (trim && outside.Count > 0 && !(editor && Settings.EditorHideHulls))
            {
                var done = new HashSet<Transform>();
                foreach (var d in ModuleSeamlessDoor.All)
                {
                    if (d.part != Part || d.Config == null) continue;
                    foreach (var name in d.Config.Meshes)
                    {
                        var t = Part.FindModelTransform(name);
                        if (t == null || !done.Add(t)) continue;
                        var mf = t.GetComponent<MeshFilter>();
                        var mr = t.GetComponent<MeshRenderer>();
                        if (mf == null || mr == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                        string lk = Part.partInfo.name + "/" + model.internalName + "/" + name + "/" + mf.sharedMesh.vertexCount + "/" + outside.Count;
                        if (!liningCache.TryGetValue(lk, out var lining))
                        {
                            var near = Lining.Near(MeshBridge.FromMesh(mf.sharedMesh),
                                MeshBridge.ToAffine(door.ModelRoot.worldToLocalMatrix * t.localToWorldMatrix), outside);
                            lining = near == null ? null : MeshBridge.ToMesh(near, mf.sharedMesh.name + " (inside)");
                            liningCache[lk] = lining;
                        }
                        if (lining == null) continue;
                        items.Add(new Item { T = t, Go = t.gameObject, Mesh = lining, Mats = mr.sharedMaterials, World = true });
                        lined++;
                    }
                }
            }
            Log.Info($"interior view of {Part.partInfo.name} ('{model.internalName}'): {items.Count} renderers, " +
                     (trim ? $"{trimmed} clipped and {dropped} hidden at the hull" + (keep ? $", {carved} out of doorways" : "") : "not clipped") + (lined > 0 ? $"; {lined} hull meshes lined" : ""));
        }

        Transform HatchOf(Transform t, HashSet<Transform> roots)
        {
            if (roots.Count == 0) return null;
            for (var x = t; x != null && x != model.transform; x = x.parent)
                if (roots.Contains(x)) return x;
            return null;
        }

        /// <summary>Active, counting only the objects below the interior (an editor interior is itself inactive).</summary>
        bool ActiveBelow(Transform t)
        {
            for (var x = t; x != null && x != model.transform; x = x.parent)
                if (!x.gameObject.activeSelf) return false;
            return true;
        }

        static bool EditorTool(string name) =>
            name == "cutout" || name.StartsWith("cutout", StringComparison.OrdinalIgnoreCase) || name == "shellCollider"
            || name == "windowMask" || name.IndexOf("Blocked", StringComparison.Ordinal) >= 0
            // FreeIVA's hatch tunnels: shown only in IVA when connected (their props never start in the editor)
            || name == "tube";

        static bool IsMask(Renderer r)
        {
            foreach (var m in r.sharedMaterials)
                if (m != null && m.shader != null && m.shader.name.IndexOf("DepthMask", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return r.name.IndexOf("DepthMask", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // identical props in different places clip differently
        static string At(Vector3 p) => $"({p.x:0.000},{p.y:0.000},{p.z:0.000})";

        static string Path(Transform t)
        {
            string p = t.name;
            for (var x = t.parent; x != null && x.GetComponent<InternalModel>() == null; x = x.parent) p = x.name + "/" + p;
            return p;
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
                if (it.Go == null || !(editor ? ActiveBelow(it.T) : it.Go.activeInHierarchy)) continue;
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
                    m = it.World ? it.T.localToWorldMatrix : toWorld * it.T.localToWorldMatrix;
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
            if (editor && Part != null) EditorInteriors.Drop(Part);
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
