using Impostor.Api.Games;
using Impostor.Api.Innersloth.Customization;
using Microsoft.Extensions.Logging;

namespace ImpostorFunPlugin.GameModes;

/// <summary>
/// MODUS 2: HOT POTATO
///
/// Regeln:
///  - Ein zufaelliger Spieler startet mit der "Kartoffel" (visualisiert z.B. per
///    Chat-Broadcast/Namenszusatz, da Among-Us keine native Item-Anzeige kennt).
///  - Bei Beruehrung (hier ueber das Murder-Event abgebildet, da Impostor.Server
///    keinen generischen "Kollisions"-Event fuer Crewmates besitzt) wird die
///    Kartoffel an das "Opfer" weitergegeben, OHNE dass es wirklich stirbt.
///  - Laeuft der Timer ab, stirbt der aktuelle Kartoffel-Traeger wirklich.
/// </summary>
public static class HotPotato
{
    private static readonly Random Rng = new();

    public static void AssignRandomHolder(IGame game, GameSession session, ILogger logger)
    {
        var players = game.Players
            .Where(p => p.Character is { PlayerInfo.IsDead: false })
            .ToList();

        if (players.Count == 0)
        {
            return;
        }

        var chosen = players[Rng.Next(players.Count)];
        session.PotatoHolderPlayerId = chosen.Character!.PlayerInfo!.PlayerId;

        BroadcastPotatoStatus(game, chosen.Character.PlayerInfo.PlayerName, logger);
        StartTimer(game, session, logger);
    }

    /// <summary>
    /// Wird aufgerufen, wenn der aktuelle Kartoffel-Traeger ein anderes Opfer "beruehrt"
    /// (im Plugin ueber das Murder-Event abgebildet). Die Kartoffel wird weitergegeben,
    /// das Opfer stirbt NICHT.
    /// </summary>
    public static void OnTouch(
        IGame game,
        GameSession session,
        IPlayerControl killer,
        IPlayerControl victim,
        ILogger logger)
    {
        var killerId = killer.PlayerInfo!.PlayerId;
        if (session.PotatoHolderPlayerId != killerId)
        {
            // Nicht der aktuelle Kartoffel-Traeger -> normales Verhalten
            // (in Hot-Potato-Runden i.d.R. Kills generell deaktivieren, siehe Commands).
            return;
        }

        session.PotatoTimer?.Cancel();

        var victimId = victim.PlayerInfo!.PlayerId;
        session.PotatoHolderPlayerId = victimId;

        BroadcastPotatoStatus(game, victim.PlayerInfo.PlayerName, logger);
        StartTimer(game, session, logger);
    }

    private static void StartTimer(IGame game, GameSession session, ILogger logger)
    {
        session.PotatoTimer = new CancellationTokenSource();
        var token = session.PotatoTimer.Token;
        var timeout = session.PotatoTimeoutSeconds;

        _ = RunAsync();

        async Task RunAsync()
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(timeout), token);
                if (token.IsCancellationRequested || session.PotatoHolderPlayerId is not { } holderId)
                {
                    return;
                }

                var holder = game.Players.FirstOrDefault(p => p.Character?.PlayerInfo?.PlayerId == holderId);
                if (holder?.Character is null)
                {
                    return;
                }

                logger.LogInformation(
                    "[HotPotato] Timer abgelaufen - {Player} stirbt.",
                    holder.Character.PlayerInfo?.PlayerName);

                // Der Kartoffel-Traeger stirbt wirklich, wenn der Timer ablaeuft.
                await GameEndHelper.KillPlayerAsync(holder.Character);

                // Naechste Runde: neuen zufaelligen Traeger unter den Ueberlebenden waehlen.
                AssignRandomHolder(game, session, logger);
            }
            catch (TaskCanceledException)
            {
                // Kartoffel wurde vorher weitergegeben -> kein Tod.
            }
        }
    }

    private static void BroadcastPotatoStatus(IGame game, string? holderName, ILogger logger)
    {
        logger.LogInformation("[HotPotato] {Player} traegt jetzt die Kartoffel!", holderName);
        // Optional: Chat-Broadcast an alle Spieler, z.B.
        // GameEndHelper.BroadcastMessage(game, $"🥔 {holderName} hat die Kartoffel!");
    }
}
