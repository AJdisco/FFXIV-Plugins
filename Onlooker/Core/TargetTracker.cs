using System;
using System.Collections.Generic;

namespace Onlooker.Core;

/// <summary>A player who has you targeted at this moment.</summary>
public readonly record struct Sighting(PlayerKey Key, string World, ulong GameObjectId);

/// <summary>Someone in the live window.</summary>
public sealed class Onlooking
{
    public required PlayerKey Key { get; init; }
    public required string World { get; init; }
    public ulong GameObjectId { get; internal set; }
    public bool IsCurrent { get; internal set; }

    /// <summary>When they most recently started targeting you.</summary>
    public DateTime SinceUtc { get; internal set; }

    /// <summary>When they were last seen targeting you.</summary>
    public DateTime LastUtc { get; internal set; }

    internal Encounter? Encounter { get; set; }
}

/// <summary>Turns "who is targeting me now" samples into counted encounters and a recent list.</summary>
public sealed class TargetTracker(EncounterStore store)
{
    private readonly Dictionary<PlayerKey, Onlooking> people = [];
    private readonly List<Onlooking> ordered = [];
    private readonly HashSet<PlayerKey> seen = [];

    /// <summary>People targeting you now, then recent ones, newest first.</summary>
    public IReadOnlyList<Onlooking> People => this.ordered;

    public Onlooking? Find(PlayerKey key) => this.people.GetValueOrDefault(key);

    /// <param name="sightings">Everyone targeting you right now.</param>
    /// <param name="place">Only called when a new encounter is logged.</param>
    /// <param name="mergeWithin">Looking away for less than this does not count as a new time.</param>
    /// <param name="keepFor">How long people stay in the recent list.</param>
    /// <returns>True if anyone started, stopped or dropped off the list.</returns>
    public bool Update(
        IEnumerable<Sighting> sightings, Func<Place> place, DateTime now, TimeSpan mergeWithin, TimeSpan keepFor)
    {
        var changed = false;
        this.seen.Clear();

        foreach (var sighting in sightings)
        {
            if (!this.seen.Add(sighting.Key))
                continue;

            if (!this.people.TryGetValue(sighting.Key, out var person))
            {
                person = new Onlooking { Key = sighting.Key, World = sighting.World };
                this.people.Add(sighting.Key, person);
            }

            if (!person.IsCurrent)
            {
                changed = true;
                person.IsCurrent = true;
                person.SinceUtc = now;
                if (person.Encounter == null || now - person.LastUtc > mergeWithin)
                    person.Encounter = store.AddTargeted(sighting.Key, sighting.World, place(), now);
            }

            person.GameObjectId = sighting.GameObjectId;
            person.LastUtc = now;
        }

        foreach (var person in this.people.Values)
        {
            if (person.IsCurrent && !this.seen.Contains(person.Key))
            {
                changed = true;
                this.Stop(person);
            }
        }

        // Keep people at least as long as the merge window, or a glance back would count twice.
        var drop = keepFor > mergeWithin ? keepFor : mergeWithin;
        foreach (var (key, person) in this.people)
        {
            if (!person.IsCurrent && now - person.LastUtc > drop)
                changed |= this.people.Remove(key);
        }

        if (changed)
        {
            this.ordered.Clear();
            this.ordered.AddRange(this.people.Values);
            this.ordered.Sort((a, b) => a.IsCurrent != b.IsCurrent
                ? b.IsCurrent.CompareTo(a.IsCurrent)
                : a.IsCurrent ? b.SinceUtc.CompareTo(a.SinceUtc) : b.LastUtc.CompareTo(a.LastUtc));
        }

        return changed;
    }

    /// <summary>Records how long current onlookers have been looking. Used on shutdown.</summary>
    public void StopAll()
    {
        foreach (var person in this.people.Values)
        {
            if (person.IsCurrent)
                this.Stop(person);
        }
    }

    public void ClearRecent()
    {
        foreach (var (key, person) in this.people)
        {
            if (!person.IsCurrent)
                this.people.Remove(key);
        }

        this.ordered.RemoveAll(p => !p.IsCurrent);
    }

    private void Stop(Onlooking person)
    {
        person.IsCurrent = false;
        if (person.Encounter != null)
            store.ExtendTargeted(person.Key, person.Encounter, person.LastUtc);
    }
}
