using BepInEx.Configuration;
using DynamicMaps.Config;
using DynamicMaps.Utils;
using UnityEngine;

namespace DynamicMaps.UI.Components
{
    internal class MapPeekComponent : MonoBehaviour
    {
        public MapPeekComponent(System.IntPtr ptr) : base(ptr) { }

        public ModdedMapScreen MapScreen { get; set; }
        public RectTransform MapScreenTrueParent { get; set; }

        public RectTransform RectTransform { get; private set; }
        public KeyboardShortcut PeekShortcut { get; set; }
        public KeyboardShortcut HideMinimapShortcut { get; set; }
        public bool HoldForPeek { get; set; }  // opposite is peek toggle
        public bool IsPeeking { get; private set; }
        private static bool IsMiniMapEnabled => Settings.MiniMapEnabled.Value;
        public bool ShowingMiniMap { get; private set; }
        public bool WasMiniMapActive { get; set; }
        private bool IsMiniMapHidden = false;
        
        internal static MapPeekComponent Create(GameObject parent)
        {
            var go = UIUtils.CreateUIGameObject(parent, "MapPeek");
            go.GetRectTransform().sizeDelta = parent.GetRectTransform().sizeDelta;

            var component = go.AddComponent<MapPeekComponent>();

            return component;
        }

        private void Awake()
        {
            RectTransform = gameObject.GetRectTransform();
        }

        private void Update()
        {
            // the peek/mini-map belongs to raids only: ShouldShowMapInRaid() is also true out of
            // raid, which made the map show up in the hideout
            if (!GameUtils.IsInRaid() || !GameUtils.ShouldShowMapInRaid())
            {
                if (ShowingMiniMap)
                {
                    EndMiniMap();
                }

                if (IsPeeking)
                {
                    EndPeek();
                }

                return;
            }
            
            HandleMinimapState();
            HandlePeekState();
        }

        private void HandleMinimapState()
        {
            if (!IsMiniMapEnabled)
            {
                if (ShowingMiniMap)
                {
                    EndMiniMap();
                    WasMiniMapActive = false;
                }
                
                return;
            }
            
            if (HideMinimapShortcut.BetterIsDown())
            {
                IsMiniMapHidden = !IsMiniMapHidden;
                
                if (!IsMiniMapHidden && !ShowingMiniMap)
                {
                    BeginMiniMap(false);
                }
                else
                {
                    EndMiniMap();
                }

                return;
            }

            if (IsMiniMapHidden) return;
            
            if (!IsPeeking && !MapScreen.IsShowingMapScreen)
            {
                BeginMiniMap();
            }
            else
            {
                EndMiniMap();
            }
        }

        private void HandlePeekState()
        {
            if (HoldForPeek && PeekShortcut.BetterIsPressed() != IsPeeking)
            {
                // hold for peek
                if (PeekShortcut.BetterIsPressed())
                {
                    WasMiniMapActive = ShowingMiniMap;
                    MapScreen.SaveMainMapPos();
                    EndMiniMap();
                    BeginPeek(WasMiniMapActive && !IsMiniMapHidden);
                }
                else
                {
                    EndPeek();
                }
            }
            else if (!HoldForPeek && PeekShortcut.BetterIsDown())
            {
                // toggle peek
                if (!IsPeeking)
                {
                    WasMiniMapActive = ShowingMiniMap;
                    MapScreen.SaveMainMapPos();
                    EndMiniMap();
                    BeginPeek(WasMiniMapActive);
                }
                else
                {
                    EndPeek();
                }
            }
        }
        
        private void BeginPeek(bool playAnimation = true)
        {
            if (IsPeeking) return;
            
            // just in case something else is attached and tries to be in front
            transform.SetAsLastSibling();

            IsPeeking = true;
            
            // attach map screen to peek mask
            MapScreen.UseOverlayCanvasSorting();
            MapScreen.transform.SetParent(RectTransform);
            MapScreen.Show(playAnimation);
            MapScreen.DumpRenderState("peek");
        }

        internal void EndPeek()
        {
            if (!IsPeeking) return;

            IsPeeking = false;
            
            // un-attach map screen and re-attach to true parent
            MapScreen.Hide();
            MapScreen.transform.SetParent(MapScreenTrueParent);

            if (WasMiniMapActive)
            {
                BeginMiniMap();
            }
        }
    
        internal void BeginMiniMap(bool playAnimation = true)
        {
            if (ShowingMiniMap) return;
            
            ShowingMiniMap = true;
            
            // just in case something else is attached and tries to be in front
            transform.SetAsLastSibling();
            
            MapScreen.UseOverlayCanvasSorting();
            MapScreen.transform.SetParent(RectTransform);
            MapScreen.Show(playAnimation);

            // Only now the map view is active and laid out: entering the mini mode earlier left a
            // deferred request that could never be retried while the view was inactive, so the first
            // peek of a raid kept the full-screen zoom and drew a dark square. Applying the limits
            // after Show() also overrides the main-map zoom the freshly loaded map just applied.
            MapScreen.MapView.EnterMiniMapMode(RectTransform);
            
            MapScreen.DumpRenderState("mini-map");
        }

        internal void EndMiniMap()
        {
            if (!ShowingMiniMap) return;
            
            ShowingMiniMap = false;
            MapScreen.MapView.ExitMiniMapMode();
            
            MapScreen.Hide();
            MapScreen.transform.SetParent(MapScreenTrueParent);
        }
    }
}
