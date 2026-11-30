using DynamicMaps.UI;
using DynamicMaps.Utils;
using EFT.UI;
using EFT.UI.Map;
using HarmonyLib;
using System.Text.Json;
using SPTushonka.Common.Http;
using SPTushonka.Reflection.Patching;
using SPTushonka.Reflection.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using EFT.Communications;
using static DynamicMaps.UI.ModdedMapScreen;

namespace DynamicMaps.Patches
{
    internal class MenuLoadPatch : ModulePatch
    {
        private static bool _configLoaded;
        private static bool _configRequestInProgress;

        /// <summary>True once the server answered; until then the permission flags stay at their defaults.</summary>
        internal static bool ServerConfigLoaded => _configLoaded;

        protected override MethodBase GetTargetMethod()
        {
            // 1.3.5.1 removed MainMenuShowOperation.Init(). Execute is the operation's entry point and
            // returns the task that completes once the main menu (and the profile) is up.
            return AccessTools.Method(typeof(EFT.MainMenuShowOperation), nameof(EFT.MainMenuShowOperation.Execute))
                ?? throw new MissingMethodException(typeof(EFT.MainMenuShowOperation).FullName, "Execute");
        }

        [PatchPostfix]
        public static void PatchPostfix()
        {
            // the watcher has to exist from the menu onwards, not only once the inventory is opened
            Plugin.Instance?.EnsureWatcher();

            EnsureServerConfigLoaded();
        }

        /// <summary>
        /// Loads the server-side marker permissions once. The patch body itself is not async on purpose:
        /// an async void patch returns before the request completes and its exceptions are unobservable.
        /// A failed request resets the state, so the next main-menu load retries instead of leaving the
        /// player without player/boss/scav markers for the whole session.
        /// </summary>
        private static void EnsureServerConfigLoaded()
        {
            if (_configLoaded || _configRequestInProgress)
            {
                return;
            }

            _configRequestInProgress = true;
            _ = LoadServerConfigAsync();
        }

        private static async Task LoadServerConfigAsync()
        {
            try
            {
                var config = await LoadFromServer();

                if (config is null)
                {
                    // LoadFromServer already reported the failure; retry on the next menu load
                    return;
                }

                ModdedMapScreen.ServerConfig = config;
                _configLoaded = true;

                // The map UI can be created before the request finishes, so re-apply the marker
                // permissions that were read with the defaults in the meantime.
                Plugin.Instance?.Map?.ReadConfig();

                Plugin.Log.LogInfo("Loaded server config");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Caught error while trying to load config");
                Plugin.Log.LogError($"{e.Message}");
                Plugin.Log.LogError($"{e.StackTrace}");
            }
            finally
            {
                _configRequestInProgress = false;
            }
        }
        private static async Task<DmServerConfig> LoadFromServer()
        {
            try
            {
                string payload = await RequestHandler.GetJsonAsync("/dynamicmaps/load");
                var options = new JsonSerializerOptions
                {
                    IncludeFields = true,
                    PropertyNameCaseInsensitive = true
                };
                return JsonSerializer.Deserialize(payload, typeof(DmServerConfig), options) as DmServerConfig;

            }
            catch (Exception ex)
            {
                Plugin.Log.LogError("Failed to load: " + ex.ToString());
                NotificationManager.DisplayWarningNotification("Failed to load Dynamic Maps server config - check the server");
                return null;
            }
        }
    }
}
