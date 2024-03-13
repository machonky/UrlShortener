using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UrlShortener.Infrastructure;

namespace UrlShortener.DbInitializer;

public class Application
{
    private IServiceProvider serviceProvider;

    public Application()
    {
        var builder = Host.CreateApplicationBuilder();
            builder.Services.AddDbContext<UrlShortenerDbContext>(options =>
        {
            var connectionstring = builder.Configuration.GetConnectionString("DefaultConnection");
            options.UseSqlite(connectionstring);
        });
        var host = builder.Build();
        this.serviceProvider = host.Services;
    }

    public void Run()
    {
        using var dbContext = serviceProvider.GetRequiredService<UrlShortenerDbContext>();
        dbContext.ApplyMigrations();
    }
}