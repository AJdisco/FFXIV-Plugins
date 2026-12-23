using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Onlooker.Core;

/// <summary>
/// The saved log. Use from the main thread only. The file is written in the background from a copy.
/// </summary>
public sealed class EncounterStore
{
    /// <summary>History lines kept per person. The totals keep counting past this.</summary>
    public const int MaxEncountersPerPlayer = 200;

    private static readonly TimeSpan WhisperGap = TimeSpan.FromMinutes(10);

    private readonly string path;
    private readonly Action<Exception, string> onError;
    private readonly Dictionary<PlayerKey, PlayerRecord> players = [];
    private DateTime? saveAt;
    private Task saveTask = Task.CompletedTask;
    private volatile bool saveFailed;

    public EncounterStore(string path, Action<Exception, string> onError)
    {
        this.path = path;
        this.onError = onError;
        this.Load();
    }

    public IReadOnlyCollection<PlayerRecord> Players => this.players.Values;

    /// <summary>Goes up on every change, so windows know when to refresh.</summary>
    public int Revision { get; private set; }

    public PlayerRecord? Find(PlayerKey key) => this.players.GetValueOrDefault(key);

    public Encounter AddTargeted(PlayerKey key, string world, Place place, DateTime now)
    {
        var record = this.GetOrAdd(key, world, now);
        record.TimesTargeted++;
        var encounter = new Encounter
        {
            Kind = EncounterKind.Targeted, StartUtc = now, EndUtc = now, Nearby = true, Place = place,
        };
        this.Append(record, encounter, now);
        return encounter;
    }

    /// <summary>Extends an existing targeting line instead of counting a new one.</summary>
    public void ExtendTargeted(PlayerKey key, Encounter encounter, DateTime now)
    {
        encounter.EndUtc = now;
        if (this.Find(key) is { } record && record.LastUtc < now)
            record.LastUtc = now;
        this.Changed(now);
    }

    /// <summary>Counts every whisper, but keeps one conversation in one place as a single history line.</summary>
    public void AddWhisper(PlayerKey key, string world, Place place, bool nearby, DateTime now)
    {
        var record = this.GetOrAdd(key, world, now);
        record.TimesWhispered++;

        var last = record.Encounters.FindLast(e => e.Kind == EncounterKind.Whispered);
        if (last != null
            && now - last.EndUtc < WhisperGap
            && last.Place.Zone == place.Zone
            && last.Place.World == place.World
            && last.Place.MyCharacter == place.MyCharacter)
        {
            last.Count++;
            last.EndUtc = now;
            last.Nearby |= nearby;
            record.LastUtc = now;
            this.Changed(now);
            return;
        }

        this.Append(record, new Encounter
        {
            Kind = EncounterKind.Whispered, StartUtc = now, EndUtc = now, Nearby = nearby, Place = place,
        }, now);
    }

    public void SetNotes(PlayerRecord record, string notes, DateTime now)
    {
        record.Notes = notes;
        this.Changed(now, TimeSpan.FromSeconds(3));
    }

    public void Remove(PlayerKey key, DateTime now)
    {
        if (this.players.Remove(key))
            this.Changed(now, TimeSpan.Zero);
    }

    /// <summary>Starts a background save if one is due. Call regularly.</summary>
    public void SaveIfDue(DateTime now)
    {
        if (!this.saveTask.IsCompleted)
            return;

        if (this.saveFailed)
        {
            this.saveFailed = false;
            this.saveAt ??= now + TimeSpan.FromSeconds(30);
        }

        if (this.saveAt is not { } due || now < due)
            return;

        this.saveAt = null;
        var snapshot = this.Snapshot();
        this.saveTask = Task.Run(() => this.TryWrite(snapshot));
    }

    /// <summary>Saves right now and waits for it. Used on shutdown.</summary>
    public void Flush()
    {
        this.saveTask.Wait();
        if (this.saveAt == null && !this.saveFailed)
            return;
        this.saveAt = null;
        this.saveFailed = false;
        this.TryWrite(this.Snapshot());
    }

    private PlayerRecord GetOrAdd(PlayerKey key, string world, DateTime now)
    {
        if (!this.players.TryGetValue(key, out var record))
        {
            record = new PlayerRecord { Name = key.Name, WorldId = key.WorldId, FirstUtc = now };
            this.players[key] = record;
        }

        if (world.Length > 0)
            record.World = world;
        return record;
    }

    private void Append(PlayerRecord record, Encounter encounter, DateTime now)
    {
        record.LastUtc = now;
        record.Encounters.Add(encounter);
        var excess = record.Encounters.Count - MaxEncountersPerPlayer;
        if (excess > 0)
            record.Encounters.RemoveRange(0, excess);
        this.Changed(now);
    }

    private void Changed(DateTime now, TimeSpan? delay = null)
    {
        this.Revision++;
        var due = now + (delay ?? TimeSpan.FromSeconds(15));
        if (this.saveAt == null || due < this.saveAt)
            this.saveAt = due;
    }

    private LogFile Snapshot() => new() { Players = this.players.Values.Select(p => p.Copy()).ToList() };

    private void TryWrite(LogFile file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(this.path)!);
            var temp = this.path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, file, LogJson.Default.LogFile);
                stream.Flush(true);
            }

            if (File.Exists(this.path))
                File.Replace(temp, this.path, this.path + ".bak");
            else
                File.Move(temp, this.path);
        }
        catch (Exception ex)
        {
            this.saveFailed = true;
            this.onError(ex, "Could not save the log. Will try again.");
        }
    }

    private void Load()
    {
        foreach (var candidate in new[] { this.path, this.path + ".bak" })
        {
            if (!File.Exists(candidate))
                continue;

            try
            {
                using var stream = File.OpenRead(candidate);
                var file = JsonSerializer.Deserialize(stream, LogJson.Default.LogFile)
                           ?? throw new InvalidDataException("The log file is empty.");
                foreach (var player in file.Players)
                    this.players[player.Key] = player;
                return;
            }
            catch (JsonException ex)
            {
                this.SetAside(candidate, ex);
            }
            catch (InvalidDataException ex)
            {
                this.SetAside(candidate, ex);
            }
        }
    }

    /// <summary>Renames an unreadable file rather than letting the next save overwrite it.</summary>
    private void SetAside(string file, Exception ex)
    {
        var target = $"{file}.unreadable-{DateTime.UtcNow:yyyyMMdd-HHmmss}";
        File.Move(file, target, true);
        this.onError(ex, $"The log could not be read and was kept as {target}.");
    }
}
