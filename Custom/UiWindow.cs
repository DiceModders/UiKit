using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UIImage = UnityEngine.UI.Image;

namespace DiceModders.UiKit.Custom;

/// <summary>
/// A draggable window with a body, an optional title strip and an optional frame. It is both the builder and the handle.
/// </summary>
public sealed class UiWindow : UiElement {
    public const float DefaultWidth = 400f;
    public const float DefaultHeight = 260f;
    public const float Padding = 16f;
    public const float MinWidth = 160f;
    public const float MinHeight = 100f;
    private const float TitleTop = 10f;
    private const float TitleHeight = 32f;
    private const float TitleGap = 6f;

    // dressed in the game's Settings window parts (frame, header-style title, Close button bottom right): roomier insets
    private const float NativeSide = 28f;
    private const float NativeTitleTop = 18f;
    private const float NativeTitleHeight = 44f;
    private const float NativeCloseMargin = 16f;
    private const float NativeFooterGap = 8f;

    private static readonly List<UiWindow> LiveWindows = new();

    private readonly UiScope _scope;
    private readonly UiContainer _body = null!;
    private readonly UIImage _background = null!;
    private readonly UIImage _ornament = null!;

    private UiContainer? _titleButtons;
    private RectTransform? _titleStrip;
    private TextMeshProUGUI? _titleText;
    private UiButton? _closeButton;
    private Native.NativeButton? _nativeClose;
    private GameObject? _frame;
    private readonly bool _native;
    private UiButton? _fullscreenButton;
    private WindowDragHandler? _drag;
    private Action? _onClose;

    private Layer _layer;
    private OrnamentStyle _ornamentStyle = OrnamentStyle.Border;
    private float _width = DefaultWidth;
    private float _height = DefaultHeight;
    private Vector2 _position;
    private bool _draggable;
    private bool _fullscreenable;
    private bool _fullscreen;
    private bool _closed;
    private int? _sortingOrder;
    private bool _ordersListening;
    private bool _closeOnEscape = true;

    private Vector2 _normalAnchorMin;
    private Vector2 _normalAnchorMax;
    private Vector2 _normalPivot;
    private Vector2 _normalPosition;
    private Vector2 _normalSize;
    private bool _hasNormal;
    private Vector2 _fittedTo;

    internal UiWindow(UiScope scope) : base(CreateRoot(scope)) {
        _scope = scope;
        _layer = scope.Runtime.Options.DefaultLayer;

        try {
            var theme = scope.Runtime.Theme;
            var root = Root;
            if (root == null) throw new InvalidOperationException("window root is unavailable");
            _background = root.gameObject.AddComponent<UIImage>();
            _background.sprite = theme.Panel;
            _background.type = _background.sprite != null ? UIImage.Type.Sliced : UIImage.Type.Simple;
            _background.color = _background.sprite != null ? Color.white : new Color(0.12f, 0.10f, 0.08f, 0.98f);
            _background.raycastTarget = true;

            _native = SkinPolicy.AllowNative(scope.Runtime) && BuildNativeFrame(scope.Runtime.Templates);
            if (_native) {
                // the frame copy draws the window; the root keeps an invisible picture so clicks do not go through to the game
                _background.sprite = null;
                _background.type = UIImage.Type.Simple;
                _background.color = new Color(0f, 0f, 0f, 0f);
            }

            _body = BuildBody(theme);
            _ornament = BuildOrnament(theme);
            if (_native) _ornament.enabled = false;

            int index = scope.Runtime.NextWindowIndex();
            _position = new Vector2(60f + index * 28f, 60f + index * 28f);
            ApplyNormalLayout();
            LiveWindows.Add(this);
            EscapeKey.Ensure();
        }
        catch (Exception e) {
            UiGuard.Report("window.construct", e, scope.Id);
            base.Dispose();
            throw;
        }
    }

    private static RectTransform CreateRoot(UiScope scope) {
        RectTransform? root = null;
        try {
            var layer = scope.Runtime.Options.DefaultLayer;
            var canvas = scope.Runtime.Layers.Get(layer);
            if (canvas == null) throw new InvalidOperationException("window layer canvas is unavailable");
            root = UiFactory.NewRect("DM Window", canvas.transform);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            return root;
        }
        catch {
            if (root != null) UiFactory.Destroy(root.gameObject);
            throw;
        }
    }

    /// <summary>
    /// A copy of the game's Settings window frame (its tab area's Background: picture, drop shadow, corner ornament) stretched over the window,
    /// so a mod window looks like the game's own windows. False when the Settings window is not in this scene (the managed panel is used).
    /// </summary>
    private bool BuildNativeFrame(Native.TemplateCatalog templates) {
        var template = templates?.WindowFrame();
        if (template == null || Root == null) return false;
        try {
            var go = UnityEngine.Object.Instantiate(template, Native.Staging.Root);
            go.name = "DM Frame";
            Native.NativeButton.StripForeign(go);
            foreach (var layout in go.GetComponentsInChildren<LayoutElement>(true)) if (layout != null) layout.ignoreLayout = true;
            var rect = go.GetComponent<RectTransform>();
            if (rect == null) { UnityEngine.Object.Destroy(go); return false; }
            rect.SetParent(Root, false);
            rect.SetAsFirstSibling();
            rect.pivot = new Vector2(0.5f, 0.5f);
            UiFactory.Stretch(rect);
            go.SetActive(true);
            _frame = go;
            return true;
        }
        catch (Exception e) {
            UiLog.Once("window:frame", "the game's window frame could not be copied; using the managed panel: " + e.Message);
            return false;
        }
    }

    private float Side => _native ? NativeSide : Padding;

    // Size() is the size the window has in the managed frame; the game's frame has roomier insets (bigger title, Close button below), so it
    // grows by the difference: the body keeps the room the mod laid its content out for.
    private float ManagedTop => _titleStrip != null ? Padding + TitleTop + TitleHeight + TitleGap : Padding;
    private float NativeTop => _titleStrip != null ? NativeTitleTop + NativeTitleHeight + TitleGap : NativeSide;
    private float OuterWidth => _width + (_native ? 2f * (NativeSide - Padding) : 0f);
    private float OuterHeight => _height + (_native ? NativeTop + BottomInset - ManagedTop - Padding : 0f);

    /// <summary>The body's bottom inset: room for the Close button in the game's style, else the padding.</summary>
    private float BottomInset {
        get {
            if (!_native) return Padding;
            var close = _nativeClose?.Rt;
            if (close == null) return NativeSide;
            return NativeCloseMargin + Mathf.Max(32f, close.sizeDelta.y) + NativeFooterGap;
        }
    }

    private UiContainer BuildBody(UiTheme theme) {
        var rect = UiFactory.NewRect("DM Body", Root);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(Side, BottomInset);
        rect.offsetMax = new Vector2(-Side, -Side);
        rect.gameObject.AddComponent<RectMask2D>();

        var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.padding = new RectOffset(0, 0, 0, 0);
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        return new UiContainer(rect, layout, theme, _scope.Runtime);
    }

    private UIImage BuildOrnament(UiTheme theme) {
        var rect = UiFactory.NewRect("DM Ornament", Root);
        UiFactory.Stretch(rect);

        var image = rect.gameObject.AddComponent<UIImage>();
        image.type = UIImage.Type.Sliced;
        image.raycastTarget = false;
        image.sprite = theme.Ornament(_ornamentStyle);
        image.enabled = image.sprite != null;
        return image;
    }

    public UiContainer Body => _body;
    public Layer CurrentLayer => _layer;
    public bool IsVisible => IsAlive && Root != null && Root.gameObject.activeSelf;
    public bool IsFullscreen => _fullscreen;
    public bool CanFullscreen => _fullscreenable;

    public UiContainer? TitleBar {
        get {
            if (!IsAlive) return null;
            EnsureTitle();
            return _titleButtons;
        }
    }

    public UiWindow Title(string? text) {
        if (!IsAlive) return this;
        EnsureTitle();
        if (_titleText != null) _titleText.text = text ?? string.Empty;
        return this;
    }

    public UiWindow Size(float width, float height) {
        if (!IsAlive) return this;

        _width = Mathf.Max(MinWidth, UiGuard.Finite(width, DefaultWidth));
        _height = Mathf.Max(MinHeight, UiGuard.Finite(height, DefaultHeight));
        if (!_fullscreen) ApplyNormalLayout();
        return this;
    }

    public UiWindow Position(float x, float y) {
        if (!IsAlive) return this;

        _position = new Vector2(UiGuard.Finite(x, 0f), UiGuard.Finite(y, 0f));
        if (!_fullscreen) ApplyNormalLayout();
        return this;
    }

    public UiWindow Center() {
        if (!IsAlive || Root == null) return this;

        UiGuard.Run("window.center", () => {
            var parent = Root.parent != null ? Root.parent.TryCast<RectTransform>() : null;
            if (parent == null) return;

            _position = new Vector2(
                Mathf.Max(0f, (parent.rect.width - OuterWidth) * 0.5f),
                Mathf.Max(0f, (parent.rect.height - OuterHeight) * 0.5f));
            if (!_fullscreen) ApplyNormalLayout();
        }, _scope.Id);
        return this;
    }

    public UiWindow Layer(Layer layer) {
        if (!IsAlive || Root == null || _layer == layer) return this;

        var position = Root.anchoredPosition;
        var size = Root.sizeDelta;
        var anchorMin = Root.anchorMin;
        var anchorMax = Root.anchorMax;
        var pivot = Root.pivot;

        var parent = UiGuard.Func("window.layer", () =>
            _scope.Runtime.Layers.Get(layer)?.transform, _scope.Id);
        if (parent == null) return this;

        try {
            Root.SetParent(parent, false);
            _layer = layer;

            if (_fullscreen) {
                ApplyFullscreenLayout();
            }
            else {
                Root.anchorMin = anchorMin;
                Root.anchorMax = anchorMax;
                Root.pivot = pivot;
                Root.anchoredPosition = position;
                Root.sizeDelta = size;
                _fittedTo = default;
                FitToScreen();
            }

            ApplySorting();
        }
        catch (Exception e) {
            UiGuard.Report("window.layer", e, _scope.Id);
        }
        return this;
    }

    public UiWindow SortingOrder(int order) {
        if (!IsAlive) return this;

        _sortingOrder = order;
        ListenForLayerChanges();
        ApplySorting();
        return this;
    }

    public UiWindow Draggable(bool on = true) {
        if (!IsAlive) return this;
        _draggable = on;
        ApplyDraggable();
        return this;
    }

    public UiWindow Fullscreenable(bool on = true) {
        if (!IsAlive) return this;
        _fullscreenable = on;
        return this;
    }

    /// <summary>Adds a "Full screen / Window" toggle button to the title bar and makes the window fullscreenable.</summary>
    public UiWindow FullscreenButton(bool on = true) {
        if (!IsAlive) return this;

        if (!on) {
            _fullscreenButton?.Dispose();
            _fullscreenButton = null;
            return this;
        }

        if (_fullscreenButton != null && _fullscreenButton.IsAlive) return this;
        _fullscreenable = true;
        EnsureTitle();
        if (_titleButtons == null) return this;

        _fullscreenButton = _titleButtons.Button(_fullscreen ? UiTexts.Get("window") : UiTexts.Get("fullscreen"), HandleDoubleClick);
        UpdateFullscreenButton();
        return this;
    }

    /// <summary>Whether Escape closes this window when it is the front-most closable one (default on; only windows with a close button take part).</summary>
    public UiWindow CloseOnEscape(bool on = true) {
        _closeOnEscape = on;
        return this;
    }

    /// <summary>Closes the front-most visible window that has a close button and <see cref="CloseOnEscape"/> on. False when there is none.</summary>
    internal static bool CloseFront() {
        UiWindow? front = null;
        int frontOrder = int.MinValue, frontIndex = -1;
        foreach (var w in LiveWindows) {
            if (w == null || !w.IsVisible || (w._closeButton == null && w._nativeClose == null) || !w._closeOnEscape || w.Root == null) continue;
            var canvas = w.Root.GetComponentInParent<Canvas>();
            int order = canvas != null ? canvas.sortingOrder : 0, index = w.Root.GetSiblingIndex();
            if (order > frontOrder || (order == frontOrder && index > frontIndex)) { front = w; frontOrder = order; frontIndex = index; }
        }
        if (front == null) return false;
        front.Close();
        return true;
    }

    public UiWindow Closable(bool on = true) {
        if (!IsAlive) return this;
        EnsureTitle();
        if (_titleButtons == null) return this;

        if (!on) {
            _closeButton?.Dispose();
            _closeButton = null;
            if (_nativeClose != null) {
                UiGuard.Run("window.close-native-remove", _nativeClose.Destroy, _scope.Id);
                _nativeClose = null;
                SetBodyBottom();
            }
            SetTitleInsets();
            return this;
        }

        if (_closeButton != null || _nativeClose != null) return this;

        // in the game's style: a copy of the Settings window's own Close button, bottom right (its text in the game's language)
        if (_native && BuildNativeClose()) {
            SetBodyBottom();
            SetTitleInsets();
            return this;
        }

        _closeButton = _scope.Runtime.Theme.Icon("Misc-Cross") != null
            ? _titleButtons.IconButton("Misc-Cross", Close, "Close")
            : _titleButtons.Button("×", Close)?.Width(32f);

        if (_closeButton == null) {
            SetTitleInsets();
            return this;
        }

        EnsureCloseLast();
        SetTitleInsets();
        return this;
    }

    private bool BuildNativeClose() {
        if (Root == null) return false;
        var templates = _scope.Runtime.Templates;
        string text = UiTexts.Get("close");
        try {
            // the game's own word once its localizer has run (the prefab text is English until then): else UiKit's translation
            var donor = templates.CloseButton();
            var donorText = donor != null ? donor.GetComponentInChildren<TMP_Text>(true) : null;
            string? own = donorText != null ? donorText.text : null;
            if (!string.IsNullOrWhiteSpace(own) && (own != "Close" || UiTexts.Language.StartsWith("en", StringComparison.Ordinal))) text = own!;
        }
        catch { /* keep UiKit's text */ }

        var close = UiGuard.Func("window.close-native", () =>
            Native.NativeButton.CreateLabel(templates, Root, "DM Window Close", text, 20f, Close), _scope.Id);
        if (close?.Rt == null) {
            close?.Destroy();
            return false;
        }
        var rt = close.Rt;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-NativeCloseMargin, NativeCloseMargin);
        rt.SetAsLastSibling();
        _nativeClose = close;
        return true;
    }

    private void SetBodyBottom() {
        if (_body == null || !_body.IsAlive || _body.Root == null) return;
        UiGuard.Run("window.body-bottom", () => _body.Root.offsetMin = new Vector2(Side, BottomInset), _scope.Id);
    }

    /// <summary>Changes the corner ornament of the managed frame. A window dressed in the game's Settings frame keeps the game's ornament.</summary>
    public UiWindow Ornament(OrnamentStyle style) {
        if (!IsAlive) return this;
        _ornamentStyle = style;
        if (_ornament == null || _native) return this;

        var sprite = UiGuard.Func("window.ornament", () => _scope.Runtime.Theme.Ornament(style), _scope.Id);
        _ornament.sprite = sprite;
        _ornament.enabled = sprite != null;
        return this;
    }

    public UiWindow OnClose(Action? action) {
        _onClose = action;
        return this;
    }

    public void Show() {
        if (!IsAlive || Root == null) return;
        UiGuard.Run("window.show", () => Root.gameObject.SetActive(true), _scope.Id);
    }

    public void Hide() {
        if (!IsAlive || Root == null) return;
        UiGuard.Run("window.hide", () => Root.gameObject.SetActive(false), _scope.Id);
    }

    public void Toggle() {
        if (!IsAlive || Root == null) return;
        UiGuard.Run("window.toggle", () => Root.gameObject.SetActive(!Root.gameObject.activeSelf), _scope.Id);
    }

    public void BringToFront() {
        if (!IsAlive || Root == null) return;
        UiGuard.Run("window.bring-to-front", () => Root.SetAsLastSibling(), _scope.Id);
    }

    public void Fullscreen() {
        if (!_fullscreenable || _fullscreen || !IsAlive) return;

        UiGuard.Run("window.fullscreen", () => {
            SaveNormal();
            _fullscreen = true;
            _fittedTo = default;
            ApplyFullscreenLayout();
            UpdateFullscreenButton();
            _drag?.SetCanDrag(false);
            BringToFront();
        }, _scope.Id);
    }

    public void Restore() {
        if (!_fullscreen || !IsAlive || Root == null) return;

        UiGuard.Run("window.restore", () => {
            _fullscreen = false;
            _fittedTo = default;

            if (_hasNormal) {
                Root.anchorMin = _normalAnchorMin;
                Root.anchorMax = _normalAnchorMax;
                Root.pivot = _normalPivot;
                Root.anchoredPosition = _normalPosition;
                Root.sizeDelta = _normalSize;
            }
            else {
                ApplyNormalLayout();
            }

            _fittedTo = default;
            FitToScreen();
            UpdateFullscreenButton();
            _drag?.SetCanDrag(_draggable);
        }, _scope.Id);
    }

    public void Close() {
        if (_closed) return;
        _closed = true;

        UiGuard.Callback("window.close", _onClose);
        Dispose();
    }

    public override void Dispose() {
        _closed = true;
        UnlistenFromLayerChanges();

        if (_drag != null) {
            UiGuard.Run("window.drag-cleanup", () => UiFactory.Destroy(_drag), _scope.Id);
            _drag = null;
        }

        _closeButton = null;
        _fullscreenButton = null;
        _titleButtons = null;
        _titleStrip = null;
        _titleText = null;
        _onClose = null;
        LiveWindows.Remove(this);

        UiGuard.Run("window.untrack", () => _scope.RemoveOwned(this), _scope.Id);
        base.Dispose();
    }

    internal void FinalizeBuild() {
        if (!IsAlive) return;

        UiGuard.Run("window.finalize", () => {
            ApplyNormalLayout();
            ApplyDraggable();
            ApplySorting();
        }, _scope.Id);
    }

    internal void HandleDoubleClick() {
        if (!_fullscreenable) return;
        if (_fullscreen) Restore();
        else Fullscreen();
    }

    internal bool CanDragNow => _draggable && !_fullscreen;

    private void EnsureTitle() {
        if (_titleStrip != null || !IsAlive) return;

        try {
            CreateTitle();
        }
        catch (Exception e) {
            UiGuard.Report("window.title", e, _scope.Id);
            if (_titleStrip != null) UiGuard.Run("window.title-cleanup", () => UiFactory.Destroy(_titleStrip.gameObject), _scope.Id);
            _titleStrip = null;
            _titleText = null;
            _titleButtons = null;
            _closeButton = null;
            SetBodyTop();
        }
    }

    private void CreateTitle() {
        if (Root == null) return;

        _titleStrip = UiFactory.NewRect("DM Title Bar", Root);
        _titleStrip.anchorMin = new Vector2(0f, 1f);
        _titleStrip.anchorMax = new Vector2(1f, 1f);
        _titleStrip.pivot = new Vector2(0.5f, 1f);
        SetTitleInsets();

        var layout = _titleStrip.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 8f;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;

        _titleText = UiFactory.AddText(_titleStrip, "DM Title", string.Empty, 20f,
                                       TextAlignmentOptions.MidlineLeft, _scope.Runtime.Theme);
        _titleText.enableWordWrapping = false;
        _titleText.overflowMode = TextOverflowModes.Ellipsis;
        if (_native) ApplyHeaderStyle(_titleText);

        var titleLayout = UiFactory.Layout(_titleText.rectTransform);
        if (titleLayout != null) {
            titleLayout.minWidth = 0f;
            titleLayout.preferredWidth = 0f;
            titleLayout.flexibleWidth = 1f;
        }

        var watcher = _titleText.gameObject.AddComponent<WidthWatcher>();
        watcher.Bind(_titleText);

        var buttons = UiFactory.NewRect("DM Title Buttons", _titleStrip);
        var buttonLayout = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
        buttonLayout.spacing = 6f;
        buttonLayout.childAlignment = TextAnchor.MiddleRight;
        buttonLayout.childControlWidth = true;
        buttonLayout.childControlHeight = true;
        buttonLayout.childForceExpandWidth = false;
        buttonLayout.childForceExpandHeight = !_native;   // the game's buttons keep their own height in the taller header-style strip

        var buttonsElement = UiFactory.Layout(buttons);
        if (buttonsElement != null) buttonsElement.flexibleWidth = 0f;

        _titleButtons = new UiContainer(buttons, buttonLayout, _scope.Runtime.Theme, _scope.Runtime, textSizedButtons: true);
        _titleButtons.ChildAdded = EnsureCloseLast;
        SetBodyTop();
    }

    /// <summary>
    /// The title in the style of the Settings panels' headings (their header prefab: font, material, colour, size), centred and shrunk to fit.
    /// Font and material are taken together from the donor (a mismatched pair draws garbled letters).
    /// </summary>
    private void ApplyHeaderStyle(TextMeshProUGUI text) {
        try {
            var header = _scope.Runtime.Templates.HeaderText();
            float size = 30f;
            if (header != null) {
                if (header.font != null) {
                    text.font = header.font;
                    text.fontSharedMaterial = header.fontSharedMaterial != null ? header.fontSharedMaterial : header.font.material;
                }
                text.color = header.color;
                text.fontStyle = header.fontStyle;
                size = header.enableAutoSizing ? header.fontSizeMax : header.fontSize;
            }
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = true;
            text.fontSizeMin = 16f;
            text.fontSizeMax = Mathf.Clamp(size, 22f, 34f);
        }
        catch (Exception e) { UiLog.Once("window:title-style", "window title style: " + e.Message); }
    }

    private void EnsureCloseLast() {
        if (_closeButton != null && _closeButton.IsAlive && _closeButton.Root != null)
            UiGuard.Run("window.close-order", () => _closeButton.Root.SetAsLastSibling(), _scope.Id);
    }

    private void SetTitleInsets() {
        if (_titleStrip == null) return;

        // The layout already reserves the close button's width inside the strip. Reserving it again here
        // pushed the button a whole button-width away from the window's right padding.
        float top = _native ? NativeTitleTop : TitleTop, height = _native ? NativeTitleHeight : TitleHeight;
        _titleStrip.offsetMin = new Vector2(Side, -(top + height));
        _titleStrip.offsetMax = new Vector2(-Side, -top);
        SetBodyTop();
    }

    private void SetBodyTop() {
        if (_body == null || !_body.IsAlive || _body.Root == null) return;
        float top = _native
            ? (_titleStrip != null ? NativeTitleTop + NativeTitleHeight + TitleGap : NativeSide)
            : (_titleStrip != null ? Padding + TitleTop + TitleHeight + TitleGap : Padding);
        UiGuard.Run("window.body-top", () => _body.Root.offsetMax = new Vector2(-Side, -top), _scope.Id);
    }

    /// <summary>Keeps every live normal window inside the current canvas after a resolution or aspect-ratio change.</summary>
    internal static void FitAllToScreen() {
        if (LiveWindows.Count == 0) return;
        for (int i = LiveWindows.Count - 1; i >= 0; i--) {
            var window = LiveWindows[i];
            if (window == null || !window.IsAlive) {
                LiveWindows.RemoveAt(i);
                continue;
            }
            window.FitToScreen();
        }
    }

    private void FitToScreen() {
        if (!IsAlive || _fullscreen || Root == null) return;

        var parent = Root.parent != null ? Root.parent.TryCast<RectTransform>() : null;
        if (parent == null) return;
        var size = parent.rect.size;
        if (size.x < 1f || size.y < 1f) return;
        if (_fittedTo == size) return;

        var windowSize = Root.sizeDelta;
        windowSize.x = Mathf.Min(windowSize.x, size.x);
        windowSize.y = Mathf.Min(windowSize.y, size.y);
        var position = Root.anchoredPosition;
        position.x = Mathf.Clamp(position.x, 0f, Mathf.Max(0f, size.x - windowSize.x));
        position.y = Mathf.Clamp(position.y, -Mathf.Max(0f, size.y - windowSize.y), 0f);

        Root.sizeDelta = windowSize;
        Root.anchoredPosition = position;
        _fittedTo = size;
    }

    private void UpdateFullscreenButton() {
        if (_fullscreenButton == null || !_fullscreenButton.IsAlive) return;
        _fullscreenButton.Text(_fullscreen ? UiTexts.Get("window") : UiTexts.Get("fullscreen"));
    }

    private void ApplyNormalLayout() {
        if (!IsAlive || _fullscreen || Root == null) return;

        _fittedTo = default;
        Root.anchorMin = Root.anchorMax = new Vector2(0f, 1f);
        Root.pivot = new Vector2(0f, 1f);
        Root.anchoredPosition = new Vector2(_position.x, -_position.y);
        Root.sizeDelta = new Vector2(OuterWidth, OuterHeight);
        FitToScreen();
    }

    private void ApplyFullscreenLayout() {
        if (!IsAlive || Root == null) return;

        Root.anchorMin = Vector2.zero;
        Root.anchorMax = Vector2.one;
        Root.pivot = new Vector2(0.5f, 0.5f);
        Root.offsetMin = Vector2.zero;
        Root.offsetMax = Vector2.zero;
    }

    private void SaveNormal() {
        if (Root == null) return;

        _normalAnchorMin = Root.anchorMin;
        _normalAnchorMax = Root.anchorMax;
        _normalPivot = Root.pivot;
        _normalPosition = Root.anchoredPosition;
        _normalSize = Root.sizeDelta;
        _hasNormal = true;
    }

    private void ApplyDraggable() {
        if (!IsAlive || Root == null) return;

        UiGuard.Run("window.drag", () => {
            if (_draggable) {
                if (_drag == null) {
                    _drag = Root.gameObject.AddComponent<WindowDragHandler>();
                    WindowDragRegistry.Bind(_drag, BringToFront, HandleDoubleClick);
                    _drag.Bind(Root, Padding);
                    _drag.SetCanDrag(!_fullscreen);
                }
                else {
                    _drag.enabled = true;
                    _drag.SetCanDrag(!_fullscreen);
                }
            }
            else if (_drag != null) {
                // Keep the component and its EventTrigger alive: removing a component does not remove
                // the trigger entries it registered. Disabling it is enough and can be reversed later.
                _drag.SetCanDrag(false);
                _drag.enabled = false;
            }
        }, _scope.Id);
    }

    private void ListenForLayerChanges() {
        if (_ordersListening || _sortingOrder == null) return;

        _ordersListening = true;
        try { _scope.Runtime.Layers.OrdersChanged += ApplySorting; }
        catch (Exception e) {
            _ordersListening = false;
            UiGuard.Report("window.sorting.listen", e, _scope.Id);
        }
    }

    private void UnlistenFromLayerChanges() {
        if (!_ordersListening) return;

        _ordersListening = false;
        try { _scope.Runtime.Layers.OrdersChanged -= ApplySorting; }
        catch (Exception e) {
            UiGuard.Report("window.sorting.unlisten", e, _scope.Id);
        }
    }

    private void ApplySorting() {
        if (!IsAlive || Root == null) return;

        try {
            var canvas = Root.gameObject.GetComponent<Canvas>();
            var raycaster = Root.gameObject.GetComponent<GraphicRaycaster>();

            if (_sortingOrder == null) {
                if (canvas != null) UiFactory.Destroy(canvas);
                if (raycaster != null) UiFactory.Destroy(raycaster);
                return;
            }

            if (canvas == null) canvas = Root.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = _scope.Runtime.Layers.OrderFor(_layer) + _sortingOrder.Value;

            if (raycaster == null) Root.gameObject.AddComponent<GraphicRaycaster>();
        }
        catch (Exception e) {
            UiGuard.Report("window.sorting", e, _scope.Id);
        }
    }
}
