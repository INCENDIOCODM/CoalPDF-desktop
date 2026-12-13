namespace CoalPDF.Core;

public readonly record struct ReadingPosition(int Page, double X, double Y, double? WithinPageY = null);

public sealed class NavigationHistory
{
    private readonly Stack<ReadingPosition> back = [];
    private readonly Stack<ReadingPosition> forward = [];

    public void Record(ReadingPosition position)
    {
        if (!back.TryPeek(out var previous) || previous != position) back.Push(position);
        forward.Clear();
    }

    public ReadingPosition? Back(ReadingPosition current) => Move(back, forward, current);
    public ReadingPosition? Forward(ReadingPosition current) => Move(forward, back, current);

    public void Clear()
    {
        back.Clear();
        forward.Clear();
    }

    private static ReadingPosition? Move(Stack<ReadingPosition> from, Stack<ReadingPosition> to, ReadingPosition current)
    {
        if (!from.TryPop(out var target)) return null;
        to.Push(current);
        return target;
    }
}
