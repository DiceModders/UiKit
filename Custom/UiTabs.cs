using System;
using System.Collections.Generic;
using DiceModders.UiKit.Native;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GameTabTitle = DiceKingdoms.Interface.TabAreaTabTitle;

namespace DiceModders.UiKit.Custom;

/// <summary>
/// A row of tabs. Natively each tab is a copy of the game's Settings window tab title (its selected / unselected art, label and shadow);
/// without the game's template they are UiKit buttons shown selected / unselected. Clicking a tab selects it and calls the callback.
/// </summary>
public sealed class UiTabs : UiElement {
    private const float NativeHeight = 52f;

    private readonly List<GameTabTitle?> _native = new();
    private readonly List<TMP_Text?> _labels = new();
    private readonly List<UiButton?> _buttons = new();
    private readonly List<Button?> _clicks = new();
    private Action<int>? _onSelect;
    private int _index;
    private bool _interactable = true;

    private UiTabs(RectTransform root) : base(root) { }

    /// <summary>The selected tab.</summary>
    public int Index => _index;

    public int Count => Math.Max(_native.Count, _buttons.Count);

    internal static UiTabs? Create(UiContainer parent, IEnumerable<string>? names, int selected, Action<int>? onSelect) {
        var list = names != null ? new List<string>(names) : new List<string>();
        var root = UiFactory.NewRect("DM Tabs", parent.Root);
        try {
            var layout = root.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.padding = new RectOffset(0, 0, 0, 0);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            var tabs = new UiTabs(root) { _onSelect = onSelect, _index = Mathf.Clamp(selected, 0, Math.Max(0, list.Count - 1)) };
            var template = SkinPolicy.AllowNative(parent.Runtime) ? parent.Runtime.Templates.TabTitle() : null;
            bool native = template != null;
            for (int i = 0; i < list.Count && native; i++) native = tabs.AddNative(template!, root, list[i], i);
            if (!native) {
                if (template != null) UiLog.Once("tabs:native", "native tabs could not be made; using buttons");
                for (int i = root.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(root.GetChild(i).gameObject);
                tabs._native.Clear();
                tabs._labels.Clear();
                tabs._clicks.Clear();
                var row = new UiContainer(root, layout, parent.Theme, parent.Runtime);
                for (int i = 0; i < list.Count; i++) {
                    int index = i;
                    var button = row.Button(list[i], () => tabs.Click(index));
                    tabs._buttons.Add(button);
                }
            }

            var element = UiFactory.Layout(root);
            if (element != null) {
                element.minHeight = element.preferredHeight = native ? NativeHeight : NativeButton.Height;
                element.flexibleWidth = 1f;
                element.flexibleHeight = 0f;
            }
            tabs.Show();
            return tabs;
        }
        catch (Exception e) {
            UiGuard.Report("tabs.create", e);
            UiFactory.Destroy(root.gameObject);
            return null;
        }
    }

    private bool AddNative(GameTabTitle template, RectTransform row, string text, int index) {
        GameObject? go = null;
        try {
            go = UnityEngine.Object.Instantiate(template.gameObject, Staging.Root);
            go.name = "DM Tab " + index;
            NativeButton.StripForeign(go);
            var tab = go.GetComponent<GameTabTitle>();
            var label = go.GetComponentInChildren<TMP_Text>(true);
            if (tab == null || label == null) { UnityEngine.Object.Destroy(go); return false; }
            label.text = text ?? string.Empty;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            // the game's titles auto-size up to 30; fontSize itself is only the last fitted size
            float size = label.enableAutoSizing ? label.fontSizeMax : label.fontSize;
            label.enableAutoSizing = true;
            label.fontSizeMax = Mathf.Max(size, 14f);
            label.fontSizeMin = Mathf.Min(12f, label.fontSizeMax);

            var layout = go.GetComponent<LayoutElement>();
            if (layout != null) {
                layout.minWidth = 0f;
                layout.preferredWidth = Mathf.Min(layout.preferredWidth > 1f ? layout.preferredWidth : 160f, 160f);
                layout.flexibleWidth = 1f;
            }

            // the game picks a tab through its TabArea; here a plain Unity button on the tab's picture does it
            Graphic? target = null;
            foreach (var image in go.GetComponentsInChildren<Image>(true)) {
                if (image == null) continue;
                image.raycastTarget = true;
                target ??= image;
            }
            var click = go.AddComponent<Button>();
            click.transition = Selectable.Transition.None;
            click.targetGraphic = target;
            Action handler = () => Click(index);
            var native = Il2CppDelegates.ToUnityAction(handler);
            if (native == null) { UnityEngine.Object.Destroy(go); return false; }
            click.onClick.AddListener(native);
            Il2CppDelegates.Hold(go, new object[] { handler, native });

            go.transform.SetParent(row, false);
            go.SetActive(true);
            _native.Add(tab);
            _labels.Add(label);
            _clicks.Add(click);
            return true;
        }
        catch (Exception e) {
            UiLog.Once("tabs:native-tab", "native tab failed: " + e.Message);
            if (go != null) UnityEngine.Object.Destroy(go);
            return false;
        }
    }

    private void Click(int index) {
        if (!_interactable || !IsAlive) return;
        _index = index;
        Show();
        NativeButton.Deselect();
        var select = _onSelect;
        if (select != null) UiGuard.Callback("tabs.select", () => select(index));
    }

    /// <summary>Selects a tab without calling the callback.</summary>
    public UiTabs Select(int index) {
        if (!IsAlive) return this;
        _index = Mathf.Clamp(index, 0, Math.Max(0, Count - 1));
        Show();
        return this;
    }

    /// <summary>Changes a tab's text.</summary>
    public UiTabs Text(int index, string? text) {
        if (!IsAlive) return this;
        UiGuard.Run("tabs.text", () => {
            if (index >= 0 && index < _labels.Count && _labels[index] != null) _labels[index]!.text = text ?? string.Empty;
            else if (index >= 0 && index < _buttons.Count) _buttons[index]?.Text(text);
        });
        return this;
    }

    /// <summary>Lets the player switch tabs (default on).</summary>
    public UiTabs Interactable(bool on = true) {
        _interactable = on;
        UiGuard.Run("tabs.interactable", () => {
            foreach (var c in _clicks) if (c != null) c.interactable = on;
            foreach (var b in _buttons) b?.Interactable(on);
        });
        return this;
    }

    private void Show() {
        UiGuard.Run("tabs.show", () => {
            for (int i = 0; i < _native.Count; i++) if (_native[i] != null) _native[i]!.Selected = i == _index;
            for (int i = 0; i < _buttons.Count; i++) _buttons[i]?.Selected(i == _index);
        });
    }
}
