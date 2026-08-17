using Impostor.Api.Events;
using Impostor.Api.Events.Player;
using Impostor.Api.Games;
using Impostor.Api.Innersloth;
using Impostor.Api.Innersloth.Customization;
using ImpostorFunPlugin.Common;
using ImpostorFunPlugin.GameModes;
using Microsoft.Extensions.Logging;

namespace ImpostorFunPlugin.Listeners;

/// <summary>
/// Verdrahtet:
///  - MODUS 1 (Classic SNS): Vent-Zeitlimit fuer den Engineer + feste Shapeshift-Dauer.
///  - MODUS 2 (Hot Potato): Timer + Weitergabe der "Kartoffel" bei Kill/Beruehrung.
///  - MODUS 3 (Infection): Verwandlung von Crewmates bei Beruehrung/Kill durch Infizierte.
///  - Punkt 5: /impostor-Anzahl, /roundtime-Ablauf, /killcd-Bypass.
///
/// Hinweis: Die genauen Event-/Interface-Namen (z.B. IPlayerVentEnterEvent,
/// IPlayerShapeshiftEvent) koennen sich je nach Impostor.Api-Version leicht
/// unterscheiden. Passe die "using"-Imports und Interface-Namen ggf. an die
/// bei dir installierte NuGet-Version an (siehe Impostor.Api Changelog).
/// </summary>
public class GameModeListener
{
    private readonly ILogger _logger;
    public static readonly GameModeManager Manager = new();

    public GameModeListener(ILogger logger)
    {
        _logger = logger;
    }

    // =====================================================================
    // SPIELSTART: globale Settings anwenden (Impostor-Anzahl etc.)
    // =====================================================================

    [EventListener]
    public void OnGameStarting(IGameStartingEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);

        // Erzwingt fuer alle Spieler den freien Chat (statt nur Quick-Chat-
        // Phrasen), unabhaengig davon, was in den Client-Einstellungen des
        // jeweiligen Spielers eingestellt ist.
        e.Game.Options.QuickChatMode = QuickChatMode.FreeOrQuickChat;
        _logger.LogInformation("[Settings] QuickChatMode auf FreeOrQuickChat gesetzt (freier Chat erzwungen).");

        // /impostor <Anzahl> -> Anzahl der Impostoren fuer diese Runde erzwingen.
        if (session.ImpostorCountOverride is { } count)
        {
            e.Game.Options.NumImpostors = count;
            _logger.LogInformation("[Settings] Impostor-Anzahl auf {Count} gesetzt.", count);
        }
    }

    /// <summary>
    /// Sobald ein Spieler der Lobby beitritt:
    ///  - alle Kosmetik-Items automatisch freischalten (Punkt 2 "All Unlocked")
    ///  - falls es der Host ist, zusaetzlich dessen angezeigten Level auf 104 setzen.
    /// </summary>
    [EventListener]
    public async Task OnPlayerJoinedGame(IPlayerJoinedGameEvent e)
    {
        if (e.ClientPlayer.Character is not { } character)
        {
            return;
        }

        await UnlockAllHelper.ApplyAsync(character);

        if (e.ClientPlayer.Client.Id == e.Game.HostId)
        {
            await HostLevelHelper.ApplyAsync(character);
            _logger.LogInformation(
                "[HostLevel] Host-Level fuer {Player} auf {Level} gesetzt.",
                character.PlayerInfo?.PlayerName,
                HostLevelHelper.DesiredHostLevel);
        }
    }

    [EventListener]
    public void OnGameStarted(IGameStartedEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);

        // Punkt 5: /roundtime -> Rundenzeit-Timer starten. Nach Ablauf gewinnt die Crew.
        if (session.RoundTimeSeconds is { } seconds)
        {
            DelayedAction.RunAfter(seconds, session.RestartRoundTimer(), () =>
            {
                _logger.LogInformation("[Roundtime] Zeit abgelaufen - Crew gewinnt.");
                return GameEndHelper.EndGameAsync(e.Game, crewWins: true);
            });
        }

        // MODUS 2: Hot Potato -> zufaelligen Spieler mit der Kartoffel starten.
        if (session.Mode == GameMode.HotPotato)
        {
            HotPotato.AssignRandomHolder(e.Game, session, _logger);
        }

        // MODUS 3: Infection -> zufaelligen "Patient Null" bestimmen.
        if (session.Mode == GameMode.Infection)
        {
            Infection.AssignPatientZero(e.Game, session, _logger);
        }
    }

    // =====================================================================
    // MODUS 1: CLASSIC SNS
    // =====================================================================

    /// <summary>Engineer betritt einen Schacht -> Countdown fuer max. 5 Sekunden starten.</summary>
    [EventListener]
    public void OnPlayerVentEnter(IPlayerVentEnterEvent e)
    {
        if (!Manager.TryGetSession(e.Game, GameMode.ClassicSns, out var session))
        {
            return;
        }

        var playerId = e.PlayerControl.PlayerInfo!.PlayerId;
        session.VentEnteredAt[playerId] = DateTime.UtcNow;

        // Bestehenden Kick-Timer fuer diesen Spieler abbrechen und neu starten.
        var token = session.RestartVentKickTimer(playerId);
        var playerControl = e.PlayerControl;

        DelayedAction.RunAfter(GameSession.SnsVentMaxSeconds, token, async () =>
        {
            // Spieler zwangsweise aus dem Schacht werfen.
            // Die exakte API-Methode heisst je nach Version z.B.
            // playerControl.ExitVent(ventId) oder wird ueber ein RPC broadcastet.
            await VentHelper.ForceExitVentAsync(playerControl);

            StartVentCooldown(session, playerId);
            session.CancelVentKickTimer(playerId);

            _logger.LogInformation(
                "[SNS] {Player} wurde nach {Sekunden}s aus dem Schacht geworfen (10s Cooldown).",
                playerControl.PlayerInfo?.PlayerName, GameSession.SnsVentMaxSeconds);
        });
    }

    /// <summary>Verlaesst der Spieler den Schacht von selbst, Cooldown setzen und Timer stoppen.</summary>
    [EventListener]
    public void OnPlayerVentExit(IPlayerVentExitEvent e)
    {
        if (!Manager.TryGetSession(e.Game, GameMode.ClassicSns, out var session))
        {
            return;
        }

        var playerId = e.PlayerControl.PlayerInfo!.PlayerId;
        session.CancelVentKickTimer(playerId);
        StartVentCooldown(session, playerId);
    }

    /// <summary>Verhindert erneutes Vent-Betreten waehrend der 10-Sekunden-Abklingzeit.</summary>
    [EventListener]
    public void OnPlayerVentEnterAttempt(IPlayerVentEnterEvent e)
    {
        if (!Manager.TryGetSession(e.Game, GameMode.ClassicSns, out var session))
        {
            return;
        }

        var playerId = e.PlayerControl.PlayerInfo!.PlayerId;
        if (session.VentCooldownUntil.TryGetValue(playerId, out var until) && DateTime.UtcNow < until)
        {
            e.IsCancelled = true; // Cooldown aktiv -> Betreten verhindern.
        }
    }

    private static void StartVentCooldown(GameSession session, byte playerId) =>
        session.VentCooldownUntil[playerId] = DateTime.UtcNow.AddSeconds(GameSession.SnsVentCooldownSeconds);

    /// <summary>Erzwingt eine feste Verwandlungsdauer von 25 Sekunden fuer den Shapeshifter.</summary>
    [EventListener]
    public void OnPlayerShapeshift(IPlayerShapeshiftEvent e)
    {
        if (!Manager.TryGetSession(e.Game, GameMode.ClassicSns, out _))
        {
            return;
        }

        // Manche Impostor.Api-Versionen erlauben, die Dauer direkt am Event zu setzen.
        // Falls nicht vorhanden, muss die Rueckverwandlung manuell nach 25s per RPC
        // ausgeloest werden (siehe ShapeshiftHelper).
        _ = ShapeshiftHelper.ForceRevertAfterAsync(e.PlayerControl, GameSession.SnsShapeshiftDurationSeconds);
    }

    // =====================================================================
    // MODUS 2: HOT POTATO
    // =====================================================================

    [EventListener]
    public void OnPlayerMurderHotPotato(IPlayerMurderEvent e)
    {
        if (!Manager.TryGetSession(e.Game, GameMode.HotPotato, out var session))
        {
            return;
        }

        HotPotato.OnTouch(e.Game, session, e.ClientPlayer.Character, e.PlayerControl, _logger);
    }

    // =====================================================================
    // MODUS 3: INFECTION
    // =====================================================================

    [EventListener]
    public void OnPlayerMurderInfection(IPlayerMurderEvent e)
    {
        if (!Manager.TryGetSession(e.Game, GameMode.Infection, out var session))
        {
            return;
        }

        Infection.OnTouch(session, e.ClientPlayer.Character, e.PlayerControl, _logger);
        // Verhindert, dass die Beruehrung als "echter" Kill gewertet wird
        // (Opfer soll infiziert werden, nicht sterben/Leiche hinterlassen).
        e.IsCancelled = true;
    }

    // =====================================================================
    // PUNKT 5: KILL-COOLDOWN BYPASS
    // =====================================================================

    [EventListener]
    public void OnPlayerMurderCooldownBypass(IPlayerMurderEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);
        if (!session.BypassKillCooldown)
        {
            return;
        }

        // Setzt die Kill-Cooldown-Option des Spiels effektiv auf 0,
        // damit Impostoren sofort wieder toeten koennen.
        e.Game.Options.KillCooldown = 0f;
    }
}
