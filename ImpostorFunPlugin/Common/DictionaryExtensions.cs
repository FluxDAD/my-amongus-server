namespace ImpostorFunPlugin.Common;

public static class DictionaryExtensions
{
    /// <summary>Liest den Wert zum Schluessel oder legt ihn per Factory an.</summary>
    public static TValue GetOrAdd<TKey, TValue>(
        this Dictionary<TKey, TValue> dictionary,
        TKey key,
        Func<TKey, TValue> factory)
        where TKey : notnull
    {
        if (!dictionary.TryGetValue(key, out var value))
        {
            value = factory(key);
            dictionary[key] = value;
        }

        return value;
    }
}
