using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Onlooker.Core;

namespace Onlooker.Windows;

/// <summary>Everyone who has targeted or whispered you, with their history and your notes.</summary>
internal sealed class LogWindow : Window
{
    private const int MaxNotes = 4000;

    private readonly Plugin plugin;
    private List<PlayerRecord> rows = [];
    private int rowsRevision = -1;
    private string search = string.Empty;
    private bool onlyWithNotes;
    private int sortColumn = 4;
    private bool sortDescending = true;
    private PlayerKey? selected;

    public LogWindow(Plugin plugin)
        : base("Onlooker log###OnlookerLog")
    {
        this.plugin = plugin;
        this.Size = new Vector2(900, 480);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(620, 300),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public void Show(PlayerKey key)
    {
        this.selected = key;
        this.IsOpen = true;
        this.BringToFront();
    }

    public override void Draw()
    {
        ImGui.SetNextItemWidth(240 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputTextWithHint("##search", "Search name, world, place or notes", ref this.search, 100))
            this.rowsRevision = -1;
        ImGui.SameLine();
        if (ImGui.Checkbox("Only with notes", ref this.onlyWithNotes))
            this.rowsRevision = -1;
        ImGui.SameLine();
        if (ImGui.Button("Settings"))
            this.plugin.ToggleConfig();
        ImGui.SameLine();
        ImGui.TextDisabled($"{this.rows.Count} of {this.plugin.Store.Players.Count} people");

        var detailWidth = Math.Max(280 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X * 0.4f);
        var listWidth = ImGui.GetContentRegionAvail().X - detailWidth - ImGui.GetStyle().ItemSpacing.X;

        using (var list = ImRaii.Child("##list", new Vector2(listWidth, 0)))
        {
            if (list)
                this.DrawList();
        }

        ImGui.SameLine();
        using var detail = ImRaii.Child("##detail", Vector2.Zero, true);
        if (!detail)
            return;

        if (this.selected is { } key && this.plugin.Store.Find(key) is { } record)
            this.DrawDetail(record);
        else
            ImGui.TextDisabled("Pick someone on the left to see their history and add notes.");
    }

    private void DrawList()
    {
        const ImGuiTableFlags flags = ImGuiTableFlags.Sortable | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY
                                      | ImGuiTableFlags.Resizable | ImGuiTableFlags.BordersInnerV;
        using var table = ImRaii.Table("##people", 5, flags);
        if (!table)
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupColumn("World", ImGuiTableColumnFlags.WidthStretch, 1.2f);
        ImGui.TableSetupColumn("Targeted", ImGuiTableColumnFlags.WidthStretch | ImGuiTableColumnFlags.PreferSortDescending, 0.9f);
        ImGui.TableSetupColumn("Whispered", ImGuiTableColumnFlags.WidthStretch | ImGuiTableColumnFlags.PreferSortDescending, 1f);
        ImGui.TableSetupColumn("Last", ImGuiTableColumnFlags.WidthStretch | ImGuiTableColumnFlags.PreferSortDescending | ImGuiTableColumnFlags.DefaultSort, 0.9f);
        ImGui.TableHeadersRow();

        var sort = ImGui.TableGetSortSpecs();
        if (sort.SpecsDirty && sort.SpecsCount > 0)
        {
            this.sortColumn = sort.Specs.ColumnIndex;
            this.sortDescending = sort.Specs.SortDirection == ImGuiSortDirection.Descending;
            sort.SpecsDirty = false;
            this.rowsRevision = -1;
        }

        this.RefreshRows();

        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(this.rows.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                this.DrawRow(this.rows[i]);
        }

        clipper.End();
        clipper.Destroy();
    }

    private void DrawRow(PlayerRecord record)
    {
        using var id = ImRaii.PushId($"{record.Name}@{record.WorldId}");
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        var label = record.Notes.Length > 0 ? $"{record.Name} *" : record.Name;
        if (ImGui.Selectable(label, this.selected == record.Key, ImGuiSelectableFlags.SpanAllColumns))
            this.selected = record.Key;
        if (record.Notes.Length > 0 && ImGui.IsItemHovered())
        {
            using var tooltip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(300 * ImGuiHelpers.GlobalScale);
            ImGui.TextWrapped(record.Notes);
        }

        ImGui.TableNextColumn();
        ImGui.Text(record.World);
        ImGui.TableNextColumn();
        ImGui.Text(record.TimesTargeted.ToString());
        ImGui.TableNextColumn();
        ImGui.Text(record.TimesWhispered.ToString());
        ImGui.TableNextColumn();
        ImGui.Text(Text.Ago(record.LastUtc));
    }

    private void DrawDetail(PlayerRecord record)
    {
        ImGui.Text($"{record.Name} ({record.World})");
        ImGui.TextDisabled(
            $"Targeted you {record.TimesTargeted}x, whispered {record.TimesWhispered}x. First on {Text.When(record.FirstUtc)}.");

        ImGui.Spacing();
        ImGui.Text("Notes");
        var notes = record.Notes;
        using (ImRaii.PushId($"{record.Name}@{record.WorldId}"))
        {
            var size = new Vector2(-1, ImGui.GetTextLineHeight() * 6);
            if (ImGui.InputTextMultiline("##notes", ref notes, MaxNotes, size))
                this.plugin.Store.SetNotes(record, notes, DateTime.UtcNow);
        }

        // Deleting asks for Ctrl so it cannot happen by a stray click.
        var ctrl = ImGui.GetIO().KeyCtrl;
        using (ImRaii.Disabled(!ctrl))
        {
            if (ImGui.Button("Delete from log"))
            {
                this.plugin.Store.Remove(record.Key, DateTime.UtcNow);
                this.selected = null;
                Plugin.NamePlateGui.RequestRedraw();
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Hold Ctrl and click to delete this person, their history and your notes.");

        ImGui.Separator();
        ImGui.Text("History");
        using var history = ImRaii.Child("##history", Vector2.Zero);
        if (!history)
            return;

        for (var i = record.Encounters.Count - 1; i >= 0; i--)
        {
            var encounter = record.Encounters[i];
            ImGui.TextWrapped(Describe(encounter));
            using (ImRaii.PushIndent())
            {
                ImGui.TextDisabled(Text.When(encounter.StartUtc));
                ImGui.TextWrapped(Text.Where(encounter.Place));
                if (encounter.Place.MyCharacter.Length > 0)
                    ImGui.TextDisabled($"You were {encounter.Place.MyCharacter}");
            }

            ImGui.Spacing();
        }
    }

    private static string Describe(Encounter encounter)
    {
        if (encounter.Kind == EncounterKind.Targeted)
        {
            var length = encounter.EndUtc - encounter.StartUtc;
            return length.TotalSeconds >= 1 ? $"Targeted you over {Text.Duration(length)}" : "Targeted you";
        }

        var text = encounter.Count == 1 ? "Whispered you" : $"Whispered you {encounter.Count} times";
        return encounter.Nearby ? $"{text}, from nearby" : $"{text}, from elsewhere";
    }

    private void RefreshRows()
    {
        if (this.rowsRevision == this.plugin.Store.Revision)
            return;
        this.rowsRevision = this.plugin.Store.Revision;

        var term = this.search.Trim();
        var matches = this.plugin.Store.Players.Where(p =>
            (!this.onlyWithNotes || p.Notes.Length > 0) && (term.Length == 0 || Matches(p, term)));

        this.rows = (this.sortColumn switch
        {
            0 => this.Order(matches, p => p.Name),
            1 => this.Order(matches, p => p.World),
            2 => this.Order(matches, p => p.TimesTargeted),
            3 => this.Order(matches, p => p.TimesWhispered),
            _ => this.Order(matches, p => p.LastUtc),
        }).ToList();
    }

    private static bool Matches(PlayerRecord record, string term)
    {
        const StringComparison ignoreCase = StringComparison.OrdinalIgnoreCase;
        return record.Name.Contains(term, ignoreCase)
               || record.World.Contains(term, ignoreCase)
               || record.Notes.Contains(term, ignoreCase)
               || record.Encounters.Any(e => e.Place.Zone.Contains(term, ignoreCase));
    }

    private IOrderedEnumerable<PlayerRecord> Order<T>(IEnumerable<PlayerRecord> source, Func<PlayerRecord, T> by) =>
        (this.sortDescending ? source.OrderByDescending(by) : source.OrderBy(by)).ThenByDescending(p => p.LastUtc);
}
