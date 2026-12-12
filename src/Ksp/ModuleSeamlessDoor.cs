using System;
using System.Collections.Generic;
using SeamlessIVA.Core;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>
    /// A working outside door. On start, the hatch drawn on the hull is cut out of the hull mesh (in memory; the
    /// model files are untouched) and becomes a door leaf that swings on a hinge, with a frame lining the hole. The
    /// same outline is cut out of the IVA shell when the part's interior exists, so the inside of the door swings
    /// with it and the opening can be seen through from inside.
    /// Settings: see <see cref="DoorConfig"/> (read from the part's config, so all instances share one cut).
    /// </summary>
    public class ModuleSeamlessDoor : PartModule
    {
        [KSPField] public string doorName = "door";
        [KSPField(isPersistant = true)] public bool doorOpen;

        public static readonly List<ModuleSeamlessDoor> All = new List<ModuleSeamlessDoor>();

        internal DoorConfig Config;
        internal readonly DoorMotion Motion = new DoorMotion();
        /// <summary>The part model's root (the .mu file's root): door coordinates are in its space.</summary>
        internal Transform ModelRoot;
        internal bool Working;

        readonly List<Swing> hullSwings = new List<Swing>();
        readonly List<Swing> shellSwings = new List<Swing>();
        InternalModel shellFor;
        bool shellTried;
        V3 hingeA, hingeB;
        SurfaceMap skin;
        bool haveHinge;
        /// <summary>A convex shape round the part's outside (door coordinates, i.e. <see cref="ModelRoot"/>'s
        /// space): interiors drawn from outside are clipped to it.</summary>
        internal ConvexBound Bound;
        DoorSounds sounds;
        // FreeIVA's hatch inside this door, opened and closed with it
        InternalModule linkedHatch;
        InternalModel linkedFor;
        bool linkedOpen, linkFailed;
        float linkCheck;

        /// <summary>A door leaf's pivot and the local axis it turns about.</summary>
        class Swing
        {
            public Transform Pivot;
            public Vector3 Axis;
        }

        class CutMeshes
        {
            public Mesh Hull, Leaf, Jamb;
            public Vector3 Hinge, Axis;
            public V3 HingePartA, HingePartB;
            public SurfaceMap Skin;
            public ConvexBound Bound;
            public string Problem;
        }

        static readonly Dictionary<string, CutMeshes> cache = new Dictionary<string, CutMeshes>();
        static readonly HashSet<string> warned = new HashSet<string>();

        public bool WantOpen => Motion.WantOpen;
        public bool IsAjar => Motion.Position > 0 || Motion.WantOpen;

        // ------------------------------------------------------------------ PAW and action groups

        [KSPEvent(guiName = "Open hatch", guiActive = true, guiActiveEditor = true, guiActiveUnfocused = true, unfocusedRange = 4f)]
        public void OpenDoor() => SetOpen(true);

        [KSPEvent(guiName = "Close hatch", guiActive = true, guiActiveEditor = true, guiActiveUnfocused = true, unfocusedRange = 4f)]
        public void CloseDoor() => SetOpen(false);

        [KSPAction("Toggle hatch")]
        public void ToggleAction(KSPActionParam p) => SetOpen(!Motion.WantOpen);

        [KSPAction("Open hatch")]
        public void OpenAction(KSPActionParam p) => SetOpen(true);

        [KSPAction("Close hatch")]
        public void CloseAction(KSPActionParam p) => SetOpen(false);

        public void SetOpen(bool open)
        {
            if (!Working) return;
            var e = Motion.Request(open);
            doorOpen = Motion.WantOpen;
            sounds?.Play(e);
            UpdateEvents();
        }

        void UpdateEvents()
        {
            Events["OpenDoor"].active = Working && !Motion.WantOpen;
            Events["CloseDoor"].active = Working && Motion.WantOpen;
            Actions["ToggleAction"].active = Actions["OpenAction"].active = Actions["CloseAction"].active = Working;
        }

        // ------------------------------------------------------------------ lifecycle

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            Working = false;
            try
            {
                Config = ReadConfig();
                if (Config != null)
                {
                    Motion.OpenAngle = Config.OpenAngle;
                    Motion.OpenSeconds = Config.OpenSeconds;
                    Motion.Set(doorOpen);
                    Working = CutHull();
                }
            }
            catch (Exception e)
            {
                Log.Error($"{part.partInfo?.name} door '{doorName}': {e}");
                Working = false;
            }
            if (Working)
            {
                foreach (var e in new[] { "OpenDoor", "CloseDoor" })
                {
                    Events[e].guiName = Events[e].guiName.Replace("hatch", DoorLabel);
                }
                sounds = new DoorSounds(part.gameObject);
                All.Add(this);
                Pose();
            }
            UpdateEvents();
        }

        string DoorLabel => doorName == "hatch" || doorName == "door" ? "hatch" : doorName + " hatch";

        public void OnDestroy()
        {
            All.Remove(this);
        }

        DoorConfig ReadConfig()
        {
            var partConfig = part.partInfo?.partConfig;
            if (partConfig == null) return null;
            foreach (var node in partConfig.GetNodes("MODULE"))
            {
                if (node.GetValue("name") != nameof(ModuleSeamlessDoor)) continue;
                if ((node.GetValue("doorName") ?? "door") != doorName) continue;
                return DoorConfig.Read(k => node.GetValue(k));
            }
            Log.Warn($"{part.partInfo.name}: no config for door '{doorName}'");
            return null;
        }

        string Key(string what) => part.partInfo.name + "/" + doorName + "/" + what;

        bool CutHull()
        {
            var model = part.transform.Find("model");
            bool any = false;
            for (int i = 0; i < Config.Meshes.Count; i++)
            {
                string name = Config.Meshes[i];
                Transform t = part.FindModelTransform(name);
                var mf = t != null ? t.GetComponent<MeshFilter>() : null;
                var mr = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (mf == null || mr == null || mf.sharedMesh == null)
                {
                    WarnOnce(Key(name), $"{part.partInfo.name}: hull mesh '{name}' not found; door '{doorName}' left off (a different model?)");
                    continue;
                }
                var root = RootOf(t, model);
                if (ModelRoot == null) ModelRoot = root;
                string key = Key(name);
                if (!cache.TryGetValue(key, out var cut) && mf.sharedMesh.name.EndsWith(" hull", StringComparison.Ordinal))
                {
                    WarnOnce(key + ":copied", $"{part.partInfo.name}: hull '{name}' is already cut but not cached; door left off");
                    continue;
                }
                if (cut == null)
                {
                    int expect = i < Config.MeshVertices.Count ? Config.MeshVertices[i] : -1;
                    if (expect >= 0 && mf.sharedMesh.vertexCount != expect)
                    {
                        cut = new CutMeshes { Problem = $"'{name}' has {mf.sharedMesh.vertexCount} vertices, not the stock model's {expect} (replaced by another mod?)" };
                    }
                    else if (!mf.sharedMesh.isReadable)
                    {
                        cut = new CutMeshes { Problem = $"'{name}' is not readable" };
                    }
                    else
                    {
                        var toPart = MeshBridge.ToAffine(root.worldToLocalMatrix * t.localToWorldMatrix);
                        var data = MeshBridge.FromMesh(mf.sharedMesh);
                        cut = Cut(data, toPart, Config.Shape, CutFacing.Outward, null, null, null, key);
                        if (cut.Problem == null)
                        {
                            var pts = new List<V3>(data.VertexCount);
                            foreach (var p in data.Positions) pts.Add(toPart.Point(p));
                            cut.Bound = new ConvexBound(pts);
                        }
                    }
                    cache[key] = cut;
                    if (cut.Problem != null) Log.Warn($"{part.partInfo.name} door '{doorName}': {cut.Problem}; left off");
                }
                if (cut.Problem != null) continue;
                if (!haveHinge)
                {
                    hingeA = cut.HingePartA;
                    hingeB = cut.HingePartB;
                    skin = cut.Skin;
                    Bound = cut.Bound;
                    haveHinge = true;
                }
                mf.sharedMesh = cut.Hull;
                hullSwings.Add(Attach(t, mr, cut, "SeamlessDoor_" + doorName));
                any = true;
            }
            if (any)
            {
                try { part.ResetModelRenderersCache(); } catch (Exception) { }
            }
            return any;
        }

        static Transform RootOf(Transform t, Transform model)
        {
            var r = t;
            while (r.parent != null && r.parent != model && r.parent.GetComponent<Part>() == null) r = r.parent;
            return r;
        }

        static CutMeshes Cut(MeshData mesh, Affine toPart, DoorShape shape, CutFacing facing, V3? ha, V3? hb,
                             SurfaceMap reference, string key)
        {
            var started = DateTime.UtcNow;
            var r = HullCutter.Cut(mesh, toPart, shape, facing, ha, hb, reference);
            if (!r.Ok) return new CutMeshes { Problem = r.Problem };
            var c = new CutMeshes
            {
                Hull = MeshBridge.ToMesh(r.Hull, key + " hull"),
                Leaf = MeshBridge.ToMesh(r.Leaf, key + " door"),
                Jamb = r.Jamb != null ? MeshBridge.ToMesh(r.Jamb, key + " frame") : null,
                Hinge = MeshBridge.V(r.HingePoint),
                Axis = MeshBridge.V(r.HingeAxis),
                HingePartA = r.HingePartA,
                HingePartB = r.HingePartB,
                Skin = r.Skin,
            };
            Log.Info($"cut {key}: {r.TrianglesCut} triangles cut, door {r.LeafTriangles} (+{r.Leaf.TriangleCount - r.LeafTriangles} back/edge), " +
                     $"frame {r.Jamb?.TriangleCount ?? 0}, surface {r.CenterW:0.000} m off the door plane, {r.Residue} left in the opening, " +
                     $"{(DateTime.UtcNow - started).TotalMilliseconds:0} ms");
            return c;
        }

        static Swing Attach(Transform t, Renderer src, CutMeshes cut, string name)
        {
            // a part copied in the editor (symmetry, alt-click) already has its door: reuse it
            var existing = t.Find(name + "_pivot");
            if (existing != null)
            {
                existing.localPosition = cut.Hinge;
                return new Swing { Pivot = existing, Axis = cut.Axis };
            }
            // pivot at the hinge (mesh space), leaf under it shifted back so its vertices stay where they were cut
            var pivot = new GameObject(name + "_pivot").transform;
            pivot.SetParent(t, false);
            pivot.localPosition = cut.Hinge;
            pivot.localRotation = Quaternion.identity;
            pivot.localScale = Vector3.one;
            pivot.gameObject.layer = t.gameObject.layer;
            var leaf = new GameObject(name + "_leaf");
            leaf.layer = t.gameObject.layer;
            leaf.transform.SetParent(pivot, false);
            leaf.transform.localPosition = -cut.Hinge;
            leaf.AddComponent<MeshFilter>().sharedMesh = cut.Leaf;
            var lr = leaf.AddComponent<MeshRenderer>();
            lr.sharedMaterials = src.sharedMaterials;
            lr.shadowCastingMode = src.shadowCastingMode;
            lr.receiveShadows = src.receiveShadows;
            if (cut.Jamb != null)
            {
                var jamb = new GameObject(name + "_frame");
                jamb.layer = t.gameObject.layer;
                jamb.transform.SetParent(t, false);
                jamb.AddComponent<MeshFilter>().sharedMesh = cut.Jamb;
                var jr = jamb.AddComponent<MeshRenderer>();
                jr.sharedMaterials = src.sharedMaterials;
                jr.shadowCastingMode = src.shadowCastingMode;
                jr.receiveShadows = src.receiveShadows;
            }
            return new Swing { Pivot = pivot, Axis = cut.Axis };
        }

        // ------------------------------------------------------------------ the IVA shell

        void CutShell()
        {
            shellFor = part.internalModel;
            shellSwings.Clear();
            shellTried = true;
            if (shellFor == null || Config.IvaMeshes.Count == 0 || !haveHinge) return;
            string internalName = shellFor.internalName;
            if (Config.IvaInternal.Length > 0 && internalName != Config.IvaInternal)
            {
                WarnOnce(Key("iva:" + internalName), $"{part.partInfo.name} door '{doorName}': interior is '{internalName}', not '{Config.IvaInternal}'; inside of the door left alone");
                return;
            }
            // internal model space -> part space -> door (model root) space
            Matrix4x4 internalToPart = Matrix4x4.Rotate(MeshBridge.InternalToPart);
            Matrix4x4 partToDoor = ModelRoot.worldToLocalMatrix * part.transform.localToWorldMatrix;
            foreach (var name in Config.IvaMeshes)
            {
                Transform t = shellFor.FindModelTransform(name);
                var mf = t != null ? t.GetComponent<MeshFilter>() : null;
                var mr = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (mf == null || mr == null || mf.sharedMesh == null)
                {
                    WarnOnce(Key("iva:" + name), $"{part.partInfo.name} door '{doorName}': IVA mesh '{name}' not found in '{internalName}'");
                    continue;
                }
                string key = Key("iva:" + internalName + ":" + name + ":" + mf.sharedMesh.vertexCount);
                if (!cache.TryGetValue(key, out var cut))
                {
                    if (!mf.sharedMesh.isReadable)
                    {
                        cut = new CutMeshes { Problem = $"IVA mesh '{name}' is not readable" };
                    }
                    else
                    {
                        var toDoor = MeshBridge.ToAffine(partToDoor * internalToPart * shellFor.transform.worldToLocalMatrix * t.localToWorldMatrix);
                        cut = Cut(MeshBridge.FromMesh(mf.sharedMesh), toDoor, Config.IvaShape, CutFacing.Inward, hingeA, hingeB, skin, key);
                    }
                    cache[key] = cut;
                    if (cut.Problem != null) Log.Warn($"{part.partInfo.name} door '{doorName}' (inside): {cut.Problem}");
                }
                if (cut.Problem != null) continue;
                mf.sharedMesh = cut.Hull;
                shellSwings.Add(Attach(t, mr, cut, "SeamlessDoor_" + doorName));
                InteriorView.ShellVersion++;
            }
        }

        // ------------------------------------------------------------------ every frame

        public void Update()
        {
            if (!Working) return;
            var e = Motion.Step(Time.deltaTime);
            sounds?.Play(e);
            if (HighLogic.LoadedSceneIsFlight && (part.internalModel != shellFor || !shellTried))
            {
                try { CutShell(); }
                catch (Exception ex)
                {
                    Log.Error($"{part.partInfo.name} door '{doorName}' (inside): {ex}");
                    Config.IvaMeshes.Clear();
                }
            }
            Pose();
            if (HighLogic.LoadedSceneIsFlight && FreeIvaPatches.Installed && !linkFailed) SyncHatch();
        }

        void SyncHatch()
        {
            if (part.internalModel != linkedFor)
            {
                linkCheck -= Time.deltaTime;
                if (linkCheck > 0) return;
                linkCheck = 1f;
                linkedFor = part.internalModel;
                linkedHatch = null;
                try { linkedHatch = FreeIvaPatches.FindHatch(part, Config.AirlockName); }
                catch (Exception e) { linkFailed = true; Log.Error("FreeIVA hatch lookup: " + e.Message); return; }
                linkedOpen = !Motion.WantOpen; // sync it now
            }
            if (linkedHatch == null || linkedOpen == Motion.WantOpen) return;
            // the inside hatch starts opening with the door and closes once the door is nearly shut
            if (!Motion.WantOpen && Motion.Position > 0.15) return;
            linkedOpen = Motion.WantOpen;
            try { FreeIvaPatches.SetHatchOpen(linkedHatch, linkedOpen); }
            catch (Exception e) { linkFailed = true; Log.Error("FreeIVA hatch: " + e.Message); }
        }

        void Pose()
        {
            float angle = (float)Motion.Angle;
            foreach (var s in hullSwings)
                if (s.Pivot != null) s.Pivot.localRotation = Quaternion.AngleAxis(angle, s.Axis);
            foreach (var s in shellSwings)
                if (s.Pivot != null) s.Pivot.localRotation = Quaternion.AngleAxis(angle, s.Axis);
        }

        // ------------------------------------------------------------------ helpers for others

        /// <summary>The door's middle (on the hull) and outward normal in world space.</summary>
        public void WorldFrame(out Vector3 centre, out Vector3 normal)
        {
            var shape = Config.Shape;
            var mid = shape.OutlineCentroid;
            centre = ModelRoot.TransformPoint(MeshBridge.V(shape.ToPart(mid.X, mid.Y, 0)));
            normal = ModelRoot.TransformDirection(MeshBridge.V(shape.N)).normalized;
        }

        /// <summary>The door this part has for an airlock transform, or the nearest one to a point (world).</summary>
        public static ModuleSeamlessDoor Find(Part p, string airlockName, Vector3 near, float within)
        {
            ModuleSeamlessDoor best = null;
            float bestDist = within;
            foreach (var d in All)
            {
                if (d.part != p || !d.Working) continue;
                if (!string.IsNullOrEmpty(airlockName) && d.Config.AirlockName == airlockName) return d;
                d.WorldFrame(out var c, out _);
                float dist = Vector3.Distance(c, near);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = d;
                }
            }
            return best;
        }

        static void WarnOnce(string key, string msg)
        {
            if (warned.Add(key)) Log.Warn(msg);
        }

        public override string GetInfo() => "Working outside hatch (SeamlessIVA)";
    }
}
