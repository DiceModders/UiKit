using System;
using System.Collections.Generic;
using System.Globalization;
using DiceModders.UiKit.Custom;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GameLabel = DiceKingdoms.Interface.Label;
using GameSettingEntry = DiceKingdoms.Meta.SettingEntryInterface;

namespace DiceModders.UiKit.Native;

/// <summary>
/// Builds and owns the native row objects of one settings page. Both a mod-created tab and a mod block inside a built-in
/// tab use the same builder, so all row kinds behave identically everywhere.
/// </summary>
internal sealed class SettingsRowHost {
    private const float LabelInputGap = 40f;
    private const float RowSpacing = 6f;
    private const float InfoRightMargin = 14f;
    private const float ScrollbarReserve = 24f;
    private const float RowRightInset = ScrollbarReserve + 2f * InfoRightMargin;
    private const float StepButtonWidth = 32f;
    private const float StepValueWidth = 64f;
    private const float DescriptionHeightMinimum = 20f;

    // one-line rows (feature rows, and the ticks and buttons of a compact block), in the width of the lobby box (430):
    // |  50 free  |  label, right-aligned  | 15 |  tick 20  | 15 |  button 112  |  28 free (scrollbar)  |
    // the free strip on the left keeps the labels clear of the round gear button that lies over the lobby box's top left corner (6 + 40 wide)
    private const float LineHeight = 40f;
    private const float LineLabelLeft = 50f;
    private const float LineLabelGap = 15f;
    private const float LineControls = 175f;
    private const float LineButtonLeft = 35f;
    private const float LineButtonWidth = 112f;
    private const float LineLabelSize = 18f;
    private const float LineLabelSizeMinimum = 14f;
    private const float SectionSize = 18f;
    private const float SectionTop = 8f;
    private const string CentredHeaderName = "DM Settings Heading";   // not HeaderName: SettingsHeaderAlign leaves it centred
    private static readonly Color SectionColor = new(1f, 0.82f, 0.45f, 1f);

    private readonly UiScope _scope;
    private readonly UiKitRuntime _runtime;
    private readonly float _contentLeft;
    private readonly bool _compact;
    private readonly List<SettingsRowView> _views = new();
    private int _batchDepth;

    public SettingsRowHost(UiScope scope, RectTransform holder, GameSettingEntry entryPrefab, GameLabel? headerPrefab,
                           float contentLeft = 0f, bool compact = false) {
        _scope = scope;
        _runtime = scope.Runtime;
        Holder = holder;
        EntryPrefab = entryPrefab;
        HeaderPrefab = headerPrefab;
        _contentLeft = Mathf.Max(0f, UiGuard.Finite(contentLeft, 0f));
        _compact = compact;
    }

    public RectTransform Holder { get; }
    public GameSettingEntry EntryPrefab { get; }
    public GameLabel? HeaderPrefab { get; }
    public bool IsAlive => Holder != null && EntryPrefab != null;
    public IReadOnlyList<SettingsRowView> Views => _views;

    /// <summary>Builds a group of rows with one layout rebuild at the start and one at the end.</summary>
    public void BeginBatch() {
        if (_batchDepth++ == 0) RebuildLayout();
    }

    public void EndBatch() {
        if (_batchDepth <= 0) return;
        _batchDepth--;
        if (_batchDepth == 0) RebuildLayout();
    }

    private void RebuildLayout() {
        if (Holder != null) LayoutRebuilder.ForceRebuildLayoutImmediate(Holder);
    }

    public SettingsRowView? Build(SettingsRowHandle row) {
        if (row == null || !IsAlive) return null;

        if (row.IsHeader) return BuildHeader(row);
        if (row.Kind == SettingsRowKind.Feature || (_compact && row.Kind is SettingsRowKind.Toggle or SettingsRowKind.Button)) return BuildLine(row);

        var entryGo = NewEntry(row, row.Kind == SettingsRowKind.Info ? string.Empty : row.Label,
            row.Kind is not (SettingsRowKind.Info or SettingsRowKind.Key));   // key rows keep the game's own label width
        if (entryGo == null) return null;

        RectTransform? content = null;
        try {
            var entry = entryGo.GetComponent<GameSettingEntry>();
            content = entry != null ? entry.contentHolder : null;
            if (content == null) {
                Destroy(entryGo);
                UiLog.OnceError("settings:no-content", "settings entry prefab has no content holder");
                return null;
            }

            var view = new SettingsRowView { Go = entryGo };
            switch (row.Kind) {
                case SettingsRowKind.Toggle:
                    BuildToggle(row, content, view);
                    break;
                case SettingsRowKind.Slider:
                    BuildSlider(row, content, view);
                    break;
                case SettingsRowKind.Dropdown:
                    BuildDropdown(row, content, view);
                    break;
                case SettingsRowKind.Button:
                    BuildButton(row, content, view);
                    break;
                case SettingsRowKind.Buttons:
                    BuildButtons(row, content, view);
                    break;
                case SettingsRowKind.Stepper:
                    BuildStepper(row, content, view);
                    break;
                case SettingsRowKind.Info:
                    BuildInfo(row, entryGo, content, view);
                    break;
                case SettingsRowKind.Key:
                    BuildKey(row, content, view);
                    break;
            }

            return view;
        }
        catch {
            Destroy(entryGo);
            throw;
        }
    }

    public void Add(SettingsRowView view) {
        if (view != null) _views.Add(view);
    }

    public void Dispose() {
        foreach (var view in _views) {
            try { view.Destroy(); }
            catch (Exception e) { UiLog.Error("settings row cleanup failed: " + e.Message); }
        }
        _views.Clear();
    }

    private SettingsRowView? BuildHeader(SettingsRowHandle row) {
        if (HeaderPrefab == null) {
            UiLog.OnceError("settings:no-header", "settings header template is unavailable");
            return null;
        }

        GameObject? go = null;
        try {
            go = UnityEngine.Object.Instantiate(HeaderPrefab.gameObject, Staging.Root);
            bool section = row.Kind == SettingsRowKind.Section;
            // a title that is not in a compact block is placed off the label column after layout, see SettingsHeaderAlign
            go.name = section || _compact ? CentredHeaderName : SettingsHeaderAlign.HeaderName;
            NativeButton.StripForeign(go);
            DestroyLabel(go);
            SetText(go, row.Label);
            var title = section ? go.GetComponentInChildren<TMP_Text>(true) : null;
            if (title != null) {
                title.color = SectionColor;
                title.margin = new Vector4(0f, SectionTop, 0f, 0f);
                ShrinkToLine(title, row.Label, RowWidth - 2f * LineLabelLeft, SectionSize, 12f);   // centred and clear of the gear button
            }
            go.transform.SetParent(Holder, false);
            go.SetActive(true);
            return new SettingsRowView { Go = go };
        }
        catch {
            if (go != null) Destroy(go);
            throw;
        }
    }

    private GameObject? NewEntry(SettingsRowHandle row, string label, bool addLabelGap) {
        var entryGo = UnityEngine.Object.Instantiate(EntryPrefab.gameObject, Staging.Root);
        try {
            entryGo.name = "DM Settings Row";
            NativeButton.StripForeign(entryGo);
            DestroyLabel(entryGo);
            SetText(entryGo, label);
            WrapLabel(entryGo);
            if (addLabelGap) AddLabelGap(entryGo);
            entryGo.transform.SetParent(Holder, false);
            entryGo.SetActive(true);
            if (_batchDepth == 0) RebuildLayout();
            return entryGo;
        }
        catch {
            Destroy(entryGo);
            throw;
        }
    }

    /// <summary>"name  [tick]  [button]" on one line: the game's own entry with other column widths, so all lines and their controls are aligned.</summary>
    private SettingsRowView? BuildLine(SettingsRowHandle row) {
        var entryGo = NewEntry(row, row.Label, false);
        if (entryGo == null) return null;

        try {
            var entry = entryGo.GetComponent<GameSettingEntry>();
            var content = entry != null ? entry.contentHolder : null;
            if (content == null) {
                Destroy(entryGo);
                UiLog.OnceError("settings:no-content", "settings entry prefab has no content holder");
                return null;
            }

            float labelWidth = Mathf.Max(160f, RowWidth - LineControls);
            var labelRect = entryGo.transform.Find("Label")?.GetComponent<RectTransform>();
            SetColumn(labelRect, labelWidth);
            SetColumn(content, LineControls);
            FitLineLabel(labelRect, row.Label, labelWidth - LineLabelLeft - LineLabelGap);

            var view = new SettingsRowView { Go = entryGo };
            var controls = FixedRow(content);
            if (controls == null) return view;
            if (row.Kind == SettingsRowKind.Toggle || row.HasToggle) PlaceToggle(row, controls, view, 0f);
            if (row.HasButton || row.Kind == SettingsRowKind.Button) PlaceButton(row, controls, view, LineButtonLeft, LineButtonWidth);
            return view;
        }
        catch {
            Destroy(entryGo);
            throw;
        }
    }

    /// <summary>The width the game's entry prefab was made for (430 in the lobby box); the real width is not known before layout.</summary>
    private float RowWidth {
        get {
            float width = EntryPrefab.GetComponent<RectTransform>().sizeDelta.x;
            return width > 1f ? width : ColumnWidth;
        }
    }

    private static void SetColumn(RectTransform? rect, float width) {
        if (rect == null) return;
        var layout = UiFactory.Layout(rect);
        if (layout == null) return;
        layout.minWidth = -1f;
        layout.preferredWidth = width;
        layout.preferredHeight = LineHeight;
    }

    /// <summary>One line at the normal size when it fits, else a bit smaller; only a title that is too long even then wraps onto two lines.</summary>
    private static void FitLineLabel(RectTransform? rect, string? text, float width) {
        var label = rect != null ? rect.GetComponentInChildren<TMP_Text>(true) : null;
        if (label == null) return;
        label.margin = new Vector4(LineLabelLeft, 0f, LineLabelGap, 0f);
        if (ShrinkToLine(label, text, width, LineLabelSize, LineLabelSizeMinimum)) return;
        label.enableWordWrapping = true;
        label.fontSizeMin = 11f;
        label.fontSizeMax = LineLabelSizeMinimum;
        label.enableAutoSizing = true;   // two lines in the row's height, a long single word included
    }

    /// <summary>Draws a text on one line at <paramref name="size"/>, or smaller when it is wider than <paramref name="width"/>; false when even <paramref name="minimum"/> is too big.</summary>
    private static bool ShrinkToLine(TMP_Text label, string? text, float width, float size, float minimum) {
        label.enableAutoSizing = false;
        label.enableWordWrapping = false;
        label.fontSize = size;
        var margin = label.margin;
        label.margin = Vector4.zero;   // TextMeshPro adds the margins to the preferred size
        bool measured = TmpTextSafety.TryPreferredValues(label, text, 100000f, 0f, out var natural);
        label.margin = margin;
        if (!measured) {
            // not measurable yet (its font is not awake): TextMeshPro's own shrinking does the same
            label.fontSizeMin = minimum;
            label.fontSizeMax = size;
            label.enableAutoSizing = true;
            return true;
        }
        if (natural.x <= width) return true;
        float fitting = Mathf.Floor(size * width / natural.x * 2f) * 0.5f;
        label.fontSize = Mathf.Max(minimum, fitting);
        return fitting >= minimum;
    }

    private void BuildToggle(SettingsRowHandle row, RectTransform content, SettingsRowView view) {
        var controlRow = FixedRow(content);
        if (controlRow != null) PlaceToggle(row, controlRow, view, _contentLeft);
    }

    private void PlaceToggle(SettingsRowHandle row, RectTransform controlRow, SettingsRowView view, float left) {
        NativeToggle? toggle = null;
        toggle = SkinPolicy.TryNative("settings toggle", () =>
            NativeToggle.Create(_runtime.Templates, controlRow, row.BoolValue, value => {
                row.BoolValue = value;
                try { row.BoolChanged?.Invoke(value); }
                catch (Exception e) { UiGuard.Report("settings.toggle", e, _scope.Id); }
            }));
        if (toggle == null) {
            UiLog.OnceError("settings:no-toggle", "native toggle template is unavailable");
            throw new InvalidOperationException("native toggle template is unavailable");
        }

        view.Toggle = toggle;
        var toggleRt = toggle.Go != null ? toggle.Go.GetComponent<RectTransform>() : null;
        SetControlSize(toggleRt, 28f, 28f);
        AlignControlLeft(toggleRt, left);
    }

    private void BuildSlider(SettingsRowHandle row, RectTransform content, SettingsRowView view) {
        var controlRow = FixedRow(content);
        if (controlRow == null) return;

        NativeSlider? slider = null;
        slider = SkinPolicy.TryNative("settings slider", () =>
            NativeSlider.Create(_runtime.Templates, controlRow, row.Min, row.Max, row.FloatValue));
        if (slider == null) {
            UiLog.OnceError("settings:no-slider", "native slider template is unavailable");
            throw new InvalidOperationException("native slider template is unavailable");
        }

        slider.SetFormat(row.Format);
        slider.SetWholeNumbers(row.WholeNumbers);
        slider.SetChanged(value => {
            row.FloatValue = value;
            try { row.FloatChanged?.Invoke(value); }
            catch (Exception e) { UiGuard.Report("settings.slider", e, _scope.Id); }
        });
        view.Slider = slider;

        // Follow the row's real width: a width measured at build time is wrong while the row is not laid out yet,
        // and a slider that starts after the label column then runs over the scrollbar.
        SetControlSize(slider.Rt, 120f, slider.Height);
        StretchControlRight(slider.Rt, slider.Height);
    }

    private void BuildDropdown(SettingsRowHandle row, RectTransform content, SettingsRowView view) {
        var controlRow = FixedRow(content);
        if (controlRow == null) return;

        NativeDropdown? dropdown = null;
        dropdown = SkinPolicy.TryNative("settings dropdown", () =>
            NativeDropdown.Create(_runtime.Templates, controlRow, row.Options, row.Index));
        if (dropdown == null) {
            UiLog.OnceError("settings:no-dropdown", "native dropdown template is unavailable");
            throw new InvalidOperationException("native dropdown template is unavailable");
        }

        dropdown.SetChanged(index => {
            row.Index = index;
            try { row.IntChanged?.Invoke(index); }
            catch (Exception e) { UiGuard.Report("settings.dropdown", e, _scope.Id); }
        });
        view.Dropdown = dropdown;
        SetControlSize(dropdown.Rt, 220f, dropdown.Height);
        AlignControlLeft(dropdown.Rt, _contentLeft);
    }

    private void BuildButton(SettingsRowHandle row, RectTransform content, SettingsRowView view) {
        var controlRow = FixedRow(content);
        if (controlRow != null) PlaceButton(row, controlRow, view, _contentLeft, 110f);
    }

    private void PlaceButton(SettingsRowHandle row, RectTransform controlRow, SettingsRowView view, float left, float width) {
        NativeButton? button = null;
        button = SkinPolicy.TryNative("settings button", () =>
            NativeButton.CreateLabel(_runtime.Templates, controlRow, "DM Settings Button", row.ButtonText, 16f,
                () => {
                    try { row.Clicked?.Invoke(); }
                    catch (Exception e) { UiGuard.Report("settings.button", e, _scope.Id); }
                }));
        if (button == null) {
            UiLog.OnceError("settings:no-button", "native button template is unavailable");
            throw new InvalidOperationException("native button template is unavailable");
        }

        button.SetSize(width, NativeButton.SlicedFit);
        AlignControlLeft(button.Rt, left);
        button.SetInteractable(row.Enabled);
        view.Button = button;
    }

    private void BuildButtons(SettingsRowHandle row, RectTransform content, SettingsRowView view) {
        var controlRow = EnsureControlRow(content);
        if (controlRow == null) return;

        int count = Mathf.Max(1, row.Buttons.Count);
        float share = Mathf.Max(80f, (AvailableWidth(content) - RowSpacing * (count - 1)) / count);
        for (int i = 0; i < row.Buttons.Count; i++) {
            var definition = row.Buttons[i];
            string text = string.IsNullOrWhiteSpace(definition.Text) ? "OK" : definition.Text;
            Action? click = definition.Clicked;
            var button = SkinPolicy.TryNative("settings button", () =>
                NativeButton.CreateLabel(_runtime.Templates, controlRow, "DM Settings Button", text, 16f,
                    () => {
                        try { click?.Invoke(); }
                        catch (Exception e) { UiGuard.Report("settings.button", e, _scope.Id); }
                    }));
            if (button == null) {
                UiLog.OnceError("settings:no-button", "native button template is unavailable");
                continue;
            }

            float natural = Mathf.Max(80f, 14f * text.Length + 24f);
            button.SetSize(Mathf.Min(natural, share), NativeButton.SlicedFit);
            button.SetInteractable(row.Enabled);
            view.Buttons.Add(button);
        }

        if (view.Buttons.Count == 0) {
            UiLog.OnceError("settings:no-button", "native button template is unavailable");
            throw new InvalidOperationException("native button template is unavailable");
        }
    }

    private void BuildKey(SettingsRowHandle row, RectTransform content, SettingsRowView view) {
        // exactly where the game puts its own key widget: straight into the entry's content holder, with the prefab's own layout
        var key = SkinPolicy.TryNative("settings key", () =>
            NativeKeyField.Create(content, row.ReadText(), () => {
                try { row.Clicked?.Invoke(); }
                catch (Exception e) { UiGuard.Report("settings.key", e, _scope.Id); }
            }));
        if (key == null) {
            UiLog.OnceError("settings:no-key", "native key template is unavailable");
            throw new InvalidOperationException("native key template is unavailable");
        }
        view.Key = key;
    }

    private void BuildStepper(SettingsRowHandle row, RectTransform content, SettingsRowView view) {
        var controlRow = FixedRow(content);
        if (controlRow == null) return;

        NativeButton? minus = null;
        NativeButton? plus = null;
        TMP_Text? value = null;

        minus = SkinPolicy.TryNative("settings stepper", () =>
            NativeButton.CreateLabel(_runtime.Templates, controlRow, "DM Settings Minus", "-", 20f,
                () => Step(row, -1)));
        plus = SkinPolicy.TryNative("settings stepper", () =>
            NativeButton.CreateLabel(_runtime.Templates, controlRow, "DM Settings Plus", "+", 20f,
                () => Step(row, +1)));
        string initial = row.ReadText();
        value = UiFactory.AddText(controlRow, "DM Settings Value", initial, 16f,
            TextAlignmentOptions.Center, _runtime.Theme);

        if (minus == null || plus == null || value == null) {
            UiLog.OnceError("settings:no-stepper", "native stepper controls are unavailable");
            throw new InvalidOperationException("native stepper controls are unavailable");
        }

        minus.SetSize(StepButtonWidth, NativeButton.SlicedFit);
        Place(minus.Rt, _contentLeft);
        view.Buttons.Add(minus);

        Place(value.rectTransform, _contentLeft + StepButtonWidth + RowSpacing, StepValueWidth);

        plus.SetSize(StepButtonWidth, NativeButton.SlicedFit);
        Place(plus.Rt, _contentLeft + StepButtonWidth + StepValueWidth + RowSpacing * 2f);
        view.Buttons.Add(plus);

        view.Text = value;
    }

    private void BuildInfo(SettingsRowHandle row, GameObject entryGo, RectTransform content, SettingsRowView view) {
        if (_compact) {
            // a note in a compact list: nearly the full width instead of the control column, clear of the gear button like the labels
            SetColumn(entryGo.transform.Find("Label")?.GetComponent<RectTransform>(), LineLabelLeft);
            SetColumn(content, Mathf.Max(200f, RowWidth - LineLabelLeft));
        }
        var layout = UiFactory.Layout(entryGo.GetComponent<RectTransform>());
        var text = UiFactory.AddText(content, "DM Settings Info", row.ReadText(), 16f,
            TextAlignmentOptions.TopLeft, _runtime.Theme);
        text.enableWordWrapping = true;
        text.margin = new Vector4(0f, 0f, InfoRightMargin, 0f);

        var rect = text.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(_contentLeft, 0f);
        rect.offsetMax = new Vector2(-(ScrollbarReserve + InfoRightMargin), 0f);

        if (layout != null) {
            layout.minHeight = layout.preferredHeight = DescriptionHeightMinimum;
            layout.flexibleHeight = 0f;
            var auto = text.gameObject.AddComponent<AutoHeightText>();
            auto.Bind(text, layout);
            AutoHeightRegistry.SetAfterMeasure(auto, SettingsPageChrome.RequestRefresh);
            auto.SetEnabled(true);
            view.AutoHeight = auto;
        }

        view.Text = text;
    }

    private void Step(SettingsRowHandle row, int delta) {
        try { row.IntChanged?.Invoke(delta); }
        catch (Exception e) { UiGuard.Report("settings.stepper", e, _scope.Id); }
        row.RefreshText();
    }

    private RectTransform? EnsureControlRow(RectTransform content) {
        var row = FixedRow(content);
        if (row == null) return null;

        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = RowSpacing;
        layout.padding = new RectOffset((int)_contentLeft, 0, 0, 0);
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        return row;
    }

    private RectTransform? FixedRow(RectTransform content) {
        var row = UiFactory.NewRect("DM Settings Control Row", content);
        row.anchorMin = Vector2.zero;
        row.anchorMax = Vector2.one;
        row.offsetMin = Vector2.zero;
        row.offsetMax = Vector2.zero;

        var layout = UiFactory.Layout(row);
        if (layout == null) return row;
        layout.minHeight = layout.preferredHeight = NativeButton.Height;
        layout.flexibleWidth = 1f;
        return row;
    }

    private static void Place(RectTransform? rt, float x, float? width = null) {
        if (rt == null) return;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(width ?? StepButtonWidth, NativeButton.Height);
        rt.anchoredPosition = new Vector2(x, 0f);
    }

    private void SetControlSize(RectTransform? rt, float width, float height) {
        if (rt == null) return;
        var layout = UiFactory.Layout(rt);
        if (layout != null) {
            layout.minWidth = layout.preferredWidth = width;
            layout.minHeight = layout.preferredHeight = height;
            layout.flexibleWidth = 0f;
            layout.flexibleHeight = 0f;
        }
        rt.sizeDelta = new Vector2(width, height);
    }

    /// <summary>Stretches a control from the content's left edge to the right edge minus the scrollbar reserve and the same right margin the Info rows keep, so both end at the same x.</summary>
    private void StretchControlRight(RectTransform? rt, float height) {
        if (rt == null) return;
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.offsetMin = new Vector2(_contentLeft, -height * 0.5f);
        rt.offsetMax = new Vector2(-RowRightInset, height * 0.5f);
    }

    private static void AlignControlLeft(RectTransform? rt, float left) {
        if (rt == null) return;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(left, 0f);
    }

    private float AvailableWidth(RectTransform? content) {
        float width = content != null ? content.rect.width : 0f;
        if (width <= 1f) width = PrefabContentWidth();
        if (width <= 1f) width = ColumnWidth;
        return Mathf.Max(80f, width - _contentLeft - RowRightInset);
    }

    /// <summary>
    /// The content width the game's own entry prefab asks for (300 in the lobby box, 500 on the other pages). A row has no
    /// real width until layout has run, and the holder's full width is wrong because the label column takes space first.
    /// </summary>
    private float PrefabContentWidth() {
        var holder = EntryPrefab != null ? EntryPrefab.contentHolder : null;
        if (holder == null) return 0f;

        var layout = holder.GetComponent<LayoutElement>();
        float width = layout != null ? Mathf.Max(layout.preferredWidth, layout.minWidth) : 0f;
        return width > 1f ? width : holder.rect.width;
    }

    private static void AddLabelGap(GameObject entryGo) {
        if (entryGo == null) return;

        var row = entryGo.GetComponent<HorizontalLayoutGroup>();
        var labelGo = entryGo.transform.Find("Label");
        var label = labelGo != null ? labelGo.GetComponent<RectTransform>() : null;
        if (row == null || label == null) return;

        float oldSpacing = row.spacing;
        float gap = Mathf.Max(LabelInputGap, oldSpacing);
        float shrink = gap - oldSpacing;
        if (shrink <= 0f || label.sizeDelta.x <= shrink + 80f) return;

        label.sizeDelta = new Vector2(label.sizeDelta.x - shrink, label.sizeDelta.y);
        row.spacing = gap;
    }

    /// <summary>
    /// In the lobby box's narrow rows (content 300 units) a long title wraps onto two lines instead of shrinking to an unreadable size; the
    /// entry's own auto-size stays, from a readable minimum (11) up to at most 18. The wider Settings pages keep the game's own label.
    /// </summary>
    private void WrapLabel(GameObject go) {
        var label = go != null ? go.GetComponentInChildren<TMP_Text>(true) : null;
        if (label == null) return;
        float content = PrefabContentWidth();
        if (content <= 1f || content > 320f) return;
        label.enableWordWrapping = true;
        if (!label.enableAutoSizing) return;
        label.fontSizeMax = Mathf.Min(label.fontSizeMax, 18f);
        label.fontSizeMin = Mathf.Min(label.fontSizeMax, 11f);
    }

    private static void DestroyLabel(GameObject go) {
        if (go == null) return;
        foreach (var label in go.GetComponentsInChildren<GameLabel>(true)) {
            if (label != null) UnityEngine.Object.DestroyImmediate(label);
        }
    }

    private static void SetText(GameObject go, string? text) {
        if (go == null) return;
        var label = go.GetComponentInChildren<TMP_Text>(true);
        if (label != null) label.text = text ?? string.Empty;
    }

    private static void Destroy(GameObject go) {
        if (go != null) UnityEngine.Object.Destroy(go);
    }

    private float ColumnWidth {
        get {
            float width = Holder != null ? Holder.rect.width : 0f;
            if (width <= 50f) width = 500f;
            return Mathf.Max(200f, width);
        }
    }
}
