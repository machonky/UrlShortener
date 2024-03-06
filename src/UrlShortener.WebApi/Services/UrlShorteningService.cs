using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UrlShortener.WebApi.Domain;

namespace UrlShortener.WebApi.Services;

public class UrlShorteningService
{
    public const int ShortCodeMaxLength = 64;

    private readonly CodeGenerationStrategy codeGenerationStrategy;

    public int? CacheExpiryMins { get; }

    public UrlShorteningService(IOptions<UrlShorteningServiceOptions> options)
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        this.CacheExpiryMins = options.Value.CacheExpiryMins;

        var s = options.Value;
        if (s.CodeGenerationStrategy == UrlShorteningServiceOptions.CodeStrategy.PreCalculated)
        {
            if (!s.PrecalculatedCodeCount.HasValue) throw new ArgumentException("PrecalculatedCodeCount must be supplied for PreCalculated Codes");

            codeGenerationStrategy = new PrecalculatedCodeGenerationStrategy(s.Alphabet, s.CodeLength, s.PrecalculatedCodeCount.Value);
        }
        else
        {
            codeGenerationStrategy = new DefaultCodeGenerationStrategy(s.Alphabet, s.CodeLength);
        }
    }

    public string CalcCacheKey(string code) => $"shorturl::{code}";

    public string WriteShortUrl(HttpContext httpContext, string code)
    {
        return $"{httpContext.Request.Scheme}://{httpContext.Request.Host}/api/{code}";
    }

    abstract class CodeGenerationStrategy
    {
        protected readonly string alphabet;
        protected readonly int codeLength;
        protected readonly RandomTextGenerator randomText;

        public CodeGenerationStrategy(string alphabet, int codeLength)
        {
            this.alphabet = alphabet;
            this.codeLength = codeLength;
            randomText = new(this.codeLength);
        }

        public async Task<bool> VerifyCode(ApplicationDbContext dbContext, string trialCode)
        {
            return !await dbContext.ShortenedUrls.AnyAsync(u => u.Code == trialCode);
        }

        public abstract Task<string> GenerateCodeAsync(ApplicationDbContext dbContext);
    }

    class DefaultCodeGenerationStrategy : CodeGenerationStrategy
    {
        public DefaultCodeGenerationStrategy(string alphabet, int codeLength)
            : base(alphabet, codeLength)
        {}

        public override async Task<string> GenerateCodeAsync(ApplicationDbContext dbContext)
        {
            while (true)
            {
                var trialCode = await randomText.GenerateAsync(alphabet);
                if (await VerifyCode(dbContext, trialCode))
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

        public PrecalculatedCodeGenerationStrategy(string alphabet, int codeLength, int precalculatedCodeCount)
            : base(alphabet, codeLength)
        {
            this.precalculatedCodeCount = precalculatedCodeCount;
            precalculatedCodes = new Stack<string>(this.precalculatedCodeCount);
        }

        private async Task PreCalculateCodes(ApplicationDbContext dbContext)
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

        public override async Task<string> GenerateCodeAsync(ApplicationDbContext dbContext)
        {
            if (precalculatedCodes.Count == 0)
            {
                await PreCalculateCodes(dbContext);
            }

            return precalculatedCodes.Pop();
        }
    }

    public async Task<string> GenerateUniqueCodeAsync(ApplicationDbContext dbContext) => await codeGenerationStrategy.GenerateCodeAsync(dbContext);

    public Result ValidateRequestedCode(HttpContext httpContext, string? requestedCode, out string? resultUrl)
    {
        var trialUrl = WriteShortUrl(httpContext, requestedCode);
        Uri rewrittenUrl;
        var result = Result.Ensure(requestedCode,
            (e => !string.IsNullOrWhiteSpace(e), RequestedCodeNullOrWhiteSpace),
            (e => e.Length <= ShortCodeMaxLength, RequestedCodeLength),
            (e => Uri.TryCreate(trialUrl, UriKind.Absolute, out rewrittenUrl) && trialUrl.Equals(rewrittenUrl.AbsoluteUri), RequestedCodeParseUrl));

        resultUrl = result.IsSuccess?trialUrl : null;
        return result;
    }

    public async Task<Result> VerifyRequestedCode(ApplicationDbContext dbContext, string? requestedCode)
    {
        var requestedCodeAvailable = await codeGenerationStrategy.VerifyCode(dbContext, requestedCode);
        if (!requestedCodeAvailable) return Result.Failure(RequestedCodeAlreadyExists);
        return Result.Success();
    }

    static readonly Error RequestedCodeNullOrWhiteSpace = new Error("RequestedCode.NullOrWhiteSpace", "Requested code cannot be null or whitespace");
    static readonly Error RequestedCodeLength = new Error("RequestedCode.Length", "Requested code is too long");
    static readonly Error RequestedCodeParseUrl = new Error("RequestedCode.ParseUrl", "Requested code will result in an invalid URL");
    static readonly Error RequestedCodeAlreadyExists = new Error("RequestedCode.AlreadyExists", "Requested code cannot be redefined");
}
