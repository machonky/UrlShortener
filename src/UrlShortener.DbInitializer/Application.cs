using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UrlShortener.Infrastructure;
using System.Reflection;

namespace UrlShortener.DbInitializer;

public class Application
{
    private IServiceProvider serviceProvider;

    public Application()
    {
        // Get the base directory of the application
        var baseDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

        // Create a HostBuilder and configure services
        var builder = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration((hostingContext, config) =>
            {
                // Set the base path for configuration to the application's base directory
                config.SetBasePath(baseDir!);

                // Add the appsettings.json file
                config.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true);
            })
            .ConfigureServices((hostContext, services) =>
            {
                // Register DbContext using the configuration from appsettings.json
                services.AddDbContext<UrlShortenerDbContext>(options =>
                {
                    var connectionString = hostContext.Configuration.GetConnectionString("DefaultConnection");
                    options.UseSqlite(connectionString);
                });
            });

        // Build the host
        var host = builder.Build();
        this.serviceProvider = host.Services;
    }

    public void Run()
    {
        using var dbContext = serviceProvider.GetRequiredService<UrlShortenerDbContext>();
        dbContext.Database.Migrate();
    }
}