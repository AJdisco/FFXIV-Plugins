using System;
using System.Numerics;
using Dalamud.Configuration;

namespace Onlooker;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // Tracking
    public int MergeSeconds { get; set; } = 60;
    public bool IgnoreParty { get; set; } = true;
    public bool IgnoreFriends { get; set; }
    public bool PauseInDuty { get; set; }

    // Live window
    public bool ShowMini { get; set; } = true;
    public bool MiniHideWhenEmpty { get; set; }
    public bool MiniLocked { get; set; }
    public float MiniOpacity { get; set; } = 0.75f;
    public int RecentMinutes { get; set; } = 10;

    // Names
    public bool ColourCurrentName { get; set; } = true;
    public bool ColourRecentName { get; set; } = true;
    public bool ColourLoggedName { get; set; }
    public Vector4 CurrentColour { get; set; } = new(1.00f, 0.36f, 0.42f, 1f);
    public Vector4 RecentColour { get; set; } = new(1.00f, 0.78f, 0.35f, 1f);
    public Vector4 LoggedColour { get; set; } = new(0.55f, 0.80f, 1.00f, 1f);

    // Rings on the ground
    public bool RingCurrent { get; set; } = true;
    public bool RingRecent { get; set; }
    public float RingThickness { get; set; } = 3f;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
