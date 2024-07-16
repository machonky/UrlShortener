using HealthChecks.UI.Client;
using HealthChecks.UI.Core;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using System.Text.Json;
using System.Text.Json.Serialization;
using UrlShortener.Domain.ShortenedUrls;
using UrlShortener.Infrastructure;
using UrlShortener.WebApi;
using UrlShortener.WebApi.Extensions;
using UrlShortener.WebApi.Health;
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

builder.Services.Configure<UrlShortener.WebApi.Services.HealthCheckOptions>(builder.Configuration.GetSection("HealthChecks"));
builder.Services.AddHealthChecks()
    .AddRedis(
        builder.Configuration.GetConnectionString("Redis"), 
        "Redis", 
        HealthStatus.Unhealthy, 
        new[] { "Dependency", "Host:localhost", "Location:docker", "Description:redis:latest"});

builder.Services.AddHostedService(provider => new HealthCheckHostedService(
    provider.GetRequiredService<HealthCheckService>(),
    provider.GetRequiredService<ILogger<HealthCheckHostedService>>(),
    TimeSpan.FromMinutes(provider.GetRequiredService<IOptions<UrlShortener.WebApi.Services.HealthCheckOptions>>().Value.HealthCheckIntervalMins)
));

builder.Services.AddDbContext<UrlShortenerDbContext>(options =>
{
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection"));
});
builder.Services.Configure<UrlShorteningServiceOptions>(
    builder.Configuration.GetSection("UrlShorteningService"));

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

app.MapHealthChecks("_health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions 
{ 
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
}); // Define the health endpoint.

app.MapPost("api/shorten", async (
    ShortenUrlRequest request,
    UrlShorteningService urlShorteningService,
    UrlShortenerDbContext dbContext,
    HttpContext httpContext,
    IDistributedCache distributedCache) =>
{
    if (!Uri.TryCreate(request.Url, UriKind.Absolute, out _))
    {
        return Results.BadRequest<string>("The specified URL is invalid");
    }

    string resultCode;
    string resultUrl;
    if (request.RequestedCode is not null)
    {
        var result = urlShorteningService.ValidateRequestedCode(httpContext, request.RequestedCode, out resultUrl!);
        if (result.IsFailure)
        {
            return Results.BadRequest(result.Errors);
        }

        var verified = await urlShorteningService.VerifyRequestedCode(dbContext, request.RequestedCode);
        if (verified.IsFailure)
        {
            return Results.BadRequest(verified.Errors);
        }

        resultCode = request.RequestedCode;
    }
    else
    {
        resultCode = await urlShorteningService.GenerateUniqueCodeAsync(dbContext);
        resultUrl = urlShorteningService.WriteShortUrl(httpContext, resultCode);
    }
    
    var shortenedUrl = new ShortenedUrl
    {
        Id = Guid.NewGuid(),
        LongUrl = request.Url,
        Code = resultCode,
        ShortUrl = resultUrl,
        CreatedOnUtc = DateTime.UtcNow,
    };

    dbContext.ShortenedUrls.Add(shortenedUrl);

    await dbContext.SaveChangesAsync(); // ErrorHandling middleware?

    return Results.Ok(shortenedUrl.ShortUrl);
});

var semaphore = new SemaphoreSlim(1, 1); // Use to prevent cache stampede

app.MapGet("api/{code}", async (
    string code, 
    UrlShortenerDbContext dbContext,
    IDistributedCache distributedCache,
    UrlShorteningService urlShorteningService) =>
{
    var cacheKey = urlShorteningService.CalcCacheKey(code);

    string? cachedLongUrl = await distributedCache.GetStringAsync(cacheKey);
    if (cachedLongUrl is not null)
    {
        return Results.Redirect(cachedLongUrl);
    }

    var hasLock = await semaphore.WaitAsync(100); // begin critical section to stop cache stampede
    if (!hasLock)
    {
        return Results.NotFound();
    }

    try
    {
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
    }
    finally
    {
        semaphore.Release(); // end critical section
    }
});

app.UseHttpsRedirection();

app.RunStartupHealthChecks(healthReport => 
{
    // Build the list of faults then notify someone to sort the issue out somehow.
    var uiReport = UIHealthReport.CreateFrom(healthReport);
    var info = JsonSerializer.Serialize(uiReport, new JsonSerializerOptions
    {
        WriteIndented = true
    });

    throw new InvalidOperationException($"Health checks failed: {info}");
});

app.Run();