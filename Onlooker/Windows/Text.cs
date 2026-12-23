using System;
using Onlooker.Core;

namespace Onlooker.Windows;

internal static class Text
{
    public static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalSeconds < 60)
            return $"{Math.Max(0, (int)span.TotalSeconds)}s ago";
        if (span.TotalMinutes < 60)
            return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalHours < 24)
            return $"{(int)span.TotalHours}h ago";
        return $"{(int)span.TotalDays}d ago";
    }

    public static string Duration(TimeSpan span) => span.TotalSeconds < 60
        ? $"{Math.Max(0, (int)span.TotalSeconds)}s"
        : span.TotalMinutes < 60
            ? $"{(int)span.TotalMinutes}m {span.Seconds}s"
            : $"{(int)span.TotalHours}h {span.Minutes}m";

    public static string When(DateTime utc) => utc.ToLocalTime().ToString("g");

    public static string Where(Place place)
    {
        var text = place.Zone;
        if (place.X > 0 || place.Y > 0)
            text += $" ({place.X:0.0}, {place.Y:0.0})";
        return place.World.Length > 0 ? $"{text}, {place.World}" : text;
    }
}
