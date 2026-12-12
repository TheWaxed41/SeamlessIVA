using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>
    /// What SeamlessIVA reads from FreeIVA without Harmony (FreeIVA's own types, so kept behind <see cref="Present"/>
    /// and non-inlined calls: this class loads even if FreeIva.dll is missing).
    /// </summary>
    static class FreeIvaLink
    {
        /// <summary>FreeIva.dll is loaded (set at startup).</summary>
        public static bool Present;

        /// <summary>Door transforms of the hatch props FreeIVA ships and patches, for when FreeIVA's module
        /// can't be asked (the editor's interiors, whose props never start).</summary>
        static readonly string[] knownDoors =
            { "Hatch_External_Door", "door", "Hatch_Size0_Door", "Hatch_Size1_Door", "Hatch_Plane_Hinge_Curved" };

        /// <summary>The moving door of a hatch prop, or null if it isn't one.</summary>
        public static Transform DoorOf(InternalProp prop, string configured)
        {
            if (prop == null) return null;
            if (!string.IsNullOrEmpty(configured)) return Find(prop.transform, configured);
            if (Present)
            {
                try
                {
                    string name = DoorName(prop);
                    if (name != null) return Find(prop.transform, name);
                }
                catch (Exception) { Present = false; }
            }
            foreach (var n in knownDoors)
            {
                var t = Find(prop.transform, n);
                if (t != null) return t;
            }
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static string DoorName(InternalProp prop)
        {
            foreach (var m in prop.GetComponents<FreeIva.FreeIvaHatch>())
                if (!string.IsNullOrEmpty(m.doorTransformName)) return m.doorTransformName;
            return null;
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = Find(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }
    }
}
