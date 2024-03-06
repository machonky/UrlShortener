using Microsoft.EntityFrameworkCore;

namespace UrlShortener.WebApi.Services;

public class UrlShorteningService
{
    public const int NumberOfCharsInShortLink = 7;
    private const string Alphabet = "ABCDEFGHHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
    private readonly ICodeGenerationStrategy codeGenerationStrategy;

    public UrlShorteningService(ApplicationDbContext dbContext)
    {
        codeGenerationStrategy = new DefaultCodeGenerationStrategy(dbContext, Alphabet, NumberOfCharsInShortLink);
    }

    interface ICodeGenerationStrategy
    {
        Task<string> GenerateCodeAsync();
    }

    class DefaultCodeGenerationStrategy : ICodeGenerationStrategy
    {
        private readonly ApplicationDbContext dbContext;
        private readonly string alphabet;
        private readonly int codeLength;
        private readonly RandomTextGenerator randomText;

        public DefaultCodeGenerationStrategy(ApplicationDbContext dbContext, string alphabet, int codeLength)
        {
            this.dbContext = dbContext;
            this.alphabet = alphabet;
            this.codeLength = codeLength;
            randomText = new(this.codeLength);
        }

        public async Task<string> GenerateCodeAsync()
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

    public async Task<string> GenerateUniqueCodeAsync() => await codeGenerationStrategy.GenerateCodeAsync();
}
