using Sparnarok.Api.Application.Interfaces;

namespace Sparnarok.Api.Infrastructure.Services;

/// <summary>
/// Servicio en segundo plano que ejecuta periódicamente la limpieza de sesiones
/// de combate en vivo ya finalizadas en <see cref="ILiveCombatManager"/> para evitar
/// crecimiento ilimitado de memoria en procesos de larga duración.
/// </summary>
public sealed class LiveCombatEvictionHostedService : BackgroundService
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(30);

    private readonly ILiveCombatManager _combatManager;
    private readonly ILogger<LiveCombatEvictionHostedService> _logger;
    private readonly TimeSpan _interval;

    public LiveCombatEvictionHostedService(
        ILiveCombatManager combatManager,
        ILogger<LiveCombatEvictionHostedService> logger)
        : this(combatManager, logger, DefaultInterval)
    {
    }

    public LiveCombatEvictionHostedService(
        ILiveCombatManager combatManager,
        ILogger<LiveCombatEvictionHostedService> logger,
        TimeSpan interval)
    {
        _combatManager = combatManager ?? throw new ArgumentNullException(nameof(combatManager));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _interval = interval > TimeSpan.Zero ? interval : DefaultInterval;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                RunEvictionCycle();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado ordenado del host.
        }
    }

    public int RunEvictionCycle()
    {
        try
        {
            var evicted = _combatManager.EvictExpiredEndedSessions();
            if (evicted > 0)
            {
                _logger.LogInformation("LiveCombatEviction: purged {EvictedCount} expired ended combat session(s) from memory.", evicted);
            }
            return evicted;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LiveCombatEviction: unexpected error while evicting expired ended combat sessions.");
            return 0;
        }
    }
}
