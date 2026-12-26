using Serilog;
using Serilog.Events;

namespace HardwareHub.Api.Hosting;

internal static class LoggingSetup
{
    /// <summary>
    /// Ghi log ra file theo ngày; có API key thì gửi thêm sang LogHub (không ghi key vào repo: đặt biến môi trường LogHub__ApiKey).
    /// </summary>
    public static void AddLogging(this WebApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        var logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "HardwareHub", "logs");
        builder.Host.UseSerilog((_, logger) =>
        {
            logger.ReadFrom.Configuration(configuration)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Application", "HardwareHub.Api")
                .Enrich.WithProperty("MachineName", Environment.MachineName)
                .WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture)
                .WriteTo.File(configuration["LogFolder"] is { Length: > 0 } folder ? Path.Combine(folder, "api-.log") : Path.Combine(logs, "api-.log"),
                    formatProvider: System.Globalization.CultureInfo.InvariantCulture,
                    rollingInterval: RollingInterval.Day, retainedFileCountLimit: 60);

            var loghub = configuration.GetSection("LogHub");
            if (loghub["ServerUrl"] is { Length: > 0 } url && loghub["ApiKey"] is { Length: > 0 } key)
                logger.WriteTo.LogHub(url, key, restrictedToMinimumLevel: loghub.GetValue("MinimumLevel", LogEventLevel.Information));
        });
    }
}
