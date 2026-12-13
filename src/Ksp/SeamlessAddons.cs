using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>Once, at startup: settings and the FreeIVA patches.</summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class SeamlessStartup : MonoBehaviour
    {
        public void Start()
        {
            var version = typeof(SeamlessStartup).Assembly.GetName().Version;
            Log.Info("SeamlessIVA " + version + " starting");
            Settings.Load();
            bool freeIva = false;
            foreach (var a in AssemblyLoader.loadedAssemblies)
                if (a.name == "FreeIva") { freeIva = true; Log.Info("FreeIVA " + a.assembly.GetName().Version + " found"); }
            FreeIvaLink.Present = freeIva;
            if (!freeIva)
            {
                Log.Error("FreeIVA is not installed: SeamlessIVA needs it. Doors still work from the part menu.");
                return;
            }
            bool harmony = false;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == "0Harmony") harmony = true;
            if (!harmony)
            {
                Log.Warn("Harmony (000_Harmony) is not installed: the hatch key inside won't open the outside doors (use the part menu)");
                return;
            }
            try
            {
                Patch();
            }
            catch (Exception e)
            {
                Log.Error("Harmony patching failed: " + e);
            }
        }

        // kept apart so this class loads even without 0Harmony.dll
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Patch() => FreeIvaPatches.Install(new Harmony("SeamlessIVA"));
    }

    /// <summary>In flight: the EVA door key and the interiors seen through open doors.</summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class SeamlessFlight : MonoBehaviour
    {
        readonly Dictionary<uint, InteriorView> views = new Dictionary<uint, InteriorView>();
        readonly List<uint> drop = new List<uint>();
        KeyCode key = KeyCode.None;

        public void Start()
        {
            GameEvents.onVesselSwitching.Add(OnSwitching);
            GameEvents.onVesselUnloaded.Add(OnUnloaded);
            GameEvents.onVesselWillDestroy.Add(OnUnloaded);
            key = Settings.EvaDoorKey;
            if (key == KeyCode.None)
            {
                try { key = FreeIvaPatches.Installed ? FreeIvaPatches.HatchKey : KeyCode.F; }
                catch (Exception) { key = KeyCode.F; }
            }
        }

        public void Update()
        {
            try { EvaKey(); }
            catch (Exception e) { Log.Error("EVA door key: " + e.Message); }
        }

        void EvaKey()
        {
            var v = FlightGlobals.ActiveVessel;
            if (v == null || !v.isEVA || MapView.MapIsEnabled) return;
            if (!InputLockManager.IsUnlocked(ControlTypes.EVA_INPUT)) return;
            Vector3 pos = v.transform.position;
            ModuleSeamlessDoor best = null;
            float bestDist = Settings.EvaReach;
            foreach (var d in ModuleSeamlessDoor.All)
            {
                if (d.vessel == v || d.vessel == null || !d.vessel.loaded) continue;
                d.WorldFrame(out var c, out var n);
                if (Vector3.Dot(pos - c, n) < -0.2f) continue; // behind the door: inside the hull
                float dist = Vector3.Distance(pos, c);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = d;
                }
            }
            if (best == null) return;
            ScreenMessages.PostScreenMessage((best.WantOpen ? "Close hatch" : "Open hatch") + " [" + key + "]", 0.1f, ScreenMessageStyle.LOWER_CENTER);
            if (Input.GetKeyDown(key)) best.SetOpen(!best.WantOpen);
        }

        public void LateUpdate()
        {
            Camera cam = FlightCamera.fetch != null ? FlightCamera.fetch.mainCamera : null;
            try
            {
                foreach (var d in ModuleSeamlessDoor.All)
                {
                    if (d.part == null || !(d.IsAjar || Settings.AlwaysShowInteriors) || views.ContainsKey(d.part.flightID)) continue;
                    var view = new InteriorView(d.part);
                    if (view.Wanted(cam)) views[d.part.flightID] = view;
                }
                drop.Clear();
                foreach (var kv in views)
                {
                    bool keep;
                    try { keep = kv.Value.Tick(cam); }
                    catch (Exception e)
                    {
                        Log.Error("interior view: " + e);
                        kv.Value.Dispose();
                        keep = false;
                    }
                    if (!keep) drop.Add(kv.Key);
                }
                foreach (var id in drop) views.Remove(id);
            }
            catch (Exception e)
            {
                Log.Error("interior views: " + e.Message);
            }
        }

        void OnSwitching(Vessel from, Vessel to)
        {
            // stock makes the new active vessel's interiors now: drop the ones made here first
            Drop(v => v.MadeInterior && v.Vessel == to);
        }

        void OnUnloaded(Vessel v) => Drop(x => x.Vessel == v || x.Vessel == null);

        void Drop(Func<InteriorView, bool> which)
        {
            var gone = new List<uint>();
            foreach (var kv in views)
                if (which(kv.Value)) { kv.Value.Dispose(); gone.Add(kv.Key); }
            foreach (var id in gone) views.Remove(id);
        }

        public void OnDestroy()
        {
            GameEvents.onVesselSwitching.Remove(OnSwitching);
            GameEvents.onVesselUnloaded.Remove(OnUnloaded);
            GameEvents.onVesselWillDestroy.Remove(OnUnloaded);
            foreach (var v in views.Values) v.Dispose();
            views.Clear();
        }
    }
}
