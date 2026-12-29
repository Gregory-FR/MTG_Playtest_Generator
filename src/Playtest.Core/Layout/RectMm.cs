namespace Playtest.Core.Layout;

public readonly record struct RectMm(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double CentreX => X + Width / 2;
    public double CentreY => Y + Height / 2;

    public RectMm Inflate(double mm) => new(X - mm, Y - mm, Width + 2 * mm, Height + 2 * mm);
}
