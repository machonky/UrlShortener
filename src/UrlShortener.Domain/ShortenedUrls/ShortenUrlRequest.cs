namespace UrlShortener.Domain.ShortenedUrls;

public class ShortenUrlRequest
{
    public string Url { get; set; } = string.Empty;
    public string? RequestedCode { get; set; }
}
