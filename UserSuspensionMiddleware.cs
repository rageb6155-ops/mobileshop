using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;
using MobileShopSystem.Services;
using MobileShopSystem.ViewModels;
using System.Security.Claims;

namespace MobileShopSystem.Middleware
{
    public class UserSuspensionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<UserSuspensionMiddleware> _logger;
        private readonly IServiceScopeFactory _scopeFactory;

        public UserSuspensionMiddleware(RequestDelegate next, ILogger<UserSuspensionMiddleware> logger, IServiceScopeFactory scopeFactory)
        {
            _next = next;
            _logger = logger;
            _scopeFactory = scopeFactory;
        }

        public async Task InvokeAsync(HttpContext context, AppDbContext dbContext)
        {
            // السماح بالوصول إلى صفحات معينة دون تحقق
            var path = context.Request.Path.Value?.ToLower() ?? "";
            var allowedPaths = new[] {
                "/account/login",
                "/account/register",
                "/account/suspended",
                "/account/confirmlogoutfromsuspension",
                "/css/",
                "/js/",
                "/lib/",
                "/favicon.ico"
            };

            // التحقق إذا كان المسار مسموح به
            foreach (var allowedPath in allowedPaths)
            {
                if (path.StartsWith(allowedPath))
                {
                    await _next(context);
                    return;
                }
            }

            // التحقق من وجود مستخدم مسجل الدخول
            var username = context.Session.GetString("Username");
            var userId = context.Session.GetInt32("UserId");

            if (!string.IsNullOrEmpty(username) && userId.HasValue)
            {
                // جلب المستخدم من قاعدة البيانات
                var user = await dbContext.Users.FindAsync(userId.Value);

                if (user != null)
                {
                    // إنشاء scope للحصول على NotificationService
                    using (var scope = _scopeFactory.CreateScope())
                    {
                        var notificationService = scope.ServiceProvider.GetRequiredService<NotificationService>();

                        // ⭐⭐⭐ إذا كان المستخدم معلق - طرد فوري
                        if (user.IsSuspended)
                        {
                            _logger.LogInformation("User {Username} is suspended, immediate redirect to suspension page", username);

                            // ✅ إشعار تعليق للمستخدم نفسه
                            await notificationService.SendNotification(
                                user.Id,
                                "⏸️ تم تعليق حسابك",
                                user.SuspensionMessage ?? "حسابك معلق مؤقتاً. يرجى التواصل مع الإدارة.",
                                NotificationType.Warning,
                                null,
                                NotificationPriority.High
                            );

                            // ✅ إشعار تسجيل خروج قسري لجميع الأدمن
                            await notificationService.SendToAdmins(
                                "🚫 تسجيل خروج قسري",
                                $"المستخدم '{user.Username}' تم طرده من النظام بسبب تعليق حسابه",
                                NotificationType.Warning,
                                "/Settings/Index",
                                NotificationPriority.High
                            );

                            // حفظ معرف المستخدم المعلق في الجلسة
                            context.Session.SetInt32("SuspendedUserId", user.Id);

                            // تسجيل خروج المستخدم
                            user.IsOnline = false;
                            await dbContext.SaveChangesAsync();

                            // تنظيف الجلسة
                            context.Session.Clear();

                            // توجيه المستخدم فوراً إلى صفحة التعليق
                            context.Response.Redirect("/Account/Suspended");
                            return;
                        }

                        // إذا كان المستخدم محظور
                        if (user.IsBlocked)
                        {
                            _logger.LogInformation("User {Username} is blocked, redirecting to login", username);

                            // ✅ إشعار حظر للمستخدم نفسه
                            await notificationService.SendNotification(
                                user.Id,
                                "🚫 تم حظر حسابك",
                                "تم حظر حسابك في النظام. يرجى التواصل مع الإدارة للمزيد من المعلومات.",
                                NotificationType.Error,
                                null,
                                NotificationPriority.High
                            );

                            // ✅ إشعار حظر لجميع الأدمن
                            await notificationService.SendToAdmins(
                                "🚫 تم حظر مستخدم",
                                $"المستخدم '{user.Username}' تم حظره بواسطة النظام",
                                NotificationType.Warning,
                                "/Settings/Index",
                                NotificationPriority.High
                            );

                            user.IsOnline = false;
                            await dbContext.SaveChangesAsync();
                            context.Session.Clear();
                            context.Response.Redirect("/Account/Login?error=blocked");
                            return;
                        }

                        // إذا كان المستخدم غير موافق عليه
                        if (!user.IsApproved)
                        {
                            _logger.LogInformation("User {Username} is not approved, redirecting to login", username);

                            // ✅ إشعار لجميع الأدمن بأن مستخدم غير موافق عليه يحاول الدخول
                            await notificationService.SendToAdmins(
                                "⚠️ محاولة دخول من مستخدم غير موافق عليه",
                                $"المستخدم '{user.Username}' حاول تسجيل الدخول وحسابه غير موافق عليه بعد",
                                NotificationType.Warning,
                                "/Settings/Index",
                                NotificationPriority.Normal
                            );

                            user.IsOnline = false;
                            await dbContext.SaveChangesAsync();
                            context.Session.Clear();
                            context.Response.Redirect("/Account/Login?error=notapproved");
                            return;
                        }
                    }

                    // ⭐⭐⭐ تحديث وقت آخر نشاط للمستخدم
                    user.LastActivity = DateTime.Now;
                    await dbContext.SaveChangesAsync();
                }
            }

            await _next(context);
        }
    }
}