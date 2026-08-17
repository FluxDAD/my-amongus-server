using Impostor.Api.Games;
using Impostor.Api.Innersloth;
using ImpostorFunPlugin.Common;

namespace ImpostorFunPlugin.GameModes;

/// <summary>Verfuegbare Spielmodi.</summary>
public enum GameMode
{
    Classic,        // Standard-Among-Us, nur mit den globalen Fun-Settings aus Punkt 5.
    ClassicSns,      // MODUS 1: Shift 'N Seek
    HotPotato,       // MODUS 2: Heisse Kartoffel
    Infection        // MODUS 3: Zombie-Infektion
}

/// <summary>
/// Haelt pro laufendem <see cref="IGame"/> den gewaehlten Modus sowie
/// modusspezifische Laufzeitdaten (Timer, Kartoffel-Traeger, Infizierte, ...).
/// Statisch/Singleton-artig ueber ein ConditionalWeakTable-Pattern realisiert,
/// damit pro Game-Instanz ein eigener Zustand existiert und beim Game-Ende
/// automatisch aufgeraeumt wird.
/// </summary>
public class GameModeManager
{
    private readonly Dictionary<IGame, GameSession> _sessions = new();

    public GameSession GetOrCreateSession(IGame game) =>
        _sessions.GetOrAdd(game, g => new GameSession(g));

    /// <summary>
    /// Liefert die Session nur, wenn fuer das Spiel gerade der erwartete Modus
    /// aktiv ist. Spart in jedem Event-Listener das Muster
    /// "Session holen + Modus pruefen + return".
    /// </summary>
    public bool TryGetSession(IGame game, GameMode mode, out GameSession session)
    {
        session = GetOrCreateSession(game);
        return session.Mode == mode;
    }

    public void RemoveSession(IGame game)
    {
        if (_sessions.TryGetValue(game, out var session))
        {
            session.Dispose();
            _sessions.Remove(game);
        }
    }
}

/// <summary>
/// Laufzeitzustand fuer genau eine Runde (ein <see cref="IGame"/>).
/// </summary>
public class GameSession : IDisposable
{
    public IGame Game { get; }

    // --- Allgemeine Einstellungen (Punkt 5) -----------------------------
    public GameMode Mode { get; set; } = GameMode.Classic;
    public int? RoundTimeSeconds { get; set; }         // /roundtime
    public int? ImpostorCountOverride { get; set; }     // /impostor
    public bool BypassKillCooldown { get; set; }        // /killcd

    // --- MODUS 1: Classic SNS -------------------------------------------
    public const int SnsVentMaxSeconds = 5;
    public const int SnsVentCooldownSeconds = 10;
    public const int SnsShapeshiftDurationSeconds = 25;

    /// <summary>Wann ist ein Spieler (nach PlayerId) zuletzt aus dem Schacht geworfen worden?</summary>
    public Dictionary<byte, DateTime> VentCooldownUntil { get; } = new();

    /// <summary>Wann ist ein Spieler (nach PlayerId) in den Schacht eingestiegen?</summary>
    public Dictionary<byte, DateTime> VentEnteredAt { get; } = new();

    // --- MODUS 2: Hot Potato ---------------------------------------------
    public byte? PotatoHolderPlayerId { get; set; }
    public int PotatoTimeoutSeconds { get; set; } = 20;

    // --- MODUS 3: Infection -----------------------------------------------
    public HashSet<byte> InfectedPlayerIds { get; } = new();

    // --- Abbrechbare Timer (Rundenzeit, Kartoffel, Vent-Zeitlimit) --------
    private readonly Dictionary<byte, CancellationTokenSource> _ventKickTimers = new();
    private CancellationTokenSource? _roundTimer;
    private CancellationTokenSource? _potatoTimer;

    public GameSession(IGame game)
    {
        Game = game;
    }

    /// <summary>Startet den /roundtime-Timer neu und liefert dessen Token.</summary>
    public CancellationToken RestartRoundTimer() => DelayedAction.Restart(ref _roundTimer);

    /// <summary>Startet den Hot-Potato-Timer neu und liefert dessen Token.</summary>
    public CancellationToken RestartPotatoTimer() => DelayedAction.Restart(ref _potatoTimer);

    /// <summary>Startet das Vent-Zeitlimit eines Spielers neu und liefert dessen Token.</summary>
    public CancellationToken RestartVentKickTimer(byte playerId) =>
        DelayedAction.Restart(_ventKickTimers, playerId);

    public void CancelVentKickTimer(byte playerId)
    {
        if (_ventKickTimers.Remove(playerId, out var timer))
        {
            timer.Cancel();
        }
    }

    public void Dispose()
    {
        _roundTimer?.Cancel();
        _potatoTimer?.Cancel();
        foreach (var timer in _ventKickTimers.Values)
        {
            timer.Cancel();
        }
        _ventKickTimers.Clear();
    }
}
