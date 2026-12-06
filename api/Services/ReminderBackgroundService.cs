using Api.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Api.Services;

/// <summary>
/// Background Hosted Service that periodically processes due medication reminders
/// where Is_Sent = false and Is_Cancelled = false.
/// </summary>
public class ReminderBackgroundService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ReminderBackgroundService> _logger;

    public ReminderBackgroundService(IServiceProvider serviceProvider, ILogger<ReminderBackgroundService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var now = DateTime.UtcNow;
                var dueReminders = await db.Reminders
                    .Include(r => r.Action)
                    .Where(r => !r.IsSent && !r.IsCancelled && r.TargetTime <= now)
                    .ToListAsync(stoppingToken);

                foreach (var reminder in dueReminders)
                {
                    if (reminder.Action.Completed &&
                        (reminder.Type == Models.ReminderTypeEnum.PatientFollowUp ||
                         reminder.Type == Models.ReminderTypeEnum.BuddyAlert ||
                         reminder.Type == Models.ReminderTypeEnum.DoctorAlert))
                    {
                        reminder.IsCancelled = true;
                    }
                    else
                    {
                        reminder.IsSent = true;
                        reminder.SentAt = now;
                        _logger.LogInformation(
                            "Dispatched {Type} reminder (Id={ReminderId}) for ActionId={ActionId} to UserId={UserId}",
                            reminder.Type, reminder.Id, reminder.ActionId, reminder.RecipientUserId);
                    }
                }

                if (dueReminders.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);
                }
            }
            catch (PostgresException pgEx) when (pgEx.SqlState == "42P01")
            {
                _logger.LogWarning("Database schema missing (42P01). Running DbInitializer...");
                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    await DbInitializer.InitializeAndSeedAsync(db, _logger);
                }
                catch (Exception initEx)
                {
                    _logger.LogWarning(initEx, "Self-healing DbInitializer attempt failed.");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Error while processing due reminders in ReminderBackgroundService.");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
