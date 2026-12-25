using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceModders.UiKit.Native;

/// <summary>
/// The drawn part of an icon sprite (pixels with alpha above ~10 %), as a rect in 0..1 of the sprite's rect. The game's top-bar icons leave a margin
/// around their drawing while most mod pictures (resources, the host crown) fill theirs, so the same icon box made mod icons look bigger and
/// off-centre; the top bar sizes the drawing instead. Measured once per sprite: directly from a readable texture, else through a small GPU copy
/// (the game's atlases are not readable). An empty rect when it cannot be measured (the caller keeps its plain fit).
/// </summary>
internal static class IconMeasure {
    private static readonly Dictionary<IntPtr, Rect> Measured = new();

    public static Rect VisibleRect(Sprite? sprite) {
        if (sprite == null) return default;
        if (Measured.TryGetValue(sprite.Pointer, out var cached)) return cached;
        Rect result = default;
        try { result = Measure(sprite); }
        catch (Exception e) { UiLog.Once("icon-measure:" + sprite.name, "icon size measure failed for " + sprite.name + ": " + e.Message); }
        Measured[sprite.Pointer] = result;
        return result;
    }

    private static Rect Measure(Sprite sprite) {
        var tex = sprite.texture;
        if (tex == null) return default;
        Rect tr = sprite.textureRect;
        int w = Mathf.Max(1, Mathf.RoundToInt(tr.width)), h = Mathf.Max(1, Mathf.RoundToInt(tr.height));
        Color32[] pixels;
        if (tex.isReadable) {
            var raw = tex.GetPixels(Mathf.RoundToInt(tr.x), Mathf.RoundToInt(tr.y), w, h);
            pixels = new Color32[raw.Length];
            for (int i = 0; i < raw.Length; i++) pixels[i] = raw[i];
        }
        else {
            float scale = Mathf.Min(1f, 256f / Mathf.Max(w, h));
            w = Mathf.Max(1, Mathf.RoundToInt(w * scale));
            h = Mathf.Max(1, Mathf.RoundToInt(h * scale));
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var previous = RenderTexture.active;
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            try {
                Graphics.Blit(tex, rt, new Vector2(tr.width / tex.width, tr.height / tex.height), new Vector2(tr.x / tex.width, tr.y / tex.height));
                RenderTexture.active = rt;
                read.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                read.Apply(false);
                var raw = read.GetPixels32();
                pixels = new Color32[raw.Length];
                for (int i = 0; i < raw.Length; i++) pixels[i] = raw[i];
            }
            finally {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(read);
            }
        }

        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) {
                if (pixels[y * w + x].a <= 25) continue;
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
                if (y < y0) y0 = y;
                if (y > y1) y1 = y;
            }
        if (x1 < 0) return default;

        // texture rect -> sprite rect (a tightly packed sprite's texture rect sits inside its rect, offset by the trimmed margin)
        Vector2 offset = sprite.textureRectOffset, size = sprite.rect.size;
        if (size.x < 1f || size.y < 1f) return default;
        float sx = tr.width / w, sy = tr.height / h;
        return Rect.MinMaxRect((offset.x + x0 * sx) / size.x, (offset.y + y0 * sy) / size.y,
                               (offset.x + (x1 + 1) * sx) / size.x, (offset.y + (y1 + 1) * sy) / size.y);
    }
}
