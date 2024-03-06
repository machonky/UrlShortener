using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using UrlShortener.WebApi;
using UrlShortener.WebApi.Entities;
using UrlShortener.WebApi.Extensions;
using UrlShortener.WebApi.Models;
using UrlShortener.WebApi.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddStackExchangeRedisCache(redisOptions => 
{
    string connection = builder.Configuration.GetConnectionString("Redis")!;
    redisOptions.Configuration = connection;
});
builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection"));
});
builder.Services.Configure<UrlShorteningServiceOptions>(builder.Configuration.GetSection("UrlShorteningService"));
builder.Services.AddSingleton<UrlShorteningService>(provider => 
{
    var options = provider.GetRequiredService<IOptions<UrlShorteningServiceOptions>>();
    return new UrlShorteningService(options);
}); // Should be a singleton if we are using performance optimisations

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    app.ApplyMigrations();
}

app.MapPost("api/shorten", async (
    ShortenUrlRequest request,
    UrlShorteningService urlShorteningService,
    ApplicationDbContext dbContext,
    HttpContext httpContext,
    IDistributedCache distributedCache) =>
{
    if (!Uri.TryCreate(request.Url, UriKind.Absolute, out _))
    {
        return Results.BadRequest("The specified URL is invalid");
    }

    var code = await urlShorteningService.GenerateUniqueCodeAsync(dbContext);

    var shortenedUrl = new ShortenedUrl
    {
        Id = Guid.NewGuid(),
        LongUrl = request.Url,
        Code = code,
        ShortUrl = $"{httpContext.Request.Scheme}://{httpContext.Request.Host}/api/{code}",  // The host might be a different
        CreatedOnUtc = DateTime.UtcNow,
    };

    dbContext.ShortenedUrls.Add(shortenedUrl);

    await dbContext.SaveChangesAsync(); // ErrorHandling middleware?

    return Results.Ok(shortenedUrl.ShortUrl);
});

app.MapGet("api/{code}", async (
    string code, 
    ApplicationDbContext dbContext,
    IDistributedCache distributedCache,
    UrlShorteningService urlShorteningService) =>
{
    var cacheKey = urlShorteningService.CalcCacheKey(code);

    string? cachedLongUrl = await distributedCache.GetStringAsync(cacheKey);
    if (cachedLongUrl is not null)
    {
        return Results.Redirect(cachedLongUrl);
    }

    // Cache miss
    var shortenedUrl = await dbContext.ShortenedUrls
        .FirstOrDefaultAsync(x => x.Code == code);

    if (shortenedUrl is null)
    {
        return Results.NotFound();
    }

    // Add to cache
    DistributedCacheEntryOptions cacheOptions;
    if (urlShorteningService.CacheExpiryMins.HasValue)
    {
        cacheOptions = new DistributedCacheEntryOptions { SlidingExpiration = TimeSpan.FromMinutes(urlShorteningService.CacheExpiryMins.Value) };
    }
    else
    {
        cacheOptions = new DistributedCacheEntryOptions();
    }

    await distributedCache.SetStringAsync(cacheKey, shortenedUrl.LongUrl, cacheOptions);

    return Results.Redirect(shortenedUrl.LongUrl);
});

app.UseHttpsRedirection();

app.Run();

