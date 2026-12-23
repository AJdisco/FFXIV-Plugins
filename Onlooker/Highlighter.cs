using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Interface.Utility;

namespace Onlooker;

/// <summary>Colours names and draws rings at people's feet.</summary>
internal sealed class Highlighter : IDisposable
{
    private const int RingPoints = 40;
    private readonly Plugin plugin;

    public Highlighter(Plugin plugin)
    {
        this.plugin = plugin;
        Plugin.NamePlateGui.OnNamePlateUpdate += this.OnNamePlateUpdate;
        Plugin.PluginInterface.UiBuilder.Draw += this.DrawRings;
    }

    public void Dispose()
    {
        Plugin.PluginInterface.UiBuilder.Draw -= this.DrawRings;
        Plugin.NamePlateGui.OnNamePlateUpdate -= this.OnNamePlateUpdate;
        Plugin.NamePlateGui.RequestRedraw(); // Puts the original colours back.
    }

    private void OnNamePlateUpdate(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> handlers)
    {
        if (Plugin.ClientState.IsPvPExcludingDen)
            return;

        foreach (var handler in handlers)
        {
            if (handler.NamePlateKind == NamePlateKind.PlayerCharacter
                && handler.PlayerCharacter is { } player
                && this.NameColour(player) is { } colour)
            {
                handler.TextColor = ImGui.ColorConvertFloat4ToU32(colour);
            }
        }
    }

    private Vector4? NameColour(IPlayerCharacter player)
    {
        var config = this.plugin.Config;
        var key = Plugin.KeyOf(player);
        if (this.plugin.Tracker.Find(key) is { } person)
        {
            if (person.IsCurrent && config.ColourCurrentName)
                return config.CurrentColour;
            if (!person.IsCurrent && config.ColourRecentName)
                return config.RecentColour;
        }

        return config.ColourLoggedName && this.plugin.Store.Find(key) != null ? config.LoggedColour : null;
    }

    private void DrawRings()
    {
        var config = this.plugin.Config;
        if ((!config.RingCurrent && !config.RingRecent) || Plugin.ClientState.IsPvPExcludingDen)
            return;

        var drawList = ImGui.GetBackgroundDrawList();
        foreach (var person in this.plugin.Tracker.People)
        {
            if (!(person.IsCurrent ? config.RingCurrent : config.RingRecent))
                continue;

            // Object ids are reused, so check it is still the same player.
            if (Plugin.ObjectTable.SearchById(person.GameObjectId) is not IPlayerCharacter player
                || Plugin.KeyOf(player) != person.Key)
                continue;

            DrawRing(
                drawList,
                player.Position,
                player.HitboxRadius + 0.2f,
                ImGui.ColorConvertFloat4ToU32(person.IsCurrent ? config.CurrentColour : config.RecentColour),
                config.RingThickness * ImGuiHelpers.GlobalScale);
        }
    }

    private static void DrawRing(ImDrawListPtr drawList, Vector3 centre, float radius, uint colour, float thickness)
    {
        Span<Vector2> points = stackalloc Vector2[RingPoints];
        for (var i = 0; i < RingPoints; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / RingPoints);
            var world = centre + new Vector3(cos * radius, 0.05f, sin * radius);
            if (!Plugin.GameGui.WorldToScreen(world, out points[i], out _))
                return; // Partly behind the camera.
        }

        for (var i = 0; i < RingPoints; i++)
            drawList.AddLine(points[i], points[(i + 1) % RingPoints], colour, thickness);
    }
}
