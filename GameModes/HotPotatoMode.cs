using Impostor.Api.Games;
using Impostor.Api.Innersloth.Customization;
using ImpostorFunPlugin.Support;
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
            logger.LogWarning("[HotPotato] Kein lebender Spieler gefunden - es wird keine Kartoffel vergeben.");
            session.PotatoHolderPlayerId = null;
            return;
        }

        var chosen = players[Rng.Next(players.Count)];
        if (chosen.Character?.PlayerInfo is not { } chosenInfo)
        {
            logger.LogWarning("[HotPotato] Ausgewaehlter Spieler hat keine PlayerInfo - es wird keine Kartoffel vergeben.");
            session.PotatoHolderPlayerId = null;
            return;
        }

        session.PotatoHolderPlayerId = chosenInfo.PlayerId;

        BroadcastPotatoStatus(game, chosenInfo.PlayerName, logger);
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
        if (killer.PlayerInfo is not { } killerInfo || victim.PlayerInfo is not { } victimInfo)
        {
            logger.LogWarning("[HotPotato] Beruehrung ohne PlayerInfo - Kartoffel wird nicht weitergegeben.");
            return;
        }

        if (session.PotatoHolderPlayerId != killerInfo.PlayerId)
        {
            // Nicht der aktuelle Kartoffel-Traeger -> normales Verhalten
            // (in Hot-Potato-Runden i.d.R. Kills generell deaktivieren, siehe Commands).
            return;
        }

        session.PotatoHolderPlayerId = victimInfo.PlayerId;

        BroadcastPotatoStatus(game, victimInfo.PlayerName, logger);
        StartTimer(game, session, logger);
    }

    private static void StartTimer(IGame game, GameSession session, ILogger logger)
    {
        if (session.PotatoTimer is { } previousTimer)
        {
            previousTimer.Cancel();
            previousTimer.Dispose();
        }

        session.PotatoTimer = new CancellationTokenSource();
        var token = session.PotatoTimer.Token;
        var timeout = session.PotatoTimeoutSeconds;

        BackgroundTask.Run(RunAsync, logger, $"Hot-Potato-Timer ({timeout}s)");

        async Task RunAsync()
        {
            await Task.Delay(TimeSpan.FromSeconds(timeout), token);
            token.ThrowIfCancellationRequested();

            if (session.PotatoHolderPlayerId is not { } holderId)
            {
                logger.LogWarning("[HotPotato] Timer abgelaufen, aber kein Kartoffel-Traeger gesetzt.");
                return;
            }

            var holder = game.Players.FirstOrDefault(p => p.Character?.PlayerInfo?.PlayerId == holderId);
            if (holder?.Character is null)
            {
                logger.LogWarning(
                    "[HotPotato] Kartoffel-Traeger {PlayerId} ist nicht mehr im Spiel - neue Vergabe.",
                    holderId);
                AssignRandomHolder(game, session, logger);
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
    }

    private static void BroadcastPotatoStatus(IGame game, string? holderName, ILogger logger)
    {
        logger.LogInformation("[HotPotato] {Player} traegt jetzt die Kartoffel!", holderName);
        // Optional: Chat-Broadcast an alle Spieler, z.B.
        // GameEndHelper.BroadcastMessage(game, $"🥔 {holderName} hat die Kartoffel!");
    }
}
