namespace ImpostorFunPlugin.Common;

/// <summary>
/// Gemeinsames Muster fuer abbrechbare Verzoegerungs-Timer (Rundenzeit,
/// Vent-Zeitlimit, Hot-Potato-Timer): laufenden Timer abbrechen, neuen starten
/// und den Ablauf stillschweigend verwerfen, sobald er abgebrochen wurde.
/// </summary>
public static class DelayedAction
{
    /// <summary>Bricht den laufenden Timer ab und ersetzt ihn durch einen neuen.</summary>
    public static CancellationToken Restart(ref CancellationTokenSource? timer)
    {
        timer?.Cancel();
        timer = new CancellationTokenSource();
        return timer.Token;
    }

    /// <summary>Wie <see cref="Restart(ref CancellationTokenSource?)"/>, aber pro Schluessel (z.B. PlayerId).</summary>
    public static CancellationToken Restart<TKey>(IDictionary<TKey, CancellationTokenSource> timers, TKey key)
    {
        if (timers.TryGetValue(key, out var running))
        {
            running.Cancel();
        }

        var timer = new CancellationTokenSource();
        timers[key] = timer;
        return timer.Token;
    }

    /// <summary>Startet <paramref name="action"/> nebenlaeufig nach der Wartezeit.</summary>
    public static void RunAfter(int seconds, CancellationToken token, Func<Task> action) =>
        _ = RunAfterAsync(seconds, token, action);

    public static async Task RunAfterAsync(int seconds, CancellationToken token, Func<Task> action)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        await action();
    }
}
