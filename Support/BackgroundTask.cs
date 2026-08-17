using Microsoft.Extensions.Logging;

namespace ImpostorFunPlugin.Support;

/// <summary>
/// Startet langlaufende Hintergrund-Arbeit (Timer, verzoegerte RPC-Aufrufe),
/// deren Ergebnis niemand abwartet.
///
/// Ein blankes <c>_ = MeineTaskMethode()</c> verschluckt jede Ausnahme
/// stillschweigend: Die Task bleibt "unobserved", der Fehler landet nirgends
/// im Log und der Spielmodus haengt ohne erkennbare Ursache. Deshalb laeuft
/// jede Fire-and-Forget-Operation ueber diesen Helfer, der reguläres
/// Abbrechen von echten Fehlern trennt und letztere immer loggt.
/// </summary>
public static class BackgroundTask
{
    public static void Run(Func<Task> operation, ILogger logger, string description)
    {
        _ = ExecuteAsync(operation, logger, description);
    }

    private static async Task ExecuteAsync(Func<Task> operation, ILogger logger, string description)
    {
        try
        {
            await operation().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Erwarteter Fall: Timer wurde abgebrochen (Runde beendet, Vent
            // regulaer verlassen, Kartoffel weitergegeben).
            logger.LogDebug("[Background] {Description} wurde abgebrochen.", description);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[Background] {Description} ist fehlgeschlagen.", description);
        }
    }
}
