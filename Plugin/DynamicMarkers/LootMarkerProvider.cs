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
using EFT.UI.DragAndDrop;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;
using UnityEngine.UI;

namespace DynamicMaps.DynamicMarkers
{
    public class LootMarkerProvider : IDynamicMarkerProvider
    {
        private const string FallbackMarkerImage = "Markers/dot.png";

        // The same template is re-added on every refresh, so warn once per template instead of every tick.
        private static readonly HashSet<string> _noSpriteLogged = new();

        private MapView _lastMapView;
        private Dictionary<LootItem, MapMarker> _lootMarkers = [];
        
        public void OnShowInRaid(MapView map)
        {
            _lastMapView = map;

            // loot that appears or disappears while the map is open: dropped items show up, picked up
            // items disappear, without waiting for the map to be reopened
            LootItemInitPatch.OnRegisterLoot += OnRegisterLoot;
            GameWorldDestroyLootPatch.OnDestroyLoot += OnDestroyLoot;

            // Markers are keyed by the LootItem they belong to, so markers left over from a previous
            // view would make TryAddMarker skip that item and nothing would be drawn on the new view.
            // QuestMarkerProvider clears on show for the same reason.
            TryRemoveMarkers();

            AddWishlistedLootMarkers();
        }

        public void OnHideInRaid(MapView map)
        {
            LootItemInitPatch.OnRegisterLoot -= OnRegisterLoot;
            GameWorldDestroyLootPatch.OnDestroyLoot -= OnDestroyLoot;
        }

        public void OnRaidEnd(MapView map)
        {
            LootItemInitPatch.OnRegisterLoot -= OnRegisterLoot;
            GameWorldDestroyLootPatch.OnDestroyLoot -= OnDestroyLoot;

            TryRemoveMarkers();
        }

        public void OnMapChanged(MapView map, MapDef mapDef)
        {
            _lastMapView = map;
            TryRemoveMarkers();
            AddWishlistedLootMarkers();
        }

        public void OnDisable(MapView map)
        {
            OnRaidEnd(map);
        }

        public void RefreshMarkers()
        {
            if (!GameUtils.IsInRaid()) return;

            TryRemoveMarkers();
            AddWishlistedLootMarkers();
        }

        // a loot item that appeared in the world while the map is open (dropped item, airdrop, ...)
        private void OnRegisterLoot(LootItem lootItem)
        {
            if (_lastMapView == null || lootItem == null) return;
            if (_lootMarkers.ContainsKey(lootItem)) return;
            if (!IsWishlistLootShown(lootItem)) return;

            TryAddMarker(lootItem);
            Plugin.Log.LogInfo($"DynamicMaps wishlist loot: marker added for {lootItem.TemplateId} (registered while the map was open)");
        }

        // a loot item that no longer exists (picked up or destroyed)
        private void OnDestroyLoot(LootItem lootItem)
        {
            if (lootItem == null || !_lootMarkers.ContainsKey(lootItem)) return;

            TryRemoveMarker(lootItem);
            Plugin.Log.LogInfo($"DynamicMaps wishlist loot: marker removed for {lootItem.TemplateId} (no longer in the world)");
        }

        private bool IsWishlistLootShown(LootItem loot)
        {
            if (loot?.Item == null) return false;

            var wishlistGroups = WishlistUtils.GetIndex();
            EWishlistGroup group;

            if (wishlistGroups.Count > 0)
            {
                if (!wishlistGroups.TryGetValue(loot.TemplateId.ToString(), out group)) return false;
            }
            else if (!WishlistUtils.TryGetGroup(loot.TemplateId, out group))
            {
                return false;
            }

            return WishlistUtils.IsGroupShown(group);
        }

        private void AddWishlistedLootMarkers()
        {
            if (_lastMapView == null) return;

            var gameWorld = Singleton<GameWorld>.Instance;
            if (gameWorld == null) return;

            var wishlistGroups = WishlistUtils.BuildIndex();
            var indexSource = WishlistUtils.LastIndexSource;

            var wishlistByGroup = new Dictionary<EWishlistGroup, int>();
            foreach (var pair in wishlistGroups)
            {
                wishlistByGroup.TryGetValue(pair.Value, out var wishCount);
                wishlistByGroup[pair.Value] = wishCount + 1;
            }

            var matchedByGroup = new Dictionary<EWishlistGroup, int>();
            var matchedTotal = 0;
            var shown = 0;
            var sample = new List<string>();
            var shownDetails = new List<string>();

            foreach (var item in gameWorld.LootList)
            {
                if (item is not LootItem loot) continue;

                EWishlistGroup group;
                if (wishlistGroups.Count > 0)
                {
                    if (!wishlistGroups.TryGetValue(loot.TemplateId.ToString(), out group)) continue;
                }
                else if (!WishlistUtils.TryGetGroup(loot.TemplateId, out group))
                {
                    continue;
                }

                matchedTotal++;
                matchedByGroup.TryGetValue(group, out var matchedCount);
                matchedByGroup[group] = matchedCount + 1;

                if (sample.Count < 10)
                {
                    sample.Add($"{loot.TemplateId}={group}");
                }

                if (!WishlistUtils.IsGroupShown(group)) continue;

                TryAddMarker(loot);
                shown++;

                if (shownDetails.Count < 10)
                {
                    var position = loot.transform != null ? MathUtils.ConvertToMapPosition(loot.transform).ToString() : "<no transform>";
                    shownDetails.Add($"{loot.TemplateId}={group} pos={position} item={loot.Item != null}");
                }
            }

            Plugin.Log.LogInfo($"DynamicMaps wishlist loot: index={indexSource}, wishlist={wishlistGroups.Count} [{FormatWishlistGroups(wishlistByGroup)}], raid matches={matchedTotal} [{FormatWishlistGroups(matchedByGroup)}], shown={shown}, onlyOther={Settings.ShowOnlyOtherWishListItemsInRaid.Value}, sample=[{string.Join(", ", sample)}]");
            Plugin.Log.LogInfo($"DynamicMaps wishlist loot shown: markers={_lootMarkers.Count}, details=[{string.Join("; ", shownDetails)}]");
            LogMarkerVisibility();
        }

        // Answers "the marker exists but I cannot see it": counts markers that are actually live on the
        // current view and names the ones that are not.
        private void LogMarkerVisibility()
        {
            var active = 0;
            var hidden = new List<string>();

            foreach (var pair in _lootMarkers)
            {
                var marker = pair.Value;
                if (marker == null)
                {
                    hidden.Add($"{pair.Key.TemplateId}=destroyed");
                    continue;
                }

                if (marker.ContainingMapView == null)
                {
                    hidden.Add($"{pair.Key.TemplateId}=no-view");
                    continue;
                }

                if (!marker.gameObject.activeInHierarchy)
                {
                    hidden.Add($"{pair.Key.TemplateId}=inactive");
                    continue;
                }

                active++;
            }

            if (hidden.Count == 0)
            {
                Plugin.Log.LogInfo($"DynamicMaps wishlist loot visibility: active={active}/{_lootMarkers.Count}");
                return;
            }

            Plugin.Log.LogWarning($"DynamicMaps wishlist loot visibility: active={active}/{_lootMarkers.Count}, not visible=[{string.Join("; ", hidden.Take(10))}]");
        }

        private static string FormatWishlistGroups(Dictionary<EWishlistGroup, int> counts)
        {
            if (counts == null || counts.Count == 0)
            {
                return "none";
            }

            var parts = new List<string>();
            foreach (var pair in counts)
            {
                parts.Add($"{pair.Key}={pair.Value}");
            }

            return string.Join(", ", parts);
        }

        private void TryAddMarker(LootItem item)
        {
            if (item == null || item.Item == null)
            {
                Plugin.Log.LogWarning($"DynamicMaps loot marker skipped: item data is null ({item?.TemplateId})");
                return;
            }
            
            if (_lootMarkers.ContainsKey(item)) return;
            if (Settings.ShowWishListItemsIntelLevel.Value > GameUtils.GetIntelLevel())
            {
                Plugin.Log.LogWarning($"DynamicMaps loot marker skipped: intel level too low for {item.TemplateId}");
                return;
            }
            
            var staticIcons = EFTHardSettings.Instance.StaticIcons;
            var itemType = ItemViewFactory.GetItemType(Il2CppType.From(item.Item.GetType()));
            var itemSprite = staticIcons.ItemTypeSprites.GetValueOrDefault(itemType);

            // Custom icons are white silhouettes so the marker colour tints them cleanly, exactly like the
            // game's own type icons: white x LootItemColor = the configured colour, fully saturated.
            Sprite customSprite = TextureUtils.TryGetOrLoadCachedSprite($"Markers/Custom/{item.TemplateId}.png");
            customSprite ??= TextureUtils.TryGetOrLoadCachedSprite($"Markers/Custom/{itemType}.png");
            customSprite ??= TextureUtils.TryGetOrLoadCachedSprite("Markers/Custom/wishlist.png");

            itemSprite = customSprite ?? itemSprite;

            if (itemSprite == null)
            {
                // Items the game has no icon for (typically container or corpse contents) used to get
                // invisible markers, so fall back to the generic dot.
                if (_noSpriteLogged.Add(item.TemplateId.ToString()))
                {
                    Plugin.Log.LogWarning($"DynamicMaps loot marker without a sprite: {item.TemplateId} ({itemType}), using the fallback dot");
                }
                itemSprite = TextureUtils.GetOrLoadCachedSprite(FallbackMarkerImage);
            }

            var transform = item.transform;
            if (transform == null)
            {
                Plugin.Log.LogWarning($"DynamicMaps loot marker skipped: transform is null for {item.TemplateId}");
                return;
            }
            
            var markerDef = new MapMarkerDef
            {
                Category = "Loot",
                // Custom icons carry their own colours now, so they must not be multiplied by
                // LootItemColor: white leaves the picture untouched, while a tint would collapse it
                // into a single hue. Icons taken from the game stay white silhouettes and get tinted.
                Color = customSprite != null ? Color.white : Settings.LootItemColor.Value,
                Sprite = itemSprite,
                Position = MathUtils.ConvertToMapPosition(transform),
                Text = item.Item.TemplateId.LocalizedName()
            };
            
            var marker = _lastMapView.AddMapMarker(markerDef);

            if (customSprite != null)
            {
                // Loot is drawn a bit smaller than the rest so several stacks stay readable, and gets the
                // same black outline the other custom markers have.
                marker.Size = new Vector2(20f, 20f);

                if (marker.Image.gameObject.GetComponent<Outline>() == null)
                {
                    var outline = marker.Image.gameObject.AddComponent<Outline>();
                    outline.effectColor = Color.black;
                    outline.effectDistance = new Vector2(1.2f, -1.2f);
                }
            }

            _lootMarkers[item] = marker;
        }

        private void TryRemoveMarkers()
        {
            foreach (var item in _lootMarkers.Keys.ToList())
            {
                TryRemoveMarker(item);
            }
        }

        private void TryRemoveMarker(LootItem item)
        {
            if (!_lootMarkers.TryGetValue(item, out var marker)) return;

            // Drop the dictionary entry first: a marker whose view is already gone must not stay in
            // _lootMarkers, otherwise it blocks TryAddMarker for that item on the next view.
            _lootMarkers.Remove(item);

            if (marker == null) return;

            var view = marker.ContainingMapView;
            if (view == null) return;

            view.RemoveMapMarker(marker);
        }
        
        public void OnShowOutOfRaid(MapView map)
        {
            // Do nothing
        }

        public void OnHideOutOfRaid(MapView map)
        {
            // Do nothing
        }
    }
}
