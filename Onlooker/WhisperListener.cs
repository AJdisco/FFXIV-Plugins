using System;
using System.Linq;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Onlooker.Core;

namespace Onlooker;

/// <summary>Counts incoming whispers. The text of the message is never stored.</summary>
internal sealed class WhisperListener : IDisposable
{
    private readonly Plugin plugin;

    public WhisperListener(Plugin plugin)
    {
        this.plugin = plugin;
        Plugin.ChatGui.ChatMessage += this.OnChatMessage;
    }

    public void Dispose() => Plugin.ChatGui.ChatMessage -= this.OnChatMessage;

    private void OnChatMessage(IHandleableChatMessage message)
    {
        if (message.LogKind != XivChatType.TellIncoming)
            return;

        // The sender's name is a clickable player link that carries their home world.
        var sender = message.Sender.Payloads.OfType<PlayerPayload>().FirstOrDefault();
        if (sender == null)
        {
            Plugin.Log.Warning("Skipped a whisper because its sender could not be identified.");
            return;
        }

        var key = new PlayerKey(sender.PlayerName, sender.World.RowId);
        this.plugin.Store.AddWhisper(
            key,
            sender.World.ValueNullable?.Name.ExtractText() ?? string.Empty,
            Plugin.CurrentPlace(),
            Plugin.FindNearby(key) != null,
            DateTime.UtcNow);
    }
}
