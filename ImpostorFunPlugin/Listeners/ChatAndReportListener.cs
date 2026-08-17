using Impostor.Api.Events.Player;
using Impostor.Api.Net.Messages;
using Microsoft.Extensions.Logging;

namespace ImpostorFunPlugin.Listeners;

/// <summary>
/// 1) IN-GAME CHAT & NO REPORT
///
/// - Blockiert jedes "Leiche melden"-Event (IPlayerReportDeadBodyEvent), sodass
///   Runden nie durch eine Meldung/Meeting unterbrochen werden koennen.
/// - Der Server-seitige Chat (SendChat-RPC) wird grundsaetzlich nicht blockiert,
///   damit Spieler waehrend der laufenden Runde weiterschreiben koennen.
///
/// WICHTIG (Caveat): Der native Among-Us-Client blendet den Chat-Button waehrend
/// des Rundenspiels (GameState != Discussion/Vote) UI-seitig aus. Ein reines
/// Server-Plugin kann diese Client-UI nicht erzwingen oeffnen. Fuer echten
/// In-Game-Chat brauchst du entweder einen modifizierten Client (z.B. TownOfHost-
/// artige Mods) oder du laesst dieses Plugin lediglich sicherstellen, dass der
/// Server jede eingehende Chat-Nachricht - unabhaengig vom aktuellen GameState -
/// akzeptiert und an alle weiterleitet, statt sie zu verwerfen.
/// </summary>
public class ChatAndReportListener
{
    private readonly ILogger _logger;

    public ChatAndReportListener(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Wird ausgeloest, sobald ein Spieler versucht, eine Leiche zu melden.
    /// Durch Setzen von IsCancelled = true wird das komplette Report-Event
    /// (inkl. Meeting-Start) unterdrueckt.
    /// </summary>
    [Impostor.Api.Events.EventListener]
    public void OnPlayerReportDeadBody(IPlayerReportDeadBodyEvent e)
    {
        e.IsCancelled = true;
        _logger.LogDebug(
            "[NoReport] {Player} hat versucht eine Leiche zu melden - blockiert.",
            e.PlayerControl.PlayerInfo?.PlayerName);
    }

    /// <summary>
    /// Wird bei jeder Chat-Nachricht ausgeloest. Wir greifen hier nicht
    /// blockierend ein - die Nachricht wird normal an alle Spieler verteilt,
    /// egal ob gerade eine Runde laeuft oder ein Meeting.
    /// Optional: Hier liesse sich z.B. ein Chat-Filter/Log ergaenzen.
    /// </summary>
    [Impostor.Api.Events.EventListener]
    public void OnPlayerChat(IPlayerChatEvent e)
    {
        _logger.LogDebug(
            "[Chat] {Player}: {Message}",
            e.PlayerControl.PlayerInfo?.PlayerName,
            e.Message);
        // Kein e.IsCancelled = true -> Nachricht wird normal zugestellt.
    }
}
