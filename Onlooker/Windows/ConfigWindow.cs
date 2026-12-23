using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace Onlooker.Windows;

internal sealed class ConfigWindow : Window
{
    private readonly Plugin plugin;
    private bool unsaved;

    public ConfigWindow(Plugin plugin)
        : base("Onlooker settings###OnlookerConfig", ImGuiWindowFlags.AlwaysAutoResize)
    {
        this.plugin = plugin;
    }

    public override void Draw()
    {
        var c = this.plugin.Config;

        Heading("Tracking");
        this.Check("Ignore party and alliance members", c.IgnoreParty, v => c.IgnoreParty = v,
            "Healers would otherwise fill the log. Whispers are always logged.");
        this.Check("Ignore friends", c.IgnoreFriends, v => c.IgnoreFriends = v);
        this.Check("Pause in duties", c.PauseInDuty, v => c.PauseInDuty = v);
        this.Slider("Same look if back within (seconds)", c.MergeSeconds, 0, 600, v => c.MergeSeconds = v,
            "Someone who looks away and back within this time is counted once.");
        ImGui.TextDisabled("Targeting is never tracked in PvP.");

        Heading("Live window");
        this.Check("Show live window", c.ShowMini, v => c.ShowMini = v);
        this.Check("Hide when empty", c.MiniHideWhenEmpty, v => c.MiniHideWhenEmpty = v);
        this.Check("Lock position and size", c.MiniLocked, v => c.MiniLocked = v);
        this.Slider("Keep people for (minutes)", c.RecentMinutes, 1, 120, v => c.RecentMinutes = v);
        var opacity = c.MiniOpacity;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderFloat("Background opacity", ref opacity, 0f, 1f, "%.2f"))
        {
            c.MiniOpacity = opacity;
            this.unsaved = true;
        }

        Heading("Name colours");
        this.Check("Targeting me now", c.ColourCurrentName, v => c.ColourCurrentName = v);
        this.Colour("##current", c.CurrentColour, v => c.CurrentColour = v);
        this.Check("Targeted me recently", c.ColourRecentName, v => c.ColourRecentName = v);
        this.Colour("##recent", c.RecentColour, v => c.RecentColour = v);
        this.Check("Anyone in my log", c.ColourLoggedName, v => c.ColourLoggedName = v);
        this.Colour("##logged", c.LoggedColour, v => c.LoggedColour = v);

        Heading("Ground rings");
        this.Check("Ring around people targeting me now", c.RingCurrent, v => c.RingCurrent = v);
        this.Check("Ring around recent people", c.RingRecent, v => c.RingRecent = v);
        var thickness = c.RingThickness;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderFloat("Ring thickness", ref thickness, 1f, 10f, "%.1f"))
        {
            c.RingThickness = thickness;
            this.unsaved = true;
        }

        // Saves when the mouse is released, not on every step of a drag.
        if (this.unsaved && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            this.unsaved = false;
            this.plugin.SettingsChanged();
        }
    }

    private static void Heading(string text)
    {
        ImGui.Spacing();
        ImGui.Text(text);
        ImGui.Separator();
    }

    private static void Hint(string? hint)
    {
        if (hint != null && ImGui.IsItemHovered())
            ImGui.SetTooltip(hint);
    }

    private void Check(string label, bool value, Action<bool> set, string? hint = null)
    {
        if (ImGui.Checkbox(label, ref value))
        {
            set(value);
            this.plugin.SettingsChanged();
        }

        Hint(hint);
    }

    private void Slider(string label, int value, int min, int max, Action<int> set, string? hint = null)
    {
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt(label, ref value, min, max))
        {
            set(Math.Clamp(value, min, max));
            this.unsaved = true;
        }

        Hint(hint);
    }

    private void Colour(string id, Vector4 value, Action<Vector4> set)
    {
        ImGui.SameLine(260 * ImGuiHelpers.GlobalScale);
        if (ImGui.ColorEdit4(id, ref value, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha))
        {
            set(value);
            this.unsaved = true;
        }
    }
}
