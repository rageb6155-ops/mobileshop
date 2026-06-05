using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;

namespace MobileShopSystem.Services
{
    public class HeartbeatService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<HeartbeatService> _logger;
        private Timer? _timer;

        public HeartbeatService(IServiceProvider serviceProvider, ILogger<HeartbeatService> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        public void Start()
        {
            // فحص كل دقيقة
            _timer = new Timer(CheckHeartbeats, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
            _logger.LogInformation("HeartbeatService started - checking every 1 minute");
        }

        private async void CheckHeartbeats(object? state)
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var notificationService = scope.ServiceProvider.GetRequiredService<NotificationService>();

                // دقيقة ونصف كحد أقصى بدون نبض
                var cutoffTime = DateTime.Now.AddMinutes(-1.5);

                var staleSessions = await context.Users
                    .Where(u => u.IsOnline && (u.LastHeartbeat == null || u.LastHeartbeat < cutoffTime))
                    .ToListAsync();

                foreach (var user in staleSessions)
                {
                    var logoutTime = DateTime.Now;
                    user.IsOnline = false;
                    user.LastLogout = logoutTime;
                    user.LastHeartbeat = null;

                    // تحديث الجلسة الحالية
                    var currentSession = await context.UserSessions
                        .Where(s => s.UserId == user.Id && !s.LogoutTime.HasValue)
                        .OrderByDescending(s => s.LoginTime)
                        .FirstOrDefaultAsync();

                    if (currentSession != null)
                    {
                        currentSession.LogoutTime = logoutTime;
                        var duration = (logoutTime - currentSession.LoginTime).TotalHours;
                        currentSession.SessionDuration = (decimal)Math.Round(duration, 2);
                    }

                    await context.SaveChangesAsync();

                    await notificationService.SendNotification(
                        user.Id,
                        "🔌 انقطاع مفاجئ",
                        $"تم تسجيل خروج تلقائي بسبب انقطاع الاتصال في {logoutTime:HH:mm:ss}",
                        NotificationType.Warning,
                        null,
                        NotificationPriority.Normal
                    );

                    _logger.LogInformation("Auto-logout user {Username} (ID: {UserId}) due to heartbeat timeout", user.Username, user.Id);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in HeartbeatService.CheckHeartbeats");
            }
        }

        public void Stop()
        {
            _timer?.Dispose();
            _logger.LogInformation("HeartbeatService stopped");
        }
    }
}