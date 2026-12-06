using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TankArena.Game.Ui
{
    /// <summary>
    /// Small helpers that compose uGUI objects from the Layer Lab pieces. All sizes are in canvas
    /// units on a 2560 x 1440 reference canvas (the pack's native resolution).
    /// </summary>
    public static class UiBuild
    {
        public static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent != null ? parent.gameObject.layer : 5;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            return r;
        }

        /// <summary>Anchors to one point of the parent (0-1 each axis), with the pivot on the same point by default.</summary>
        public static RectTransform At(this RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = pivot ?? anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        /// <summary>Stretches over the parent with the given insets.</summary>
        public static RectTransform Fill(this RectTransform r, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.offsetMin = new Vector2(left, bottom);
            r.offsetMax = new Vector2(-right, -top);
            return r;
        }

        /// <summary>
        /// An image. Sprites with 9-slice borders are drawn sliced; <paramref name="artScale"/> shrinks
        /// the borders with the element, so a 145-px-tall button drawn 110 tall keeps its shape.
        /// </summary>
        public static Image Img(Transform parent, Sprite sprite, Color? color = null, float artScale = 1f, string name = "Image")
        {
            var img = Node(name, parent).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color ?? Color.white;
            img.raycastTarget = false;
            if (sprite != null && sprite.border != Vector4.zero)
            {
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.05f, artScale);
            }
            else img.preserveAspect = true;
            return img;
        }

        public static TextMeshProUGUI MakeText(Transform parent, TMP_FontAsset font, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center, string name = "Text")
        {
            var t = Node(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            t.richText = true;
            return t;
        }

        /// <summary>A Layer Lab text button: sliced sprite, outlined label, optional icon on the left.</summary>
        public static Button MakeButton(Transform parent, UiKit kit, Sprite bg, string label, Action onClick, Vector2 size,
            float fontSize = 56f, Sprite icon = null, string name = "Button")
        {
            Image img = Img(parent, bg, null, size.y / 145f, name);
            img.raycastTarget = true;
            img.rectTransform.sizeDelta = size;
            var button = img.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = Tint();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null) button.onClick.AddListener(() => onClick());
            img.gameObject.AddComponent<PressFeedback>();

            // The label sits a little high, on the face of the button above its darker lip.
            float lip = size.y * 0.07f;
            if (icon != null)
            {
                float iconSize = size.y * 0.62f;
                Image ic = Img(img.transform, icon, null, 1f, "Icon");
                ic.rectTransform.At(new Vector2(0f, 0.5f), new Vector2(size.y * 0.32f, lip), new Vector2(iconSize, iconSize), new Vector2(0f, 0.5f));
                TextMeshProUGUI t = MakeText(img.transform, kit.Display, label, fontSize, Color.white, TextAlignmentOptions.Center, "Label");
                t.rectTransform.Fill(size.y * 0.32f + iconSize * 0.8f, 0, 12, 0);
                t.rectTransform.anchoredPosition += new Vector2(0, lip);
            }
            else if (!string.IsNullOrEmpty(label))
            {
                TextMeshProUGUI t = MakeText(img.transform, kit.Display, label, fontSize, Color.white, TextAlignmentOptions.Center, "Label");
                t.rectTransform.Fill(12, 0, 12, 0);
                t.rectTransform.anchoredPosition += new Vector2(0, lip);
            }
            return button;
        }

        /// <summary>A round or square button showing one icon (and optionally a caption underneath).</summary>
        public static Button MakeIconButton(Transform parent, Sprite bg, Sprite icon, Action onClick, Vector2 size, float iconScale = 0.5f,
            string name = "IconButton")
        {
            Image img = Img(parent, bg, null, size.y / Mathf.Max(1f, bg != null ? bg.rect.height : size.y), name);
            img.preserveAspect = false;
            img.raycastTarget = true;
            img.rectTransform.sizeDelta = size;
            var button = img.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            button.colors = Tint();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null) button.onClick.AddListener(() => onClick());
            img.gameObject.AddComponent<PressFeedback>();
            if (icon != null)
            {
                Image ic = Img(img.transform, icon, null, 1f, "Icon");
                float s = Mathf.Min(size.x, size.y) * iconScale;
                ic.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, size.y * 0.04f), new Vector2(s, s));
            }
            return button;
        }

        private static ColorBlock Tint() => new ColorBlock
        {
            normalColor = Color.white,
            highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f),
            pressedColor = new Color(0.82f, 0.82f, 0.86f, 1f),
            selectedColor = Color.white,
            disabledColor = new Color(0.55f, 0.55f, 0.6f, 0.7f),
            colorMultiplier = 1f,
            fadeDuration = 0.08f,
        };

        /// <summary>
        /// A Layer Lab style slider: navy track, coloured fill, white pill handle. Size is the whole
        /// control; the track is a little thinner than the handle.
        /// </summary>
        public static Slider MakeSlider(Transform parent, UiKit kit, Color fill, Vector2 size, float min, float max, bool whole,
            Action<float> onChange, string name = "Slider")
        {
            RectTransform root = Node(name, parent);
            root.sizeDelta = size;
            var slider = root.gameObject.AddComponent<Slider>();

            float trackH = size.y * 0.62f;
            Image track = Img(root, kit.SliderBg, null, trackH / 46f, "Track");
            track.rectTransform.anchorMin = new Vector2(0, 0.5f);
            track.rectTransform.anchorMax = new Vector2(1, 0.5f);
            track.rectTransform.sizeDelta = new Vector2(0, trackH);
            track.raycastTarget = true;   // the whole track is clickable

            RectTransform fillArea = Node("Fill Area", root);
            fillArea.anchorMin = new Vector2(0, 0.5f);
            fillArea.anchorMax = new Vector2(1, 0.5f);
            fillArea.sizeDelta = new Vector2(-10, trackH - 10);
            Image fillImg = Img(fillArea, kit.SliderFill, fill, (trackH - 10) / 67f, "Fill");
            fillImg.rectTransform.anchorMin = Vector2.zero;
            fillImg.rectTransform.anchorMax = new Vector2(0, 1);
            fillImg.rectTransform.sizeDelta = new Vector2(10, 0);

            RectTransform handleArea = Node("Handle Area", root);
            handleArea.Fill(size.y * 0.22f, 0, size.y * 0.22f, 0);
            Image handle = Img(handleArea, kit.SliderHandle, null, 1f, "Handle");
            handle.rectTransform.sizeDelta = new Vector2(size.y * 0.46f, 0);
            handle.rectTransform.anchorMin = new Vector2(0, 0);
            handle.rectTransform.anchorMax = new Vector2(0, 1);
            handle.preserveAspect = false;
            handle.raycastTarget = true;

            slider.fillRect = fillImg.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = whole;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.colors = Tint();
            if (onChange != null) slider.onValueChanged.AddListener(v => onChange(v));
            return slider;
        }

        /// <summary>
        /// A Kenney tank (body and barrel) as UI images. <paramref name="angle"/> is in degrees,
        /// counter-clockwise from facing up (-90 faces right, 90 faces left).
        /// </summary>
        public static RectTransform TankIcon(Transform parent, GameArt art, int team, float size, float angle)
        {
            RectTransform root = Node("Tank", parent);
            root.sizeDelta = new Vector2(size, size);
            TeamArt ta = art.Team(team);
            float k = size / 84f;   // the blue body is 84 px; both teams draw at the same scale
            Image body = Img(root, ta.Body, null, 1f, "Body");
            body.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, ta.Body.rect.size * k);
            Image barrel = Img(root, ta.Barrel, null, 1f, "Barrel");
            barrel.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, ta.Barrel.rect.size * k, new Vector2(0.5f, 0.12f));
            root.localEulerAngles = new Vector3(0f, 0f, angle);
            return root;
        }

        /// <summary>Destroys every child (used when a cached view rebuilds its dynamic content).</summary>
        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
        }

        /// <summary>Stops an element from catching clicks (and from counting as "pointer over the UI").</summary>
        public static void NoRaycast(GameObject go)
        {
            foreach (Graphic g in go.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        }
    }
}
