namespace Vitalink.Application.DTOs;

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public static class Paging
{
    public const int MaxPageSize = 100;
    public static int ClampPageSize(int pageSize) => pageSize is < 1 ? 20 : Math.Min(pageSize, MaxPageSize);
    public static int ClampPage(int page) => page < 1 ? 1 : page;
}
