using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace UrlShortener.WebApi.Health;

public static class HealthCheckApplicationBuilderExtensions
{
    public static IApplicationBuilder RunStartupHealthChecks(this IApplicationBuilder app, Action<HealthReport> healthCheckFailureAction)
    {
        var healthCheckService = app.ApplicationServices.GetRequiredService<HealthCheckService>();
        var healthReport = healthCheckService.CheckHealthAsync().GetAwaiter().GetResult();
        if (healthReport.Status != HealthStatus.Healthy)
        {
            healthCheckFailureAction(healthReport);
        }

        return app;
    }
}
