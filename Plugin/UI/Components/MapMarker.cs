using System;
using System.Collections.Generic;
using DynamicMaps.Data;
using DynamicMaps.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DynamicMaps.UI.Components
{
    public class MapMarker : MonoBehaviour, ILayerBound, IPointerEnterHandler, IPointerExitHandler
    {
        public MapMarker() { }
        public MapMarker(System.IntPtr ptr) : base(ptr) { }

        // TODO: this seems... not great?
        private static readonly HashSet<string> _missingSpriteLogged = new();

        public static Dictionary<string, Dictionary<LayerStatus, float>> CategoryImageAlphaLayerStatus { get; protected set; }
            = new Dictionary<string, Dictionary<LayerStatus, float>>
            {
                {"Extract", new Dictionary<LayerStatus, float> {
                    {LayerStatus.Hidden, 0.50f},
                    {LayerStatus.Underneath, 0.75f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
                {"Secret", new Dictionary<LayerStatus, float> {
                    {LayerStatus.Hidden, 0.50f},
                    {LayerStatus.Underneath, 0.75f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
                {"Transit", new Dictionary<LayerStatus, float> {
                    {LayerStatus.Hidden, 0.50f},
                    {LayerStatus.Underneath, 0.75f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
                {"Quest", new Dictionary<LayerStatus, float> {
                    {LayerStatus.Hidden, 0.50f},
                    {LayerStatus.Underneath, 0.75f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
                {"Airdrop", new Dictionary<LayerStatus, float> {
                    {LayerStatus.Hidden, 0.50f},
                    {LayerStatus.Underneath, 0.75f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
                {"Loot", new Dictionary<LayerStatus, float> {
                    // the icon stays readable next to the level indicator (^ / v)
                    {LayerStatus.Hidden, 0.80f},
                    {LayerStatus.Underneath, 0.80f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
            };
        public static Dictionary<string, Dictionary<LayerStatus, float>> CategoryLabelAlphaLayerStatus { get; protected set; }
            = new Dictionary<string, Dictionary<LayerStatus, float>>
            {
                {"Extract", new Dictionary<LayerStatus, float> {
                    {LayerStatus.Hidden, 0.0f},
                    {LayerStatus.Underneath, 0.0f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
                {"Secret", new Dictionary<LayerStatus, float> {
                    {LayerStatus.Hidden, 0.0f},
                    {LayerStatus.Underneath, 0.0f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
                {"Transit", new Dictionary<LayerStatus, float> {
                    {LayerStatus.Hidden, 0.0f},
                    {LayerStatus.Underneath, 0.0f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
                {"Quest", new Dictionary<LayerStatus, float> {
                    {LayerStatus.Hidden, 0.0f},
                    {LayerStatus.Underneath, 0.0f},
                    {LayerStatus.OnTop, 1.0f},
                    {LayerStatus.FullReveal, 1.0f},
                }},
            };

        private static Vector2 _labelSizeMultiplier = new Vector2(2.5f, 2f);
        private static float _markerMinFontSize = 9f;
        private static float _markerMaxFontSize = 13f;

        public event Action<ILayerBound> OnPositionChanged;

        private const string _lootCategory = "Loot";
        private const string _aboveLevelIndicator = "^";         // loot is above the shown level
        private const string _belowLevelIndicator = "v";         // loot is below the shown level
        private const float _levelIndicatorOffset = 22f;         // distance from the icon, in marker units

        public string Text { get; protected set; }
        private TextMeshProUGUI _levelIndicator;
        private RectTransform _levelArrowRect;
        private Image _levelArrowImage;
        public string Category { get; protected set; }
        public MapView ContainingMapView { get; set; }

        public Image Image { get; protected set; }
        public TextMeshProUGUI Label { get; protected set; }
        public RectTransform RectTransform => gameObject.transform as RectTransform;

        public string AssociatedItemId { get; protected set; } = "";
        public bool IsDynamic { get; protected set; } = false;
        public bool ShowInRaid { get; protected set; } = true;

        private Vector3 _position;
        public Vector3 Position
        {
            get
            {
                return _position;
            }

            set
            {
                Move(value);
            }
        }

        private float _rotation = 0f;
        public float Rotation
        {
            get
            {
                return _rotation;
            }

            set
            {
                SetRotation(value);
            }
        }

        private Color _color = Color.white;
        public Color Color
        {
            get
            {
                return _color;
            }

            set
            {
                _color = value;
                Image.color = value;
                Label.color = value;
            }
        }

        private Vector2 _size = new Vector2(30f, 30f);
        public Vector2 Size
        {
            get
            {
                return _size;
            }

            set
            {
                _size = value;
                RectTransform.sizeDelta = _size;
                Image.GetRectTransform().sizeDelta = _size;
                Label.GetRectTransform().sizeDelta = _size * _labelSizeMultiplier;
            }
        }

        public Dictionary<LayerStatus, float> ImageAlphaLayerStatus { get; protected set; } = new Dictionary<LayerStatus, float>
            {
                {LayerStatus.Hidden, 0.25f},
                {LayerStatus.Underneath, 0.25f},
                {LayerStatus.OnTop, 1f},
                {LayerStatus.FullReveal, 1f},
            };
        public Dictionary<LayerStatus, float> LabelAlphaLayerStatus { get; protected set; } = new Dictionary<LayerStatus, float>
            {
                {LayerStatus.Hidden, 0.0f},
                {LayerStatus.Underneath, 0.0f},
                {LayerStatus.OnTop, 0.0f},
                {LayerStatus.FullReveal, 1f},
            };

        private float _initialRotation;
        private bool _hasSetOutline = false;
        private bool _isInFullReveal = false;

        public static MapMarker Create(GameObject parent, MapMarkerDef def, Vector2 size, float degreesRotation, float scale)
        {
            var mapMarker = Create<MapMarker>(parent, def.Text, def.Category, def.ImagePath, def.Color, def.Position, size,
                                              def.Pivot, degreesRotation, scale, def.ShowInRaid, def.Sprite);
            mapMarker.AssociatedItemId = def.AssociatedItemId;

            return mapMarker;
        }

        public static T Create<T>(GameObject parent, string text, string category, string imageRelativePath, Color color,
                                  Vector3 position, Vector2 size, Vector2 pivot, float degreesRotation, float scale,
                                  bool showInRaid = true, Sprite sprite = null)
                            where T : MapMarker
        {
            var go = UIUtils.CreateUIGameObject(parent, $"MapMarker {text}");

            // this is to receive mouse events
            var fakeImage = go.AddComponent<Image>();
            fakeImage.color = Color.clear;
            fakeImage.raycastTarget = true;

            var rectTransform = go.GetRectTransform();
            rectTransform.anchoredPosition = position;
            rectTransform.sizeDelta = size;
            rectTransform.localScale = scale * Vector2.one;
            rectTransform.localRotation = Quaternion.Euler(0, 0, degreesRotation);
            rectTransform.pivot = pivot;

            var marker = go.AddComponent<T>();
            marker.Text = text;
            marker.Category = category;
            marker.Position = position;
            marker._initialRotation = degreesRotation;
            marker.ShowInRaid = showInRaid;

            // image
            var imageGO = UIUtils.CreateUIGameObject(go, "image");
            imageGO.AddComponent<CanvasRenderer>();
            imageGO.GetRectTransform().sizeDelta = size;
            imageGO.GetRectTransform().pivot = new Vector2(0.5f, 0.5f);
            marker.Image = imageGO.AddComponent<Image>();
            marker.Image.raycastTarget = false;
            if (sprite is null && !string.IsNullOrEmpty(imageRelativePath))
            {
                sprite = TextureUtils.GetOrLoadCachedSprite(imageRelativePath);
            }

            if (sprite is null)
            {
                // without an icon the marker is drawn as a plain coloured quad
                var missingKey = $"{category}|{imageRelativePath}";
                if (_missingSpriteLogged.Add(missingKey))
                {
                    Plugin.Log.LogWarning($"MapMarker: no sprite for category '{category}' (image '{imageRelativePath}'), drawing a plain quad");
                }
            }

            marker.Image.sprite = sprite;
            marker.Image.type = Image.Type.Simple;

            // var outline = imageGO.AddComponent<Outline>();
            // outline.effectColor = Color.black;
            // outline.effectDistance = Vector2.one;

            // label
            var labelGO = UIUtils.CreateUIGameObject(go, "label");
            labelGO.AddComponent<CanvasRenderer>();
            labelGO.GetRectTransform().anchorMin = new Vector2(0.5f, 0f);
            labelGO.GetRectTransform().anchorMax = new Vector2(0.5f, 0f);
            labelGO.GetRectTransform().pivot = new Vector2(0.5f, 1f);
            labelGO.GetRectTransform().sizeDelta = size * _labelSizeMultiplier;
            marker.Label = labelGO.AddComponent<TextMeshProUGUI>();
            marker.Label.alignment = TextAlignmentOptions.Top;
            marker.Label.enableWordWrapping = true;
            marker.Label.enableAutoSizing = true;
            marker.Label.fontSizeMin = _markerMinFontSize;
            marker.Label.fontSizeMax = _markerMaxFontSize;
            marker.Label.text = marker.Text;

            marker._hasSetOutline = UIUtils.TrySetTMPOutline(marker.Label);

            marker.Color = color;
            marker._size = size;

            marker.Label.gameObject.SetActive(false);

            return marker;
        }

        /// <summary>
        /// Small "^" / "v" above (or below) the icon, shown when the item lies on another level.
        /// It is created lazily so that markers never on another level do not pay for it.
        /// </summary>
        private void ShowLevelIndicator(bool above)
        {
            if (_levelIndicator == null)
            {
                var indicatorGO = UIUtils.CreateUIGameObject(gameObject, "levelIndicator");
                indicatorGO.AddComponent<CanvasRenderer>();

                var rect = indicatorGO.GetRectTransform();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(24f, 24f);

                // The arrow is a child so the text and the sprite do not share one CanvasRenderer.
                var arrowGO = UIUtils.CreateUIGameObject(indicatorGO, "arrow");
                arrowGO.AddComponent<CanvasRenderer>();
                _levelArrowRect = arrowGO.GetRectTransform();
                _levelArrowRect.anchorMin = new Vector2(0.5f, 0.5f);
                _levelArrowRect.anchorMax = new Vector2(0.5f, 0.5f);
                _levelArrowRect.pivot = new Vector2(0.5f, 0.5f);
                _levelArrowRect.sizeDelta = new Vector2(20f, 20f);
                _levelArrowRect.anchoredPosition = Vector2.zero;
                _levelArrowImage = arrowGO.AddComponent<Image>();
                _levelArrowImage.raycastTarget = false;

                _levelIndicator = indicatorGO.AddComponent<TextMeshProUGUI>();
                _levelIndicator.alignment = TextAlignmentOptions.Center;
                _levelIndicator.enableAutoSizing = false;
                _levelIndicator.fontSize = 22f;
                _levelIndicator.raycastTarget = false;
                _levelIndicator.text = "v";

                TrySetOutlineAndResize();
                UIUtils.TrySetTMPOutline(_levelIndicator);
            }

            // Scales with the marker: 30 px icon -> 19 px gap, 20 px icon -> 12 px. Both sprites carry
            // transparent margins (the chevron fills 76 of 128 px), so the visible gap is a couple of pixels.
            float indicatorOffset = _size.y * 0.62f;
            _levelIndicator.GetRectTransform().anchoredPosition = new Vector2(0f, above ? indicatorOffset : -indicatorOffset);
            _levelArrowRect.sizeDelta = new Vector2(_size.y * 0.62f, _size.y * 0.62f);

            Sprite arrow = LevelArrowSprite();
            if (arrow != null)
            {
                _levelArrowImage.sprite = arrow;
                _levelArrowImage.enabled = true;
                // the arrow is a white silhouette, so it takes the marker colour like the icon does
                _levelArrowImage.color = new Color(Color.r, Color.g, Color.b, 0.95f);
                _levelArrowRect.localRotation = above ? Quaternion.identity : Quaternion.Euler(0f, 0f, 180f);
                _levelIndicator.text = string.Empty;
            }
            else
            {
                _levelArrowImage.enabled = false;
                _levelArrowRect.localRotation = Quaternion.identity;
                _levelIndicator.text = above ? _aboveLevelIndicator : _belowLevelIndicator;
                _levelIndicator.color = new Color(Color.r, Color.g, Color.b, 0.95f);
            }

            _levelIndicator.gameObject.SetActive(true);
        }

        private static Sprite _levelArrowSprite;
        private static bool _levelArrowProbed;

        private static Sprite LevelArrowSprite()
        {
            if (!_levelArrowProbed)
            {
                _levelArrowProbed = true;
                _levelArrowSprite = TextureUtils.TryGetOrLoadCachedSprite("Markers/level_arrow.png");
                // older layouts kept it under Custom; keep reading that so existing installs still work
                _levelArrowSprite ??= TextureUtils.TryGetOrLoadCachedSprite("Markers/Custom/level_arrow.png");
            }

            return _levelArrowSprite;
        }

        protected virtual void OnEnable()
        {
            TrySetOutlineAndResize();
        }

        protected virtual void OnDestroy()
        {
            OnPositionChanged = null;
        }

        public void Move(Vector3 newPosition, bool callback = true)
        {
            RectTransform.anchoredPosition = newPosition; // vector3 to vector2 discards z
            _position = newPosition;

            if (callback)
            {
                OnPositionChanged?.Invoke(this);
            }
        }

        public void SetRotation(float degreesRotation)
        {
            _rotation = degreesRotation;
            Image.gameObject.GetRectTransform().localRotation = Quaternion.Euler(0, 0, degreesRotation - _initialRotation);
        }

        public void MoveAndRotate(Vector3 newPosition, float rotation, bool callback = true)
        {
            Move(newPosition, callback);
            SetRotation(rotation);
        }

        public void HandleNewLayerStatus(LayerStatus status)
        {
            if (!ShowInRaid && GameUtils.IsInRaid())
            {
                gameObject.SetActive(false);
                return;
            }

            if (_isInFullReveal)
            {
                status = LayerStatus.FullReveal;
            }

            var imageAlpha = ImageAlphaLayerStatus[status];
            var labelAlpha = LabelAlphaLayerStatus[status];

            if (CategoryImageAlphaLayerStatus.ContainsKey(Category))
            {
                imageAlpha = CategoryImageAlphaLayerStatus[Category][status];
            }
            if (CategoryLabelAlphaLayerStatus.ContainsKey(Category))
            {
                labelAlpha = CategoryLabelAlphaLayerStatus[Category][status];
            }

            // Loot markers of another level get a small "above"/"below" indicator next to the icon,
            // so it is clear which floor to look at without switching levels. The icon and the name
            // stay untouched.
            if (Category == _lootCategory)
            {
                var above = status == LayerStatus.Hidden;
                var below = status == LayerStatus.Underneath;

                if (above || below)
                {
                    ShowLevelIndicator(above);
                }
                else if (_levelIndicator != null)
                {
                    _levelIndicator.gameObject.SetActive(false);
                }
            }

            Image.color = new Color(Image.color.r, Image.color.g, Image.color.b, imageAlpha);
            Label.color = new Color(Label.color.r, Label.color.g, Label.color.b, labelAlpha);

            Image.gameObject.SetActive(imageAlpha > 0f);
            Label.gameObject.SetActive(labelAlpha > 0f);
            gameObject.SetActive(labelAlpha > 0f || imageAlpha > 0f);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            TrySetOutlineAndResize();

            _isInFullReveal = true;
            transform.SetAsLastSibling();
            HandleNewLayerStatus(LayerStatus.FullReveal);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isInFullReveal = false;
            OnPositionChanged?.Invoke(this);
        }

        private void TrySetOutlineAndResize()
        {
            if (_hasSetOutline || Label == null)
            {
                return;
            }

            // try resetting text, since it seems like if outline fails, it doesn't size properly
            Label.enableAutoSizing = true;
            Label.enableWordWrapping = true;
            Label.fontSizeMin = _markerMinFontSize;
            Label.fontSizeMax = _markerMaxFontSize;
            Label.alignment = TextAlignmentOptions.Top;
            Label.text = $"{Label.text}";

            _hasSetOutline = UIUtils.TrySetTMPOutline(Label);
        }
    }
}
