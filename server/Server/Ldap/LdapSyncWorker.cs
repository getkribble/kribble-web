namespace Server.Ldap;

/// <summary>
/// Syncs the accounts with the LDAP directories once an hour. Also runs without
/// directories in the settings, to disable accounts of a removed one.
/// </summary>
public sealed class LdapSyncWorker(IServiceScopeFactory scopeFactory, ILogger<LdapSyncWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var ldapAccountService = scope.ServiceProvider.GetRequiredService<LdapAccountService>();
                await ldapAccountService.SyncAllAccountsAsync();
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Checking the directories failed; it will be tried again");
            }
        }
    }
}
