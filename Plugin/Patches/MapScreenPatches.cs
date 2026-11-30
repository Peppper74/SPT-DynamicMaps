using System;
using System.Linq;
using System.Reflection;
using SPTushonka.Reflection.Patching;
using DynamicMaps.Config;
using DynamicMaps.Utils;
using EFT.InventoryLogic;
using EFT.UI.Map;
using HarmonyLib;

namespace DynamicMaps.Patches
{
    internal class MapScreenShowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
                {
                    // MapScreen itself declares only Show(InventoryController, CompoundItem). The parameterless
                    // Show() that appears in the same decompiled file belongs to a NESTED UI element, so asking
                    // AccessTools for a Show() with no parameters returned null and aborted the whole plugin load.
                    var method = AccessTools.Method(typeof(MapScreen), nameof(MapScreen.Show),
                                                    new[] { typeof(InventoryController), typeof(CompoundItem) });

                    if (method is not null)
                    {
                        return method;
                    }

                    // fall back to whatever Show the type declares itself - never one inherited from a base screen
                    return typeof(MapScreen)
                               .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                               .FirstOrDefault(m => m.Name == nameof(MapScreen.Show))
                           ?? throw new MissingMethodException(typeof(MapScreen).FullName, nameof(MapScreen.Show));
                }

        [PatchPostfix]
        public static void PatchPostfix(MapScreen __instance)
        {
            try
            {
                Plugin.Instance?.EnsureWatcher();

                Plugin.Log.LogInfo($"MapScreen.Show patch fired; modAttached={Plugin.Instance.Map != null}");

                // Let EFT perform its SPT 5 screen activation first, then replace its map contents.
                if (Plugin.Instance.Map == null && __instance != null)
                {
                    Plugin.Instance.TryAttachToMapScreen(__instance);
                }

                if (!Settings.ReplaceMapScreen.Value || !GameUtils.ShouldShowMapInRaid())
                {
                    Plugin.Instance.Map?.OnMapScreenClose();
                    return;
                }

                Plugin.Instance.Map?.OnMapScreenShow();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Caught error while trying to show map");
                Plugin.Log.LogError($"{e.Message}");
                Plugin.Log.LogError($"{e.StackTrace}");
            }
        }
    }

    internal class MapScreenClosePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(MapScreen), nameof(MapScreen.Close), Type.EmptyTypes);
        }

        [PatchPostfix]
        public static void PatchPostfix()
        {
            try
            {
                Plugin.Log.LogInfo($"MapScreen.Close patch fired; modAttached={Plugin.Instance.Map != null}");

                if (Settings.ReplaceMapScreen.Value && GameUtils.ShouldShowMapInRaid())
                {
                    Plugin.Instance.Map?.OnMapScreenClose();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Caught error while trying to close map");
                Plugin.Log.LogError($"{e.Message}");
                Plugin.Log.LogError($"{e.StackTrace}");
            }
        }
    }
}
