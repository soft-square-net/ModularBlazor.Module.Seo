using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Notify;

/// <summary>One tick of a tenant at a time across replicas: a try-lock; a replica that does not get it skips the tenant this tick.</summary>
public interface INotifyLock
{
    Task<IAsyncDisposable?> TryAcquireAsync(TenantInfo tenant, CancellationToken ct);
}

/// <summary>The lock in the tenant's own database (the platform's advisory lock, as for migrations), without waiting.</summary>
public sealed class TenantDatabaseNotifyLock(TenantDatabases databases) : INotifyLock
{
    public const string LockName = "seo:notify";

    public Task<IAsyncDisposable?> TryAcquireAsync(TenantInfo tenant, CancellationToken ct)
    {
        var server = databases.ServerOf(tenant);
        var connection = server.Adapter.LockConnectionString(server.ConnectionString, databases.ConnectionString(tenant));
        return server.Adapter.TryLockAsync(connection, $"{tenant.DatabaseName}:{LockName}", ct);
    }
}

/// <summary>The tenants this replica serves: added once the module's tenant initializers ran for one, so the job never reads an unmigrated database.</summary>
public sealed class NotifyTenants : ITenantInitializer
{
    private readonly ConcurrentDictionary<string, bool> _ready = new(StringComparer.OrdinalIgnoreCase);

    public Task InitializeAsync(TenantInfo tenant, CancellationToken ct)
    {
        _ready[tenant.Id] = true;
        return Task.CompletedTask;
    }

    public bool IsReady(string tenantId) => _ready.ContainsKey(tenantId);
}

/// <summary>
/// The background job (a hosted service of the module's container, stopped on unload): every <see cref="Interval"/> it sends
/// the due notifications of each active tenant (<see cref="NotifySender"/>), in a tenant scope of its own, under
/// <see cref="INotifyLock"/>. A tenant that fails is logged and tried again at the next tick; the failed notification's own
/// retry schedule is on the notification (1, 5, 15, 60 minutes).
/// </summary>
public sealed class NotifyClock(IServiceProvider services, ITenantDirectory tenants, NotifyTenants ready, INotifyLock locks,
    ILogger<NotifyClock> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try { await RunOnceAsync(stoppingToken); }
                catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    log.LogWarning(e, "The search engines job's tick failed; retrying in {Interval}.", Interval);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The module is unloading.
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        foreach (var tenant in tenants.All.Where(t => t.IsActive && ready.IsReady(t.Id)))
            await TickAsync(tenant, ct);
    }

    public async Task TickAsync(TenantInfo tenant, CancellationToken ct)
    {
        try
        {
            await using var held = await locks.TryAcquireAsync(tenant, ct);
            if (held is null) return; // another replica runs this tenant
            await using var scope = services.CreateTenantScope(tenant);
            await scope.ServiceProvider.GetRequiredService<NotifySender>().RunDueAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "The search engines job could not run for tenant {Tenant}; it tries again at the next tick.", tenant.Id);
        }
    }
}
