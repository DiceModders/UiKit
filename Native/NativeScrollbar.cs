using System;
using UnityEngine;
using UnityEngine.UI;

namespace DiceModders.UiKit.Native;

/// <summary>
/// A vertical scrollbar cloned from the game's own scroll view (the Settings window's, see <see cref="TemplateCatalog.VerticalScrollbar"/>),
/// with the donor's value listeners removed. Its track and handle art, its width and its inset from the view's edges stay the donor's.
/// </summary>
internal static class NativeScrollbar {
    public static Scrollbar? Create(TemplateCatalog? templates, RectTransform? parent) {
        var template = templates?.VerticalScrollbar();
        if (template == null) return null;

        try {
            var go = UnityEngine.Object.Instantiate(template.gameObject, Staging.Root);
            go.name = "DM Scrollbar";
            NativeButton.StripForeign(go);
            NativeButton.RepairBaseButtons(go);

            var bar = go.GetComponent<Scrollbar>();
            if (bar == null || bar.handleRect == null) {
                UnityEngine.Object.Destroy(go);
                return null;
            }

            bar.onValueChanged = new Scrollbar.ScrollEvent();
            bar.direction = Scrollbar.Direction.BottomToTop;

            var rect = go.GetComponent<RectTransform>();
            var donor = template.GetComponent<RectTransform>();
            if (rect == null || donor == null) { UnityEngine.Object.Destroy(go); return null; }

            // the donor's own placement when it is a right-edge bar (anchors x = 1, stretched vertically): same width and insets
            bool rightEdge = Mathf.Approximately(donor.anchorMin.x, 1f) && Mathf.Approximately(donor.anchorMax.x, 1f) &&
                             donor.anchorMin.y <= 0.001f && donor.anchorMax.y >= 0.999f;
            Vector2 size = donor.sizeDelta, position = donor.anchoredPosition, pivot = donor.pivot;
            float width = Mathf.Clamp(rightEdge ? size.x : (donor.rect.width > 1f ? donor.rect.width : 10f), 4f, 32f);

            go.transform.SetParent(parent, false);
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            if (rightEdge) {
                rect.pivot = pivot;
                rect.sizeDelta = new Vector2(width, size.y);
                rect.anchoredPosition = position;
            }
            else {
                rect.pivot = new Vector2(1f, 1f);
                rect.sizeDelta = new Vector2(width, 0f);
                rect.anchoredPosition = Vector2.zero;
            }

            go.SetActive(true);
            return bar;
        }
        catch (Exception e) {
            UiLog.Once("native:scrollbar", "native scrollbar failed: " + e.Message);
            return null;
        }
    }

    /// <summary>The room a right-edge bar takes from its scroll view: its width plus how far it sits in from the edge.</summary>
    public static float Reserve(Scrollbar? bar) {
        var rect = bar != null ? bar.GetComponent<RectTransform>() : null;
        if (rect == null) return 14f;
        float width = Mathf.Max(rect.sizeDelta.x, rect.rect.width);
        float inset = Mathf.Max(0f, -rect.anchoredPosition.x - (1f - rect.pivot.x) * width);
        return Mathf.Max(8f, width + inset);
    }
}
