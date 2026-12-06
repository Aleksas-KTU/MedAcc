namespace Api.DTOs;

public record LinkDto(string Href, string Rel, string Method);

public class PagedResponse<T>
{
    public IEnumerable<T> Items { get; set; } = Enumerable.Empty<T>();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
    public List<LinkDto> Links { get; set; } = new();
}
