namespace QuickKsef.Application.Common;

/// <summary>One page of a longer list, with what the UI needs to render a paginator.</summary>
public sealed record PagedList<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public static class Paging
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Turns user input into a valid page number and size instead of failing on it.</summary>
    public static (int Page, int PageSize) Normalize(int? page, int? pageSize) => (
        Math.Max(page ?? 1, 1),
        Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize));
}
