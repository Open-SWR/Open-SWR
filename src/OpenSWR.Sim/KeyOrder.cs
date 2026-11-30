namespace OpenSWR.Sim;

/// <summary>Key order for lists that are usually built in key order already.</summary>
internal static class KeyOrder
{
    /// <summary>
    /// The list in ascending key order, equal keys in list order (the order OrderBy gives). A list already in that
    /// order is returned as it is, without a copy.
    /// </summary>
    internal static List<T> Sorted<T>(List<T> list, Func<T, ulong> key)
    {
        for (int i = 1; i < list.Count; i++)
        {
            if (key(list[i - 1]) > key(list[i]))
            {
                return [.. list.OrderBy(key)];
            }
        }

        return list;
    }
}
