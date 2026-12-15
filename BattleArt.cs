using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SilverpineRpgCombat;

// Map sprites can have large transparent margins around their directional frames.
internal sealed class BattleArt
{
    private readonly Dictionary<Sprite, Sprite> trimmed = new();
    private readonly List<Texture2D> textures = new();
    internal Sprite Get(Sprite source)
    {
        if (!source || !source.texture) return null;
        if (trimmed.TryGetValue(source, out var cached)) return cached;
        Sprite result = source;
        if (!source.packed || source.packingMode == SpritePackingMode.Rectangle && source.packingRotation == SpritePackingRotation.None)
        {
            Rect rect = source.textureRect;
            float scale = Math.Min(1, 256f / Math.Max(1, Math.Max(rect.width, rect.height)));
            int w = Math.Max(1, Mathf.RoundToInt(rect.width * scale)), h = Math.Max(1, Mathf.RoundToInt(rect.height * scale));
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                var src = source.texture;
                Graphics.Blit(src, rt, new Vector2(rect.width / src.width, rect.height / src.height), new Vector2(rect.x / src.width, rect.y / src.height));
                RenderTexture.active = rt;
                var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                textures.Add(texture);
                texture.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                var pixels = texture.GetRawTextureData<Color32>();
                int left = w, right = -1, bottom = h, top = -1;
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    if (pixels[y * w + x].a < 20) continue;
                    left = Math.Min(x, left); right = Math.Max(x, right); bottom = Math.Min(y, bottom); top = Math.Max(y, top);
                }
                if (right >= left && top >= bottom)
                {
                    texture.Apply(false, true);
                    result = Sprite.Create(texture, new Rect(left, bottom, right - left + 1, top - bottom + 1), new Vector2(.5f, 0), 32, 0, SpriteMeshType.FullRect);
                }
                else { textures.RemoveAt(textures.Count - 1); Object.Destroy(texture); }
            }
            catch (UnityException ex) { Plugin.Log.LogWarning("Using the original battle sprite for " + source.name + ". " + ex.Message); }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); }
        }
        trimmed[source] = result; return result;
    }
    internal void Clear()
    {
        foreach (var pair in trimmed) if (pair.Value && pair.Value != pair.Key) Object.Destroy(pair.Value);
        foreach (var texture in textures) if (texture) Object.Destroy(texture);
        trimmed.Clear(); textures.Clear();
    }
}
