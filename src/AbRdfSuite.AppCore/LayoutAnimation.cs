namespace AbRdfSuite.AppCore;

/// <summary>Moves canvas boxes from where they are to the places a layout gave them, over a short time with an ease-out curve.</summary>
public sealed class LayoutAnimation
{
    /// <summary>The time the move takes.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(400);

    private readonly (CanvasNode Node, double FromX, double FromY, double ToX, double ToY)[] moves;

    /// <summary>Initializes a new instance of the <see cref="LayoutAnimation"/> class.</summary>
    /// <param name="plan">Each node and the place it should end up; the nodes' current places are the start.</param>
    public LayoutAnimation(IEnumerable<(CanvasNode Node, double X, double Y)> plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        moves = plan.Select(p => (p.Node, p.Node.X, p.Node.Y, p.X, p.Y)).ToArray();
    }

    /// <summary>Gets a value indicating whether the animation has reached its end.</summary>
    public bool IsFinished { get; private set; }

    /// <summary>Gets how far along an ease-out cubic curve a fraction of the time is.</summary>
    /// <param name="fraction">The share of the time that has passed, 0 to 1.</param>
    /// <returns>The share of the distance covered, 0 to 1.</returns>
    public static double EaseOut(double fraction)
    {
        var t = Math.Clamp(double.IsNaN(fraction) ? 0 : fraction, 0, 1);
        return 1 - Math.Pow(1 - t, 3);
    }

    /// <summary>Puts every node where it belongs after the given time; from <see cref="Duration"/> on, exactly at its target.</summary>
    /// <param name="elapsed">The time since the animation began.</param>
    public void Advance(TimeSpan elapsed)
    {
        var done = elapsed >= Duration;
        var eased = done ? 1 : EaseOut(elapsed / Duration);
        foreach (var (node, fromX, fromY, toX, toY) in moves)
        {
            node.X = fromX + ((toX - fromX) * eased);
            node.Y = fromY + ((toY - fromY) * eased);
        }

        IsFinished = done;
    }
}
