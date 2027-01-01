using UnityEngine;
using UnityEngine.UI;

namespace ModOptions
{
    /// <summary>A thin line around the inside of its rectangle, matching UCP-CustomStarts' ConsolePage chrome.</summary>
    internal sealed class ConsoleBorder : MaskableGraphic
    {
        public float Thickness = 1.5f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            Rect r = GetPixelAdjustedRect();
            float t = Thickness;
            vh.Clear();
            AddBox(vh, r.xMin, r.yMax - t, r.xMax, r.yMax);
            AddBox(vh, r.xMin, r.yMin, r.xMax, r.yMin + t);
            AddBox(vh, r.xMin, r.yMin + t, r.xMin + t, r.yMax - t);
            AddBox(vh, r.xMax - t, r.yMin + t, r.xMax, r.yMax - t);
        }

        private void AddBox(VertexHelper vh, float left, float bottom, float right, float top)
        {
            int first = vh.currentVertCount;
            vh.AddVert(new Vector3(left, bottom), color, Vector2.zero);
            vh.AddVert(new Vector3(left, top), color, Vector2.zero);
            vh.AddVert(new Vector3(right, top), color, Vector2.zero);
            vh.AddVert(new Vector3(right, bottom), color, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first + 2, first + 3, first);
        }
    }

    /// <summary>Turns an object into a vertical scroll area with a slim right-edge bar matching UCP-CustomStarts.</summary>
    internal static class ConsoleScrollArea
    {
        private const float BarWidth = 6f;

        public static GameObject Build(GameObject host, Color barColor)
        {
            RectTransform viewport = Child("Viewport", host.transform);
            viewport.pivot = new Vector2(0f, 1f);
            viewport.gameObject.AddComponent<RectMask2D>();

            RectTransform content = Child("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform bar = Child("Bar", host.transform);
            bar.anchorMin = new Vector2(1f, 0f);
            bar.pivot = new Vector2(1f, 0.5f);
            bar.sizeDelta = new Vector2(BarWidth, 0f);
            RectTransform handle = Child("Handle", bar);
            Image handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = barColor;
            Scrollbar scrollbar = bar.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handleImage;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };

            // Transparent graphic so the mouse wheel works over gaps between cards too.
            host.AddComponent<Image>().color = Color.clear;
            ScrollRect scroll = host.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            scroll.verticalScrollbarSpacing = 6f;
            return content.gameObject;
        }

        private static RectTransform Child(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }
    }
}
