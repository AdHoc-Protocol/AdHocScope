// The lists of the generated packs.

namespace AdHocScope;

internal static class Lists
{
    /// <summary>Fills a list field of a pack: make is its ..._new method.</summary>
    public static List<T> Of<T>(Func<int, List<T>?> make, params T[] values)
    {
        var list = make(values.Length)!;
        list.Clear();
        list.AddRange(values);
        return list;
    }
}
