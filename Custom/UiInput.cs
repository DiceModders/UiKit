using System;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UIImage = UnityEngine.UI.Image;

namespace DiceModders.UiKit.Custom;

/// <summary>
/// A one-line text field (TextMeshPro input field) in the game's font, on the game's dark button art. <see cref="Value"/> is the current text.
/// </summary>
public sealed class UiInput : UiElement {
    private const float Height = 31.75f;   // sliced Button-1 art: a hair below 32 (no hairlines)

    private readonly TMP_InputField _field;
    private Action<string>? _changed;

    private UiInput(RectTransform root, TMP_InputField field) : base(root) => _field = field;

    /// <summary>The text in the field.</summary>
    public string Value {
        get => _field != null ? _field.text ?? string.Empty : string.Empty;
        set { if (_field != null) UiGuard.Run("input.value", () => _field.SetTextWithoutNotify(value ?? string.Empty)); }
    }

    internal static UiInput? Create(UiContainer parent, string? value, Action<string>? onChanged, string? placeholder) {
        var theme = parent.Theme;
        // built switched off: the input field wakes up only once its text parts are set
        var root = UiFactory.NewRect("DM Input", parent.Root);
        root.gameObject.SetActive(false);
        try {
            var background = root.gameObject.AddComponent<UIImage>();
            background.sprite = theme.Button(AssetCatalog.ButtonVariant.Regular, AssetCatalog.ButtonState.Disabled);
            background.type = background.sprite != null ? UIImage.Type.Sliced : UIImage.Type.Simple;
            background.color = background.sprite != null ? Color.white : new Color(0.12f, 0.10f, 0.08f, 0.9f);
            background.raycastTarget = true;

            var area = UiFactory.NewRect("DM Text Area", root);
            UiFactory.Stretch(area);
            area.offsetMin = new Vector2(10f, 3f);
            area.offsetMax = new Vector2(-10f, -3f);
            area.gameObject.AddComponent<RectMask2D>();

            var hint = UiFactory.AddText(area, "DM Placeholder", placeholder, 16f, TextAlignmentOptions.MidlineLeft, theme);
            UiFactory.Stretch(hint.rectTransform);
            hint.fontStyle = FontStyles.Italic;
            hint.color = new Color(0.80f, 0.76f, 0.70f, 0.6f);
            hint.enableWordWrapping = false;

            var text = UiFactory.AddText(area, "DM Text", string.Empty, 16f, TextAlignmentOptions.MidlineLeft, theme);
            UiFactory.Stretch(text.rectTransform);
            text.enableWordWrapping = false;
            text.richText = false;

            var field = root.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = hint;
            field.targetGraphic = background;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = 64;
            field.richText = false;
            field.caretColor = theme.TextColor;
            field.customCaretColor = true;
            field.selectionColor = new Color(1f, 0.82f, 0.45f, 0.35f);
            var font = theme.Font;
            if (font != null) field.fontAsset = font;
            field.SetTextWithoutNotify(value ?? string.Empty);

            var layout = UiFactory.Layout(root);
            if (layout != null) {
                layout.minHeight = layout.preferredHeight = Height;
                layout.minWidth = 80f;
                layout.flexibleWidth = 1f;
                layout.flexibleHeight = 0f;
            }

            var input = new UiInput(root, field) { _changed = onChanged };
            Action<string> handler = input.OnChanged;
            var native = DelegateSupport.ConvertDelegate<UnityAction<string>>(handler);
            field.onValueChanged.AddListener(native);
            Native.Il2CppDelegates.Hold(root.gameObject, new object?[] { handler, native });

            root.gameObject.SetActive(true);
            return input;
        }
        catch (Exception e) {
            UiGuard.Report("input.create", e);
            UiFactory.Destroy(root.gameObject);
            return null;
        }
    }

    private void OnChanged(string value) {
        var changed = _changed;
        if (changed != null) UiGuard.Callback("input.changed", () => changed(value ?? string.Empty));
    }

    /// <summary>Lets the player type (default on).</summary>
    public UiInput Interactable(bool on = true) {
        if (_field != null) UiGuard.Run("input.interactable", () => _field.interactable = on);
        return this;
    }
}
