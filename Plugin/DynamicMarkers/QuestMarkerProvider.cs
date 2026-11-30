using System.Collections.Generic;
using System.Linq;
using DynamicMaps.Data;
using DynamicMaps.DynamicMarkers;
using DynamicMaps.UI.Components;
using DynamicMaps.Utils;
using UnityEngine;

namespace DynamicMaps
{
    public class QuestMarkerProvider : IDynamicMarkerProvider
    {
        // objectives can be finished while the map stays open, so the markers are re-checked
        private const float RefreshIntervalSeconds = 2f;

        private List<MapMarker> _questMarkers = [];
        private bool _shownInRaid;
        private float _nextRefreshTime;

        public void OnShowInRaid(MapView map)
        {
            if (GameUtils.IsScavRaid())
            {
                return;
            }

            _shownInRaid = true;
            AddQuestObjectiveMarkers(map);
        }

        public void OnHideInRaid(MapView map)
        {
            _shownInRaid = false;
            TryRemoveMarkers();
        }

        public void OnMapChanged(MapView map, MapDef mapDef)
        {
            if (!GameUtils.IsInRaid())
            {
                return;
            }

            TryRemoveMarkers();
            AddQuestObjectiveMarkers(map);
        }

        public void OnRaidEnd(MapView map)
        {
            _shownInRaid = false;
            QuestUtils.DiscardQuestData();
            TryRemoveMarkers();
        }

        public void OnDisable(MapView map)
        {
            _shownInRaid = false;
            TryRemoveMarkers();
        }

        /// <summary>
        /// Re-checks the objectives while the map is shown, so the marker of a finished objective
        /// disappears without closing and reopening the map (called from DynamicMapsWatcher).
        /// </summary>
        internal void Tick(MapView map)
        {
            if (!_shownInRaid || map == null)
            {
                return;
            }

            var now = Time.realtimeSinceStartup;
            if (now < _nextRefreshTime)
            {
                return;
            }

            _nextRefreshTime = now + RefreshIntervalSeconds;

            List<MapMarkerDef> markerDefs;
            try
            {
                markerDefs = QuestUtils.GetMarkerDefsForPlayer(GameUtils.GetMainPlayer())?.ToList();
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"Quest marker refresh failed, keeping current markers: {e.Message}");
                return;
            }

            if (markerDefs == null)
            {
                return;
            }

            var removed = 0;
            for (var i = _questMarkers.Count - 1; i >= 0; i--)
            {
                var marker = _questMarkers[i];
                if (marker == null)
                {
                    _questMarkers.RemoveAt(i);
                    continue;
                }

                if (markerDefs.Any(def => IsSameMarker(def, marker)))
                {
                    continue;
                }

                var containingMap = marker.ContainingMapView;
                if (containingMap != null)
                {
                    containingMap.RemoveMapMarker(marker);
                }

                _questMarkers.RemoveAt(i);
                removed++;
            }

            // objectives that only became active while the map was open
            var added = 0;
            foreach (var markerDef in markerDefs)
            {
                if (_questMarkers.Any(marker => marker != null && IsSameMarker(markerDef, marker)))
                {
                    continue;
                }

                _questMarkers.Add(map.AddMapMarker(markerDef));
                added++;
            }

            if (removed > 0 || added > 0)
            {
                Plugin.Log.LogInfo($"DynamicMaps quest markers: {removed} finished objective(s) removed, "
                    + $"{added} new objective(s) added");
            }
        }

        private static bool IsSameMarker(MapMarkerDef markerDef, MapMarker marker)
        {
            return markerDef.Category == marker.Category
                && markerDef.Text == marker.Text
                && MathUtils.ApproxEquals(markerDef.Position.x, marker.Position.x)
                && MathUtils.ApproxEquals(markerDef.Position.y, marker.Position.y)
                && MathUtils.ApproxEquals(markerDef.Position.z, marker.Position.z);
        }

        private void AddQuestObjectiveMarkers(MapView map)
        {
            QuestUtils.TryCaptureQuestData();

            var player = GameUtils.GetMainPlayer();

            var markerDefs = QuestUtils.GetMarkerDefsForPlayer(player).ToList();
            foreach (var markerDef in markerDefs)
            {
                var marker = map.AddMapMarker(markerDef);
                _questMarkers.Add(marker);
            }

            Plugin.Log.LogInfo($"DynamicMaps quest markers: {markerDefs.Count} marker(s) for the current map");
        }

        private void TryRemoveMarkers()
        {
            foreach (var marker in _questMarkers)
            {
                marker.ContainingMapView.RemoveMapMarker(marker);
            }
            _questMarkers.Clear();
        }

        public void OnShowOutOfRaid(MapView map)
        {
            // do nothing
        }

        public void OnHideOutOfRaid(MapView map)
        {
            // do nothing
        }
    }
}
