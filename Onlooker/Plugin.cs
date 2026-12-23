using System;
using System.Collections.Generic;
using System.IO;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using Lumina.Excel.Sheets;
using Onlooker.Core;
using Onlooker.Windows;

namespace Onlooker;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ITargetManager TargetManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static INamePlateGui NamePlateGui { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/onlooker";
    private static readonly TimeSpan SampleEvery = TimeSpan.FromMilliseconds(100);

    private readonly WindowSystem windowSystem = new("Onlooker");
    private readonly LogWindow logWindow;
    private readonly MiniWindow miniWindow;
    private readonly ConfigWindow configWindow;
    private readonly WhisperListener whispers;
    private readonly Highlighter highlighter;
    private readonly List<Sighting> sightings = [];
    private DateTime nextSample;
    private int lastLoggedCount = -1;

    public Plugin()
    {
        this.Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.Store = new EncounterStore(
            Path.Combine(PluginInterface.GetPluginConfigDirectory(), "log.json"),
            (ex, message) => Log.Error(ex, message));
        this.Tracker = new TargetTracker(this.Store);

        this.logWindow = new LogWindow(this);
        this.miniWindow = new MiniWindow(this);
        this.configWindow = new ConfigWindow(this);
        this.windowSystem.AddWindow(this.logWindow);
        this.windowSystem.AddWindow(this.miniWindow);
        this.windowSystem.AddWindow(this.configWindow);

        this.whispers = new WhisperListener(this);
        this.highlighter = new Highlighter(this);

        CommandManager.AddHandler(CommandName, new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Open the log. Add \"mini\" for the live window or \"config\" for settings.",
        });

        PluginInterface.UiBuilder.Draw += this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += this.logWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += this.configWindow.Toggle;
        Framework.Update += this.OnUpdate;
    }

    internal Configuration Config { get; }
    internal EncounterStore Store { get; }
    internal TargetTracker Tracker { get; }

    public void Dispose()
    {
        Framework.Update -= this.OnUpdate;
        PluginInterface.UiBuilder.Draw -= this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= this.logWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= this.configWindow.Toggle;
        CommandManager.RemoveHandler(CommandName);

        this.whispers.Dispose();
        this.highlighter.Dispose();
        this.windowSystem.RemoveAllWindows();

        this.Tracker.StopAll();
        this.Store.Flush();
    }

    internal void OpenLogFor(PlayerKey key) => this.logWindow.Show(key);

    internal void ToggleLog() => this.logWindow.Toggle();

    internal void ToggleConfig() => this.configWindow.Toggle();

    /// <summary>Call after a setting that affects highlighting has changed.</summary>
    internal void SettingsChanged()
    {
        this.Config.Save();
        NamePlateGui.RequestRedraw();
    }

    internal static PlayerKey KeyOf(IPlayerCharacter player) => new(player.Name.TextValue, player.HomeWorld.RowId);

    internal static IPlayerCharacter? FindNearby(PlayerKey key)
    {
        foreach (var obj in ObjectTable.PlayerObjects)
        {
            if (obj is IPlayerCharacter player && player.HomeWorld.RowId == key.WorldId && KeyOf(player) == key)
                return player;
        }

        return null;
    }

    /// <summary>Where you are right now.</summary>
    internal static Place CurrentPlace()
    {
        var me = ObjectTable.LocalPlayer;
        var zone = DataManager.GetExcelSheet<TerritoryType>().TryGetRow(ClientState.TerritoryType, out var territory)
            ? territory.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty
            : string.Empty;
        if (zone.Length == 0)
            zone = $"Zone {ClientState.TerritoryType}";
        if (ClientState.Instance > 0)
            zone += $" (instance {ClientState.Instance})";

        if (me == null)
            return new Place(zone, 0, 0, string.Empty, string.Empty);

        var map = me.GetMapCoordinates();
        return new Place(
            zone,
            map.X,
            map.Y,
            me.CurrentWorld.ValueNullable?.Name.ExtractText() ?? string.Empty,
            me.Name.TextValue);
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "mini":
                this.Config.ShowMini = !this.Config.ShowMini;
                this.Config.Save();
                break;
            case "config" or "settings":
                this.configWindow.Toggle();
                break;
            default:
                this.logWindow.Toggle();
                break;
        }
    }

    private void OnUpdate(IFramework framework)
    {
        var now = DateTime.UtcNow;
        if (now < this.nextSample)
            return;
        this.nextSample = now + SampleEvery;

        this.CollectSightings();
        var changed = this.Tracker.Update(
            this.sightings,
            CurrentPlace,
            now,
            TimeSpan.FromSeconds(this.Config.MergeSeconds),
            TimeSpan.FromMinutes(this.Config.RecentMinutes));

        // The count also changes on the first sample and when someone new whispers.
        if (changed || this.lastLoggedCount != this.Store.Players.Count)
        {
            this.lastLoggedCount = this.Store.Players.Count;
            NamePlateGui.RequestRedraw();
        }

        this.Store.SaveIfDue(now);
    }

    private void CollectSightings()
    {
        this.sightings.Clear();

        // Never in PvP: knowing who targets you there would be an unfair advantage.
        if (ClientState.IsPvPExcludingDen || ObjectTable.LocalPlayer is not { } me)
            return;
        if (this.Config.PauseInDuty && Condition[ConditionFlag.BoundByDuty])
            return;

        var myId = me.GameObjectId;
        foreach (var obj in ObjectTable.PlayerObjects)
        {
            if (obj.TargetObjectId != myId || obj.GameObjectId == myId || obj is not IPlayerCharacter player)
                continue;

            var flags = player.StatusFlags;
            if (this.Config.IgnoreParty && (flags & (StatusFlags.PartyMember | StatusFlags.AllianceMember)) != 0)
                continue;
            if (this.Config.IgnoreFriends && (flags & StatusFlags.Friend) != 0)
                continue;

            var key = KeyOf(player);
            if (key.Name.Length == 0)
                continue;

            this.sightings.Add(new Sighting(
                key, player.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty, player.GameObjectId));
        }
    }
}
