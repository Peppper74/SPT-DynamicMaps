using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using DynamicMaps.Config;
using DynamicMaps.Data;
using DynamicMaps.UI.Components;
using DynamicMaps.Utils;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace DynamicMaps.DynamicMarkers
{
    public class ExtractMarkerProvider : IDynamicMarkerProvider
    {
        // TODO: move to config
        private const string _extractCategory = "Extract";
        private const string _extractImagePath = "Markers/exit.png";
        //

        private bool _showExtractStatusInRaid = true;
        public bool ShowExtractStatusInRaid
        {
            get
            {
                return _showExtractStatusInRaid;
            }

            set
            {
                if (_showExtractStatusInRaid == value)
                {
                    return;
                }

                _showExtractStatusInRaid = value;

                // force update all statuses
                foreach (var extract in _extractMarkers.Keys)
                {
                    UpdateExtractStatus(extract, extract.Status);
                }
            }
        }

        private Dictionary<ExfiltrationPoint, MapMarker> _extractMarkers = [];

        // Tracks which extracts the status handler is currently subscribed to. Without it a map change
        // (remove + add) silently dropped the subscription, because only OnShowInRaid subscribed.
        private readonly HashSet<ExfiltrationPoint> _subscribed = [];

        public void OnShowInRaid(MapView map)
        {
            // get valid extracts only on first time that this is run in a raid
            if (_extractMarkers.Count == 0)
            {
                AddExtractMarkers(map);
            }

            foreach (var extract in _extractMarkers.Keys.ToList())
            {
                if (extract is null)
                {
                    continue;
                }

                // update color based on exfil status, the status may have changed while the map was hidden
                UpdateExtractStatus(extract, extract.Status);

                // subscribe to status changes while map is shown
                if (_subscribed.Add(extract))
                {
                    extract.OnStatusChanged += UpdateExtractStatus;
                }
            }
        }

        public void OnHideInRaid(MapView map)
        {
            // unsubscribe from updates while map is hidden
            foreach (var extract in _subscribed)
            {
                extract.OnStatusChanged -= UpdateExtractStatus;
            }

            _subscribed.Clear();
        }

        public void OnRaidEnd(MapView map)
        {
            TryRemoveMarkers();
        }

        public void OnMapChanged(MapView map, MapDef mapDef)
        {
            foreach (var extract in _extractMarkers.Keys.ToList())
            {
                TryRemoveMarker(extract);
                TryAddMarker(map, extract);
            }
        }

        public void OnDisable(MapView map)
        {
            TryRemoveMarkers();
        }

        private void AddExtractMarkers(MapView map)
        {
            var gameWorld = Singleton<GameWorld>.Instance;
            var player = GameUtils.GetMainPlayer();

            IEnumerable<ExfiltrationPoint> extracts;
            if (GameUtils.IsScavRaid())
            {
                extracts = gameWorld.ExfiltrationController.ScavExfiltrationPoints
                                .Where(p => p != null && p.InfiltrationMatch(player));
            }
            else
            {
                extracts = gameWorld.ExfiltrationController.ExfiltrationPoints
                                .Where(p => p != null && p.InfiltrationMatch(player));
            }

            // Markers are added once per raid, so every extract of this raid is included even if it
            // is not active yet (on Labs they are activated during the raid); the colour follows the
            // extract status - closed, requirements or open - and is updated by the status event.
            foreach (var extract in extracts)
            {
                TryAddMarker(map, extract);
            }
        }

        private void TryRemoveMarkers()
        {
            foreach (var extract in _extractMarkers.Keys.ToList())
            {
                TryRemoveMarker(extract);
            }
        }

        private void UpdateExtractStatus(ExfiltrationPoint extract, EExfiltrationStatus status)
        {
            if (!_extractMarkers.ContainsKey(extract))
            {
                return;
            }

            var marker = _extractMarkers[extract];
            if (!_showExtractStatusInRaid)
            {
                marker.Color = Settings.ExtractDefaultColor.Value;
                return;
            }

            // use the status the event carried, not a fresh read of the property
            switch (status)
            {
                case EExfiltrationStatus.NotPresent:
                    marker.Color = Settings.ExtractClosedColor.Value;
                    break;
                case EExfiltrationStatus.UncompleteRequirements:
                    marker.Color = Settings.ExtractHasRequirementsColor.Value;
                    return;
                default:
                    marker.Color = Settings.ExtractOpenColor.Value;
                    break;
            }
        }

        private void TryAddMarker(MapView map, ExfiltrationPoint extract)
        {
            if (_extractMarkers.ContainsKey(extract))
            {
                return;
            }

            var markerDef = new MapMarkerDef
            {
                Category = _extractCategory,
                ImagePath = _extractImagePath,
                Text = extract.Settings.Name.BSGLocalized(),
                Position = MathUtils.ConvertToMapPosition(extract.transform)
            };

            var marker = map.AddMapMarker(markerDef);
            _extractMarkers[extract] = marker;

            // a marker re-added by OnMapChanged (remove + add) needs its status subscription back
            if (_subscribed.Add(extract))
            {
                extract.OnStatusChanged += UpdateExtractStatus;
            }

            UpdateExtractStatus(extract, extract.Status);
        }

        private void TryRemoveMarker(ExfiltrationPoint extract)
        {
            if (!_extractMarkers.ContainsKey(extract))
            {
                return;
            }

            if (_subscribed.Remove(extract))
            {
                extract.OnStatusChanged -= UpdateExtractStatus;
            }

            _extractMarkers[extract].ContainingMapView.RemoveMapMarker(_extractMarkers[extract]);
            _extractMarkers.Remove(extract);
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
