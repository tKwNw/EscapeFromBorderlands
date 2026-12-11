using System;
using System.Collections.Generic;

namespace EscapeFromBorderlands.Client;

// Each invocation owns its list, including nested Unity/native callbacks.
// Return only after every consumer finishes, including an awaited transaction.
internal static class WorkList<T>
{
    [ThreadStatic] private static Stack<List<T>>? Spare;

    internal static List<T> Rent()
    {
        var spare = Spare;
        return spare is { Count: > 0 } ? spare.Pop() : new List<T>();
    }

    internal static void Return(List<T> list)
    {
        list.Clear();
        if (list.Capacity > 4096)
            return;
        var spare = Spare ??= new Stack<List<T>>(4);
        if (spare.Count < 4)
            spare.Push(list);
    }
}
