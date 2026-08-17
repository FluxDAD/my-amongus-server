using System.Collections.Concurrent;
using Impostor.Api.Games;
using Impostor.Api.Innersloth;
using Microsoft.Extensions.Logging;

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
    // Event-Handler laufen parallel fuer mehrere Lobbys: eine normale
    // Dictionary koennte dabei intern korrumpieren und spaeter mit scheinbar
    // unerklaerlichen Ausnahmen aus Event-Handlern auffallen.
    private readonly ConcurrentDictionary<IGame, GameSession> _sessions = new();

    public GameSession GetOrCreateSession(IGame game) =>
        _sessions.GetOrAdd(game, static g => new GameSession(g));

    /// <summary>
    /// Entfernt die Session und raeumt deren Timer auf. Fehler beim Aufraeumen
    /// werden geloggt (statt verschluckt), verhindern aber nicht das Entfernen.
    /// </summary>
    public void RemoveSession(IGame game, ILogger? logger = null)
    {
        if (!_sessions.TryRemove(game, out var session))
        {
            return;
        }

        try
        {
            session.Dispose();
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "[Session] Aufraeumen der Session fuer Spiel {Code} fehlgeschlagen.", game.Code);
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
    public Dictionary<byte, CancellationTokenSource> VentKickTimers { get; } = new();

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
        // Jeden Timer einzeln abbrechen: ein fehlgeschlagenes Cancel() darf die
        // restlichen Timer nicht am Aufraeumen hindern (sonst laufen sie weiter
        // und feuern in eine bereits beendete Runde). Gesammelte Fehler werden
        // anschliessend gebuendelt weitergegeben.
        var failures = new List<Exception>();

        CancelAndDispose(failures, RoundTimer);
        RoundTimer = null;

        CancelAndDispose(failures, PotatoTimer);
        PotatoTimer = null;

        foreach (var cts in VentKickTimers.Values)
        {
            CancelAndDispose(failures, cts);
        }
        VentKickTimers.Clear();

        if (failures.Count > 0)
        {
            throw new AggregateException("Timer der Session konnten nicht vollstaendig abgebrochen werden.", failures);
        }
    }

    private static void CancelAndDispose(List<Exception> failures, CancellationTokenSource? cts)
    {
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Timer war schon aufgeraeumt - erwarteter, harmloser Fall.
        }
        catch (Exception ex)
        {
            failures.Add(ex);
        }

        try
        {
            cts.Dispose();
        }
        catch (Exception ex)
        {
            failures.Add(ex);
        }
    }
}
