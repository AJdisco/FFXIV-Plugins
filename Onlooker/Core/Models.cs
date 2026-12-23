using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Onlooker.Core;

/// <summary>Identifies a player by character name and home world, which is what the game shows you.</summary>
public readonly record struct PlayerKey(string Name, uint WorldId);

public enum EncounterKind
{
    Targeted,
    Whispered,
}

/// <summary>Where you were standing when something happened.</summary>
public sealed record Place(string Zone, float X, float Y, string World, string MyCharacter);

/// <summary>One line in a person's history.</summary>
public sealed class Encounter
{
    public EncounterKind Kind { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }

    /// <summary>Number of whispers in this conversation. Always 1 for targeting.</summary>
    public int Count { get; set; } = 1;

    /// <summary>Whether the other player was visible near you. Whispers often come from elsewhere.</summary>
    public bool Nearby { get; set; }

    public Place Place { get; set; } = new(string.Empty, 0, 0, string.Empty, string.Empty);

    internal Encounter Copy() => (Encounter)this.MemberwiseClone();
}

public sealed class PlayerRecord
{
    public string Name { get; set; } = string.Empty;
    public uint WorldId { get; set; }
    public string World { get; set; } = string.Empty;
    public int TimesTargeted { get; set; }
    public int TimesWhispered { get; set; }
    public DateTime FirstUtc { get; set; }
    public DateTime LastUtc { get; set; }
    public string Notes { get; set; } = string.Empty;

    /// <summary>Oldest first.</summary>
    public List<Encounter> Encounters { get; set; } = [];

    [JsonIgnore]
    public PlayerKey Key => new(this.Name, this.WorldId);

    internal PlayerRecord Copy()
    {
        var copy = (PlayerRecord)this.MemberwiseClone();
        copy.Encounters = this.Encounters.ConvertAll(e => e.Copy());
        return copy;
    }
}

public sealed class LogFile
{
    public int Version { get; set; } = 1;
    public List<PlayerRecord> Players { get; set; } = [];
}

// Source-generated, so the serializer does not hold on to plugin types after a reload.
[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(LogFile))]
internal sealed partial class LogJson : JsonSerializerContext;
