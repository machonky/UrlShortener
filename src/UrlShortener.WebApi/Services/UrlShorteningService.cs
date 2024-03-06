using Microsoft.EntityFrameworkCore;

namespace UrlShortener.WebApi.Services;

public class UrlShorteningService
{
    public const int NumberOfCharsInShortLink = 7;
    private const string Alphabet = "ABCDEFGHHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
    private readonly CodeGenerationStrategy codeGenerationStrategy;

    public UrlShorteningService(ApplicationDbContext dbContext)
    {
        //codeGenerationStrategy = new DefaultCodeGenerationStrategy(dbContext, Alphabet, NumberOfCharsInShortLink);
        codeGenerationStrategy = new PrecalculatedCodeGenerationStrategy(dbContext, Alphabet, NumberOfCharsInShortLink, 5);
    }

    abstract class CodeGenerationStrategy
    {
        protected readonly ApplicationDbContext dbContext;
        protected readonly string alphabet;
        protected readonly int codeLength;
        protected readonly RandomTextGenerator randomText;

        public CodeGenerationStrategy(ApplicationDbContext dbContext, string alphabet, int codeLength)
        {
            this.dbContext = dbContext;
            this.alphabet = alphabet;
            this.codeLength = codeLength;
            randomText = new(this.codeLength);
        }

        public abstract Task<string> GenerateCodeAsync();
    }

    class DefaultCodeGenerationStrategy : CodeGenerationStrategy
    {
        public DefaultCodeGenerationStrategy(ApplicationDbContext dbContext, string alphabet, int codeLength)
            : base(dbContext, alphabet, codeLength)
        {}

        public override async Task<string> GenerateCodeAsync()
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

    /// <summary>
    /// PrecalculatedCodeGenerationStrategy should only be used where the service is a singleton
    /// </summary>
    class PrecalculatedCodeGenerationStrategy : CodeGenerationStrategy
    {
        private readonly int precalculatedCodeCount;
        private Stack<string> precalculatedCodes;

        public PrecalculatedCodeGenerationStrategy(ApplicationDbContext dbContext, string alphabet, int codeLength, int precalculatedCodeCount)
            : base(dbContext, alphabet, codeLength)
        {
            this.precalculatedCodeCount = precalculatedCodeCount;
            precalculatedCodes = new Stack<string>(this.precalculatedCodeCount);
            PreCalculateCodes().Wait();
        }

        private async Task PreCalculateCodes()
        {
            while (precalculatedCodes.Count < precalculatedCodeCount)
            {
                var trialCodes = new HashSet<string>();
                for(int i = 0; i < precalculatedCodeCount; i++)
                {
                    trialCodes.Add(await randomText.GenerateAsync(alphabet));
                }

                // Check the DB for the collection in a single call.
                var existingTrialCodes = new HashSet<string>(
                    dbContext.ShortenedUrls
                        .Where(su => trialCodes.Contains(su.Code))
                        .Select(su => su.Code));

                trialCodes.ExceptWith(existingTrialCodes);
                foreach (var code in trialCodes)
                {
                    precalculatedCodes.Push(code);
                }
            }
        }

        public override async Task<string> GenerateCodeAsync()
        {
            if (precalculatedCodes.Count == 0)
            {
                await PreCalculateCodes();
            }

            return precalculatedCodes.Pop();
        }
    }

    public async Task<string> GenerateUniqueCodeAsync() => await codeGenerationStrategy.GenerateCodeAsync();
}
