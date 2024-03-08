using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace UrlShortener.WebApi.Health;

public class HealthCheckHostedService : BackgroundService
{
    private readonly HealthCheckService healthCheckService;
    private readonly ILogger logger;
    private readonly TimeSpan checkInterval;

    public HealthCheckHostedService(HealthCheckService healthCheckService, ILogger logger, TimeSpan checkInterval)
    {
        this.healthCheckService = healthCheckService;
        this.logger = logger;
        this.checkInterval = checkInterval;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var report = await healthCheckService.CheckHealthAsync(stoppingToken);
            if (report.Status != HealthStatus.Healthy)
            {
                foreach (var entry in report.Entries)
                {
                    logger.LogError("{Timestamp} Health Check: {CheckName} - {Status} - {Description}", DateTimeOffset.Now, entry.Key, entry.Value.Status, entry.Value.Description);
                }
            }

            await Task.Delay(checkInterval, stoppingToken);
        }
    }
}
