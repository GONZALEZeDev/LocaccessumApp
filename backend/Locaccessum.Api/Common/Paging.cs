namespace Locaccessum.Api.Common;

public static class Paging
{
    public const int DefaultTake = 100;
    public const int MaxTake = 200;

    public static (int Skip, int Take) Clamp(int skip, int take) =>
        (Math.Max(0, skip), Math.Clamp(take <= 0 ? DefaultTake : take, 1, MaxTake));
}
