using System;
using System.Collections.Generic;
using System.Reflection;
using SPTushonka.Reflection.Patching;
using DynamicMaps.Utils;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;

namespace DynamicMaps.Patches
{
    internal class PlayerOnDeadPatch : ModulePatch
    {
        internal static event Action<Player> OnDead;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(Player), nameof(Player.OnDead));
        }

        [PatchPostfix]
        public static void PatchPostfix(Player __instance)
        {
            OnDead?.Invoke(__instance);
        }
    }

    internal class PlayerInventoryThrowItemPatch : ModulePatch
    {
        /// <summary>
        /// Items the main player threw away, keyed by the item id string.
        /// </summary>
        /// <remarks>
        /// The key used to be <c>item.Id.GetHashCode()</c> while everything on the loot side looked the
        /// entry up with <c>LootItem.GetNetId()</c>. Whether those two agree is not documented anywhere
        /// (GetNetId is a native method), so the thrown-backpack markers only worked by luck. The item id
        /// string is available on both sides and cannot diverge.
        /// </remarks>
        internal static Dictionary<string, Item> ThrownItems = new(StringComparer.Ordinal);

        private bool _hasRegisteredEvents;

        protected override MethodBase GetTargetMethod()
        {
            if (!_hasRegisteredEvents)
            {
                GameWorldOnDestroyPatch.OnRaidEnd += OnRaidEnd;
                GameWorldDestroyLootPatch.OnDestroyLoot += OnDestroyLoot;
                _hasRegisteredEvents = true;
            }

            return AccessTools.Method(typeof(Player.PlayerInventoryController),
                                      nameof(Player.PlayerInventoryController.ThrowItem));
        }

        [PatchPostfix]
        public static void PatchPostfix(Player.PlayerInventoryController __instance, Item item)
        {
            if (item == null)
            {
                return;
            }

            // only look at main player's dropped items
            var player = __instance.Player;
            if (player == null || player != GameUtils.GetMainPlayer())
            {
                return;
            }

            ThrownItems[ItemKey(item)] = item;
        }

        /// <summary>
        /// Identifies a thrown item on both sides of the patch: the throw itself only has the
        /// <see cref="Item"/>, the loot side only a <see cref="LootItem"/>.
        /// </summary>
        internal static string ItemKey(Item item)
        {
            return item?.Id.ToString();
        }

        internal static void OnDestroyLoot(LootItem lootItem)
        {
            if (lootItem == null || lootItem.Item == null)
            {
                return;
            }

            ThrownItems.Remove(ItemKey(lootItem.Item));
        }

        internal static void OnRaidEnd()
        {
            ThrownItems.Clear();
        }
    }
}
