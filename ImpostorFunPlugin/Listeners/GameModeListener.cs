using Impostor.Api.Events;
using Impostor.Api.Events.Player;
using Impostor.Api.Games;
using Impostor.Api.Innersloth;
using ImpostorFunPlugin.GameModes;
using ImpostorFunPlugin.Services;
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
    private readonly BotManager _botManager;
    public static readonly GameModeManager Manager = new();

    public GameModeListener(ILogger logger, BotManager botManager)
    {
        _logger = logger;
        _botManager = botManager;
    }

    /// <summary>
    /// Gibt Session- und Bot-Zustand einer beendeten Lobby frei. Ohne dieses
    /// Aufraeumen halten die statischen Dictionaries jede jemals gestartete
    /// Lobby (inkl. Timern und IGame-Referenzen) bis zum Server-Neustart.
    /// </summary>
    [EventListener]
    public void OnGameDestroyed(IGameDestroyedEvent e)
    {
        Manager.RemoveSession(e.Game);
        _botManager.RemoveGame(e.Game);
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
        if (e.ClientPlayer.Character is not null)
        {
            await UnlockAllHelper.ApplyAsync(e.ClientPlayer.Character);
        }

        var isHost = e.ClientPlayer.Client.Id == e.Game.HostId;
        if (isHost && e.ClientPlayer.Character is not null)
        {
            await HostLevelHelper.ApplyAsync(e.ClientPlayer.Character);
            _logger.LogInformation(
                "[HostLevel] Host-Level fuer {Player} auf {Level} gesetzt.",
                e.ClientPlayer.Character.PlayerInfo?.PlayerName,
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
            session.RoundTimer?.Cancel();
            session.RoundTimer = new CancellationTokenSource();
            var token = session.RoundTimer.Token;

            _ = RunRoundTimerAsync(e.Game, seconds, token);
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
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            _logger.LogInformation("[Roundtime] Zeit abgelaufen - Crew gewinnt.");
            // GameHelper.EndGameCrewWin(game); // Passe an die tatsaechliche
            // Impostor.Api-Methode zum erzwungenen Spielende an, z.B.
            // game.GameNet.GameData... oder eine eigene RPC-Broadcast-Loesung.
            await GameEndHelper.EndGameAsync(game, crewWins: true);
        }
        catch (TaskCanceledException)
        {
            // Runde wurde vorher regulaer beendet -> nichts zu tun.
        }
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

        var playerId = e.PlayerControl.PlayerInfo!.PlayerId;
        session.VentEnteredAt[playerId] = DateTime.UtcNow;

        // Bestehenden Kick-Timer fuer diesen Spieler abbrechen und neu starten.
        if (session.VentKickTimers.TryRemove(playerId, out var oldCts))
        {
            oldCts.Cancel();
        }

        var cts = new CancellationTokenSource();
        session.VentKickTimers[playerId] = cts;

        _ = KickFromVentAfterDelayAsync(e.Game, e.PlayerControl, session, cts.Token);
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

        var playerId = e.PlayerControl.PlayerInfo!.PlayerId;

        if (session.VentKickTimers.TryRemove(playerId, out var cts))
        {
            cts.Cancel();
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

        var playerId = e.PlayerControl.PlayerInfo!.PlayerId;
        if (session.VentCooldownUntil.TryGetValue(playerId, out var until) && DateTime.UtcNow < until)
        {
            e.IsCancelled = true; // Cooldown aktiv -> Betreten verhindern.
        }
    }

    private async Task KickFromVentAfterDelayAsync(
        IGame game,
        Impostor.Api.Innersloth.Customization.IPlayerControl playerControl,
        GameSession session,
        CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(GameSession.SnsVentMaxSeconds), token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            // Spieler zwangsweise aus dem Schacht werfen.
            // Die exakte API-Methode heisst je nach Version z.B.
            // playerControl.ExitVent(ventId) oder wird ueber ein RPC broadcastet.
            await VentHelper.ForceExitVentAsync(playerControl);

            var playerId = playerControl.PlayerInfo!.PlayerId;
            session.VentCooldownUntil[playerId] = DateTime.UtcNow.AddSeconds(GameSession.SnsVentCooldownSeconds);
            session.VentKickTimers.TryRemove(playerId, out _);

            _logger.LogInformation(
                "[SNS] {Player} wurde nach {Sekunden}s aus dem Schacht geworfen (10s Cooldown).",
                playerControl.PlayerInfo?.PlayerName, GameSession.SnsVentMaxSeconds);
        }
        catch (TaskCanceledException)
        {
            // Spieler ist regulaer ausgestiegen, bevor die Zeit ablief.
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
        _ = ShapeshiftHelper.ForceRevertAfterAsync(e.PlayerControl, GameSession.SnsShapeshiftDurationSeconds);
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

        // Character/PlayerInfo stammen aus Netcode-Daten des Clients und koennen
        // fehlen - ohne Pruefung wirft der Handler dann eine NullReferenceException.
        var killer = e.ClientPlayer.Character;
        if (killer?.PlayerInfo is null || e.PlayerControl?.PlayerInfo is null)
        {
            return;
        }

        HotPotato.OnTouch(e.Game, session, killer, e.PlayerControl, _logger);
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

        var toucher = e.ClientPlayer.Character;
        if (toucher?.PlayerInfo is null || e.PlayerControl?.PlayerInfo is null)
        {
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
