namespace CoalPDF.Core;

public static class PageReordering
{
    public static T[] Move<T>(IReadOnlyList<T> order, int source, int target)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(source);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(source, order.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(target);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(target, order.Count);
        var reordered = order.ToList();
        var page = reordered[source];
        reordered.RemoveAt(source);
        reordered.Insert(target, page);
        return reordered.ToArray();
    }

    public static T[] Range<T>(IReadOnlyList<T> order, int anchor, int target) =>
        order.Skip(Math.Min(anchor, target)).Take(Math.Abs(anchor - target) + 1).ToArray();
}
