using Impostor.Api.Events;
using Impostor.Api.Events.Player;
using Impostor.Api.Games;
using Impostor.Api.Innersloth;
using Impostor.Api.Innersloth.Customization;
using ImpostorFunPlugin.GameModes;
using ImpostorFunPlugin.Support;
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
        var character = e.ClientPlayer.Character;
        if (character is null)
        {
            _logger.LogDebug("[Join] Client {ClientId} hat noch keinen Character - Kosmetik/Level werden uebersprungen.", e.ClientPlayer.Client.Id);
            return;
        }

        var playerName = character.PlayerInfo?.PlayerName;

        // Beide Helfer sind reine Komfort-Features: schlaegt einer fehl, darf das
        // den Beitritt nicht abbrechen - der Fehler muss aber im Log landen.
        try
        {
            await UnlockAllHelper.ApplyAsync(character);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[UnlockAll] Konnte Kosmetik fuer {Player} nicht freischalten.", playerName);
        }

        if (e.ClientPlayer.Client.Id != e.Game.HostId)
        {
            return;
        }

        try
        {
            await HostLevelHelper.ApplyAsync(character);
            _logger.LogInformation(
                "[HostLevel] Host-Level fuer {Player} auf {Level} gesetzt.",
                playerName,
                HostLevelHelper.DesiredHostLevel);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[HostLevel] Konnte Host-Level fuer {Player} nicht setzen.", playerName);
        }
    }

    [EventListener]
    public void OnGameStarted(IGameStartedEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);

        // Punkt 5: /roundtime -> Rundenzeit-Timer starten. Nach Ablauf gewinnt die Crew.
        if (session.RoundTimeSeconds is { } seconds)
        {
            if (session.RoundTimer is { } previousTimer)
            {
                previousTimer.Cancel();
                previousTimer.Dispose();
            }

            session.RoundTimer = new CancellationTokenSource();
            var token = session.RoundTimer.Token;

            BackgroundTask.Run(
                () => RunRoundTimerAsync(e.Game, seconds, token),
                _logger,
                $"Rundenzeit-Timer ({seconds}s)");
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

    private async Task RunRoundTimerAsync(IGame game, int seconds, CancellationToken token)
    {
        await Task.Delay(TimeSpan.FromSeconds(seconds), token);
        token.ThrowIfCancellationRequested();

        _logger.LogInformation("[Roundtime] Zeit abgelaufen - Crew gewinnt.");
        // GameHelper.EndGameCrewWin(game); // Passe an die tatsaechliche
        // Impostor.Api-Methode zum erzwungenen Spielende an, z.B.
        // game.GameNet.GameData... oder eine eigene RPC-Broadcast-Loesung.
        await GameEndHelper.EndGameAsync(game, crewWins: true);
    }

    // =====================================================================
    // MODUS 1: CLASSIC SNS
    // =====================================================================

    /// <summary>Engineer betritt einen Schacht -> Countdown fuer max. 5 Sekunden starten.</summary>
    [EventListener]
    public void OnPlayerVentEnter(IPlayerVentEnterEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);
        if (session.Mode != GameMode.ClassicSns)
        {
            return;
        }

        if (e.PlayerControl.PlayerInfo is not { } playerInfo)
        {
            _logger.LogWarning("[SNS] Vent-Eintritt ohne PlayerInfo - Zeitlimit kann nicht gesetzt werden.");
            return;
        }

        var playerId = playerInfo.PlayerId;
        session.VentEnteredAt[playerId] = DateTime.UtcNow;

        // Bestehenden Kick-Timer fuer diesen Spieler abbrechen und neu starten.
        if (session.VentKickTimers.Remove(playerId, out var oldCts))
        {
            oldCts.Cancel();
            oldCts.Dispose();
        }

        var cts = new CancellationTokenSource();
        session.VentKickTimers[playerId] = cts;

        BackgroundTask.Run(
            () => KickFromVentAfterDelayAsync(e.PlayerControl, session, playerId, cts.Token),
            _logger,
            $"Vent-Zeitlimit fuer {playerInfo.PlayerName}");
    }

    /// <summary>Verlaesst der Spieler den Schacht von selbst, Cooldown setzen und Timer stoppen.</summary>
    [EventListener]
    public void OnPlayerVentExit(IPlayerVentExitEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);
        if (session.Mode != GameMode.ClassicSns)
        {
            return;
        }

        if (e.PlayerControl.PlayerInfo is not { } playerInfo)
        {
            _logger.LogWarning("[SNS] Vent-Austritt ohne PlayerInfo - Cooldown kann nicht gesetzt werden.");
            return;
        }

        var playerId = playerInfo.PlayerId;

        if (session.VentKickTimers.Remove(playerId, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
        }

        session.VentCooldownUntil[playerId] = DateTime.UtcNow.AddSeconds(GameSession.SnsVentCooldownSeconds);
    }

    /// <summary>Verhindert erneutes Vent-Betreten waehrend der 10-Sekunden-Abklingzeit.</summary>
    [EventListener]
    public void OnPlayerVentEnterAttempt(IPlayerVentEnterEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);
        if (session.Mode != GameMode.ClassicSns)
        {
            return;
        }

        if (e.PlayerControl.PlayerInfo is not { } playerInfo)
        {
            _logger.LogWarning("[SNS] Vent-Versuch ohne PlayerInfo - Cooldown kann nicht geprueft werden.");
            return;
        }

        if (session.VentCooldownUntil.TryGetValue(playerInfo.PlayerId, out var until) && DateTime.UtcNow < until)
        {
            e.IsCancelled = true; // Cooldown aktiv -> Betreten verhindern.
        }
    }

    private async Task KickFromVentAfterDelayAsync(
        IPlayerControl playerControl,
        GameSession session,
        byte playerId,
        CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(GameSession.SnsVentMaxSeconds), token);
            token.ThrowIfCancellationRequested();

            // Spieler zwangsweise aus dem Schacht werfen.
            // Die exakte API-Methode heisst je nach Version z.B.
            // playerControl.ExitVent(ventId) oder wird ueber ein RPC broadcastet.
            await VentHelper.ForceExitVentAsync(playerControl);

            // Cooldown auch dann setzen, wenn der Rauswurf oben fehlschlaegt:
            // sonst kaeme der Spieler durch einen API-Fehler um die Abklingzeit
            // herum. Deshalb steht das Aufraeumen im finally-Block.
            _logger.LogInformation(
                "[SNS] {Player} wurde nach {Sekunden}s aus dem Schacht geworfen (10s Cooldown).",
                playerControl.PlayerInfo?.PlayerName, GameSession.SnsVentMaxSeconds);
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                session.VentCooldownUntil[playerId] = DateTime.UtcNow.AddSeconds(GameSession.SnsVentCooldownSeconds);
                if (session.VentKickTimers.Remove(playerId, out var cts))
                {
                    cts.Dispose();
                }
            }
        }
    }

    /// <summary>Erzwingt eine feste Verwandlungsdauer von 25 Sekunden fuer den Shapeshifter.</summary>
    [EventListener]
    public void OnPlayerShapeshift(IPlayerShapeshiftEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);
        if (session.Mode != GameMode.ClassicSns)
        {
            return;
        }

        // Manche Impostor.Api-Versionen erlauben, die Dauer direkt am Event zu setzen.
        // Falls nicht vorhanden, muss die Rueckverwandlung manuell nach 25s per RPC
        // ausgeloest werden (siehe ShapeshiftHelper).
        BackgroundTask.Run(
            () => ShapeshiftHelper.ForceRevertAfterAsync(e.PlayerControl, GameSession.SnsShapeshiftDurationSeconds),
            _logger,
            $"Rueckverwandlung von {e.PlayerControl.PlayerInfo?.PlayerName}");
    }

    // =====================================================================
    // MODUS 2: HOT POTATO
    // =====================================================================

    [EventListener]
    public void OnPlayerMurderHotPotato(IPlayerMurderEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);
        if (session.Mode != GameMode.HotPotato)
        {
            return;
        }

        if (e.ClientPlayer.Character is not { } toucher)
        {
            _logger.LogWarning("[HotPotato] Murder-Event ohne Character des Ausloesers - Kartoffel wird nicht weitergegeben.");
            return;
        }

        HotPotato.OnTouch(e.Game, session, toucher, e.PlayerControl, _logger);
    }

    // =====================================================================
    // MODUS 3: INFECTION
    // =====================================================================

    [EventListener]
    public void OnPlayerMurderInfection(IPlayerMurderEvent e)
    {
        var session = Manager.GetOrCreateSession(e.Game);
        if (session.Mode != GameMode.Infection)
        {
            return;
        }

        if (e.ClientPlayer.Character is not { } toucher)
        {
            _logger.LogWarning("[Infection] Murder-Event ohne Character des Ausloesers - Infektion wird nicht uebertragen.");
            return;
        }

        Infection.OnTouch(session, toucher, e.PlayerControl, _logger);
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
