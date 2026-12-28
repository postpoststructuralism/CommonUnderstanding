using Microsoft.Extensions.Options;

namespace CommonUnderstanding.Services.CostManagement;

public sealed class DailyCostFloorWorker : BackgroundService
{
    private readonly DailyCostFloorMonitor _monitor;
    private readonly DailyCostFloorCheckOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DailyCostFloorWorker> _logger;

    public DailyCostFloorWorker(
        DailyCostFloorMonitor monitor,
        IOptions<DailyCostFloorCheckOptions> options,
        TimeProvider timeProvider,
        ILogger<DailyCostFloorWorker> logger)
    {
        _monitor = monitor;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastRunDate = DateOnly.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = _timeProvider.GetUtcNow();
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            if (now.Hour >= _options.RunHourUtc && lastRunDate < today)
            {
                try
                {
                    await _monitor.CheckDayAsync(today.AddDays(-1), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Daily workload cost-floor check failed for {CostDateUtc}.", today.AddDays(-1));
                }

                lastRunDate = today;
            }

            now = _timeProvider.GetUtcNow();
            var nextCheckUtc = now.UtcDateTime.Date.AddHours(_options.RunHourUtc);
            if (nextCheckUtc <= now.UtcDateTime)
                nextCheckUtc = nextCheckUtc.AddDays(1);

            await Task.Delay(nextCheckUtc - now.UtcDateTime, _timeProvider, stoppingToken);
        }
    }
}
