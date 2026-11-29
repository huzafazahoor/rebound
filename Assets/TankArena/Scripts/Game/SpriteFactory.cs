using UnityEngine;

namespace TankArena.Game
{
    /// <summary>Small sprites drawn in code (dots, rings, pixels) so the game needs no extra art files.</summary>
    public static class SpriteFactory
    {
        private static Sprite _dot, _ring, _pixel;

        /// <summary>A soft-edged white disc, 1 unit across.</summary>
        public static Sprite Dot => _dot ??= Make(64, (d, r) => Mathf.Clamp01((r - d) * 1.5f), "Dot");

        /// <summary>A white ring, 1 unit across.</summary>
        public static Sprite Ring => _ring ??= Make(96, (d, r) =>
        {
            float inner = r * 0.78f;
            return Mathf.Clamp01((r - d) * 1.5f) * Mathf.Clamp01((d - inner) * 1.5f);
        }, "Ring");

        /// <summary>A 1x1 white square, 1 unit across, for lines and bars.</summary>
        public static Sprite Pixel
        {
            get
            {
                if (_pixel != null) return _pixel;
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, name = "Pixel" };
                var px = new Color32[16];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px);
                tex.Apply(false, true);
                _pixel = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
                _pixel.name = "Pixel";
                return _pixel;
            }
        }

        private static Sprite Make(int size, System.Func<float, float, float> alpha, string name)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, name = name };
            var px = new Color32[size * size];
            float r = size * 0.5f - 1f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(255f * alpha(d, r)));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.name = name;
            return sprite;
        }

        public static SpriteRenderer NewRenderer(string name, Transform parent, Sprite sprite, int order, Color? color = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            if (color.HasValue) sr.color = color.Value;
            return sr;
        }
    }
}
