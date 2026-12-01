using UnityEngine;
using UnityEngine.UI;

namespace DynamicMaps.Utils;

// Port diagnostics for SPT 5: the map screen can open and still show nothing, so the exact UI state
// is dumped into the log.
public static class RenderDiagnostics
{
    public static string State(GameObject go)
    {
        if (go == null)
        {
            return "<null>";
        }

        return $"activeInHierarchy={go.activeInHierarchy} activeSelf={go.activeSelf} layer={go.layer}";
    }

    public static string RectState(RectTransform rectTransform)
    {
        if (rectTransform == null)
        {
            return "<null>";
        }

        var world = rectTransform.position;
        var scale = rectTransform.lossyScale;

        return $"anchoredPos={rectTransform.anchoredPosition} size={rectTransform.rect.size} localScale={rectTransform.localScale} lossyScale={scale} worldPos=({world.x:F0},{world.y:F0},{world.z:F0})";
    }

    public static string ImageState(Image image)
    {
        if (image == null)
        {
            return "<null>";
        }

        var sprite = image.sprite;
        var texture = sprite != null ? sprite.texture : null;
        var spriteName = sprite != null ? sprite.name : "<null>";
        var textureSize = texture != null ? $"{texture.width}x{texture.height}" : "<null>";

        return $"enabled={image.enabled} color={image.color} sprite={spriteName} texture={textureSize}";
    }

    public static string MaskState(Mask mask)
    {
        if (mask == null)
        {
            return "<null>";
        }

        return $"enabled={mask.enabled} showMaskGraphic={mask.showMaskGraphic}";
    }
}
