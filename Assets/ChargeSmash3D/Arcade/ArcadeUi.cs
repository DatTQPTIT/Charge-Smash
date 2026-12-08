using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    /// <summary>
    /// Small helpers to build UI from code in the same look as the in-game HUD
    /// (dark panel + orange border + bold outlined text).
    /// </summary>
    public static class ArcadeUi
    {
        public static readonly Color Gold = new Color(1f, .72f, .2f);
        public static readonly Color GoldText = new Color(1f, .87f, .49f);
        public static readonly Color Panel = new Color(.05f, .08f, .12f, .94f);
        public static readonly Color Cream = new Color(1f, .94f, .82f);

        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(Transform parent, string name)
        {
            RectTransform rt = Rect(parent, name, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image Fill(RectTransform rt, Color color)
        {
            Image image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text AddText(RectTransform rt, int fontSize, TextAnchor align, Color color, Font font, bool outline, bool wrap)
        {
            Text text = rt.gameObject.AddComponent<Text>();
            text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = align;
            text.color = color;
            text.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.supportRichText = true;
            if (outline)
            {
                Outline o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, .85f);
                o.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return text;
        }

        /// <summary>Text whose rect is anchored (and pivoted) at <paramref name="anchor"/>.</summary>
        public static Text Label(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize,
                                 TextAnchor align, Color color, Font font, bool outline = true, bool wrap = false)
        {
            RectTransform rt = Rect(parent, name, anchor, anchor, pos, size);
            return AddText(rt, fontSize, align, color, font, outline, wrap);
        }

        public static Text StretchLabel(Transform parent, string name, int fontSize, TextAnchor align, Color color, Font font,
                                        bool outline = false, float padLeft = 0f, float padRight = 0f)
        {
            RectTransform rt = Stretch(parent, name);
            rt.offsetMin = new Vector2(padLeft, 0f);
            rt.offsetMax = new Vector2(-padRight, 0f);
            return AddText(rt, fontSize, align, color, font, outline, false);
        }

        /// <summary>Orange border + dark fill, like the Arcade time card. Returns the outer rect; the dark fill is <paramref name="inner"/>.</summary>
        public static RectTransform Frame(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size,
                                          out RectTransform inner, float thickness = 3f)
        {
            RectTransform outer = Rect(parent, name, anchor, anchor, pos, size);
            Fill(outer, Gold);
            inner = Stretch(outer, "Fill");
            inner.offsetMin = new Vector2(thickness, thickness);
            inner.offsetMax = new Vector2(-thickness, -thickness);
            Fill(inner, Panel);
            return outer;
        }
    }
}
