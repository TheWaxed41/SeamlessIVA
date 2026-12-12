using System;
using FreeIva;
using HarmonyLib;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>
    /// FreeIVA's EVA hatches open and close the outside door: with the door shut, the hatch key opens it; with the
    /// door open, the key goes EVA as before (FreeIVA's jump; 0.3 makes it a walk) and modifier + key shuts it.
    /// </summary>
    static class FreeIvaPatches
    {
        public static bool Installed;

        public static void Install(Harmony harmony)
        {
            try
            {
                var hatch = typeof(FreeIvaHatch);
                harmony.Patch(AccessTools.Method(hatch, nameof(FreeIvaHatch.GetInteraction)),
                              postfix: new HarmonyMethod(typeof(FreeIvaPatches), nameof(GetInteraction_Postfix)));
                harmony.Patch(AccessTools.Method(hatch, nameof(FreeIvaHatch.SetDesiredOpen)),
                              prefix: new HarmonyMethod(typeof(FreeIvaPatches), nameof(SetDesiredOpen_Prefix)));
                Installed = true;
                Log.Info("FreeIVA hatches patched");
            }
            catch (Exception e)
            {
                Log.Error("could not patch FreeIVA's hatches (FreeIVA version?): " + e);
            }
        }

        public static KeyCode HatchKey => FreeIva.Settings.OpenHatchKey;
        public static KeyCode ModifierKey => FreeIva.Settings.ModifierKey;

        /// <summary>The outside door an EVA hatch belongs to: by airlock name, else the nearest within half a metre.</summary>
        static ModuleSeamlessDoor DoorFor(FreeIvaHatch hatch)
        {
            if (hatch == null || !hatch.CanEVA) return null;
            var part = hatch.part;
            if (part == null) return null;
            Vector3 world = InternalSpace.InternalToWorld(hatch.transform.position);
            string airlock = hatch.AirlockTransform != null ? hatch.AirlockTransform.name : null;
            return ModuleSeamlessDoor.Find(part, airlock, world, 0.5f);
        }

        static void GetInteraction_Postfix(FreeIvaHatch __instance, ref FreeIvaHatch.Interaction __result)
        {
            try
            {
                if (__result != FreeIvaHatch.Interaction.EVA) return;
                var door = DoorFor(__instance);
                if (door == null) return;
                if (!door.WantOpen) __result = FreeIvaHatch.Interaction.Open;
                else if (Input.GetKey(ModifierKey)) __result = FreeIvaHatch.Interaction.Close;
            }
            catch (Exception e)
            {
                Log.Error("GetInteraction: " + e.Message);
            }
        }

        static bool SetDesiredOpen_Prefix(FreeIvaHatch __instance, bool open)
        {
            try
            {
                var door = DoorFor(__instance);
                if (door == null) return true;
                if (!door.WantOpen)
                {
                    door.SetOpen(true);
                    return false;
                }
                if (Input.GetKey(ModifierKey))
                {
                    door.SetOpen(false);
                    return false;
                }
                return true; // door open: FreeIVA goes EVA through it
            }
            catch (Exception e)
            {
                Log.Error("SetDesiredOpen: " + e.Message);
                return true;
            }
        }
    }
}
