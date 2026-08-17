using Impostor.Api.Events.Player;
using Impostor.Api.Games;

namespace ImpostorFunPlugin.Common;

/// <summary>
/// Zentrale Stelle fuer Plugin-Chatnachrichten (Antwort an den Absender bzw.
/// Broadcast an die ganze Lobby).
/// </summary>
public static class ChatHelper
{
    public static Task ReplyAsync(IPlayerChatEvent e, string text)
    {
        // BEISPIEL: Systemnachricht nur an den Absender senden.
        // return e.PlayerControl.SendChatToPlayerAsync($"[Plugin] {text}");
        return Task.CompletedTask;
    }

    public static Task BroadcastAsync(IGame game, string message)
    {
        // BEISPIEL: Systemnachricht an alle Spieler im Chat senden.
        // foreach (var player in game.Players)
        // {
        //     await player.Character?.SendChatToPlayerAsync(message);
        // }
        return Task.CompletedTask;
    }
}
