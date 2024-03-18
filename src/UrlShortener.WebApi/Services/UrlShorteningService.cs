using Macrobert.ResultPattern;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UrlShortener.Domain.Shared;
using UrlShortener.Infrastructure;
using UrlShortener.WebApi;

namespace UrlShortener.WebApi.Services;

public class UrlShorteningService
{
    public const int ShortCodeMaxLength = UrlShortenerConsts.ShortCodeMaxLength;

    private readonly CodeGenerationStrategy codeGenerationStrategy;

    public int? CacheExpiryMins { get; }

    public UrlShorteningService(IOptions<UrlShorteningServiceOptions> options)
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        this.CacheExpiryMins = options.Value.CacheExpiryMins;

        codeGenerationStrategy = CreateCodeGenerationStrategy(options.Value);
    }

    private static CodeGenerationStrategy CreateCodeGenerationStrategy(UrlShorteningServiceOptions options)
    {
        if (options.CodeGenerationStrategy == UrlShorteningServiceOptions.CodeStrategy.PreCalculated)
        {
            if (!options.PrecalculatedCodeCount.HasValue) throw new ArgumentException("PrecalculatedCodeCount must be supplied for PreCalculated Codes");

            return new PrecalculatedCodeGenerationStrategy(options.Alphabet, options.CodeLength, options.PrecalculatedCodeCount.Value);
        }

        return new DefaultCodeGenerationStrategy(options.Alphabet, options.CodeLength);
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

        public async Task<bool> VerifyCode(UrlShortenerDbContext dbContext, string trialCode)
        {
            return !await dbContext.ShortenedUrls.AnyAsync(u => u.Code == trialCode);
        }

        public abstract Task<string> GenerateCodeAsync(UrlShortenerDbContext dbContext);
    }

    class DefaultCodeGenerationStrategy : CodeGenerationStrategy
    {
        public DefaultCodeGenerationStrategy(string alphabet, int codeLength)
            : base(alphabet, codeLength)
        {}

        public override async Task<string> GenerateCodeAsync(UrlShortenerDbContext dbContext)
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

        private async Task PreCalculateCodes(UrlShortenerDbContext dbContext)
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

        public override async Task<string> GenerateCodeAsync(UrlShortenerDbContext dbContext)
        {
            if (precalculatedCodes.Count == 0)
            {
                await PreCalculateCodes(dbContext);
            }

            return precalculatedCodes.Pop();
        }
    }

    public async Task<string> GenerateUniqueCodeAsync(UrlShortenerDbContext dbContext) => await codeGenerationStrategy.GenerateCodeAsync(dbContext);

    public Result ValidateRequestedCode(HttpContext httpContext, string? requestedCode, out string? resultUrl)
    {
        var trialUrl = WriteShortUrl(httpContext, requestedCode);
        Uri rewrittenUrl;
        var result = Result.Ensure(requestedCode,
            (e => !string.IsNullOrWhiteSpace(e), RequestedCodeError.NullOrWhiteSpace),
            (e => e.Length <= ShortCodeMaxLength, RequestedCodeError.Length),
            (e => Uri.TryCreate(trialUrl, UriKind.Absolute, out rewrittenUrl) && trialUrl.Equals(rewrittenUrl.AbsoluteUri), RequestedCodeError.ParseUrl));

        resultUrl = result.IsSuccess?trialUrl : null;
        return result;
    }

    public async Task<Result> VerifyRequestedCode(UrlShortenerDbContext dbContext, string? requestedCode)
    {
        var requestedCodeAvailable = await codeGenerationStrategy.VerifyCode(dbContext, requestedCode);
        if (!requestedCodeAvailable) return Result.Failure(RequestedCodeError.AlreadyExists);
        return Result.Success();
    }

    public static class RequestedCodeError
    {
        public static readonly Error NullOrWhiteSpace = new Error($"{nameof(RequestedCodeError)}.{nameof(NullOrWhiteSpace)}", "Requested code cannot be null or whitespace");
        public static readonly Error Length = new Error($"{nameof(RequestedCodeError)}.{nameof(Length)}", "Requested code is too long");
        public static readonly Error ParseUrl = new Error($"{nameof(RequestedCodeError)}.{nameof(ParseUrl)}", "Requested code will result in an invalid URL");
        public static readonly Error AlreadyExists = new Error($"{nameof(RequestedCodeError)}.{nameof(AlreadyExists)}", "Requested code cannot be redefined");
    }
}
