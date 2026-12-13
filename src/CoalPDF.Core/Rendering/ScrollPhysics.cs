namespace CoalPDF.Core;

public static class ScrollPhysics
{
    public static double Follow(double position, double target, double seconds, double response)
    {
        if (Math.Abs(target - position) <= .5) return target;
        return position + (target - position) * (1 - Math.Exp(-response * Math.Clamp(seconds, 0, .05)));
    }

    public static double WheelTarget(double target, double delta, double extent) =>
        Math.Clamp(target - delta * 108, 0, Math.Max(0, extent));
}
