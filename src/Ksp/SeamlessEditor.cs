using System;
using System.Collections.Generic;
using KSP.UI.Screens;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>In the editor: interiors seen through open doors (when the setting is on).</summary>
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class SeamlessEditor : MonoBehaviour
    {
        readonly Dictionary<Part, InteriorView> views = new Dictionary<Part, InteriorView>();
        readonly List<Part> drop = new List<Part>();
        // crewed parts' outside renderers hidden for "hide the outsides" (to look at their interiors alone)
        readonly HashSet<Renderer> hidden = new HashSet<Renderer>();

        public void LateUpdate()
        {
            try
            {
                Camera cam = EditorLogic.fetch != null && EditorLogic.fetch.editorCamera != null ? EditorLogic.fetch.editorCamera : Camera.main;
                HideHulls();
                if (Settings.EditorInteriors || Settings.EditorHideHulls)
                {
                    foreach (var d in ModuleSeamlessDoor.All)
                    {
                        if (d.part == null || views.ContainsKey(d.part)) continue;
                        bool bare = Settings.EditorHideHulls && d.part.CrewCapacity > 0;
                        if (!(bare || (Settings.EditorInteriors && (d.IsAjar || Settings.AlwaysShowInteriors)))) continue;
                        views[d.part] = new InteriorView(d.part, editor: true);
                    }
                }
                drop.Clear();
                foreach (var kv in views)
                {
                    bool keep;
                    try { keep = kv.Key != null && kv.Value.Tick(cam); }
                    catch (Exception e)
                    {
                        Log.Error("editor interior view: " + e);
                        keep = false;
                    }
                    if (!keep) { kv.Value.Dispose(); drop.Add(kv.Key); }
                }
                foreach (var p in drop) views.Remove(p);
                EditorInteriors.Prune();
            }
            catch (Exception e)
            {
                Log.Error("editor interior views: " + e.Message);
            }
        }

        /// <summary>With the setting on, the outsides of crewed parts with doors are hidden (their interiors drawn alone);
        /// off again, the renderers hidden here come back.</summary>
        void HideHulls()
        {
            if (!Settings.EditorHideHulls)
            {
                if (hidden.Count > 0) Restore();
                return;
            }
            foreach (var d in ModuleSeamlessDoor.All)
            {
                if (d.part == null || d.part.CrewCapacity <= 0) continue;
                foreach (var r in d.part.FindModelComponents<Renderer>())
                {
                    if (r == null || !r.enabled) continue;
                    r.enabled = false;
                    hidden.Add(r);
                }
            }
        }

        void Restore()
        {
            foreach (var r in hidden)
                if (r != null) r.enabled = true;
            hidden.Clear();
        }

        public void OnDestroy()
        {
            Restore();
            foreach (var v in views.Values) v.Dispose();
            views.Clear();
            EditorInteriors.Clear();
        }
    }

    /// <summary>The settings window, from a toolbar button (space centre, editor, flight).</summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class SeamlessSettingsWindow : MonoBehaviour
    {
        ApplicationLauncherButton button;
        bool shown;
        Rect rect = new Rect(Screen.width - 420, 90, 340, 10);
        static Texture2D icon;
        readonly int id = "SeamlessIVA settings".GetHashCode();

        public void Start()
        {
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(RemoveButton);
            if (ApplicationLauncher.Ready) AddButton();
        }

        void AddButton()
        {
            if (button != null || ApplicationLauncher.Instance == null) return;
            button = ApplicationLauncher.Instance.AddModApplication(
                () => shown = true, () => shown = false, null, null, null, null,
                ApplicationLauncher.AppScenes.SPACECENTER | ApplicationLauncher.AppScenes.VAB | ApplicationLauncher.AppScenes.SPH
                | ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW,
                Icon());
        }

        void RemoveButton()
        {
            if (button != null && ApplicationLauncher.Instance != null) ApplicationLauncher.Instance.RemoveModApplication(button);
            button = null;
        }

        public void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(RemoveButton);
            RemoveButton();
        }

        public void OnGUI()
        {
            if (!shown) return;
            rect = GUILayout.Window(id, rect, Draw, "SeamlessIVA " + Version(), GUILayout.Width(340));
        }

        void Draw(int windowId)
        {
            bool editor = GUILayout.Toggle(Settings.EditorInteriors, " Show the IVA in the editor when doors are open");
            if (editor != Settings.EditorInteriors)
            {
                Settings.EditorInteriors = editor;
                Settings.Save();
            }
            bool always = GUILayout.Toggle(Settings.AlwaysShowInteriors, " Always draw the IVA (not only while a door is open)");
            if (always != Settings.AlwaysShowInteriors)
            {
                Settings.AlwaysShowInteriors = always;
                Settings.Save();
            }
            if (HighLogic.LoadedSceneIsEditor)
            {
                bool bare = GUILayout.Toggle(Settings.EditorHideHulls, " Hide crewed parts' outsides (editor: the IVA alone)");
                if (bare != Settings.EditorHideHulls)
                {
                    Settings.EditorHideHulls = bare;
                    Settings.Save();
                }
            }
            bool keep = GUILayout.Toggle(Settings.KeepInsideHull, " Keep the IVA inside the part (doors excepted)");
            if (keep != Settings.KeepInsideHull)
            {
                Settings.KeepInsideHull = keep;
                Settings.Save();
            }
            GUILayout.Space(4);
            if (GUILayout.Button("Close"))
            {
                shown = false;
                if (button != null) button.SetFalse(false);
            }
            GUI.DragWindow();
        }

        static string Version()
        {
            var v = typeof(SeamlessSettingsWindow).Assembly.GetName().Version;
            return v.Major + "." + v.Minor + "." + v.Build;
        }

        /// <summary>A 38 px toolbar icon drawn here (a door in its frame), so nothing needs shipping.</summary>
        static Texture2D Icon()
        {
            if (icon != null) return icon;
            const int n = 38;
            icon = new Texture2D(n, n, TextureFormat.ARGB32, false);
            var clear = new Color(0, 0, 0, 0);
            var white = Color.white;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool frame = x >= 8 && x <= 29 && y >= 4 && y <= 33 && (x <= 10 || x >= 27 || y <= 6 || y >= 31);
                    bool door = x >= 13 && x <= 24 && y >= 9 && y <= 28 && (x <= 14 || x >= 23 || y <= 10 || y >= 27);
                    bool handle = x >= 20 && x <= 21 && y >= 17 && y <= 20;
                    icon.SetPixel(x, y, frame || door || handle ? white : clear);
                }
            icon.Apply();
            return icon;
        }
    }
}
