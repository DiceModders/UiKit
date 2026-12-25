using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

namespace DiceModders.UiKit.Native;

internal enum SettingsRowKind {
    Header,
    Toggle,
    Slider,
    Dropdown,
    Button,
    Buttons,
    Stepper,
    Info,
    Key,
    Section,
    Feature,
}

internal readonly struct SettingsButtonDefinition {
    public SettingsButtonDefinition(string? text, Action? clicked) {
        Text = string.IsNullOrWhiteSpace(text) ? "OK" : text!;
        Clicked = clicked;
    }

    public string Text { get; }
    public Action? Clicked { get; }
}

/// <summary>
/// A row in a mod-created settings tab or in a block added to one of the game's built-in Settings tabs. The row keeps its
/// value and callback while the settings screen is rebuilt on a scene change; only the native visual is recreated.
/// </summary>
public sealed class SettingsRowHandle {
    private readonly string _ownerId;

    internal SettingsRowHandle(string ownerId, SettingsRowKind kind, string? label) {
        _ownerId = ownerId;
        Kind = kind;
        Label = label ?? string.Empty;
    }

    internal SettingsRowKind Kind { get; }

    /// <summary>The row's label (the text of a header).</summary>
    public string Label { get; }

    /// <summary>True for a row that is only a heading (a block's title, <c>AddHeader</c>, <c>AddSection</c>).</summary>
    public bool IsHeader => Kind is SettingsRowKind.Header or SettingsRowKind.Section;

    /// <summary>The text of <see cref="SetTooltip"/>, or null.</summary>
    public string? Tooltip { get; private set; }

    /// <summary>True for a row with one button (<see cref="Click"/> runs it).</summary>
    public bool HasButton => Kind == SettingsRowKind.Button || (Kind == SettingsRowKind.Feature && Clicked != null);

    internal bool BoolValue;
    internal float FloatValue;
    internal float Min;
    internal float Max = 1f;
    internal bool WholeNumbers;
    internal string Format = "0.##";
    internal List<string> Options = new();
    internal int Index;
    internal string ButtonText = "Open";
    internal bool HasToggle;
    internal bool Enabled = true;
    internal bool ButtonEnabled = true;
    internal bool Visible = true;
    internal string Text = string.Empty;
    internal Func<string>? TextProvider;

    internal List<SettingsButtonDefinition> Buttons = new();

    internal Action<bool>? BoolChanged;
    internal Action<float>? FloatChanged;
    internal Action<int>? IntChanged;
    internal Action? Clicked;

    internal SettingsRowView? View;

    /// <summary>True while this row has a live native control.</summary>
    public bool IsAttached => View != null && View.IsAlive;

    internal void Attach(SettingsRowView? view) {
        View = view;
        if (view == null) return;
        UiGuard.Run("settings.row.text", RefreshTextInternal, _ownerId);
        UiGuard.Run("settings.row.enabled", ApplyEnabled, _ownerId);
        UiGuard.Run("settings.row.visible", () => {
            if (view.Go != null) view.Go.SetActive(Visible);
        }, _ownerId);
        if (Tooltip != null) UiGuard.Run("settings.row.tooltip", ApplyTooltip, _ownerId);
    }

    internal void ResetView() => View = null;

    internal void RefreshText() => UiGuard.Run("settings.row.text", RefreshTextInternal, _ownerId);

    internal string ReadText() {
        if (TextProvider == null) return Text;
        try { return TextProvider() ?? string.Empty; }
        catch (Exception e) {
            UiLog.Once("settings:text:" + _ownerId, "settings value text: " + e.Message);
            return Text;
        }
    }

    private void RefreshTextInternal() {
        if (Kind is not (SettingsRowKind.Info or SettingsRowKind.Stepper)) return;
        string text = ReadText();
        View?.SetText(text);
    }

    public SettingsRowHandle SetValue(bool value) {
        if (Kind is not (SettingsRowKind.Toggle or SettingsRowKind.Feature)) return this;
        BoolValue = value;
        UiGuard.Run("settings.row.value", () => View?.SetBool(value), _ownerId);
        return this;
    }

    public SettingsRowHandle SetValue(float value) {
        if (Kind != SettingsRowKind.Slider) return this;
        float next = Mathf.Clamp(UiGuard.Finite(value, FloatValue), Min, Max);
        if (WholeNumbers) next = Mathf.Round(next);
        FloatValue = next;
        UiGuard.Run("settings.row.value", () => View?.SetFloat(FloatValue), _ownerId);
        return this;
    }

    public SettingsRowHandle SetValue(int index) {
        if (Kind != SettingsRowKind.Dropdown) return this;
        Index = Mathf.Clamp(index, 0, Mathf.Max(0, Options.Count - 1));
        UiGuard.Run("settings.row.value", () => View?.SetIndex(Index), _ownerId);
        return this;
    }

    /// <summary>Replaces the choices of a Dropdown row (e.g. a list of saved files) and selects <paramref name="index"/>; other rows are left unchanged.</summary>
    public SettingsRowHandle SetOptions(IEnumerable<string>? options, int index = 0) {
        if (Kind != SettingsRowKind.Dropdown) return this;
        Options = options != null ? new List<string>(options) : new List<string>();
        Index = Mathf.Clamp(index, 0, Mathf.Max(0, Options.Count - 1));
        UiGuard.Run("settings.row.options", () => View?.Dropdown?.SetOptions(Options, Index), _ownerId);
        return this;
    }

    /// <summary>Updates the displayed text of an Info or Stepper row. The stepper's value provider still wins on its next refresh.</summary>
    public SettingsRowHandle SetText(string? text) {
        if (Kind is not (SettingsRowKind.Info or SettingsRowKind.Stepper or SettingsRowKind.Key)) return this;
        Text = text ?? string.Empty;
        UiGuard.Run("settings.row.text", () => View?.SetText(Text), _ownerId);
        return this;
    }

    /// <summary>
    /// Changes the caption of a Button row's button, or of button <paramref name="index"/> of a Buttons row (for example a key binding that shows the
    /// current key). Other row kinds are left unchanged.
    /// </summary>
    public SettingsRowHandle SetButtonText(string? text, int index = 0) {
        string caption = string.IsNullOrWhiteSpace(text) ? "OK" : text!;
        if (Kind is SettingsRowKind.Button or SettingsRowKind.Feature) {
            ButtonText = caption;
            UiGuard.Run("settings.row.button", () => View?.Button?.SetText(caption), _ownerId);
        }
        else if (Kind == SettingsRowKind.Buttons && index >= 0 && index < Buttons.Count) {
            Buttons[index] = new SettingsButtonDefinition(caption, Buttons[index].Clicked);
            UiGuard.Run("settings.row.button", () => {
                if (View != null && index < View.Buttons.Count) View.Buttons[index].SetText(caption);
            }, _ownerId);
        }
        return this;
    }

    /// <summary>Whether the player can use the row's control. On a feature row: its tick box (the button has <see cref="SetButtonEnabled"/>).</summary>
    public SettingsRowHandle SetEnabled(bool enabled = true) {
        Enabled = enabled;
        UiGuard.Run("settings.row.enabled", ApplyEnabled, _ownerId);
        return this;
    }

    /// <summary>Whether the button of a feature row can be clicked; other rows are left unchanged.</summary>
    public SettingsRowHandle SetButtonEnabled(bool enabled = true) {
        if (Kind != SettingsRowKind.Feature) return this;
        ButtonEnabled = enabled;
        UiGuard.Run("settings.row.enabled", ApplyEnabled, _ownerId);
        return this;
    }

    /// <summary>Shows a text in the game's tooltip while the pointer rests on the row (a description without a paragraph under it); null removes it.</summary>
    public SettingsRowHandle SetTooltip(string? text) {
        Tooltip = string.IsNullOrWhiteSpace(text) ? null : text;
        UiGuard.Run("settings.row.tooltip", ApplyTooltip, _ownerId);
        return this;
    }

    /// <summary>Runs the action of the row's button, as if the player clicked it. Nothing happens on a row without one (<see cref="HasButton"/>).</summary>
    public void Click() {
        if (!HasButton) return;
        try { Clicked?.Invoke(); }
        catch (Exception e) { UiGuard.Report("settings.button", e, _ownerId); }
    }

    public SettingsRowHandle SetVisible(bool visible = true) {
        Visible = visible;
        UiGuard.Run("settings.row.visible", () => {
            if (View?.Go != null) View.Go.SetActive(visible);
        }, _ownerId);
        return this;
    }

    private void ApplyEnabled() {
        if (Kind == SettingsRowKind.Feature) {
            View?.Toggle?.SetInteractable(Enabled);
            View?.Button?.SetInteractable(ButtonEnabled);
        }
        else View?.SetEnabled(Enabled);
    }

    private void ApplyTooltip() {
        if (View?.Go != null) NativeTooltip.Set(View.Go, Tooltip);
    }
}
