namespace OrangeCoach.Core.Capture;

/// <summary>화면 좌표의 사각형. WinForms 없이 겹침을 판단하기 위한 것이다.</summary>
public readonly record struct ScreenRect(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>넓이가 있는 부분이 겹치면 true. 변만 맞닿은 것은 겹친 것으로 보지 않는다.</summary>
    public bool Intersects(ScreenRect other) =>
        !IsEmpty && !other.IsEmpty &&
        X < (long)other.X + other.Width && other.X < (long)X + Width &&
        Y < (long)other.Y + other.Height && other.Y < (long)Y + Height;

    /// <summary>
    /// 왼쪽, 오른쪽, 아래쪽을 border만큼 줄인다.
    /// Windows 창의 영역에는 눈에 보이지 않는 크기 조절용 테두리가 들어 있어서,
    /// 그대로 쓰면 옆 모니터에 붙여 둔 창이 그 모니터와 겹친 것으로 잘못 판단된다.
    /// </summary>
    public ScreenRect WithoutSideBorders(int border)
    {
        if (border <= 0)
        {
            return this;
        }
        return new ScreenRect(X + border, Y, Width - 2 * border, Height - border);
    }
}
