namespace UrlShortener.WebApi.Services;

public class UrlShorteningServiceOptions
{
    public enum CodeStrategy
    {
        Default,
        PreCalculated
    };

    public int CodeLength { get; set; } = UrlShorteningService.ShortCodeMaxLength;
    public string Alphabet { get; set; } = "ABCDEFGHHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
    public int? CacheExpiryMins { get; set; }
    public CodeStrategy CodeGenerationStrategy { get; set; } = CodeStrategy.Default;
    public int? PrecalculatedCodeCount { get; set; }
}
