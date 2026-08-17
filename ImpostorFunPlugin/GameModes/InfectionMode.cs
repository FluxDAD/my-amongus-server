using Impostor.Api.Games;
using Impostor.Api.Innersloth.Customization;
using ImpostorFunPlugin.Common;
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
    public static void AssignPatientZero(IGame game, GameSession session, ILogger logger)
    {
        var patientZero = PlayerLookup.PickRandomAlive(game);
        if (patientZero is null)
        {
            return;
        }

        session.InfectedPlayerIds.Add(patientZero.PlayerInfo!.PlayerId);

        logger.LogInformation(
            "[Infection] {Player} ist der primaere Infizierte (Patient Null).",
            patientZero.PlayerInfo.PlayerName);

        // Optional: Farbe/Kosmetik des Patient Null visuell hervorheben,
        // z.B. via game.GameNet-RPC fuer SetColor.
    }

    /// <summary>
    /// Wird bei "Beruehrung" (Murder-Event) durch einen Infizierten aufgerufen.
    /// Das Opfer wird zum Infizierten, statt zu sterben.
    /// </summary>
    public static void OnTouch(GameSession session, IPlayerControl toucher, IPlayerControl victim, ILogger logger)
    {
        var toucherId = toucher.PlayerInfo!.PlayerId;
        if (!session.InfectedPlayerIds.Contains(toucherId))
        {
            // Nur Infizierte koennen andere anstecken.
            return;
        }

        var victimId = victim.PlayerInfo!.PlayerId;
        if (session.InfectedPlayerIds.Contains(victimId))
        {
            // Bereits infiziert -> nichts zu tun.
            return;
        }

        session.InfectedPlayerIds.Add(victimId);

        logger.LogInformation(
            "[Infection] {Player} wurde von {Toucher} infiziert.",
            victim.PlayerInfo.PlayerName, toucher.PlayerInfo.PlayerName);

        // Optional: Kosmetik/Farbe des neu Infizierten anpassen, damit andere
        // Infizierte ihn erkennen (z.B. per RPC SetColor/SetSkin broadcasten).
    }

    public static bool IsInfected(GameSession session, byte playerId) =>
        session.InfectedPlayerIds.Contains(playerId);
}
