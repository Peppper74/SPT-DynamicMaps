using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DynamicMaps.Data;
using DynamicMaps.Utils;
using EFT.UI;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace DynamicMaps.UI.Controls
{
    public class MapSelectDropdown : MonoBehaviour
    {
        public MapSelectDropdown(IntPtr ptr) : base(ptr) { }

        private static readonly HashSet<string> AcceptableExtensions = new HashSet<string>{ "json", "jsonc" };

        public event Action<MapDef> OnMapSelected;
        public RectTransform RectTransform => gameObject.transform as RectTransform;

        private DropDownBox _dropdown;
        private readonly Dictionary<string, DateTime> _writeTimes = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, MapDef> _mapDefs = new Dictionary<string, MapDef>();
        private List<MapDef> _selectableMapDefs;
        private string _nameFilter = null;

        public static MapSelectDropdown Create(GameObject prefab, Transform parent)
        {
            var go = GameObject.Instantiate(prefab);
            go.name = "MapSelectDropdown";

            var rectTransform = go.GetRectTransform();
            rectTransform.SetParent(parent);
            rectTransform.localScale = Vector3.one;

            var dropdown = go.AddComponent<MapSelectDropdown>();
            return dropdown;
        }

        private void Awake()
        {
            _dropdown = gameObject.GetComponentInChildren<DropDownBox>();
            _dropdown.SetLabelText("Select a Map");
        }

        private void OnSelectDropdownMap(int index)
        {
            OnMapSelected?.Invoke(_selectableMapDefs[index]);
        }

        private void ChangeAvailableMapDefs(IEnumerable<MapDef> mapDefs)
        {
            // check if these are the same map defs as before
            if (_selectableMapDefs != null && Enumerable.SequenceEqual(mapDefs, _selectableMapDefs))
            {
                return;
            }

            _selectableMapDefs = mapDefs.ToList();

            var displayNames = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var mapDef in _selectableMapDefs)
            {
                displayNames.Add(mapDef.DisplayName);
            }
            _dropdown.Show(displayNames);

            // TODO: this references a BSG method of GInterface390
            _dropdown.OnValueChanged.Subscribe(
                DelegateSupport.ConvertDelegate<Il2CppSystem.Action<int>>((Action<int>)OnSelectDropdownMap));

            gameObject.SetActive(_selectableMapDefs.Count > 1);
        }

        public void LoadMapDefsFromPath(string relPath)
        {
            var absolutePath = Path.Combine(Plugin.Path, relPath);
            var paths = Directory.EnumerateFiles(absolutePath, "*.*", SearchOption.AllDirectories)
                .Where(p => AcceptableExtensions.Contains(Path.GetExtension(p).TrimStart('.').ToLowerInvariant()));

            // NOTE: this will not catch deleted maps, which I'm fine with
            foreach (var path in paths)
            {
                var writeTime = File.GetLastWriteTimeUtc(path);
                if (_writeTimes.ContainsKey(path) && _writeTimes[path] == writeTime)
                {
                    // this is the same file as before
                    continue;
                }

                _writeTimes[path] = writeTime;

                Plugin.Log.LogInfo($"Trying to load MapDef from path: {path}");
                var mapDef = MapDef.LoadFromPath(path);
                if (mapDef != null)
                {
                    Plugin.Log.LogInfo($"Loaded MapDef with display name: {mapDef.DisplayName}");
                    _mapDefs[path] = mapDef;
                }
            }

            ChangeAvailableMapDefs(FilteredMapDefs());
        }

        private IEnumerable<MapDef> FilteredMapDefs()
        {
            return _mapDefs.Values.Where(m =>
                {
                    if (string.IsNullOrEmpty(_nameFilter))
                    {
                        return true;
                    }

                    return m.MapInternalNames.Any(n => string.Equals(n, _nameFilter, StringComparison.OrdinalIgnoreCase));
                }).OrderBy(m => m.DisplayName);
        }

        public IEnumerable<MapDef> GetMapDefs()
        {
            return _mapDefs.Values;
        }

        public void LoadFirstAvailableMap()
        {
            if (_selectableMapDefs.Count  == 0)
            {
                return;
            }

            OnSelectDropdownMap(0);
        }

        /// <summary>
        /// Restricts the dropdown to the MapDef of the current location. Returns false when this location
        /// has no map data: the caller must not auto-load then, otherwise the alphabetically first map
        /// (Customs) is opened for an unrelated location - which is what Factory did on SPT 1.3.0.
        /// </summary>
        public bool FilterByInternalMapName(string internalMapName)
        {
            _nameFilter = internalMapName;

            var matched = FilteredMapDefs().FirstOrDefault() != null;
            if (!matched)
            {
                _nameFilter = "";
                Plugin.Log.LogWarning($"Cannot filter by '{internalMapName}': no map data for this location. "
                                      + "All maps stay selectable; pick one manually.");
            }

            ChangeAvailableMapDefs(FilteredMapDefs());
            return matched;
        }

        public void ClearFilter()
        {
            _nameFilter = null;
            ChangeAvailableMapDefs(FilteredMapDefs());
        }

        public void OnLoadMap(MapDef mapDef)
        {
            // EFT's IL2CPP BaseDropDownBox.UpdateValue wrapper throws when called from
            // this injected component. Map selection itself is already handled by the
            // dropdown callback; avoid failing the whole map display here.
        }

        public bool IsDropdownOpen()
        {
            return _dropdown.CurrentState;
        }

        public void TryCloseDropdown()
        {
            _dropdown.Close();
        }
    }
}
