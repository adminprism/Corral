namespace Corral.Models;

internal readonly record struct PixelPoint(int X, int Y)
{
    public static PixelPoint operator +(PixelPoint a, PixelPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static PixelPoint operator -(PixelPoint a, PixelPoint b) => new(a.X - b.X, a.Y - b.Y);

    public int DistanceTo(PixelPoint other)
    {
        double dx = (double)X - other.X;
        double dy = (double)Y - other.Y;
        return (int)Math.Min(int.MaxValue, Math.Sqrt(dx * dx + dy * dy));
    }
}

internal readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public PixelPoint Location => new(X, Y);
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(int x, int y) => x >= X && y >= Y && x < Right && y < Bottom;

    public bool Contains(PixelPoint point) => Contains(point.X, point.Y);

    public bool Intersects(PixelRect other) =>
        X < other.Right && Right > other.X && Y < other.Bottom && Bottom > other.Y;

    public PixelRect Offset(int dx, int dy) => new(X + dx, Y + dy, Width, Height);

    public PixelRect WithSize(int width, int height) => new(X, Y, width, height);
}
