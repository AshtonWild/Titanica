using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Titanica
{
    /// <summary>Small helpers for building the menu and versus screens in code, in the same parchment-and-ink look as the HUD.</summary>
    public static class UiKit
    {
        public static readonly Color Parchment = new Color(0.97f, 0.91f, 0.78f);
        public static readonly Color Gold = new Color(0.98f, 0.76f, 0.3f);
        public static readonly Color Ink = new Color(0.07f, 0.05f, 0.04f, 0.88f);
        public static readonly Color InkSoft = new Color(0.12f, 0.09f, 0.07f, 0.75f);
        public static readonly Color Arcane = new Color(0.66f, 0.42f, 1f);
        public static readonly Color Blood = new Color(0.86f, 0.22f, 0.16f);

        public static TMP_FontAsset Display;
        public static TMP_FontAsset Body;

        static Sprite _round;

        /// <summary>A soft rounded-rectangle sprite, 9-sliced, so panels and buttons are not hard boxes.</summary>
        public static Sprite Round
        {
            get
            {
                if (_round != null)
                    return _round;
                const int size = 64;
                const float r = 18f;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = Mathf.Max(0f, Mathf.Max(r - x - 0.5f, x + 0.5f - (size - r)));
                        float dy = Mathf.Max(0f, Mathf.Max(r - y - 0.5f, y + 0.5f - (size - r)));
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(r - d)));
                    }
                }

                tex.Apply();
                _round = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
                return _round;
            }
        }

        static Sprite _vignette;

        /// <summary>Clear in the middle, solid at the edges. Tint it for screen-edge glows.</summary>
        public static Sprite Vignette
        {
            get
            {
                if (_vignette != null)
                    return _vignette;
                const int size = 128;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x + 0.5f) / size * 2f - 1f;
                        float dy = (y + 0.5f) / size * 2f - 1f;
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.41f;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0.25f, 1f, d)));
                    }
                }

                tex.Apply();
                _vignette = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
                return _vignette;
            }
        }

        static Sprite _leftFade;

        /// <summary>Opaque on the left, clear on the right, with a soft ease. For washing behind a left-hand menu.</summary>
        public static Sprite LeftFade
        {
            get
            {
                if (_leftFade != null)
                    return _leftFade;
                const int w = 256;
                var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int x = 0; x < w; x++)
                {
                    float t = x / (w - 1f);
                    float a = 1f - Mathf.SmoothStep(0.35f, 1f, t);
                    tex.SetPixel(x, 0, new Color(1f, 1f, 1f, a));
                }

                tex.Apply();
                _leftFade = Sprite.Create(tex, new Rect(0, 0, w, 1), new Vector2(0.5f, 0.5f));
                return _leftFade;
            }
        }

                public static Canvas Canvas(string name, int order)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Fill(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image Panel(RectTransform rt, Color color, bool rounded = true)
        {
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            if (rounded)
            {
                image.sprite = Round;
                image.type = Image.Type.Sliced;
            }
            return image;
        }

        public static TMP_Text Label(Transform parent, string text, float size, Color color, TextAlignmentOptions align, bool display = false)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var label = go.AddComponent<TextMeshProUGUI>();
            if (display ? Display != null : Body != null)
                label.font = display ? Display : Body;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal;
            return label;
        }

        public static Button Button(Transform parent, string text, Vector2 anchor, Vector2 position, Vector2 size, Color fill, Action onClick, float fontSize = 34f)
        {
            RectTransform rt = Rect(parent, text, anchor, new Vector2(0.5f, 0.5f), position, size);
            Image image = Panel(rt, fill);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.12f, 1.05f);
            colors.pressedColor = new Color(0.8f, 0.78f, 0.75f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);
            colors.colorMultiplier = 1.4f;
            button.colors = colors;
            Label(rt, text, fontSize, Parchment, TextAlignmentOptions.Center, true);
            if (onClick != null)
                button.onClick.AddListener(() => onClick());
            rt.gameObject.AddComponent<ButtonSquash>();
            return button;
        }

        public static void SetText(Button button, string text)
        {
            var label = button.GetComponentInChildren<TMP_Text>();
            if (label != null)
                label.text = text;
        }

        public static TMP_InputField Input(Transform parent, string placeholder, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rt = Rect(parent, "Input", anchor, new Vector2(0.5f, 0.5f), position, size);
            Image back = Panel(rt, new Color(0.02f, 0.015f, 0.01f, 0.9f));

            RectTransform area = Fill(rt, "Text Area");
            area.offsetMin = new Vector2(18f, 6f);
            area.offsetMax = new Vector2(-18f, -6f);
            area.gameObject.AddComponent<RectMask2D>();

            TMP_Text hint = Label(area, placeholder, 34f, new Color(1f, 1f, 1f, 0.3f), TextAlignmentOptions.Center, true);
            hint.textWrappingMode = TextWrappingModes.NoWrap;
            TMP_Text text = Label(area, "", 40f, Gold, TextAlignmentOptions.Center, true);
            text.textWrappingMode = TextWrappingModes.NoWrap;

            var field = rt.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = back;
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = hint;
            field.characterLimit = 32;
            if (Display != null)
                field.fontAsset = Display;
            field.pointSize = 40f;
            return field;
        }
    }
}
