using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;
using MobileShopSystem.Services;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MobileShopSystem.Controllers
{
    public class NotificationController : Controller
    {
        private readonly AppDbContext _context;
        private readonly NotificationService _notificationService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public NotificationController(
            AppDbContext context,
            NotificationService notificationService,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _notificationService = notificationService;
            _httpContextAccessor = httpContextAccessor;
        }

        private int? GetCurrentUserId()
        {
            return _httpContextAccessor.HttpContext?.Session.GetInt32("UserId");
        }

        private string GetCurrentUsername()
        {
            return _httpContextAccessor.HttpContext?.Session.GetString("Username") ?? "زائر";
        }

        // ===== صفحة الإشعارات الرئيسية =====
        public async Task<IActionResult> Index()
        {
            var userId = GetCurrentUserId();

            if (userId == null)
            {
                ViewBag.IsGuest = true;
                ViewBag.GuestMessage = "أنت تتصفح كزائر. الإشعارات الحقيقية ستظهر بعد تسجيل الدخول.";
                ViewBag.UnreadCount = 0;
                ViewBag.CurrentUsername = "زائر";
                return View();
            }

            var unreadCount = await _notificationService.GetUnreadCount(userId.Value);
            ViewBag.IsGuest = false;
            ViewBag.UnreadCount = unreadCount;
            ViewBag.CurrentUsername = GetCurrentUsername();

            return View();
        }

        // ===== الحصول على قائمة الإشعارات =====
        [HttpGet]
        public async Task<IActionResult> GetNotifications(int take = 50, bool unreadOnly = false)
        {
            var userId = GetCurrentUserId();

            if (userId == null)
            {
                var demoNotifications = GetDemoNotifications();
                return Json(new { success = true, notifications = demoNotifications, isDemo = true });
            }

            var notifications = await _context.Notifications
                .Where(n => n.UserId == userId)
                .OrderByDescending(n => n.CreatedAt)
                .Take(take)
                .Select(n => new
                {
                    n.Id,
                    n.Title,
                    n.Message,
                    Type = (int)n.Type,
                    TypeName = n.Type.ToString(),
                    Priority = (int)n.Priority,
                    PriorityName = n.Priority.ToString(),
                    n.IsRead,
                    n.CreatedAt,
                    Link = n.Link ?? "#"
                })
                .ToListAsync();

            if (unreadOnly)
            {
                notifications = notifications.Where(n => !n.IsRead).ToList();
            }

            // إضافة TimeAgo
            var result = notifications.Select(n => new
            {
                n.Id,
                n.Title,
                n.Message,
                n.Type,
                n.TypeName,
                n.Priority,
                n.PriorityName,
                n.IsRead,
                n.CreatedAt,
                n.Link,
                TimeAgo = GetTimeAgo(n.CreatedAt)
            }).ToList();

            return Json(new { success = true, notifications = result, isDemo = false });
        }

        // ===== إشعارات تجريبية =====
        private List<object> GetDemoNotifications()
        {
            var now = DateTime.Now;
            return new List<object>
            {
                new { Id = 1, Title = "👋 مرحباً بك في نظام الإشعارات", Message = "هذه إشعارات تجريبية. سجل الدخول لمشاهدة الإشعارات الحقيقية.", Type = 0, TypeName = "Info", Priority = 1, PriorityName = "Normal", IsRead = false, CreatedAt = now, TimeAgo = "الآن", Link = "#" },
                new { Id = 2, Title = "💡 نصيحة", Message = "يمكنك تخصيص إعدادات الإشعارات من خلال زر الإعدادات.", Type = 0, TypeName = "Info", Priority = 1, PriorityName = "Normal", IsRead = false, CreatedAt = now.AddMinutes(-5), TimeAgo = "منذ 5 دقائق", Link = "#" },
                new { Id = 3, Title = "✅ نظام جاهز", Message = "نظام الإشعارات يعمل بشكل صحيح. قم بتسجيل الدخول للحصول على تجربة كاملة.", Type = 1, TypeName = "Success", Priority = 1, PriorityName = "Normal", IsRead = false, CreatedAt = now.AddHours(-1), TimeAgo = "منذ ساعة", Link = "#" }
            };
        }

        // ===== عدد الإشعارات غير المقروءة =====
        [HttpGet]
        public async Task<IActionResult> GetUnreadCount()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Json(new { count = 3 });
            var count = await _notificationService.GetUnreadCount(userId.Value);
            return Json(new { count = count });
        }

        // ===== تعليم إشعار كمقروء =====
        [HttpPost]
        public async Task<IActionResult> MarkAsRead(int id)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Json(new { success = true });
            await _notificationService.MarkAsRead(id, userId.Value);
            return Json(new { success = true });
        }

        // ===== تعليم جميع الإشعارات كمقروءة =====
        [HttpPost]
        public async Task<IActionResult> MarkAllAsRead()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Json(new { success = true });
            await _notificationService.MarkAllAsRead(userId.Value);
            return Json(new { success = true });
        }

        // ===== حذف إشعار =====
        [HttpPost]
        public async Task<IActionResult> DeleteNotification(int id)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Json(new { success = true });

            var notification = await _context.Notifications
                .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);

            if (notification != null)
            {
                _context.Notifications.Remove(notification);
                await _context.SaveChangesAsync();
                return Json(new { success = true });
            }

            return Json(new { success = false });
        }

        // ===== حذف جميع الإشعارات المقروءة =====
        [HttpPost]
        public async Task<IActionResult> DeleteReadNotifications()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Json(new { success = true, count = 0 });

            var notifications = await _context.Notifications
                .Where(n => n.UserId == userId && n.IsRead)
                .ToListAsync();

            _context.Notifications.RemoveRange(notifications);
            await _context.SaveChangesAsync();

            return Json(new { success = true, count = notifications.Count });
        }

        // ===== دالة مساعدة لحساب الوقت المنقضي =====
        private string GetTimeAgo(DateTime dateTime)
        {
            var diff = DateTime.Now - dateTime;
            if (diff.TotalSeconds < 60) return "الآن";
            if (diff.TotalMinutes < 60) return $"منذ {Math.Floor(diff.TotalMinutes)} دقيقة";
            if (diff.TotalHours < 24) return $"منذ {Math.Floor(diff.TotalHours)} ساعة";
            if (diff.TotalDays < 7) return $"منذ {Math.Floor(diff.TotalDays)} يوم";
            if (diff.TotalDays < 30) return $"منذ {Math.Floor(diff.TotalDays / 7)} أسبوع";
            return dateTime.ToString("yyyy/MM/dd");
        }
    }
}