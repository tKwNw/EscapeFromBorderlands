namespace EscapeFromBorderlands.Server;

internal static class SequenceView
{
    // Existing indexed collections need no copy. Deferred native/foreign
    // sequences are still materialized once before repeated grid comparisons.
    internal static IReadOnlyList<T> Read<T>(IEnumerable<T>? source)
    {
        if (source is null)
            return Array.Empty<T>();
        if (source is T[] array)
            return array;
        if (source.GetType() == typeof(List<T>))
            return (List<T>)source;
        // Custom enumerable/indexer contracts still take their original snapshot.
        return source.ToArray();
    }

    internal static T? FirstNamed<T>(IReadOnlyList<T> source, string? name, Func<T, string?> nameOf) where T : class
    {
        for (var i = 0; i < source.Count; i++)
            if (nameOf(source[i]) == name)
                return source[i];
        return null;
    }
}
