using System;
using System.Collections.Generic;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>
    /// Interiors made in the editor to be seen through open doors (stock makes none there). Each is a copy of the
    /// part's INTERNAL kept inactive, so none of its props' modules start (no FreeIVA, RPM or seats in the editor):
    /// it is only drawn (by <see cref="InteriorView"/>), never run. Kept apart from the part, so copying the part
    /// doesn't copy it.
    /// </summary>
    static class EditorInteriors
    {
        static readonly Dictionary<Part, InternalModel> made = new Dictionary<Part, InternalModel>();
        static GameObject holder;

        public static InternalModel Of(Part p)
        {
            if (p == null || !HighLogic.LoadedSceneIsEditor) return null;
            return made.TryGetValue(p, out var m) && m != null ? m : null;
        }

        public static InternalModel Make(Part p)
        {
            var have = Of(p);
            if (have != null) return have;
            var cfg = p.partInfo?.internalConfig;
            string name = cfg != null && cfg.HasData ? cfg.GetValue("name") : null;
            if (string.IsNullOrEmpty(name)) return null;
            var prefab = PartLoader.GetInternalPart(name);
            if (prefab == null) return null;
            if (holder == null) holder = new GameObject("SeamlessIVA editor interiors");
            bool wasActive = prefab.gameObject.activeSelf;
            InternalModel m;
            try
            {
                if (wasActive) prefab.gameObject.SetActive(false); // the copy must not start
                m = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
            }
            finally
            {
                if (wasActive) prefab.gameObject.SetActive(true);
            }
            m.gameObject.name = name + " (SeamlessIVA editor view)";
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.identity;
            made[p] = m;
            Log.Info($"interior '{name}' made for {p.partInfo.name} in the editor");
            return m;
        }

        public static void Drop(Part p)
        {
            if (p != null && made.TryGetValue(p, out var m))
            {
                if (m != null) UnityEngine.Object.Destroy(m.gameObject);
                made.Remove(p);
            }
        }

        /// <summary>Drops interiors of parts that are gone.</summary>
        public static void Prune()
        {
            List<Part> gone = null;
            foreach (var kv in made)
                if (kv.Key == null || kv.Value == null) (gone ?? (gone = new List<Part>())).Add(kv.Key);
            if (gone == null) return;
            foreach (var p in gone)
            {
                if (made.TryGetValue(p, out var m) && m != null) UnityEngine.Object.Destroy(m.gameObject);
                made.Remove(p);
            }
        }

        public static void Clear()
        {
            foreach (var m in made.Values)
                if (m != null) UnityEngine.Object.Destroy(m.gameObject);
            made.Clear();
            if (holder != null) UnityEngine.Object.Destroy(holder);
            holder = null;
        }
    }
}
