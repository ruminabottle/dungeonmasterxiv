using System;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Encounters;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace DungeonMasterXIV.Services;

/// <summary>Prints alerts in the player's own game chat log, where nobody else sees them, and plays their sound.</summary>
public sealed class GameChatAlerts
{
    private const string Prefix = "[Dungeon Master XIV] ";

    /// <summary>The sound that "&lt;se.3&gt;" plays in game chat.</summary>
    private const uint Sound = 3;

    private readonly IChatGui _chat;
    private readonly IPluginLog _log;

    private bool _printFailed;
    private bool _soundFailed;

    public GameChatAlerts(IChatGui chat, IPluginLog log)
    {
        _chat = chat;
        _log = log;
    }

    /// <summary>Gives one alert. Call it on the framework thread.</summary>
    public void Give(TurnAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);

        Try(() => Print(alert.Text), ref _printFailed, "An alert could not be printed in game chat.");
        if (alert.HasSound)
        {
            Try(() => UIGlobals.PlayChatSoundEffect(Sound), ref _soundFailed, "An alert's sound could not be played.");
        }
    }

    // One plain text payload, so a name can never act as a link, a macro code or formatting.
    private void Print(string text) => _chat.Print(new XivChatEntry
    {
        Type = XivChatType.Echo,
        Message = new SeString(new TextPayload(Prefix + text)),
    });

    /// <summary>Logs only the first failure, because every later alert would likely fail the same way.</summary>
    private void Try(Action give, ref bool failed, string problem)
    {
        try
        {
            give();
        }
        catch (Exception exception)
        {
            if (!failed)
            {
                _log.Error(exception, problem);
            }

            failed = true;
        }
    }
}
