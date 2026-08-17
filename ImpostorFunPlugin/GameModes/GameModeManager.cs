using System.Collections.Concurrent;
using Impostor.Api.Games;
using Impostor.Api.Innersloth;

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
    // Nebenlaeufig: Chat-Befehle und Spiel-Events verschiedener Lobbies laufen
    // parallel, ein nicht synchronisiertes Dictionary kann dabei korrumpieren.
    private readonly ConcurrentDictionary<IGame, GameSession> _sessions = new();

    public GameSession GetOrCreateSession(IGame game) =>
        _sessions.GetOrAdd(game, g => new GameSession(g));

    public void RemoveSession(IGame game)
    {
        if (_sessions.TryRemove(game, out var session))
        {
            session.Dispose();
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
    public ConcurrentDictionary<byte, DateTime> VentCooldownUntil { get; } = new();

    /// <summary>Wann ist ein Spieler (nach PlayerId) in den Schacht eingestiegen?</summary>
    public ConcurrentDictionary<byte, DateTime> VentEnteredAt { get; } = new();
    public ConcurrentDictionary<byte, CancellationTokenSource> VentKickTimers { get; } = new();

    // --- MODUS 2: Hot Potato ---------------------------------------------
    public byte? PotatoHolderPlayerId { get; set; }
    public CancellationTokenSource? PotatoTimer { get; set; }
    public int PotatoTimeoutSeconds { get; set; } = 20;

    // --- MODUS 3: Infection -----------------------------------------------
    public HashSet<byte> InfectedPlayerIds { get; } = new();

    // --- Rundenzeit-Timer (Punkt 5, /roundtime) ---------------------------
    public CancellationTokenSource? RoundTimer { get; set; }

    public GameSession(IGame game)
    {
        Game = game;
    }

    public void Dispose()
    {
        RoundTimer?.Cancel();
        PotatoTimer?.Cancel();
        foreach (var cts in VentKickTimers.Values)
        {
            cts.Cancel();
        }
        VentKickTimers.Clear();
    }
}
