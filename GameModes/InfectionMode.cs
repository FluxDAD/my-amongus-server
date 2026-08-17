using Impostor.Api.Games;
using Impostor.Api.Innersloth.Customization;
using Microsoft.Extensions.Logging;

namespace ImpostorFunPlugin.GameModes;

/// <summary>
/// MODUS 3: INFECTION (Zombie-Modus)
///
/// Regeln:
///  - Ein primaerer Infizierter ("Patient Null") wird zu Rundenbeginn zufaellig
///    bestimmt.
///  - Beruehrt (im Plugin: "toetet") ein Infizierter einen gesunden Crewmate,
///    wird dieser ebenfalls zum Infizierten - er stirbt NICHT.
///  - Die Runde endet klassischerweise, wenn alle Crewmates infiziert sind
///    (Sieg der Infizierten) oder die reguläre Aufgaben-/Impostor-Bedingung
///    eintritt.
/// </summary>
public static class Infection
{
    private static readonly Random Rng = new();

    public static void AssignPatientZero(IGame game, GameSession session, ILogger logger)
    {
        var players = game.Players
            .Where(p => p.Character is { PlayerInfo.IsDead: false })
            .ToList();

        if (players.Count == 0)
        {
            logger.LogWarning("[Infection] Kein lebender Spieler gefunden - es wird kein Patient Null bestimmt.");
            return;
        }

        var patientZero = players[Rng.Next(players.Count)];
        if (patientZero.Character?.PlayerInfo is not { } patientInfo)
        {
            logger.LogWarning("[Infection] Ausgewaehlter Spieler hat keine PlayerInfo - es wird kein Patient Null bestimmt.");
            return;
        }

        session.InfectedPlayerIds.Add(patientInfo.PlayerId);

        logger.LogInformation(
            "[Infection] {Player} ist der primaere Infizierte (Patient Null).",
            patientInfo.PlayerName);

        // Optional: Farbe/Kosmetik des Patient Null visuell hervorheben,
        // z.B. via game.GameNet-RPC fuer SetColor.
    }

    /// <summary>
    /// Wird bei "Beruehrung" (Murder-Event) durch einen Infizierten aufgerufen.
    /// Das Opfer wird zum Infizierten, statt zu sterben.
    /// </summary>
    public static void OnTouch(GameSession session, IPlayerControl toucher, IPlayerControl victim, ILogger logger)
    {
        if (toucher.PlayerInfo is not { } toucherInfo || victim.PlayerInfo is not { } victimInfo)
        {
            logger.LogWarning("[Infection] Beruehrung ohne PlayerInfo - Infektion wird nicht uebertragen.");
            return;
        }

        if (!session.InfectedPlayerIds.Contains(toucherInfo.PlayerId))
        {
            // Nur Infizierte koennen andere anstecken.
            return;
        }

        if (session.InfectedPlayerIds.Contains(victimInfo.PlayerId))
        {
            // Bereits infiziert -> nichts zu tun.
            return;
        }

        session.InfectedPlayerIds.Add(victimInfo.PlayerId);

        logger.LogInformation(
            "[Infection] {Player} wurde von {Toucher} infiziert.",
            victimInfo.PlayerName, toucherInfo.PlayerName);

        // Optional: Kosmetik/Farbe des neu Infizierten anpassen, damit andere
        // Infizierte ihn erkennen (z.B. per RPC SetColor/SetSkin broadcasten).
    }

    public static bool IsInfected(GameSession session, byte playerId) =>
        session.InfectedPlayerIds.Contains(playerId);
}
