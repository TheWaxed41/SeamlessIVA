using System;
using System.IO;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>PluginData/settings.cfg (written with defaults on first run).</summary>
    static class Settings
    {
        /// <summary>Interiors are drawn for open doors within this distance of the camera (metres).</summary>
        public static float InteriorRange = 50f;
        public static bool ShowInteriors = true;
        /// <summary>In the editor, show a part's interior through its open doors.</summary>
        public static bool EditorInteriors = true;
        /// <summary>Draw interiors (within range, and in the editor) all the time, not only while a door is open.</summary>
        public static bool AlwaysShowInteriors = false;
        public static bool EditorHideHulls = false;
        /// <summary>Interiors seen from outside are kept inside the part: clipped to the hull and out of doorways
        /// (doors and the hatches swinging with them excepted).</summary>
        public static bool KeepInsideHull = true;
        /// <summary>Hide interior geometry that sticks out through the hull.</summary>
        public static bool TrimInteriors = true;
        /// <summary>A soft light inside a part whose interior is shown through an open door.</summary>
        public static bool CabinLight = true;
        /// <summary>Key to open or close a door from outside, on EVA. None = FreeIVA's hatch key.</summary>
        public static KeyCode EvaDoorKey = KeyCode.None;
        /// <summary>How close (metres) an EVA kerbal must be to a door to use the key.</summary>
        public static float EvaReach = 1.6f;
        public static float SoundVolume = 1f;

        static string Path => System.IO.Path.Combine(KSPUtil.ApplicationRootPath, "GameData/SeamlessIVA/PluginData/settings.cfg");

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path))
                {
                    Save();
                    return;
                }
                var root = ConfigNode.Load(Path);
                var n = root?.GetNode("SEAMLESS_IVA");
                if (n == null) return;
                n.TryGetValue("interiorRange", ref InteriorRange);
                n.TryGetValue("showInteriors", ref ShowInteriors);
                n.TryGetValue("editorInteriors", ref EditorInteriors);
                n.TryGetValue("alwaysShowInteriors", ref AlwaysShowInteriors);
                n.TryGetValue("editorHideHulls", ref EditorHideHulls);
                n.TryGetValue("keepInsideHull", ref KeepInsideHull);
                n.TryGetValue("trimInteriors", ref TrimInteriors);
                n.TryGetValue("cabinLight", ref CabinLight);
                n.TryGetValue("evaReach", ref EvaReach);
                n.TryGetValue("soundVolume", ref SoundVolume);
                string key = n.GetValue("evaDoorKey");
                if (!string.IsNullOrEmpty(key))
                {
                    try { EvaDoorKey = (KeyCode)Enum.Parse(typeof(KeyCode), key, true); }
                    catch (ArgumentException) { Log.Warn("settings: unknown key '" + key + "'"); }
                }
                Log.Info($"Settings: interiors {ShowInteriors} within {InteriorRange} m, trim {TrimInteriors}, cabin light {CabinLight}, EVA key {EvaDoorKey}, reach {EvaReach} m");
            }
            catch (Exception e)
            {
                Log.Error("settings could not be read: " + e.Message);
            }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                var root = new ConfigNode();
                var n = root.AddNode("SEAMLESS_IVA");
                n.AddValue("interiorRange", InteriorRange, "draw interiors through open doors within this many metres of the camera");
                n.AddValue("showInteriors", ShowInteriors);
                n.AddValue("editorInteriors", EditorInteriors, "in the editor, show the interior through open doors (also in the toolbar window)");
                n.AddValue("alwaysShowInteriors", AlwaysShowInteriors, "draw interiors all the time, not only while a door is open (also in the toolbar window)");
                n.AddValue("editorHideHulls", EditorHideHulls, "in the editor, hide crewed parts' outsides and show their interiors alone (to look for gaps; also in the toolbar window)");
                n.AddValue("keepInsideHull", KeepInsideHull, "nothing of the interior shows outside the part, doors excepted (also in the toolbar window)");
                n.AddValue("trimInteriors", TrimInteriors, "hide interior pieces that stick out through the hull");
                n.AddValue("cabinLight", CabinLight, "a soft light inside parts seen through an open door");
                n.AddValue("evaDoorKey", EvaDoorKey == KeyCode.None ? "" : EvaDoorKey.ToString(), "Unity KeyCode name; empty = FreeIVA's hatch key");
                n.AddValue("evaReach", EvaReach);
                n.AddValue("soundVolume", SoundVolume);
                root.Save(Path);
            }
            catch (Exception e)
            {
                Log.Warn("settings could not be written: " + e.Message);
            }
        }
    }
}
