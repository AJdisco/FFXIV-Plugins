using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Onlooker.Core;

namespace Onlooker.Windows;

/// <summary>The small live window.</summary>
internal sealed class MiniWindow : Window
{
    private readonly Plugin plugin;

    public MiniWindow(Plugin plugin)
        : base("Onlookers###OnlookerMini")
    {
        this.plugin = plugin;
        this.Size = new Vector2(250, 180);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(170, 70),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        this.RespectCloseHotkey = false;
        this.DisableWindowSounds = true;
        this.IsOpen = true;
    }

    // The window stays registered as open. Whether it shows is decided by the saved setting.
    public override bool DrawConditions() =>
        this.plugin.Config.ShowMini
        && Plugin.ObjectTable.LocalPlayer != null
        && !Plugin.ClientState.IsPvPExcludingDen
        && (!this.plugin.Config.MiniHideWhenEmpty || this.AnyoneToShow());

    public override void PreDraw()
    {
        this.BgAlpha = this.plugin.Config.MiniOpacity;
        this.Flags = ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoCollapse;
        if (this.plugin.Config.MiniLocked)
            this.Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoTitleBar;
    }

    public override void OnClose()
    {
        this.plugin.Config.ShowMini = false;
        this.plugin.Config.Save();
        this.IsOpen = true;
    }

    public override void Draw()
    {
        var shown = 0;
        Onlooking? target = null;

        foreach (var person in this.plugin.Tracker.People)
        {
            if (!this.ShouldShow(person))
                continue;
            shown++;
            if (this.DrawPerson(person))
                target = person;
        }

        if (shown == 0)
            ImGui.TextDisabled("Nobody has targeted you lately.");

        using (var popup = ImRaii.ContextPopup("##menu", ImGuiPopupFlags.MouseButtonRight | ImGuiPopupFlags.NoOpenOverItems))
        {
            if (popup)
            {
                if (ImGui.MenuItem("Open log"))
                    this.plugin.ToggleLog();
                if (ImGui.MenuItem("Settings"))
                    this.plugin.ToggleConfig();
                if (ImGui.MenuItem("Clear recent"))
                {
                    this.plugin.Tracker.ClearRecent();
                    Plugin.NamePlateGui.RequestRedraw();
                }
            }
        }

        if (target != null && Plugin.FindNearby(target.Key) is { } player)
            Plugin.TargetManager.Target = player;
    }

    private bool ShouldShow(Onlooking person) =>
        person.IsCurrent
        || DateTime.UtcNow - person.LastUtc <= TimeSpan.FromMinutes(this.plugin.Config.RecentMinutes);

    private bool AnyoneToShow()
    {
        foreach (var person in this.plugin.Tracker.People)
        {
            if (this.ShouldShow(person))
                return true;
        }

        return false;
    }

    /// <returns>True if the row was clicked.</returns>
    private bool DrawPerson(Onlooking person)
    {
        var config = this.plugin.Config;
        var record = this.plugin.Store.Find(person.Key);
        using var id = ImRaii.PushId($"{person.Key.Name}@{person.Key.WorldId}");
        using var colour = ImRaii.PushColor(ImGuiCol.Text, person.IsCurrent ? config.CurrentColour : config.RecentColour);

        var clicked = ImGui.Selectable("##row");
        var hovered = ImGui.IsItemHovered();
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            this.plugin.OpenLogFor(person.Key);

        // Icon as well as colour, so the two states are easy to tell apart.
        ImGui.SameLine(ImGui.GetStyle().WindowPadding.X);
        using (ImRaii.PushFont(UiBuilder.IconFont))
            ImGui.Text((person.IsCurrent ? FontAwesomeIcon.Eye : FontAwesomeIcon.Clock).ToIconString());

        ImGui.SameLine(ImGui.GetStyle().WindowPadding.X + (24 * ImGuiHelpers.GlobalScale));
        ImGui.Text(person.Key.Name);

        var time = person.IsCurrent
            ? Text.Duration(DateTime.UtcNow - person.SinceUtc)
            : Text.Ago(person.LastUtc);
        ImGui.SameLine();
        var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(time).X;
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), right));
        ImGui.Text(time);

        if (!hovered)
            return clicked;

        colour.Pop();
        using var tooltip = ImRaii.Tooltip();
        ImGui.Text($"{person.Key.Name} ({person.World})");
        if (record != null)
        {
            ImGui.Text($"Targeted you {record.TimesTargeted}x, whispered {record.TimesWhispered}x");
            if (record.Notes.Length > 0)
            {
                using var wrap = ImRaii.TextWrapPos(300 * ImGuiHelpers.GlobalScale);
                ImGui.TextWrapped(record.Notes);
            }
        }

        ImGui.TextDisabled("Click to target. Right-click for notes.");
        return clicked;
    }
}
