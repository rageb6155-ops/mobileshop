using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;
using MobileShopSystem.Services;
using MobileShopSystem.ViewModels;
using QRCoder;
using System.IO;

namespace MobileShopSystem.Controllers
{
    public class SettingsController : Controller
    {
        private readonly AppDbContext _context;
        private readonly NotificationService _notificationService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly ILogger<SettingsController> _logger;
        private readonly QrScheduleService _qrScheduleService;

        public SettingsController(AppDbContext context, NotificationService notificationService, IHttpContextAccessor httpContextAccessor, ILogger<SettingsController> logger, QrScheduleService qrScheduleService)
        {
            _context = context;
            _notificationService = notificationService;
            _httpContextAccessor = httpContextAccessor;
            _logger = logger;
            _qrScheduleService = qrScheduleService;
        }

        private int? GetCurrentUserId()
        {
            var username = _httpContextAccessor.HttpContext?.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return null;
            var user = _context.Users.FirstOrDefault(u => u.Username == username);
            return user?.Id;
        }

        private string GetCurrentUsername()
        {
            return _httpContextAccessor.HttpContext?.Session.GetString("Username") ?? "Unknown";
        }

        private bool IsAdmin()
        {
            return _httpContextAccessor.HttpContext?.Session.GetString("IsAdmin") == "True";
        }

        public async Task<IActionResult> Index()
        {
            var users = await _context.Users.ToListAsync();
            return View(users);
        }

        // ===== دوال الواتساب =====
        [HttpGet]
        public async Task<IActionResult> GetAllUsersForBulk()
        {
            try
            {
                var users = await _context.Users
                    .Where(u => !string.IsNullOrEmpty(u.Phone))
                    .Select(u => new
                    {
                        u.Id,
                        u.Username,
                        u.Phone,
                        u.Password,
                        u.IsAdmin,
                        u.IsOnline,
                        u.IsBlocked,
                        u.IsApproved,
                        u.IsSuspended,
                        u.SuspensionMessage,
                        LastLogin = u.LastLogin.HasValue ? u.LastLogin.Value.ToString("yyyy-MM-dd HH:mm") : null,
                        LastLogout = u.LastLogout.HasValue ? u.LastLogout.Value.ToString("yyyy-MM-dd HH:mm") : null,
                        Role = u.IsAdmin ? "أدمن" : "مستخدم",
                        Status = u.IsSuspended ? "معلق" : (u.IsBlocked ? "محظور" : (u.IsOnline ? "متصل" : "غير متصل")),
                        StatusText = u.IsSuspended ? "معلق" : (u.IsBlocked ? "محظور" : (u.IsOnline ? "متصل حالياً" : "غير متصل"))
                    })
                    .OrderBy(u => u.Username)
                    .ToListAsync();

                return Json(new { success = true, users });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // ===== دوال المستخدمين الأساسية =====

        public async Task<IActionResult> Edit(int id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null)
                return NotFound();

            return View(user);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Username,Phone,Password,IsAdmin,IsSuspended,SuspensionMessage")] User model)
        {
            if (id != model.Id)
                return NotFound();

            var currentUsername = HttpContext.Session.GetString("Username");
            var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);

            if (currentUser == null || !currentUser.IsAdmin)
            {
                TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                return RedirectToAction("Index");
            }

            try
            {
                var user = await _context.Users.FindAsync(id);
                if (user == null)
                    return NotFound();

                var oldPassword = user.Password;
                var wasSuspended = user.IsSuspended;
                var wasAdmin = user.IsAdmin;
                var wasBlocked = user.IsBlocked;
                var wasApproved = user.IsApproved;

                user.Username = model.Username;
                user.Phone = model.Phone;
                user.Password = model.Password;
                user.IsAdmin = model.IsAdmin;
                user.IsSuspended = model.IsSuspended;
                user.SuspensionMessage = model.SuspensionMessage;

                // إذا تغيرت كلمة المرور، نعيد توليد الـ QrToken تلقائياً
                if (oldPassword != model.Password && !string.IsNullOrEmpty(user.QrToken))
                {
                    user.QrToken = EncryptionService.GenerateQrToken(user.Username, model.Password);
                }

                if (user.IsSuspended && user.IsOnline)
                {
                    user.IsOnline = false;
                }

                user.UpdatedAt = DateTime.Now;
                user.UpdatedBy = currentUser.Id;

                await _context.SaveChangesAsync();
                if (!wasSuspended && user.IsSuspended)
                {
                    await _notificationService.SendUserSuspendedNotification(user.Id, user.Username, currentUsername, user.SuspensionMessage);
                }
                else if (wasSuspended && !user.IsSuspended)
                {
                    await _notificationService.SendUserUnsuspendedNotification(user.Id, user.Username, currentUsername);
                }

                if (!wasAdmin && user.IsAdmin)
                {
                    await _notificationService.SendUserPromotedNotification(user.Id, user.Username, currentUsername);
                }
                else if (wasAdmin && !user.IsAdmin)
                {
                    await _notificationService.SendUserDemotedNotification(user.Id, user.Username, currentUsername);
                }

                TempData["SuccessMessage"] = $"✅ تم تحديث بيانات المستخدم {user.Username} بنجاح";
                return RedirectToAction("Index");
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!await _context.Users.AnyAsync(u => u.Id == id))
                    return NotFound();
                else
                    throw;
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء تحديث بيانات المستخدم";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Suspend(int id, string suspensionMessage)
        {
            try
            {
                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }

                var currentUsername = HttpContext.Session.GetString("Username"); var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);

                if (currentUser == null || !currentUser.IsAdmin)
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }
                if (user.Id == currentUser.Id)
                {
                    TempData["ErrorMessage"] = "❌ لا يمكنك تعليق حسابك الخاص";
                    return RedirectToAction("Index");
                }

                var wasSuspended = user.IsSuspended;
                user.IsSuspended = true;
                user.SuspensionMessage = string.IsNullOrEmpty(suspensionMessage)
                    ? "حسابك معلق مؤقتاً. يرجى التواصل مع الإدارة."
                    : suspensionMessage;

                if (user.IsOnline)
                {
                    user.IsOnline = false;
                    user.LastLogout = DateTime.Now;
                }

                await _context.SaveChangesAsync();

                if (!wasSuspended)
                {
                    await _notificationService.SendUserSuspendedNotification(user.Id, user.Username, currentUsername, user.SuspensionMessage);
                }

                TempData["SuccessMessage"] = $"✅ تم تعليق حساب {user.Username} بنجاح" +
                                              (user.IsOnline ? " وتم طرده فوراً من النظام" : "");
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء تعليق المستخدم";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Unsuspend(int id)
        {
            try
            {
                var user = await _context.Users.FindAsync(id); if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }

                var currentUsername = HttpContext.Session.GetString("Username");
                var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);

                if (currentUser == null || !currentUser.IsAdmin)
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }

                var wasSuspended = user.IsSuspended;
                user.IsSuspended = false;
                user.SuspensionMessage = null;

                await _context.SaveChangesAsync();

                if (wasSuspended)
                {
                    await _notificationService.SendUserUnsuspendedNotification(user.Id, user.Username, currentUsername);
                }

                TempData["SuccessMessage"] = $"✅ تم فك تعليق حساب {user.Username} بنجاح";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء فك تعليق المستخدم";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Block(int id)
        {
            try
            {
                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }

                var currentUsername = HttpContext.Session.GetString("Username"); var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);

                if (currentUser == null || !currentUser.IsAdmin)
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }
                var wasBlocked = user.IsBlocked;
                user.IsBlocked = true;

                if (user.IsOnline)
                {
                    user.IsOnline = false;
                    user.LastLogout = DateTime.Now;
                }

                await _context.SaveChangesAsync();

                if (!wasBlocked)
                {
                    await _notificationService.SendUserBlockedNotification(user.Id, user.Username, currentUsername);
                }

                TempData["SuccessMessage"] = $"✅ تم حظر حساب {user.Username} بنجاح";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء حظر المستخدم";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Unblock(int id)
        {
            try
            {
                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }

                var currentUsername = HttpContext.Session.GetString("Username");
                var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);

                if (currentUser == null || !currentUser.IsAdmin)
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }

                var wasBlocked = user.IsBlocked;
                user.IsBlocked = false;
                await _context.SaveChangesAsync();

                if (wasBlocked)
                {
                    await _notificationService.SendUserUnblockedNotification(user.Id, user.Username, currentUsername);
                }

                TempData["SuccessMessage"] = $"✅ تم فك حظر حساب {user.Username} بنجاح";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء فك حظر المستخدم";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Promote(int id)
        {
            try
            {
                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }

                var currentUsername = HttpContext.Session.GetString("Username");
                var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);

                if (currentUser == null || !currentUser.IsAdmin)
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }

                var wasAdmin = user.IsAdmin;
                user.IsAdmin = true;
                await _context.SaveChangesAsync();
                if (!wasAdmin)
                {
                    await _notificationService.SendUserPromotedNotification(user.Id, user.Username, currentUsername);
                }

                TempData["SuccessMessage"] = $"✅ تم ترقية {user.Username} إلى أدمن بنجاح";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء ترقية المستخدم";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Demote(int id)
        {
            try
            {
                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }

                var currentUsername = HttpContext.Session.GetString("Username");
                var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);

                if (currentUser == null || !currentUser.IsAdmin)
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }

                var wasAdmin = user.IsAdmin;
                user.IsAdmin = false;
                await _context.SaveChangesAsync();

                if (wasAdmin)
                {
                    await _notificationService.SendUserDemotedNotification(user.Id, user.Username, currentUsername);
                }

                TempData["SuccessMessage"] = $"✅ تم تنزيل صلاحية {user.Username} إلى مستخدم بنجاح";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء تنزيل صلاحية المستخدم";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(int id)
        {
            try
            {
                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }

                var currentUsername = HttpContext.Session.GetString("Username");
                var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);

                if (currentUser == null || !currentUser.IsAdmin)
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }

                user.IsApproved = true;
                await _context.SaveChangesAsync();

                await _notificationService.SendUserApprovedNotification(user.Id, user.Username);

                TempData["SuccessMessage"] = $"✅ تم الموافقة على حساب {user.Username} بنجاح";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء الموافقة على المستخدم";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                var user = await _context.Users.FindAsync(id); if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }
                var currentUsername = HttpContext.Session.GetString("Username");
                var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);

                if (currentUser == null || !currentUser.IsAdmin)
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }

                if (user.Id == currentUser.Id)
                {
                    TempData["ErrorMessage"] = "❌ لا يمكنك حذف حسابك الخاص";
                    return RedirectToAction("Index");
                }

                _context.Users.Remove(user);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"✅ تم حذف المستخدم {user.Username} بنجاح";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء حذف المستخدم";
                return RedirectToAction("Index");
            }
        }

        // ===== دوال الباركود الثابت الجديد =====

        [HttpGet]
        public async Task<IActionResult> GenerateUserQRCode(int id)
        {
            try
            {
                if (!IsAdmin())
                {
                    return Unauthorized();
                }

                var user = await _context.Users.FindAsync(id);
                if (user == null || !user.IsApproved)
                {
                    return NotFound();
                }
                if (string.IsNullOrEmpty(user.QrToken))
                {
                    user.QrToken = EncryptionService.GenerateQrToken(user.Username, user.Password);
                    user.UpdatedAt = DateTime.Now;
                    user.UpdatedBy = GetCurrentUserId();
                    await _context.SaveChangesAsync();
                }

                var schedule = await _qrScheduleService.GetSchedule(id);
                string scheduleToken = schedule?.ScheduleToken ?? null;

                string qrData = EncryptionService.GenerateStaticQRData(
                    username: user.Username,
                    password: user.Password,
                    qrToken: user.QrToken,
                    scheduleToken: scheduleToken
                );

                if (string.IsNullOrEmpty(qrData))
                {
                    return BadRequest("فشل في توليد بيانات الباركود المشفرة");
                }

                using (var ms = new MemoryStream())
                {
                    using (var qrCodeGenerator = new QRCodeGenerator())
                    {
                        using (var qrCodeData = qrCodeGenerator.CreateQrCode(qrData, QRCodeGenerator.ECCLevel.Q))
                        using (var qrCodeImage = new PngByteQRCode(qrCodeData))
                        {
                            byte[] qrCodeBytes = qrCodeImage.GetGraphic(20);
                            await ms.WriteAsync(qrCodeBytes, 0, qrCodeBytes.Length);
                            ms.Position = 0;
                            return File(ms.ToArray(), "image/png", $"qr_login_user_{id}_static.png");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error generating static QR code for user {UserId}", id);
                return StatusCode(500, "حدث خطأ داخلي أثناء توليد الباركود");
            }
        }

        // ✅✅✅ الدالة الجديدة لإرجاع صورة الباركود بصيغة PNG (للواتساب) ✅✅✅
        [HttpGet]
        public async Task<IActionResult> DownloadUserQRCodeImage(int id)
        {
            try
            {
                if (!IsAdmin())
                {
                    return Unauthorized();
                }

                var user = await _context.Users.FindAsync(id);
                if (user == null || !user.IsApproved)
                {
                    return NotFound();
                }

                if (string.IsNullOrEmpty(user.QrToken))
                {
                    user.QrToken = EncryptionService.GenerateQrToken(user.Username, user.Password);
                    user.UpdatedAt = DateTime.Now;
                    user.UpdatedBy = GetCurrentUserId();
                    await _context.SaveChangesAsync();
                }

                var schedule = await _qrScheduleService.GetSchedule(id);
                string scheduleToken = schedule?.ScheduleToken ?? null;

                string qrData = EncryptionService.GenerateStaticQRData(
                    username: user.Username,
                    password: user.Password,
                    qrToken: user.QrToken,
                    scheduleToken: scheduleToken
                );

                if (string.IsNullOrEmpty(qrData))
                {
                    return BadRequest("فشل في توليد بيانات الباركود المشفرة");
                }

                using (var qrCodeGenerator = new QRCodeGenerator())
                {
                    using (var qrCodeData = qrCodeGenerator.CreateQrCode(qrData, QRCodeGenerator.ECCLevel.Q))
                    using (var qrCodeImage = new PngByteQRCode(qrCodeData))
                    {
                        byte[] qrCodeBytes = qrCodeImage.GetGraphic(20);
                        return File(qrCodeBytes, "image/png", $"qr_login_{user.Username}.png");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error downloading QR code image for user {UserId}", id);
                return StatusCode(500, "حدث خطأ داخلي أثناء تحميل الباركود");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegenerateUserQRCode(int id)
        {
            try
            {
                if (!IsAdmin())
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }

                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }

                string oldToken = user.QrToken;
                user.QrToken = EncryptionService.GenerateQrToken(user.Username, user.Password);
                user.UpdatedAt = DateTime.Now;
                user.UpdatedBy = GetCurrentUserId();

                var schedule = await _qrScheduleService.GetSchedule(id);
                if (schedule != null)
                {
                    schedule.ScheduleToken = _qrScheduleService.GenerateScheduleToken(schedule.StartTime, schedule.EndTime, schedule.DaysOfWeek);
                    schedule.Version++;
                    schedule.UpdatedAt = DateTime.Now;
                    schedule.UpdatedBy = GetCurrentUserId();
                }

                await _context.SaveChangesAsync();

                _logger?.LogInformation("🔄 QR Token regenerated for user {Username} (ID: {UserId}) by admin {Admin}",
                    user.Username, user.Id, GetCurrentUsername());

                TempData["SuccessMessage"] = $"✅ تم إعادة توليد باركود الدخول الثابت للمستخدم {user.Username} بنجاح";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error regenerating QR code for user {UserId}", id);
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء إعادة توليد الباركود";
                return RedirectToAction("Index");
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetUserQRInfo(int id)
        {
            try
            {
                if (!IsAdmin())
                {
                    return Json(new { success = false, message = "غير مصرح" });
                }

                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    return Json(new { success = false, message = "المستخدم غير موجود" });
                }

                return Json(new
                {
                    success = true,
                    username = user.Username,
                    hasQrToken = !string.IsNullOrEmpty(user.QrToken),
                    qrTokenPreview = string.IsNullOrEmpty(user.QrToken) ? null :
                        (user.QrToken.Length > 20 ? user.QrToken.Substring(0, 20) + "..." : user.QrToken),
                    lastUpdated = user.UpdatedAt?.ToString("yyyy-MM-dd HH:mm"),
                    message = string.IsNullOrEmpty(user.QrToken) ? "لم يُولد الباركود بعد" : "الباركود ثابت وجاهز للاستخدام"
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // ===== دوال إدارة الجدول الزمني =====

        [HttpGet]
        public async Task<IActionResult> GetUserSchedule(int id)
        {
            try
            {
                if (!IsAdmin())
                    return Json(new { success = false, message = "غير مصرح" });

                var schedule = await _qrScheduleService.GetSchedule(id);

                return Json(new
                {
                    success = true,
                    hasSchedule = schedule != null,
                    startTime = schedule?.StartTime?.ToString(@"hh\:mm"),
                    endTime = schedule?.EndTime?.ToString(@"hh\:mm"),
                    daysOfWeek = schedule?.DaysOfWeek ?? "All",
                    version = schedule?.Version ?? 0
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveUserSchedule(int userId, string? startTime, string? endTime, string? daysOfWeek)
        {
            try
            {
                if (!IsAdmin())
                {
                    return Json(new { success = false, message = "غير مصرح" });
                }

                var user = await _context.Users.FindAsync(userId);
                if (user == null)
                {
                    return Json(new { success = false, message = "المستخدم غير موجود" });
                }

                TimeOnly? start = null;
                TimeOnly? end = null;

                if (!string.IsNullOrEmpty(startTime))
                    start = TimeOnly.Parse(startTime);
                if (!string.IsNullOrEmpty(endTime))
                    end = TimeOnly.Parse(endTime);

                if (string.IsNullOrEmpty(daysOfWeek))
                    daysOfWeek = "All";

                var schedule = await _qrScheduleService.SaveSchedule(userId, start, end, daysOfWeek, GetCurrentUserId());

                // إعادة توليد الباركود لأن ScheduleToken تغير
                if (!string.IsNullOrEmpty(user.QrToken))
                {
                    user.UpdatedAt = DateTime.Now;
                    user.UpdatedBy = GetCurrentUserId();
                    await _context.SaveChangesAsync();
                }

                return Json(new { success = true, message = $"✅ تم حفظ إعدادات الوقت للمستخدم {user.Username} بنجاح" });
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error saving schedule for user {UserId}", userId);
                return Json(new { success = false, message = "❌ حدث خطأ أثناء حفظ الإعدادات" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUserSchedule(int userId)
        {
            try
            {
                if (!IsAdmin())
                {
                    return Json(new { success = false, message = "غير مصرح" });
                }

                var result = await _qrScheduleService.DeleteSchedule(userId);

                if (result)
                {
                    return Json(new { success = true, message = "✅ تم إلغاء القيود الزمنية للمستخدم بنجاح" });
                }
                else
                {
                    return Json(new { success = false, message = "❌ لم يتم العثور على إعدادات للمستخدم" });
                }
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "❌ حدث خطأ أثناء إلغاء الإعدادات" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleBypassTimeRestrictions(int id)
        {
            try
            {
                if (!IsAdmin())
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }

                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }
                user.BypassTimeRestrictions = !user.BypassTimeRestrictions;
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = user.BypassTimeRestrictions
                    ? $"✅ تم تفعيل تجاوز القيود الزمنية للمستخدم {user.Username}"
                    : $"✅ تم إلغاء تجاوز القيود الزمنية للمستخدم {user.Username}";

                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء تغيير الإعداد";
                return RedirectToAction("Index");
            }
        }

        // ===== تقارير انتهاكات الوقت =====

        public async Task<IActionResult> ViolationsReport(int? userId, DateTime? fromDate, DateTime? toDate)
        {
            if (!IsAdmin())
                return RedirectToAction("Login", "Account");

            var violations = await _qrScheduleService.GetViolations(userId, fromDate, toDate);

            var users = await _context.Users
                .Where(u => u.IsApproved && !u.IsDeleted)
                .OrderBy(u => u.Username)
                .ToListAsync();

            ViewBag.Users = users;
            ViewBag.SelectedUserId = userId;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");

            return View(violations);
        }

        [HttpGet]
        public async Task<IActionResult> GetViolationsStats()
        {
            try
            {
                if (!IsAdmin())
                    return Json(new { success = false });

                var stats = await _qrScheduleService.GetViolationsStats();
                return Json(new { success = true, stats });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // ===== باقي الدوال =====

        public async Task<IActionResult> FixUserStatus()
        {
            try
            {
                var tenMinutesAgo = DateTime.Now.AddMinutes(-10);
                var stuckOnlineUsers = await _context.Users
                    .Where(u => u.IsOnline && (u.LastActivity < tenMinutesAgo || u.LastActivity == null))
                    .ToListAsync();
                foreach (var user in stuckOnlineUsers)
                {
                    user.IsOnline = false;
                    user.LastLogout = DateTime.Now;
                }
                await _context.SaveChangesAsync();

                return Json(new
                {
                    success = true,
                    message = $"✅ تم تصحيح حالة {stuckOnlineUsers.Count} مستخدم"
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForceLogoutUser(int id)
        {
            try
            {
                var user = await _context.Users.FindAsync(id);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير موجود";
                    return RedirectToAction("Index");
                }

                var currentUsername = HttpContext.Session.GetString("Username");
                var currentUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);
                if (currentUser == null || !currentUser.IsAdmin)
                {
                    TempData["ErrorMessage"] = "❌ ليس لديك صلاحية للقيام بهذا الإجراء";
                    return RedirectToAction("Index");
                }

                if (!user.IsOnline)
                {
                    TempData["ErrorMessage"] = "❌ المستخدم غير متصل حالياً";
                    return RedirectToAction("Index");
                }

                user.IsOnline = false;
                user.LastLogout = DateTime.Now;
                user.LastHeartbeat = null;

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"✅ تم تسجيل خروج المستخدم {user.Username} بنجاح";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "❌ حدث خطأ أثناء تسجيل خروج المستخدم";
                return RedirectToAction("Index");
            }
        }

        public async Task<IActionResult> Details(int id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null)
                return NotFound();

            return View(user);
        }

        // ===== Attendance Report Functions =====
        public async Task<IActionResult> AttendanceReport(int? userId, int? month, int? year)
        {
            var currentUserId = GetCurrentUserId();
            if (currentUserId == null)
                return RedirectToAction("Login", "Account");

            var targetMonth = month ?? DateTime.Now.Month;
            var targetYear = year ?? DateTime.Now.Year;

            ViewBag.SelectedMonth = targetMonth;
            ViewBag.SelectedYear = targetYear;
            ViewBag.SelectedUserId = userId;
            var users = await _context.Users
                .Where(u => u.IsApproved && !u.IsDeleted)
                .OrderBy(u => u.Username)
                .ToListAsync();

            ViewBag.Users = users;

            var startDate = new DateTime(targetYear, targetMonth, 1);
            var endDate = startDate.AddMonths(1).AddDays(-1);
            var daysInMonth = DateTime.DaysInMonth(targetYear, targetMonth);

            var reports = new List<AttendanceReportViewModel>();
            foreach (var user in users)
            {
                if (userId.HasValue && user.Id != userId.Value)
                    continue;

                var sessions = await _context.UserSessions
                    .Where(s => s.UserId == user.Id && s.LoginTime >= startDate &&
                                s.LoginTime <= endDate)
                    .Select(s => s.LoginTime.Date)
                    .Distinct()
                    .ToListAsync();

                var leaves = await _context.LeaveRequests
                    .Where(l => l.UserId == user.Id &&
                                l.LeaveDate >= startDate &&
                                l.LeaveDate <= endDate)
                    .ToListAsync();

                var workDays = new List<DateTime>();
                var allDays = new List<DateTime>();
                for (int i = 0; i < daysInMonth; i++)
                {
                    var currentDay = startDate.AddDays(i);
                    allDays.Add(currentDay);

                    if (currentDay.DayOfWeek == DayOfWeek.Friday)
                        continue;

                    if (sessions.Contains(currentDay.Date))
                    {
                        workDays.Add(currentDay);
                    }
                }

                var absentDays = allDays
                    .Where(d => d.DayOfWeek != DayOfWeek.Friday && !sessions.Contains(d.Date))
                    .ToList();
                var totalWorkDays = workDays.Count;
                var totalAbsentDays = absentDays.Count;
                var totalLeaveDays = leaves.Count(l => l.LeaveType == "إجازة");
                var totalSickDays = leaves.Count(l => l.LeaveType == "مرض");
                var totalUnpaidDays = leaves.Count(l => l.LeaveType == "غياب بدون إذن");

                reports.Add(new AttendanceReportViewModel
                {
                    UserId = user.Id,
                    UserName = user.Username,
                    TotalWorkDays = totalWorkDays,
                    TotalAbsentDays = totalAbsentDays,
                    TotalLeaveDays = totalLeaveDays,
                    TotalSickDays = totalSickDays,
                    TotalUnpaidDays = totalUnpaidDays,
                    AttendancePercentage = totalWorkDays > 0 ? (totalWorkDays * 100 / (totalWorkDays + totalAbsentDays)) : 0,
                    WorkDays = workDays.Select(d => new DailyAttendanceViewModel
                    {
                        Date = d,
                        Status = "حاضر",
                        LeaveType = null
                    }).ToList(),
                    AbsentDays = absentDays.Select(d => new DailyAttendanceViewModel
                    {
                        Date = d,
                        Status = "غائب",
                        LeaveType = leaves.FirstOrDefault(l => l.LeaveDate == d)?.LeaveType,
                        Reason = leaves.FirstOrDefault(l => l.LeaveDate == d)?.Reason
                    }).ToList(),
                    Leaves = leaves.Select(l => new DailyAttendanceViewModel
                    {
                        Date = l.LeaveDate,
                        Status = l.LeaveType == "إجازة" ? "إجازة" : (l.LeaveType == "مرض" ? "مرض" : "غياب"),
                        LeaveType = l.LeaveType,
                        Reason = l.Reason,
                        IsApproved = l.Status == "approved"
                    }).ToList()
                });
            }

            return View(reports);
        }

        [HttpPost]
        public async Task<IActionResult> AddLeaveRequest(int userId, DateTime leaveDate, string leaveType, string reason)
        {
            try
            {
                if (!IsAdmin()) return Json(new { success = false, message = "غير مصرح" });

                var user = await _context.Users.FindAsync(userId);
                if (user == null)
                    return Json(new { success = false, message = "المستخدم غير موجود" });

                var currentUserId = GetCurrentUserId();

                var leaveRequest = new LeaveRequest
                {
                    UserId = userId,
                    LeaveDate = leaveDate,
                    LeaveType = leaveType,
                    Reason = reason,
                    Status = "approved",
                    ApprovedBy = currentUserId,
                    ApprovedAt = DateTime.Now,
                    CreatedBy = currentUserId
                };
                _context.LeaveRequests.Add(leaveRequest);
                await _context.SaveChangesAsync();

                await _notificationService.SendLeaveRequestNotification(userId, user.Username, leaveDate, leaveType, reason, GetCurrentUsername());

                return Json(new { success = true, message = $"✅ تم تسجيل غياب للموظف {user.Username} بتاريخ {leaveDate:yyyy-MM-dd}" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> DeleteLeaveRequest(int id)
        {
            try
            {
                if (!IsAdmin())
                    return Json(new { success = false, message = "غير مصرح" });

                var leave = await _context.LeaveRequests.FindAsync(id);
                if (leave == null)
                    return Json(new { success = false, message = "طلب الغياب غير موجود" });

                _context.LeaveRequests.Remove(leave);
                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "✅ تم حذف طلب الغياب بنجاح" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetAttendanceDetails(int userId, int month, int year)
        {
            try
            {
                var user = await _context.Users.FindAsync(userId);
                if (user == null)
                    return Json(new { success = false, message = "المستخدم غير موجود" });

                var startDate = new DateTime(year, month, 1);
                var endDate = startDate.AddMonths(1).AddDays(-1);
                var daysInMonth = DateTime.DaysInMonth(year, month);
                var sessions = await _context.UserSessions
                    .Where(s => s.UserId == userId &&
                                s.LoginTime >= startDate &&
                                s.LoginTime <= endDate)
                    .Select(s => s.LoginTime.Date)
                    .Distinct()
                    .ToListAsync();

                var leaves = await _context.LeaveRequests
                    .Where(l => l.UserId == userId &&
                                l.LeaveDate >= startDate &&
                                l.LeaveDate <= endDate)
                    .ToListAsync();

                var dailyReport = new List<object>();

                for (int i = 0; i < daysInMonth; i++)
                {
                    var currentDay = startDate.AddDays(i);
                    var isHoliday = currentDay.DayOfWeek == DayOfWeek.Friday;
                    var isPresent = sessions.Contains(currentDay.Date);
                    var leave = leaves.FirstOrDefault(l => l.LeaveDate == currentDay);

                    string status;
                    if (isHoliday)
                        status = "عطلة أسبوعية";
                    else if (isPresent)
                        status = "✅ حاضر";
                    else if (leave != null)
                        status = leave.LeaveType == "إجازة" ? "📅 إجازة" : (leave.LeaveType == "مرض" ? "🤒 مرض" : "❌ غياب");
                    else
                        status = "❌ غائب";
                    dailyReport.Add(new
                    {
                        Date = currentDay.ToString("yyyy-MM-dd"),
                        DayName = GetDayName(currentDay.DayOfWeek),
                        Status = status,
                        LeaveType = leave?.LeaveType,
                        Reason = leave?.Reason,
                        IsHoliday = isHoliday
                    });
                }

                return Json(new
                {
                    success = true,
                    userName = user.Username,
                    month = month,
                    year = year,
                    monthName = GetMonthName(month),
                    dailyReport = dailyReport
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // ===== Employee Work Hours Functions =====
        public async Task<IActionResult> EmployeeWorkHours(int? userId, int? month, int? year)
        {
            var currentUserId = GetCurrentUserId();
            if (currentUserId == null)
                return RedirectToAction("Login", "Account");

            var targetMonth = month ?? DateTime.Now.Month;
            var targetYear = year ?? DateTime.Now.Year;

            ViewBag.SelectedMonth = targetMonth;
            ViewBag.SelectedYear = targetYear;
            ViewBag.SelectedUserId = userId;

            var users = await _context.Users
                .Where(u => u.IsApproved && !u.IsDeleted)
                .OrderBy(u => u.Username)
                .ToListAsync();

            ViewBag.Users = users;

            var reports = new List<EmployeeWorkHoursReportViewModel>();
            foreach (var user in users)
            {
                if (userId.HasValue && user.Id != userId.Value)
                    continue;

                var startDate = new DateTime(targetYear, targetMonth, 1);
                var endDate = startDate.AddMonths(1).AddDays(-1);

                var sessions = await _context.UserSessions
                    .Where(s => s.UserId == user.Id &&
                                s.LoginTime >= startDate &&
                                s.LoginTime <= endDate)
                    .OrderBy(s => s.LoginTime)
                    .ToListAsync();

                var totalHours = sessions.Sum(s => s.SessionDuration ?? 0);
                var totalMinutes = (int)(totalHours * 60);
                var totalDays = sessions.Count;

                var dailyDetails = sessions.Select(s => new DailyWorkHoursViewModel
                {
                    Date = s.LoginTime,
                    CheckIn = s.LoginTime,
                    CheckOut = s.LogoutTime ?? s.LoginTime,
                    Hours = s.SessionDuration ?? 0,
                    Minutes = (int)((s.SessionDuration ?? 0) * 60)
                }).ToList();

                reports.Add(new EmployeeWorkHoursReportViewModel
                {
                    UserId = user.Id,
                    UserName = user.Username,
                    TotalHours = totalHours,
                    TotalMinutes = totalMinutes,
                    TotalDays = totalDays,
                    DailyDetails = dailyDetails
                });
            }

            return View(reports);
        }

        [HttpGet]
        public async Task<IActionResult> GetUserWorkHoursStats(int userId, int month, int year)
        {
            try
            {
                var user = await _context.Users.FindAsync(userId);
                if (user == null)
                    return Json(new { success = false, message = "المستخدم غير موجود" });
                var startDate = new DateTime(year, month, 1);
                var endDate = startDate.AddMonths(1).AddDays(-1);

                var sessions = await _context.UserSessions
                    .Where(s => s.UserId == userId &&
                                s.LoginTime >= startDate &&
                                s.LoginTime <= endDate)
                    .OrderBy(s => s.LoginTime)
                    .ToListAsync();

                var totalHours = sessions.Sum(s => s.SessionDuration ?? 0);
                var totalMinutes = (int)(totalHours * 60);
                var totalDays = sessions.Count;
                var avgHoursPerDay = totalDays > 0 ? totalHours / totalDays : 0;

                var currentWeekStart = DateTime.Now.AddDays(-(int)DateTime.Now.DayOfWeek);
                var weekSessions = sessions
                    .Where(s => s.LoginTime >= currentWeekStart)
                    .ToList();
                var weekHours = weekSessions.Sum(s => s.SessionDuration ?? 0);

                var todaySessions = sessions
                    .Where(s => s.LoginTime.Date == DateTime.Today)
                    .ToList();
                var todayHours = todaySessions.Sum(s => s.SessionDuration ?? 0);

                var dailyDetails = sessions.Select(s => new
                {
                    Date = s.LoginTime.ToString("yyyy-MM-dd"),
                    CheckIn = s.LoginTime.ToString("HH:mm"),
                    CheckOut = s.LogoutTime?.ToString("HH:mm") ?? "لم يسجل خروج",
                    Hours = s.SessionDuration ?? 0,
                    Minutes = (int)((s.SessionDuration ?? 0) * 60)
                }).ToList();

                return Json(new
                {
                    success = true,
                    stats = new
                    {
                        userName = user.Username,
                        totalHours = Math.Round(totalHours, 2),
                        totalMinutes = totalMinutes,
                        totalDays = totalDays,
                        avgHoursPerDay = Math.Round(avgHoursPerDay, 2),
                        weekHours = Math.Round(weekHours, 2),
                        todayHours = Math.Round(todayHours, 2),
                        month = month,
                        year = year,
                        monthName = GetMonthName(month)
                    },
                    dailyDetails = dailyDetails
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportWorkHoursToPDF(int userId, int month, int year)
        {
            try
            {
                var user = await _context.Users.FindAsync(userId);
                if (user == null)
                    return NotFound();

                var startDate = new DateTime(year, month, 1);
                var endDate = startDate.AddMonths(1).AddDays(-1);

                var attendances = await _context.UserAttendances
                    .Where(a => a.UserId == userId &&
                                a.CheckInTime >= startDate &&
                                a.CheckInTime <= endDate &&
                                a.CheckOutTime.HasValue)
                    .OrderBy(a => a.CheckInTime)
                    .ToListAsync();

                var totalHours = attendances.Sum(a => a.WorkHours ?? 0);
                var totalMinutes = (int)(totalHours * 60);
                var totalDays = attendances.Count;

                var html = $@"
                <!DOCTYPE html>
                <html dir='rtl'>
                <head>
                    <meta charset='UTF-8'>
                    <title>تقرير ساعات العمل - {user.Username}</title>
                    <style>
                        body {{ font-family: 'Segoe UI', Tahoma, sans-serif; padding: 20px; }}
                        h1 {{ color: #f39c12; text-align: center; }}
                        .header {{ text-align: center; margin-bottom: 20px; }}
                        .stats {{ display: flex; justify-content: space-around; margin: 20px 0; flex-wrap: wrap; }}
                        .stat-box {{ background: #f8f9fa; padding: 10px; border-radius: 8px; text-align: center; width: 150px; margin: 5px; }}
                        .stat-value {{ font-size: 24px; font-weight: bold; color: #f39c12; }}
                        table {{ width: 100%; border-collapse: collapse; margin-top: 20px; }}
                        th, td {{ border: 1px solid #ddd; padding: 8px; text-align: center; }}
                        th {{ background: #f39c12; color: white; }}
                        .footer {{ margin-top: 30px; text-align: center; font-size: 12px; color: #666; }}
                    </style>
                </head>
                <body>
                    <div class='header'>
                        <h1>📱 Mobile Shop - تقرير ساعات العمل</h1>
                        <h3>{user.Username}</h3>
                        <p>الشهر: {GetMonthName(month)} {year}</p>
                    </div>
                    <div class='stats'>
                        <div class='stat-box'>
                            <div class='stat-value'>{totalHours:F2}</div>
                            <div>إجمالي الساعات</div>
                        </div>
                        <div class='stat-box'>
                            <div class='stat-value'>{totalMinutes}</div>
                            <div>إجمالي الدقائق</div>
                        </div>
                        <div class='stat-box'>
                            <div class='stat-value'>{totalDays}</div>
                            <div>أيام العمل</div>
                        </div>
                    </div>
                    <table>
                        <thead>
                            <tr><th>#</th><th>التاريخ</th><th>تسجيل الدخول</th><th>تسجيل الخروج</th><th>عدد الساعات</th><th>عدد الدقائق</th></tr>
                        </thead>
                        <tbody>";

                int counter = 1;
                foreach (var a in attendances)
                {
                    var hours = a.WorkHours ?? 0;
                    var minutes = (int)(hours * 60);
                    html += $@"
                            <tr>
                                <td>{counter++}</td>
                                <td>{a.CheckInTime:yyyy/MM/dd}</td>
                                <td>{a.CheckInTime:HH:mm}</td>
                                <td>{a.CheckOutTime:HH:mm}</td>
                                <td>{hours:F2}</td>
                                <td>{minutes}</td>
                            </tr>";
                }

                html += $@"
                        </tbody>
                    </table>
                    <div class='footer'>
                        <p>تم إنشاء التقرير بواسطة نظام Mobile Shop - {DateTime.Now:yyyy/MM/dd HH:mm}</p>
                        <p>📍 مركز الصيانة - MobileShop | 📞 01064211484</p>
                    </div>
                </body>
                </html>";

                return Content(html, "text/html");
            }
            catch (Exception ex)
            {
                return Content($"حدث خطأ: {ex.Message}");
            }
        }

        private string GetMonthName(int month)
        {
            string[] months = { "يناير", "فبراير", "مارس", "إبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر" };
            return months[month - 1];
        }

        private string GetDayName(DayOfWeek day)
        {
            string[] days = { "الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت" };
            return days[(int)day];
        }
    }
}