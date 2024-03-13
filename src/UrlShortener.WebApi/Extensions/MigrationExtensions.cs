using Microsoft.EntityFrameworkCore;
using UrlShortener.Infrastructure;

namespace UrlShortener.WebApi.Extensions;

public static class MigrationExtensions
{
    public static void ApplyMigrations(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<UrlShortenerDbContext>();
        dbContext.ApplyMigrations();
    }
}
