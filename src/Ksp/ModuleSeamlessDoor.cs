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
        // the hinge in door (ModelRoot) space; the axis turns the door open for positive angles
        V3 hingePointDoor, hingeAxisDoor;
        // the inside hatch (an interior prop's door) swinging with this door
        InternalModel hatchFor;
        bool hatchTried;
        Transform hatchDoor;
        Matrix4x4 hatchBase;           // the hatch door's pose at rest, in the interior's space
        Vector3 hatchPivot, hatchAxis; // in the interior's space
        float hatchScale = 1;          // its angle per degree of the outside door's
        bool hatchMoved;
        // where the inside hatch's door stands at rest (door coordinates): the opening it fills
        double hMinU, hMaxU, hMinV, hMaxV, hMinW, hMaxW;
        // an attach node over this door (an end hatch): something attached there keeps it shut
        bool blocked;
        float blockCheck;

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

        /// <summary>A hull mesh made by cutting doors: the stock mesh's vertex count, and the doors cut in it so
        /// far (a part's doors cut its shared hull one after another, each in the hull the ones before left).</summary>
        class CutHullInfo
        {
            public int OriginalVertices;
            public List<string> Doors;
        }

        static readonly Dictionary<Mesh, CutHullInfo> cutHulls = new Dictionary<Mesh, CutHullInfo>();
        // each door's cut (per part type, door and mesh), for parts whose hull already has it (copies in the editor)
        static readonly Dictionary<string, CutMeshes> doorCuts = new Dictionary<string, CutMeshes>();
        static readonly HashSet<string> warned = new HashSet<string>();

        public bool WantOpen => Motion.WantOpen;
        /// <summary>A part is attached over this door: it stays shut (FreeIVA's hatch is the way through).</summary>
        public bool Blocked => blocked;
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
            if (!Working || (open && blocked)) return;
            var e = Motion.Request(open);
            doorOpen = Motion.WantOpen;
            sounds?.Play(e);
            UpdateEvents();
        }

        void UpdateEvents()
        {
            Events["OpenDoor"].active = Working && !blocked && !Motion.WantOpen;
            Events["CloseDoor"].active = Working && !blocked && Motion.WantOpen;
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
                string title = Config.Title;
                Events["OpenDoor"].guiName = "Open " + title;
                Events["CloseDoor"].guiName = "Close " + title;
                Actions["ToggleAction"].guiName = "Toggle " + title;
                Actions["OpenAction"].guiName = "Open " + title;
                Actions["CloseAction"].guiName = "Close " + title;
                CheckBlocked(true);
                sounds = new DoorSounds(part.gameObject);
                All.Add(this);
                Pose();
            }
            UpdateEvents();
        }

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
            try
            {
                // before the cut: the door's leaf and frame take the hull's materials
                HullTextures.Apply(part, model);
            }
            catch (Exception e)
            {
                WarnOnce(part.partInfo.name + ":paint", $"{part.partInfo.name}: repainting the hull failed: {e}");
            }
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
                string doorKey = Key(name);
                var current = mf.sharedMesh;
                cutHulls.TryGetValue(current, out var info);
                int original = info != null ? info.OriginalVertices : current.vertexCount;
                var before = info != null ? info.Doors : new List<string>();
                bool alreadyIn = before.Contains(doorName);
                CutMeshes cut;
                if (alreadyIn)
                {
                    // this hull already has this door (a part copied in the editor): use the door's own pieces
                    if (!doorCuts.TryGetValue(doorKey, out cut))
                    {
                        WarnOnce(doorKey + ":copied", $"{part.partInfo.name}: hull '{name}' already has door '{doorName}' but it is not cached; door left off");
                        continue;
                    }
                }
                else
                {
                    string key = doorKey + (before.Count > 0 ? " after " + string.Join("+", before) : "");
                    if (!cache.TryGetValue(key, out cut))
                    {
                        int expect = i < Config.MeshVertices.Count ? Config.MeshVertices[i] : -1;
                        if (info == null && current.name.EndsWith(" hull", StringComparison.Ordinal))
                        {
                            cut = new CutMeshes { Problem = $"'{name}' is already cut by something else" };
                        }
                        else if (expect >= 0 && original != expect)
                        {
                            cut = new CutMeshes { Problem = $"'{name}' has {original} vertices, not the stock model's {expect} (replaced by another mod?)" };
                        }
                        else if (!current.isReadable)
                        {
                            cut = new CutMeshes { Problem = $"'{name}' is not readable" };
                        }
                        else
                        {
                            var toPart = MeshBridge.ToAffine(root.worldToLocalMatrix * t.localToWorldMatrix);
                            var data = MeshBridge.FromMesh(current);
                            cut = Cut(data, toPart, Config.Shape, CutFacing.Outward, null, null, null, key);
                            if (cut.Problem == null)
                            {
                                var pts = new List<V3>(data.VertexCount);
                                foreach (var p in data.Positions) pts.Add(toPart.Point(p));
                                // the hull's own faces give flat sides planes of their own; 3 mm inside it, so nothing of the
                                // interior stands on the surface either
                                cut.Bound = new ConvexBound(pts, ConvexBound.FaceDirections(data, toPart), 400, -Config.BoundInset);
                                var doors = new List<string>(before) { doorName };
                                cutHulls[cut.Hull] = new CutHullInfo { OriginalVertices = original, Doors = doors };
                            }
                        }
                        cache[key] = cut;
                        if (cut.Problem != null) Log.Warn($"{part.partInfo.name} door '{doorName}': {cut.Problem}; left off");
                    }
                    if (cut.Problem == null) doorCuts[doorKey] = cut;
                }
                if (cut.Problem != null) continue;
                if (!haveHinge)
                {
                    hingeA = cut.HingePartA;
                    hingeB = cut.HingePartB;
                    var toDoor = MeshBridge.ToAffine(root.worldToLocalMatrix * t.localToWorldMatrix);
                    hingePointDoor = toDoor.Point(MeshBridge.V(cut.Hinge));
                    hingeAxisDoor = toDoor.Vector(MeshBridge.V(cut.Axis)).Normalized();
                    skin = cut.Skin;
                    Bound = cut.Bound;
                    haveHinge = true;
                }
                if (!alreadyIn) mf.sharedMesh = cut.Hull;
                hullSwings.Add(Attach(t, mr, cut, "SeamlessDoor_" + doorName));
                any = true;
            }
            if (any)
            {
                try { part.ResetModelRenderersCache(); } catch (Exception) { }
            }
            return any;
        }

        internal static Transform RootOf(Transform t, Transform model)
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

        /// <summary>The part's interior: stock's (flight), or one made to be seen in the editor.</summary>
        internal InternalModel Interior => part.internalModel != null ? part.internalModel : EditorInteriors.Of(part);

        void CutShell()
        {
            shellFor = Interior;
            shellSwings.Clear();
            shellTried = true;
            if (shellFor == null || !Config.AnyIvaWork || !haveHinge) return;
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
            foreach (var name in Config.IvaClear) ClearShell(name, internalName, partToDoor * internalToPart);
            if (Config.Ring.Any) AddRing(internalName, partToDoor * internalToPart);
        }

        /// <summary>Adds the ivaRing round the inside hatch: a flat ring continuing the edge of the nearest mesh named
        /// ivaRingLike (the hatch's frame), with its material.</summary>
        void AddRing(string internalName, Matrix4x4 internalToDoor)
        {
            string goName = "SeamlessDoor_ring_" + doorName;
            if (shellFor.transform.Find(goName) != null) return;
            var sh = Config.Shape;
            Matrix4x4 worldToDoor = internalToDoor * shellFor.transform.worldToLocalMatrix;
            Transform like = null;
            double bestD = double.MaxValue;
            foreach (var t in shellFor.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != Config.Ring.Like || t.GetComponent<MeshFilter>() == null) continue;
                Vector3 p = worldToDoor.MultiplyPoint3x4(t.position);
                double d = (new V3(p.x, p.y, p.z) - sh.Center).Length;
                if (d < bestD) { bestD = d; like = t; }
            }
            var mf = like != null ? like.GetComponent<MeshFilter>() : null;
            var mr = like != null ? like.GetComponent<MeshRenderer>() : null;
            if (mf == null || mr == null || mf.sharedMesh == null)
            {
                WarnOnce(Key("ivaRing:" + internalName), $"{part.partInfo.name} door '{doorName}': ring mesh '{Config.Ring.Like}' not found in '{internalName}'");
                return;
            }
            if (!mf.sharedMesh.isReadable)
            {
                WarnOnce(Key("ivaRing:" + internalName), $"{part.partInfo.name} door '{doorName}': ring mesh '{Config.Ring.Like}' is not readable");
                return;
            }
            Matrix4x4 likeToDoor = worldToDoor * like.localToWorldMatrix;
            var verts = mf.sharedMesh.vertices;
            var uvs = mf.sharedMesh.uv;
            var pts = new List<V3>(verts.Length);
            var uv = new List<V2>(verts.Length);
            for (int i = 0; i < verts.Length && i < uvs.Length; i++)
            {
                Vector3 p = likeToDoor.MultiplyPoint3x4(verts[i]);
                sh.ToDoor(new V3(p.x, p.y, p.z), out double u, out double v, out double w);
                pts.Add(new V3(u, v, w));
                uv.Add(new V2(uvs[i].x, uvs[i].y));
            }
            var ring = IvaRing.Build(Config.Ring, pts, uv);
            if (ring == null) return;
            // door coordinates -> door (model root) space -> the interior's space
            Matrix4x4 doorToInternal = internalToDoor.inverse;
            for (int i = 0; i < ring.Positions.Count; i++)
            {
                var q = ring.Positions[i];
                var m = sh.ToPart(q.X, q.Y, q.Z);
                Vector3 r = doorToInternal.MultiplyPoint3x4(new Vector3((float)m.X, (float)m.Y, (float)m.Z));
                ring.Positions[i] = new V3(r.x, r.y, r.z);
                var nn = ring.Normals[i];
                var nm = sh.R * nn.X + sh.U * nn.Y + sh.N * nn.Z;
                Vector3 rn = doorToInternal.MultiplyVector(new Vector3((float)nm.X, (float)nm.Y, (float)nm.Z)).normalized;
                ring.Normals[i] = new V3(rn.x, rn.y, rn.z);
            }
            var go = new GameObject(goName);
            go.layer = like.gameObject.layer;
            go.transform.SetParent(shellFor.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = MeshBridge.ToMesh(ring, goName);
            var rr = go.AddComponent<MeshRenderer>();
            rr.sharedMaterial = mr.sharedMaterial;
            rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            InteriorView.ShellVersion++;
            Log.Info($"{part.partInfo.name} door '{doorName}': ring round the inside hatch ({ring.TriangleCount} triangles, like {like.name})");
        }

        /// <summary>Cuts the door's outline out of an interior mesh to ivaClearDepth and drops what was cut.</summary>
        void ClearShell(string name, string internalName, Matrix4x4 internalToDoor)
        {
            Transform t = shellFor.FindModelTransform(name);
            var mf = t != null ? t.GetComponent<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null)
            {
                WarnOnce(Key("ivaClear:" + name), $"{part.partInfo.name} door '{doorName}': IVA mesh '{name}' not found in '{internalName}'");
                return;
            }
            if (mf.sharedMesh.name.EndsWith(" cleared", StringComparison.Ordinal)) return;
            string key = Key("ivaClear:" + internalName + ":" + name + ":" + mf.sharedMesh.vertexCount);
            if (!cache.TryGetValue(key, out var cut))
            {
                if (!mf.sharedMesh.isReadable)
                {
                    cut = new CutMeshes { Problem = $"IVA mesh '{name}' is not readable" };
                }
                else
                {
                    var iv = Config.IvaShape;
                    var shape = new DoorShape
                    {
                        Center = iv.Center, Normal = iv.Normal, Up = iv.Up, Outline = iv.Outline, HingeA = iv.HingeA, HingeB = iv.HingeB,
                        DepthOut = iv.DepthOut, DepthIn = Config.IvaClearDepth, SearchDepth = iv.SearchDepth, MinFacing = iv.MinFacing,
                        IslandDepth = 0, LeafThickness = 0, JambDepth = 0, LeafBack = false,
                    };
                    var toDoor = MeshBridge.ToAffine(internalToDoor * shellFor.transform.worldToLocalMatrix * t.localToWorldMatrix);
                    var r = HullCutter.Cut(MeshBridge.FromMesh(mf.sharedMesh), toDoor, shape, CutFacing.Inward, hingeA, hingeB, skin);
                    cut = r.Ok ? new CutMeshes { Hull = MeshBridge.ToMesh(r.Hull, key + " cleared") } : new CutMeshes { Problem = r.Problem };
                    if (r.Ok) Log.Info($"cleared {key}: {r.TrianglesCut} triangles cut, {r.Leaf.TriangleCount} dropped");
                }
                cache[key] = cut;
                if (cut.Problem != null) Log.Warn($"{part.partInfo.name} door '{doorName}' (clearing '{name}'): {cut.Problem}");
            }
            if (cut.Problem != null) return;
            mf.sharedMesh = cut.Hull;
            InteriorView.ShellVersion++;
        }

        // ------------------------------------------------------------------ every frame

        public void Update()
        {
            if (!Working) return;
            CheckBlocked(false);
            var e = Motion.Step(Time.deltaTime);
            sounds?.Play(e);
            bool scene = HighLogic.LoadedSceneIsFlight || HighLogic.LoadedSceneIsEditor;
            if (scene && (Interior != shellFor || !shellTried))
            {
                try { CutShell(); }
                catch (Exception ex)
                {
                    Log.Error($"{part.partInfo.name} door '{doorName}' (inside): {ex}");
                    Config.IvaMeshes.Clear();
                }
            }
            Pose();
        }

        public void LateUpdate()
        {
            // after animations, which would put FreeIVA's hatch back where its own animation has it
            if (!Working) return;
            try { PoseHatch(); }
            catch (Exception ex)
            {
                Log.Error($"{part.partInfo.name} door '{doorName}' (inside hatch): {ex.Message}");
                hatchDoor = null;
                Config.IvaHatch = "none";
            }
        }

        void CheckBlocked(bool now)
        {
            if (Config == null || Config.AttachNode.Length == 0) return;
            blockCheck -= Time.deltaTime;
            if (!now && blockCheck > 0) return;
            blockCheck = 0.25f;
            var node = part.FindAttachNode(Config.AttachNode);
            bool b = node != null && node.attachedPart != null;
            if (b == blocked && !now) return;
            blocked = b;
            if (blocked && (Motion.WantOpen || Motion.Position > 0))
            {
                Motion.Set(false); // something attached over an open end door: it shuts at once
                doorOpen = false;
            }
            UpdateEvents();
        }

        // ------------------------------------------------------------------ the inside hatch

        /// <summary>Finds the interior prop whose door swings with this one, and where it turns.</summary>
        // door (ModelRoot) space -> part space -> the interior's space
        Matrix4x4 DoorToModel()
        {
            Matrix4x4 doorToPart = part.transform.worldToLocalMatrix * ModelRoot.localToWorldMatrix;
            Matrix4x4 partToModel = Matrix4x4.Rotate(Quaternion.Inverse(MeshBridge.InternalToPart));
            return partToModel * doorToPart;
        }

        /// <summary>How well an interior's hatch prop fits this door (lower is better), NaN if not at all.</summary>
        internal double HatchScore(InternalProp prop, InternalModel model)
        {
            if (Config.IvaHatch == "none") return double.NaN;
            if (Config.IvaHatch != "auto" && prop.propName != Config.IvaHatch) return double.NaN;
            var shape = Config.Shape;
            var mid = shape.OutlineCentroid;
            Vector3 p = DoorToModel().inverse.MultiplyPoint3x4(model.transform.InverseTransformPoint(prop.transform.position));
            shape.ToDoor(MeshBridge.V(p), out double u, out double v, out double w);
            double lateral = Math.Sqrt((u - mid.X) * (u - mid.X) + (v - mid.Y) * (v - mid.Y));
            if (Config.IvaHatch == "auto" && (lateral > 0.8 || w > 0.1 || w < -2.0)) return double.NaN;
            return lateral + Math.Abs(w) * 0.25;
        }

        void LinkHatch(InternalModel model)
        {
            hatchFor = model;
            hatchTried = true;
            hatchDoor = null;
            hatchMoved = false;
            if (model == null || !haveHinge || Config.IvaHatch == "none") return;
            Matrix4x4 doorToModel = DoorToModel();
            Matrix4x4 modelToDoor = doorToModel.inverse;
            var shape = Config.Shape;
            Transform best = null;
            double bestScore = double.MaxValue;
            foreach (var prop in model.GetComponentsInChildren<InternalProp>(true))
            {
                var door = FreeIvaLink.DoorOf(prop, Config.IvaHatchDoor);
                if (door == null) continue;
                double score = HatchScore(prop, model);
                if (double.IsNaN(score) || score >= bestScore) continue;
                // a hatch another door here fits better is that door's (the Mk1 pods' top hatch is near the side door)
                bool theirs = false;
                if (Config.IvaHatch == "auto")
                    foreach (var other in All)
                    {
                        if (other == this || other.part != part || !other.Working || other.Config == null || other.ModelRoot == null) continue;
                        if (other.Config.IvaHatch == prop.propName) { theirs = true; break; }
                        if (other.Config.IvaHatch != "auto") continue;
                        double o = other.HatchScore(prop, model);
                        if (!double.IsNaN(o) && o < score) { theirs = true; break; }
                    }
                if (theirs) continue;
                bestScore = score;
                best = door;
            }
            if (best == null)
            {
                if (Config.IvaHatch != "auto") WarnOnce(Key("hatch:" + model.internalName), $"{part.partInfo.name} door '{doorName}': inside hatch '{Config.IvaHatch}' not found in '{model.internalName}'");
                return;
            }
            hatchDoor = best;
            hatchBase = model.transform.worldToLocalMatrix * best.localToWorldMatrix;
            double full = double.IsNaN(Config.IvaHatchAngle) ? Config.OpenAngle : Config.IvaHatchAngle;
            // the hatch door's extent in door coordinates (at rest): the opening it fills, and its own edges
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue, sumW = 0;
            hMinW = double.MaxValue; hMaxW = double.MinValue;
            int nW = 0;
            foreach (var mf in best.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                Matrix4x4 toDoor = modelToDoor * model.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    shape.ToDoor(MeshBridge.V(toDoor.MultiplyPoint3x4(c)), out double u, out double v, out double w);
                    minU = Math.Min(minU, u); maxU = Math.Max(maxU, u); minV = Math.Min(minV, v); maxV = Math.Max(maxV, v);
                    hMinW = Math.Min(hMinW, w); hMaxW = Math.Max(hMaxW, w);
                    sumW += w; nW++;
                }
            }
            if (nW == 0) { hatchDoor = null; return; }
            hMinU = minU; hMaxU = maxU; hMinV = minV; hMaxV = maxV;
            if (Config.IvaHatchHinge == "outer")
            {
                hatchPivot = doorToModel.MultiplyPoint3x4(MeshBridge.V(hingePointDoor));
                hatchAxis = doorToModel.MultiplyVector(MeshBridge.V(hingeAxisDoor)).normalized;
                hatchScale = (float)(full / Config.OpenAngle);
                return;
            }
            // its own edge
            double hw = sumW / nW;
            V3 pa, pb;
            switch (Config.IvaHatchHinge)
            {
                case "left": pa = shape.ToPart(minU, minV, hw); pb = shape.ToPart(minU, maxV, hw); break;
                case "right": pa = shape.ToPart(maxU, minV, hw); pb = shape.ToPart(maxU, maxV, hw); break;
                case "top": pa = shape.ToPart(minU, maxV, hw); pb = shape.ToPart(maxU, maxV, hw); break;
                default: pa = shape.ToPart(minU, minV, hw); pb = shape.ToPart(maxU, minV, hw); break;
            }
            V3 axis = (pb - pa).Normalized();
            // positive turns the hatch's middle outwards (along the door's normal)
            V3 middle = shape.ToPart((minU + maxU) / 2, (minV + maxV) / 2, hw);
            V3 turned = pa + V3.Rotate(middle - pa, axis, 0.3);
            if (V3.Dot(turned - middle, shape.N) < 0) axis = -axis;
            hatchPivot = doorToModel.MultiplyPoint3x4(MeshBridge.V(pa));
            hatchAxis = doorToModel.MultiplyVector(MeshBridge.V(axis)).normalized;
            hatchScale = (float)(full / Config.OpenAngle);
        }

        /// <summary>The door of the interior's hatch that swings with this door (linked now if need be), or null.</summary>
        internal Transform InsideHatch(InternalModel model)
        {
            if (!Working) return null;
            EnsureHatch(model);
            return hatchDoor;
        }

        /// <summary>The doorway's pieces (door coordinates), from the frame's inner end outwards: for keeping the
        /// interior out of it. The frame's inner end follows the hull's surface, unless the frame ends at an inner
        /// outline (a flat face that deep); a door whose interior wall is cut (and swings with it) ends at that wall.</summary>
        internal Region Doorway()
        {
            var shape = Config.CarveShape;
            var map = skin;
            return Carve.Lining(shape, (u, v) => map != null ? map.W(u, v) : 0, Config.CarveDepthOrDoorway, 0.003);
        }

        /// <summary>The space the outside door takes when shut (door coordinates, as convex pieces): from its back face
        /// outwards over its outline. An inside hatch's door swinging with it is kept out of it, or the hatch's door
        /// stands through the outside one.</summary>
        internal Region LeafSpace()
        {
            var shape = Config.Shape;
            double t = Math.Max(shape.LeafThickness, 0.005) + 0.002;
            var map = skin;
            // the door's back face follows the hull: the space over it, not over each cell's lowest point
            var plain = new DoorShape { Outline = shape.Outline, Center = shape.Center, Normal = shape.Normal, Up = shape.Up };
            return Carve.Lining(shape.JambInner == null ? shape : plain, (u, v) => map != null ? map.W(u, v) : 0, t, 0, 4);
        }

        /// <summary>The inside hatch's door at rest, in the interior's space.</summary>
        internal Matrix4x4 HatchRest => hatchBase;

        void EnsureHatch(InternalModel model)
        {
            if (model != hatchFor || !hatchTried)
            {
                if (hatchDoor != null && hatchFor != null && hatchMoved) RestHatch();
                LinkHatch(model);
            }
        }

        void PoseHatch()
        {
            var model = Interior;
            EnsureHatch(model);
            if (hatchDoor == null || hatchFor == null) return;
            float angle = blocked ? 0 : (float)Motion.Angle * hatchScale;
            if (angle == 0 && !hatchMoved) return; // at rest: leave it to FreeIVA
            Matrix4x4 m = Matrix4x4.Translate(hatchPivot) * Matrix4x4.Rotate(Quaternion.AngleAxis(angle, hatchAxis))
                          * Matrix4x4.Translate(-hatchPivot) * hatchBase;
            Matrix4x4 world = hatchFor.transform.localToWorldMatrix * m;
            hatchDoor.SetPositionAndRotation(world.MultiplyPoint3x4(Vector3.zero), world.rotation);
            hatchMoved = angle != 0;
        }

        void RestHatch()
        {
            Matrix4x4 world = hatchFor.transform.localToWorldMatrix * hatchBase;
            hatchDoor.SetPositionAndRotation(world.MultiplyPoint3x4(Vector3.zero), world.rotation);
            hatchMoved = false;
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
