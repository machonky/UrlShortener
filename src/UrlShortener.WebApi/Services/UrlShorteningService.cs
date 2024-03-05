using Microsoft.EntityFrameworkCore;

namespace UrlShortener.WebApi.Services;

public class UrlShorteningService
{
    public const int NumberOfCharsInShortLink = 7;
    private const string Alphabet = "ABCDEFGHHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
    private readonly RandomTextGenerator randomText = new(NumberOfCharsInShortLink);
    private readonly ApplicationDbContext dbContext;

    public UrlShorteningService(ApplicationDbContext dbContext)
    {
        this.dbContext = dbContext;
    }

    public async Task<string> GenerateUniqueCodeAsync()
    {
        while (true)
        {
            var trialCode = await randomText.GenerateAsync(Alphabet);
            if (!await dbContext.ShortenedUrls.AnyAsync(u => u.Code == trialCode))
            {
                return trialCode;
            }
        }
    }
}
