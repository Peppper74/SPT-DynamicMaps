using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using DynamicMaps.Config;
using DynamicMaps.Data;
using DynamicMaps.Utils;
using EFT;
using UnityEngine;
using UnityEngine.UI;

namespace DynamicMaps.UI.Components
{
    public class MapView : MonoBehaviour
    {
        public MapView(System.IntPtr ptr) : base(ptr) { }

        private static Vector2 _markerSize = new Vector2(30, 30);
        private static float _zoomMaxScaler = 10f;  // multiplier against zoomMin
        private static float _zoomMinScaler = 1.1f; // divider against ratio of a provided rect

        public event Action<int> OnLevelSelected;

        public RectTransform RectTransform => gameObject.transform as RectTransform;
        private RectTransform _maskTransform;
        public MapDef CurrentMapDef { get; private set; }
        public float CoordinateRotation { get; private set; }
        public int SelectedLevel { get; private set; }

        public GameObject MapMarkerContainer { get; private set; }
        public GameObject MapLabelsContainer { get; private set; }
        public GameObject MapLayerContainer { get; private set; }

        // Zoom holders
        public float ZoomMin { get; private set; }      // set when map loaded
        public float ZoomMax { get; private set; }      // set when map loaded
        public float ZoomMain { get; private set; }
        public float ZoomMini { get; private set; }
        public bool IsMiniMapActive { get; set; }
        private float ZoomCurrent => IsMiniMapActive ? ZoomMini : ZoomMain;

        // Zoom limits are derived from the mask the map is drawn into. The mini-map reuses the same map
        // view inside a 275 px frame, so the full-screen limits made every mini zoom value behave as "max".
        private RectTransform _miniMaskTransform;
        private RectTransform _pendingMiniMask;
        private float _mainZoomMin;
        private float _mainZoomMax;
        private bool _miniLimitsActive;
        public Vector2 MainMapPos { get; private set; } = Vector2.zero;
        
        private Vector2 _immediateMapAnchor = Vector2.zero;

        private List<MapMarker> _markers = new List<MapMarker>();
        private List<MapLayer> _layers = new List<MapLayer>();
        private List<MapLabel> _labels = new List<MapLabel>();

        public static MapView Create(GameObject parent, string name)
        {
            var go = UIUtils.CreateUIGameObject(parent, name);
            var canvas = go.AddComponent<Canvas>();
            // EFT/Unity UI now places this nested canvas behind the inventory canvas
            // unless it has its own sorting order. Keep the map above the game UI.
            canvas.overrideSorting = true;
            canvas.sortingOrder = 1000;
            go.AddComponent<GraphicRaycaster>();

            var view = go.AddComponent<MapView>();
            return view;
        }

        private void Awake()
        {
            MapLayerContainer = UIUtils.CreateUIGameObject(gameObject, "Layers");
            MapMarkerContainer = UIUtils.CreateUIGameObject(gameObject, "Markers");
            MapLabelsContainer = UIUtils.CreateUIGameObject(gameObject, "Labels");

            // for some reason these don't follow creation order in some cases
            MapLayerContainer.transform.SetAsFirstSibling();
            MapMarkerContainer.transform.SetAsLastSibling();
        }

        private void OnEnable()
        {
            Settings.OnZoomMainMapChanged += HandleZoomMainChanged;
            Settings.OnZoomMiniMapChanged += HandleZoomMiniChanged;
        }

        private void OnDisable()
        {
            Settings.OnZoomMainMapChanged -= HandleZoomMainChanged;
            Settings.OnZoomMiniMapChanged -= HandleZoomMiniChanged;
        }

        public void AddMapMarker(MapMarker marker)
        {
            if (_markers.Contains(marker))
            {
                return;
            }

            // hook marker position changed event up, so that when markers change position, they get notified
            // about layer status
            marker.OnPositionChanged += UpdateLayerBound;
            UpdateLayerBound(marker);  // call immediately;

            marker.ContainingMapView = this;

            _markers.Add(marker);
        }

        public MapMarker AddMapMarker(MapMarkerDef markerDef)
        {
            var marker = MapMarker.Create(MapMarkerContainer, markerDef, _markerSize, -CoordinateRotation, 1f/ZoomCurrent);
            AddMapMarker(marker);
            return marker;
        }

        public TransformMapMarker AddTransformMarker(Transform followingTransform, string name, string category, Color color,
                                                     string imagePath, Vector2 size)
        {
            var marker = TransformMapMarker.Create(followingTransform, MapMarkerContainer, imagePath, color, name, category,
                                                   size, -CoordinateRotation, 1f/ZoomCurrent);
            AddMapMarker(marker);
            return marker;
        }

        public PlayerMapMarker AddPlayerMarker(IPlayer player, string category, Color color, string imagePath)
        {
            var marker = PlayerMapMarker.Create(player, MapMarkerContainer, imagePath, color, category,
                                                _markerSize, -CoordinateRotation, 1f/ZoomCurrent);
            AddMapMarker(marker);
            return marker;
        }

        public IEnumerable<MapMarker> GetMapMarkersByCategory(string category)
        {
            return _markers.Where(m => m.Category == category);
        }

        public void ChangeMarkerCategoryStatus(string category, bool status)
        {
            foreach (var marker in _markers)
            {
                if (marker.Category != category)
                {
                    continue;
                }

                marker.gameObject.SetActive(status);
            }
        }

        public void ChangeMarkerPartialCategoryStatus(string partial, bool status)
        {
            foreach (var marker in _markers)
            {
                if (!marker.Category.Contains(partial))
                {
                    continue;
                }

                marker.gameObject.SetActive(status);
            }
        }

        public void RemoveMapMarker(MapMarker marker)
        {
            if (!_markers.Contains(marker))
            {
                return;
            }

            _markers.Remove(marker);

            try
            {
                marker.OnPositionChanged -= UpdateLayerBound;
                DOTween.Kill(marker.transform);
                marker.gameObject.SetActive(false);  // destroy not guaranteed to be called immediately
                GameObject.Destroy(marker.gameObject);
            }
            catch (Exception e)
            {
                // The marker can already be destroyed (map change, raid transition) while a provider
                // still holds a reference to it. Removing it from the lists is what matters, and the
                // exception must not escape into the game code that triggered the removal.
                Plugin.Log.LogWarning($"RemoveMapMarker: marker was already destroyed ({e.Message})");
            }
        }

        public void AddMapLabel(MapLabelDef labelDef)
        {
            var label = MapLabel.Create(MapLabelsContainer, labelDef, -CoordinateRotation, 1f/ZoomCurrent);

            UpdateLayerBound(label);

            _labels.Add(label);
        }

        public void RemoveMapLabel(MapLabel label)
        {
            if (!_labels.Contains(label))
            {
                return;
            }

            _labels.Remove(label);

            try
            {
                DOTween.Kill(label.transform);
                label.gameObject.SetActive(false);  // destroy not guaranteed to be called immediately
                GameObject.Destroy(label.gameObject);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"RemoveMapLabel: label was already destroyed ({e.Message})");
            }
        }

        public void LoadMap(MapDef mapDef, RectTransform maskTransform)
        {
            _maskTransform = maskTransform;
            if (mapDef == null || CurrentMapDef == mapDef)
            {
                return;
            }

            if (CurrentMapDef != null)
            {
                UnloadMap();
            }

            CurrentMapDef = mapDef;
            CoordinateRotation = mapDef.CoordinateRotation;

            // set width and height for top level
            var size = mapDef.Bounds.Max - mapDef.Bounds.Min;
            var rotatedSize = MathUtils.GetRotatedRectangle(size, CoordinateRotation);
            RectTransform.sizeDelta = rotatedSize;

            // rotate all of the map content
            RectTransform.localRotation = Quaternion.Euler(0, 0, CoordinateRotation);

            // set min/max zoom based on parent's rect transform
            // a stale mini-map mode with no laid-out frame would otherwise apply a mini zoom to the full screen
            if (IsMiniMapActive && (_miniMaskTransform == null
                                    || _miniMaskTransform.sizeDelta.x <= 0f
                                    || _miniMaskTransform.sizeDelta.y <= 0f))
            {
                IsMiniMapActive = false;
            }

            SetMinMaxZoom(maskTransform);

            // the map can be loaded while the mini-map is already up; that frame is much smaller, so the
            // limits have to come from it or the mini zoom looks maxed out
            if (IsMiniMapActive && _miniMaskTransform != null)
            {
                ApplyMiniMapLimits(_miniMaskTransform);
            }

            // load all layers in the order of level
            // BSG has extension method deconstruct for KVP, so have to do this
            foreach (var pair in mapDef.Layers.OrderBy(pair => pair.Value.Level))
            {
                var layerName = pair.Key;
                var layerDef = pair.Value;
                var layer = MapLayer.Create(MapLayerContainer, layerName, layerDef, -CoordinateRotation);
                if (layer is null)
                {
                    // the layer image did not load; skipping it keeps the rest of the map usable instead
                    // of throwing a NullReferenceException out of LoadMap
                    Plugin.Log.LogWarning($"Skipping layer '{layerName}' of '{mapDef.DisplayName}': image '{layerDef.ImagePath}' could not be loaded");
                    continue;
                }

                layer.IsOnDefaultLevel = layerDef.Level == mapDef.DefaultLevel;

                _layers.Add(layer);
            }

            // select layer by the default level
            SelectTopLevel(mapDef.DefaultLevel);

            // load all static map markers
            foreach (var markerDef in mapDef.StaticMarkers)
            {
                AddMapMarker(markerDef);
            }

            // load all static labels
            foreach (var labelDef in mapDef.Labels)
            {
                AddMapLabel(labelDef);
            }
        }

        public void UnloadMap()
        {
            if (CurrentMapDef == null)
            {
                return;
            }

            // remove all markers and reset to empty
            var markersCopy = _markers.ToList();
            foreach (var marker in markersCopy)
            {
                RemoveMapMarker(marker);
            }
            markersCopy.Clear();
            _markers.Clear();

            // remove all markers and reset to empty
            var labelsCopy = _labels.ToList();
            foreach (var label in labelsCopy)
            {
                RemoveMapLabel(label);
            }
            labelsCopy.Clear();
            _labels.Clear();

            // clear layers and reset to empty
            foreach (var layer in _layers)
            {
                GameObject.Destroy(layer.gameObject);
            }
            _layers.Clear();

            _immediateMapAnchor = Vector2.zero;
            CurrentMapDef = null;
        }

        public void SelectTopLevel(int level)
        {
            // go through each layer and change top level
            foreach (var layer in _layers)
            {
                layer.OnTopLevelSelected(level);
            }

            SelectedLevel = level;

            UpdateLayerStatus();

            OnLevelSelected?.Invoke(level);
        }

        public void SelectLevelByCoords(Vector3 coords)
        {
            var matchingLayer = FindMatchingLayerByCoordinate(coords);
            if (matchingLayer == null)
            {
                return;
            }

            SelectTopLevel(matchingLayer.Level);
        }

        private float NormalizedToActual(float normalized)
        {
            return Mathf.Lerp(ZoomMin, ZoomMax, normalized);
        }

        private float ActualToNormalized(float actual)
        {
            return Mathf.InverseLerp(ZoomMin, ZoomMax, actual);
        }
        
        public void ClampToMapBounds()
        {
            if (CurrentMapDef == null || _maskTransform == null) return;

            var mapSize = CurrentMapDef.Bounds.Max - CurrentMapDef.Bounds.Min;
            var rotatedSize = MathUtils.GetRotatedRectangle(mapSize, CoordinateRotation);
            var scaledMapSize = rotatedSize * ZoomCurrent;
            var maskSize = _maskTransform.rect.size;

            var boundsCenter = MathUtils.GetMidpoint(CurrentMapDef.Bounds.Min, CurrentMapDef.Bounds.Max);
            var rotatedCenter = MathUtils.GetRotatedVector2(boundsCenter, CoordinateRotation);
            var scaledCenter = rotatedCenter * ZoomCurrent;

            var paddingX = maskSize.x * 0.5f;
            var paddingY = maskSize.y * 0.5f;

            var halfMap = scaledMapSize * 0.5f;
            var halfMask = maskSize * 0.5f;

            var sizeDiff = halfMap - halfMask;

            var rangeX = sizeDiff.x + paddingX;
            var rangeY = sizeDiff.y + paddingY;

            const float epsilon = 0.05f;

            if (Mathf.Abs(rangeX) < epsilon)
                rangeX = 0f;

            if (Mathf.Abs(rangeY) < epsilon)
                rangeY = 0f;

            rangeX = Mathf.Max(0f, rangeX);
            rangeY = Mathf.Max(0f, rangeY);

            var maxX = rangeX;
            var maxY = rangeY;

            var clamped = new Vector2(
                Mathf.Clamp(RectTransform.anchoredPosition.x, -scaledCenter.x - maxX, -scaledCenter.x + maxX),
                Mathf.Clamp(RectTransform.anchoredPosition.y, -scaledCenter.y - maxY, -scaledCenter.y + maxY));

            if (clamped != RectTransform.anchoredPosition)
            {
                RectTransform.anchoredPosition = clamped;
                _immediateMapAnchor = clamped;
                MainMapPos = clamped;
            }
        }
        
        public void SetMinMaxZoom(RectTransform parentTransform)
        {
            // set zoom min and max based on size of map and size of mask
            var mapSize = RectTransform.sizeDelta;
            if (mapSize.x <= 0f || mapSize.y <= 0f)
            {
                return;
            }

            var parentReady = parentTransform != null && parentTransform.sizeDelta.x > 0f && parentTransform.sizeDelta.y > 0f;
            if (parentReady)
            {
                ZoomMin = Mathf.Min(parentTransform.sizeDelta.x / mapSize.x, parentTransform.sizeDelta.y / mapSize.y) / _zoomMinScaler;
                ZoomMax = _zoomMaxScaler * ZoomMin;
            }
            else if (ZoomMin <= 0f || ZoomMax <= 0f)
            {
                // the mask has no layout yet; a zero range would collapse the map to a zero scale
                ZoomMin = 1f / _zoomMaxScaler;
                ZoomMax = 1f;
                Plugin.Log.LogWarning("DynamicMaps: mask is not laid out yet, using a fallback zoom range");
            }

            // this will set everything up for initial zoom - mini comes from the settings on load, main needs to be minimum so the user can change it
            ZoomMain = ZoomMin;
            ZoomMini = NormalizedToActual(Settings.ZoomMiniMap.Value);
            
            ApplyZoom(ZoomCurrent, 0f);

            // shift map to center it
            // FIXME: this doesn't center in the parent
            RectTransform.anchoredPosition = Vector2.zero;

            var midpoint = MathUtils.GetMidpoint(CurrentMapDef.Bounds.Min, CurrentMapDef.Bounds.Max);
            ShiftMapToCoordinate(midpoint, 0, false);
        }

        public void SetMapZoom(float zoomNew, float tweenTime, bool updateMainZoom = true, bool updateMiniZoom = false)
        {
            zoomNew = Mathf.Clamp(zoomNew, ZoomMin, ZoomMax);

            if (updateMainZoom)
            {
                if (Mathf.Approximately(zoomNew, ZoomMain)) 
                    return;
                
                ZoomMain = zoomNew;
                Settings.SetValueSilently(Settings.ZoomMainMap, ActualToNormalized(zoomNew));
            }

            if (updateMiniZoom)
            {
                if (Mathf.Approximately(zoomNew, ZoomMini)) 
                    return;
                
                ZoomMini = zoomNew;
                Settings.SetValueSilently(Settings.ZoomMiniMap, ActualToNormalized(zoomNew));
            }

            ApplyZoom(ZoomCurrent, tweenTime);
        }
        
        public void ApplyMainMapZoom()
        {
            ApplyZoom(ZoomMain, 0f);
        }
        
        public void ApplyMiniMapZoom()
        {
            ApplyZoom(ZoomMini, 0f);
        }

        /// <summary>
        /// Switch the view into the mini-map frame: the zoom range belongs to that frame, not to the
        /// full-screen mask the map was loaded with.
        /// </summary>
        public void EnterMiniMapMode(RectTransform miniMask)
        {
            if (miniMask == null)
            {
                return;
            }

            // The peek frame is often still 0x0 on the frame it gets created. Computing limits from it
            // yields ZoomMin = 0, and ApplyZoom then clamps the whole map to a zero scale - the map
            // disappears while the markers (which counter-scale by 1/zoom) stay visible. Wait a frame.
            if (miniMask.sizeDelta.x <= 0f || miniMask.sizeDelta.y <= 0f)
            {
                _pendingMiniMask = miniMask;
                return;
            }

            if (!_miniLimitsActive && ZoomMin > 0f && ZoomMax > 0f)
            {
                _mainZoomMin = ZoomMin;
                _mainZoomMax = ZoomMax;
                _miniLimitsActive = true;
            }

            _miniMaskTransform = miniMask;
            _pendingMiniMask = null;
            ApplyMiniMapLimits(miniMask);

            IsMiniMapActive = true;
            ApplyZoom(ZoomMini, 0f);
        }

        private void LateUpdate()
        {
            if (_pendingMiniMask is null)
            {
                return;
            }

            if (_pendingMiniMask.sizeDelta.x <= 0f || _pendingMiniMask.sizeDelta.y <= 0f)
            {
                return;
            }

            var mask = _pendingMiniMask;
            _pendingMiniMask = null;
            EnterMiniMapMode(mask);
        }

        public void ExitMiniMapMode()
        {
            IsMiniMapActive = false;
            _pendingMiniMask = null;

            if (_miniLimitsActive)
            {
                _miniLimitsActive = false;

                if (_mainZoomMin > 0f && _mainZoomMax > 0f)
                {
                    ZoomMin = _mainZoomMin;
                    ZoomMax = _mainZoomMax;
                }
                else
                {
                    // the saved limits were captured while the mini frame had no size; rebuild them
                    SetMinMaxZoom(_maskTransform);
                }
            }

            if (ZoomMin <= 0f || ZoomMax <= 0f)
            {
                SetMinMaxZoom(_maskTransform);
            }

            ZoomMain = Mathf.Clamp(ZoomMain <= 0f ? ZoomMin : ZoomMain, ZoomMin, ZoomMax);

            ApplyZoom(ZoomMain, 0f);
        }

        /// <summary>
        /// Drops the mini-map ranges without touching the view - used at raid end, when the map is about
        /// to be torn down and applying a zoom would touch destroyed objects.
        /// </summary>
        public void ResetMiniMapLimits()
        {
            IsMiniMapActive = false;
            _pendingMiniMask = null;

            if (!_miniLimitsActive)
            {
                return;
            }

            _miniLimitsActive = false;

            // no zoom application here: this runs at raid end, when the view is already being torn down
            if (_mainZoomMin > 0f && _mainZoomMax > 0f)
            {
                ZoomMin = _mainZoomMin;
                ZoomMax = _mainZoomMax;
            }

            ZoomMain = Mathf.Clamp(ZoomMain <= 0f ? ZoomMin : ZoomMain, ZoomMin, ZoomMax);
        }

        private void ApplyMiniMapLimits(RectTransform miniMask)
        {
            var mapSize = RectTransform.sizeDelta;
            if (miniMask == null || mapSize.x <= 0f || mapSize.y <= 0f)
            {
                return;
            }

            // a frame that is not laid out yet reports 0x0, and 0 is a destructive answer here
            if (miniMask.sizeDelta.x <= 0f || miniMask.sizeDelta.y <= 0f)
            {
                return;
            }

            ZoomMin = Mathf.Min(miniMask.sizeDelta.x / mapSize.x, miniMask.sizeDelta.y / mapSize.y) / _zoomMinScaler;
            ZoomMax = _zoomMaxScaler * ZoomMin;
            ZoomMini = NormalizedToActual(Settings.ZoomMiniMap.Value);
        }
        
        private void ApplyZoom(float zoom, float tweenTime)
        {
            // never let a degenerate range collapse the map: a zero scale is invisible and the markers,
            // which counter-scale by 1/zoom, keep floating on an empty screen
            if (ZoomMin <= 0f || ZoomMax <= 0f)
            {
                Plugin.Log.LogWarning($"DynamicMaps: skipped zoom {zoom:F3}, limits are [{ZoomMin:F3}, {ZoomMax:F3}]");
                return;
            }

            zoom = Mathf.Clamp(zoom, ZoomMin, ZoomMax);
    
            RectTransform.DOScale(zoom * Vector3.one, tweenTime);

            foreach (var marker in _markers)
                marker.GetRectTransform().DOScale(1 / zoom * Vector3.one, tweenTime);
            foreach (var label in _labels)
                label.GetRectTransform().DOScale(1 / zoom * Vector3.one, tweenTime);
        }
        
        private void HandleZoomMainChanged(float normalized)
        {
            var actual = NormalizedToActual(normalized);
            ZoomMain = actual;

            if (!IsMiniMapActive)
            {
                ApplyZoom(actual, 0);
            }
        }

        private void HandleZoomMiniChanged(float normalized)
        {
            var actual = NormalizedToActual(normalized);
            ZoomMini = actual;
            
            if (IsMiniMapActive)
            {
                ApplyZoom(actual, 0);
            }
        }

        public void IncrementalZoomInto(float zoomDelta, Vector2 rectPoint, float zoomTweenTime)
        {
            CancelPositionTween();
            
            var zoomNew = Mathf.Clamp(ZoomMain + zoomDelta, ZoomMin, ZoomMax);
            var actualDelta = zoomNew - ZoomMain;
            var rotatedPoint = MathUtils.GetRotatedVector2(rectPoint, CoordinateRotation);

            // have to shift first, so that the tween is started in the shift first
            ShiftMap(-rotatedPoint * actualDelta, zoomTweenTime, false);
            SetMapZoom(zoomNew, zoomTweenTime);
        }
        
        public void IncrementalZoomIntoMiniMap(float zoomDelta, Vector2 rectPoint, float zoomTweenTime)
        {
            CancelPositionTween();
            
            var zoomNew = Mathf.Clamp(ZoomMini + zoomDelta, ZoomMin, ZoomMax);
            var actualDelta = zoomNew - ZoomMini;
            var rotatedPoint = MathUtils.GetRotatedVector2(rectPoint, CoordinateRotation);

            // have to shift first, so that the tween is started in the shift first
            ShiftMap(-rotatedPoint * actualDelta, zoomTweenTime, true);
            SetMapZoom(zoomNew, zoomTweenTime, false, true);
        }
        
        public void CancelPositionTween()
        {
            DOTween.Kill(RectTransform, true);
            _immediateMapAnchor = RectTransform.anchoredPosition;
        }

        public void ShiftMap(Vector2 shift, float tweenTime, bool isMini)
        {
            if (shift == Vector2.zero)
            {
                return;
            }

            // check if tweening to update _immediateMapAnchor, since the scroll rect might have moved the anchor
            if (!DOTween.IsTweening(RectTransform, true) || tweenTime == 0)
            {
                _immediateMapAnchor = RectTransform.anchoredPosition;
            }

            _immediateMapAnchor += shift;

            if (!isMini)
            {
                MainMapPos = _immediateMapAnchor;
            }
            
            RectTransform.DOAnchorPos(_immediateMapAnchor, tweenTime);
        }

        public void SetMapPos(Vector2 pos, float tweenTime)
        {
            MainMapPos = pos;
            RectTransform.DOAnchorPos(pos, tweenTime);
        }
        
        public void ShiftMapToCoordinate(Vector2 coord, float tweenTime, bool isMini)
        {
            var rotatedCoord = MathUtils.GetRotatedVector2(coord, CoordinateRotation);
            var currentCenter = RectTransform.anchoredPosition / ZoomCurrent;
            ShiftMap((-rotatedCoord - currentCenter) * ZoomCurrent, tweenTime, isMini);
        }

        public void ShiftMapToPlayer(Vector2 coord, float tweenTime, bool isMini)
        {
            var rotatedCoord = MathUtils.GetRotatedVector2(coord, CoordinateRotation);
            var currentCenter = RectTransform.anchoredPosition / ZoomMain;
            ShiftMap((-rotatedCoord - currentCenter) * ZoomMain, tweenTime, isMini);
        }

        public void ScaledShiftMap(Vector2 shiftIncrements, float incrementScale, bool isMini)
        {
            var smallestDimension = Mathf.Min(CurrentMapDef.Bounds.Max.x - CurrentMapDef.Bounds.Min.x,
                                              CurrentMapDef.Bounds.Max.y - CurrentMapDef.Bounds.Min.y);
            
            var incrementSize = smallestDimension * ZoomCurrent * incrementScale;
            ShiftMap(shiftIncrements * incrementSize, 0, isMini);
        }

        private MapLayer FindMatchingLayerByCoordinate(Vector3 coordinate)
        {
            // if multiple matching, use the one with the lowest bound volume
            // this might be expensive to compute with lots of layers and bounds
            return _layers.Where(l => l.IsCoordinateInLayer(coordinate))
                          .OrderBy(l => l.GetMatchingBoundVolume(coordinate))
                          .FirstOrDefault();
        }

        private void UpdateLayerBound(ILayerBound bound)
        {
            var layer = FindMatchingLayerByCoordinate(bound.Position);
            
            if (layer is null) return;
            
            bound.HandleNewLayerStatus(layer.Status);
        }

        private void UpdateLayerStatus()
        {
            var theBound = _markers.Cast<ILayerBound>().Concat(_labels);
            foreach (var bound in theBound)
            {
                UpdateLayerBound(bound);
            }
        }
    }
}
