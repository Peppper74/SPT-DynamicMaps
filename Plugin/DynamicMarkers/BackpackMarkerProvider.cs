using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using DynamicMaps.Config;
using DynamicMaps.Data;
using DynamicMaps.Patches;
using DynamicMaps.UI.Components;
using DynamicMaps.Utils;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using Il2CppInterop.Runtime;
using UnityEngine;
using MapMarker = DynamicMaps.UI.Components.MapMarker;

namespace DynamicMaps.DynamicMarkers
{
    public class BackpackMarkerProvider : IDynamicMarkerProvider
    {
        // TODO: move to config
        private const string _backpackCategory = "Backpack";
        private const string _backpackImagePath = "Markers/backpack.png";
        private static Vector2 _backpackSize = new Vector2(30f, 30f);
        //

        private MapView _lastMapView;

        // markers are keyed by the loot item's net id, because that is the key of GameWorld.LootItems
        private readonly Dictionary<int, MapMarker> _backpackMarkers = new Dictionary<int, MapMarker>();

        // thrown items already seen as a LootItem, keyed by the item id string used in
        // PlayerInventoryThrowItemPatch.ThrownItems - avoids guessing how GetNetId relates to the item id
        private readonly Dictionary<string, LootItem> _thrownLootItems = new Dictionary<string, LootItem>(StringComparer.Ordinal);

        public void OnShowInRaid(MapView map)
        {
            _lastMapView = map;

            // subscribe before scanning, so a backpack thrown while the map is being prepared is not lost
            LootItemInitPatch.OnRegisterLoot += OnRegisterLoot;
            GameWorldDestroyLootPatch.OnDestroyLoot += OnDestroyLoot;

            RemoveStaleMarkers();
            AddThrownBackpacks();
        }

        public void OnHideInRaid(MapView map)
        {
            LootItemInitPatch.OnRegisterLoot -= OnRegisterLoot;
            GameWorldDestroyLootPatch.OnDestroyLoot -= OnDestroyLoot;
        }

        public void OnMapChanged(MapView map, MapDef mapDef)
        {
            _lastMapView = map;

            foreach (var itemNetId in _backpackMarkers.Keys.ToList())
            {
                TryRemoveMarker(itemNetId);

                // the marker follows the LootItem, so it can only come back if the item is still in the world
                if (!LootItemExists(itemNetId))
                {
                    continue;
                }

                TryAddMarker(map, GetLootItem(itemNetId));
            }
        }

        public void OnRaidEnd(MapView map)
        {
            LootItemInitPatch.OnRegisterLoot -= OnRegisterLoot;
            GameWorldDestroyLootPatch.OnDestroyLoot -= OnDestroyLoot;

            _thrownLootItems.Clear();
            TryRemoveMarkers();
        }

        public void OnDisable(MapView map)
        {
            LootItemInitPatch.OnRegisterLoot -= OnRegisterLoot;
            GameWorldDestroyLootPatch.OnDestroyLoot -= OnDestroyLoot;

            _thrownLootItems.Clear();
            TryRemoveMarkers();
        }

        /// <summary>
        /// Re-resolves the thrown backpacks of the current raid. Thrown items that registered as loot
        /// while the map was hidden are found in the loot list, so their marker appears on the next show
        /// instead of never.
        /// </summary>
        private void AddThrownBackpacks()
        {
            if (PlayerInventoryThrowItemPatch.ThrownItems.Count == 0)
            {
                return;
            }

            var lootList = Singleton<GameWorld>.Instance?.LootList;
            if (lootList is null)
            {
                return;
            }

            try
            {
                foreach (var entry in lootList)
                {
                    if (entry is not LootItem lootItem || lootItem.Item is null)
                    {
                        continue;
                    }

                    var key = PlayerInventoryThrowItemPatch.ItemKey(lootItem.Item);
                    if (string.IsNullOrEmpty(key) || !PlayerInventoryThrowItemPatch.ThrownItems.ContainsKey(key))
                    {
                        continue;
                    }

                    _thrownLootItems[key] = lootItem;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Backpack marker scan of the loot list failed: {e.Message}");
            }

            foreach (var pair in _thrownLootItems)
            {
                TryAddMarker(_lastMapView, pair.Value);
            }
        }

        private void OnRegisterLoot(LootItem lootItem)
        {
            if (lootItem?.Item is null)
            {
                return;
            }

            var key = PlayerInventoryThrowItemPatch.ItemKey(lootItem.Item);
            if (string.IsNullOrEmpty(key) || !PlayerInventoryThrowItemPatch.ThrownItems.ContainsKey(key))
            {
                return;
            }

            _thrownLootItems[key] = lootItem;
            TryAddMarker(_lastMapView, lootItem);
        }

        private void OnDestroyLoot(LootItem lootItem)
        {
            if (lootItem?.Item is null)
            {
                return;
            }

            _thrownLootItems.Remove(PlayerInventoryThrowItemPatch.ItemKey(lootItem.Item));

            TryRemoveMarker(lootItem.GetNetId());
        }

        private void RemoveStaleMarkers()
        {
            foreach (var itemNetId in _backpackMarkers.Keys.ToList())
            {
                if (LootItemExists(itemNetId))
                {
                    continue;
                }

                TryRemoveMarker(itemNetId);
            }
        }

        private static bool LootItemExists(int itemNetId)
        {
            var lootItems = Singleton<GameWorld>.Instance?.LootItems;
            if (lootItems is null)
            {
                return false;
            }

            try
            {
                return lootItems.ContainsKey(itemNetId);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Backpack marker: loot lookup for net id {itemNetId} failed: {e.Message}");
                return false;
            }
        }

        private static LootItem GetLootItem(int itemNetId)
        {
            var lootItems = Singleton<GameWorld>.Instance?.LootItems;
            if (lootItems is null)
            {
                return null;
            }

            try
            {
                return lootItems.GetByKey(itemNetId);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Backpack marker: loot item {itemNetId} could not be resolved: {e.Message}");
                return null;
            }
        }

        private void TryAddMarker(MapView map, LootItem lootItem)
        {
            if (map is null || lootItem?.Item is null)
            {
                return;
            }

            var itemNetId = lootItem.GetNetId();
            if (_backpackMarkers.ContainsKey(itemNetId) || !IsBackpack(lootItem.Item))
            {
                return;
            }

            var color = Settings.BackpackColor.Value;

            // lootItem.transform, not lootItem.TrackableTransform: the latter is an InteractableObject
            // accessor that can access-violate under IL2CPP, and that crash cannot be caught.
            var marker = map.AddTransformMarker(lootItem.transform, lootItem.Item.ShortName.BSGLocalized(),
                                                _backpackCategory, color, _backpackImagePath, _backpackSize);

            _backpackMarkers[itemNetId] = marker;
        }

        private static bool IsBackpack(Item item)
        {
            if (item is null)
            {
                return false;
            }

            try
            {
                return ItemViewFactory.GetItemType(Il2CppType.From(item.GetType())) == EItemType.Backpack;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Backpack marker: item type lookup failed: {e.Message}");
                return false;
            }
        }

        private void TryRemoveMarker(int itemNetId)
        {
            if (!_backpackMarkers.ContainsKey(itemNetId))
            {
                return;
            }

            var marker = _backpackMarkers[itemNetId];
            _backpackMarkers.Remove(itemNetId);

            marker?.ContainingMapView?.RemoveMapMarker(marker);
        }

        private void TryRemoveMarkers()
        {
            foreach (var itemNetId in _backpackMarkers.Keys.ToList())
            {
                TryRemoveMarker(itemNetId);
            }

            _backpackMarkers.Clear();
        }

        public void OnHideOutOfRaid(MapView map)
        {
            // do nothing
        }

        public void OnShowOutOfRaid(MapView map)
        {
            // do nothing
        }
    }
}
