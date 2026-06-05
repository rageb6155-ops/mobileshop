using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;
using MobileShopSystem.Services;
using QRCoder;
using System.Drawing;
using System.IO;
using System.Text.Json;

namespace MobileShopSystem.Controllers
{
    public class AccountController : Controller
    {
        private readonly AppDbContext _context;
        private readonly NotificationService _notificationService;
        private readonly ILogger<AccountController> _logger;
        private readonly QrScheduleService _qrScheduleService;

        public AccountController(AppDbContext context, NotificationService notificationService, ILogger<AccountController> logger, QrScheduleService qrScheduleService)
        {
            _context = context;
            _notificationService = notificationService;
            _logger = logger;
            _qrScheduleService = qrScheduleService;
        }

        private int? GetCurrentUserId()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId.HasValue)
                return userId.Value;

            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return null;

            var user = _context.Users.FirstOrDefault(u => u.Username == username);
            return user?.Id;
        }

        private string GetCurrentUsername()
        {
            return HttpContext.Session.GetString("Username") ?? "Unknown";
        }

        public IActionResult Login() => View();

        [HttpPost]
        public async Task<IActionResult> Login(string username, string password)
        {
            var user = await _context.Users.FirstOrDefaultAsync(x =>
                x.Username == username && x.Password == password && !x.IsDeleted);

            if (user == null)
            {
                await _qrScheduleService.LogViolation(0, "Manual", "WrongCredentials",
                    HttpContext.Connection.RemoteIpAddress?.ToString(),
                    HttpContext.Request.Headers["User-Agent"]);
                ViewBag.Error = "❌ اسم المستخدم أو كلمة المرور غير صحيحة";
                return View();
            }

            if (!user.IsApproved)
            {
                ViewBag.Error = "⏳ حسابك قيد الموافقة، يرجى الانتظار حتى توافق الإدارة";
                return View();
            }

            if (user.IsBlocked)
            {
                ViewBag.Error = "🚫 حسابك محظور، يرجى التواصل مع الإدارة";
                return View();
            }

            if (user.IsSuspended)
            {
                HttpContext.Session.SetInt32("SuspendedUserId", user.Id);
                return RedirectToAction("Suspended");
            }

            // التحقق من الصلاحية الزمنية
            var timeCheck = await _qrScheduleService.IsTimeAllowed(user.Id, user.IsAdmin);
            if (!timeCheck.IsAllowed)
            {
                await _qrScheduleService.LogViolation(user.Id, "Manual", "OutsideSchedule",
                    HttpContext.Connection.RemoteIpAddress?.ToString(),
                    HttpContext.Request.Headers["User-Agent"]);

                ViewBag.Error = $"⏰ {timeCheck.Reason}";
                return View();
            }

            // عرض تحذير إذا كان الوقت قارب على الانتهاء
            if (!string.IsNullOrEmpty(timeCheck.Reason) && timeCheck.Reason.Contains("تبقى"))
            {
                TempData["WarningMessage"] = timeCheck.Reason;
            }

            var loginTime = DateTime.Now;
            var formattedTime = loginTime.ToString("yyyy-MM-dd HH:mm:ss");

            await _notificationService.SendNotification(
                user.Id,
                "🔐 تسجيل دخول",
                $"تم تسجيل دخولك إلى النظام في {formattedTime}",
                NotificationType.Success,
                null,
                NotificationPriority.Low
            );

            if (!user.IsAdmin)
            {
                await _notificationService.SendToAdmins(
                    "🔐 مستخدم جديد دخل النظام",
                    $"📌 المستخدم: {user.Username}\n🕐 وقت الدخول: {formattedTime}",
                    NotificationType.Info,
                    "/Settings/Index",
                    NotificationPriority.Normal
                );
            }

            var session = new UserSession
            {
                UserId = user.Id,
                LoginTime = loginTime
            };
            _context.UserSessions.Add(session);
            await _context.SaveChangesAsync();

            user.IsOnline = true;
            user.LastLogin = loginTime;
            user.LastActivity = loginTime;
            user.LastHeartbeat = DateTime.Now;
            await _context.SaveChangesAsync();

            HttpContext.Session.SetInt32("CurrentSessionId", session.Id);
            HttpContext.Session.SetString("Username", user.Username);
            HttpContext.Session.SetInt32("UserId", user.Id);
            HttpContext.Session.SetString("IsAdmin", user.IsAdmin.ToString());

            return RedirectToAction("Index", "Home");
        }

        // ✅✅✅ دالة جلب الوقت المتبقي للمستخدم (لشريط العد التنازلي) ✅✅✅
        [HttpGet]
        public async Task<IActionResult> GetTimeRemaining()
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue)
                return Json(new { success = false, message = "غير مسجل دخول" });

            var user = await _context.Users.FindAsync(userId.Value);
            if (user == null)
                return Json(new { success = false });

            // التحقق من الصلاحية الزمنية
            var timeCheck = await _qrScheduleService.IsTimeAllowed(user.Id, user.IsAdmin);

            if (!timeCheck.IsAllowed)
            {
                return Json(new { success = true, hasSchedule = true, isAllowed = false, remainingSeconds = 0 });
            }

            // الحصول على الجدول الزمني
            var schedule = await _qrScheduleService.GetSchedule(user.Id);
            if (schedule == null || !schedule.EndTime.HasValue)
            {
                return Json(new { success = true, hasSchedule = false, isAllowed = true });
            }

            var now = DateTime.Now;
            var currentTime = new TimeOnly(now.Hour, now.Minute, now.Second);
            var endTime = schedule.EndTime.Value;

            // التحقق من اليوم أيضاً
            if (schedule.DaysOfWeek != "All" && !string.IsNullOrEmpty(schedule.DaysOfWeek))
            {
                var currentDay = now.DayOfWeek.ToString().Substring(0, 3);
                var allowedDays = schedule.DaysOfWeek.Split(',');
                if (!allowedDays.Contains(currentDay))
                {
                    return Json(new { success = true, hasSchedule = true, isAllowed = false, remainingSeconds = 0 });
                }
            }

            if (currentTime > endTime)
            {
                return Json(new { success = true, hasSchedule = true, isAllowed = false, remainingSeconds = 0 });
            }

            var remaining = endTime - currentTime;
            var remainingSeconds = (int)remaining.TotalSeconds;

            return Json(new
            {
                success = true,
                hasSchedule = true,
                isAllowed = true,
                remainingSeconds = remainingSeconds,
                endTime = endTime.ToString("hh:mm tt"),
                startTime = schedule.StartTime?.ToString("hh:mm tt") ?? "غير محدد"
            });
        }

        // دالة نبض الجلسة
        [HttpPost]
        public async Task<IActionResult> Heartbeat()
        {
            var userId = GetCurrentUserId();
            if (userId.HasValue)
            {
                var user = await _context.Users.FindAsync(userId.Value);
                if (user != null && user.IsOnline)
                {
                    user.LastHeartbeat = DateTime.Now;
                    await _context.SaveChangesAsync();
                    return Json(new { success = true });
                }
            }
            return Json(new { success = false });
        }

        [HttpGet]
        public async Task<IActionResult> GenerateUserQRCode(int id)
        {
            try
            {
                var user = await _context.Users.FindAsync(id);
                if (user == null)
                    return NotFound("المستخدم غير موجود");

                var isAdmin = HttpContext.Session.GetString("IsAdmin") == "True";
                if (!isAdmin)
                    return Forbid();

                if (string.IsNullOrEmpty(user.QrToken))
                {
                    user.QrToken = EncryptionService.GenerateQrToken(user.Username, user.Password);
                    user.UpdatedAt = DateTime.Now;
                    user.UpdatedBy = GetCurrentUserId();
                    await _context.SaveChangesAsync();
                }

                // الحصول على ScheduleToken إذا وجد
                var schedule = await _qrScheduleService.GetSchedule(id);
                string scheduleToken = schedule?.ScheduleToken ?? null;

                string qrData = EncryptionService.GenerateStaticQRData(
                    username: user.Username,
                    password: user.Password,
                    qrToken: user.QrToken,
                    scheduleToken: scheduleToken);

                if (string.IsNullOrEmpty(qrData)) return BadRequest("فشل في توليد بيانات الباركود");

                using (var qrGenerator = new QRCodeGenerator())
                {
                    using (var qrCodeData = qrGenerator.CreateQrCode(qrData, QRCodeGenerator.ECCLevel.Q))
                    {
                        using (var qrCode = new PngByteQRCode(qrCodeData))
                        {
                            byte[] qrCodeBytes = qrCode.GetGraphic(20);

                            using (var ms = new MemoryStream())
                            {
                                await ms.WriteAsync(qrCodeBytes, 0, qrCodeBytes.Length);
                                ms.Position = 0;
                                return File(ms.ToArray(), "image/png", $"qr_login_user_{id}_static.png");
                            }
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

        [HttpPost]
        public async Task<IActionResult> DecryptQRData([FromBody] JsonElement requestData)
        {
            try
            {
                if (!requestData.TryGetProperty("data", out var dataProperty) || string.IsNullOrEmpty(dataProperty.GetString()))
                {
                    _logger?.LogWarning("❌ QR Login failed: بيانات فارغة أو غير صالحة");
                    return Json(new { success = false, message = "بيانات غير صالحة" });
                }

                string encryptedData = dataProperty.GetString();
                var decryptResult = EncryptionService.DecryptStaticQRData(encryptedData);

                if (!decryptResult.success)
                {
                    _logger?.LogWarning("❌ QR Login failed: {Error}", decryptResult.error);
                    await _qrScheduleService.LogViolation(0, "QR", "WrongCredentials",
                        HttpContext.Connection.RemoteIpAddress?.ToString(),
                        HttpContext.Request.Headers["User-Agent"]);
                    return Json(new { success = false, message = decryptResult.error ?? "فشل في فك تشفير البيانات" });
                }

                var user = await _context.Users.FirstOrDefaultAsync(u => u.Username == decryptResult.username && !u.IsDeleted);

                if (user == null)
                {
                    await _qrScheduleService.LogViolation(0, "QR", "UserNotFound",
                        HttpContext.Connection.RemoteIpAddress?.ToString(),
                        HttpContext.Request.Headers["User-Agent"]);
                    return Json(new { success = false, message = "المستخدم غير موجود" });
                }

                if (!user.IsApproved)
                {
                    return Json(new { success = false, message = "⏳ حسابك قيد الموافقة" });
                }

                if (user.IsBlocked)
                {
                    return Json(new { success = false, message = "🚫 حسابك محظور" });
                }

                if (user.IsSuspended)
                {
                    return Json(new { success = false, message = "⏸️ حسابك معلق" });
                }

                if (user.Password != decryptResult.password)
                {
                    await _qrScheduleService.LogViolation(user.Id, "QR", "WrongPassword",
                        HttpContext.Connection.RemoteIpAddress?.ToString(),
                        HttpContext.Request.Headers["User-Agent"]);
                    return Json(new { success = false, message = "كلمة المرور غير صحيحة" });
                }

                if (!string.IsNullOrEmpty(user.QrToken) && user.QrToken != decryptResult.qrToken)
                {
                    await _qrScheduleService.LogViolation(user.Id, "QR", "WrongQRToken",
                        HttpContext.Connection.RemoteIpAddress?.ToString(),
                        HttpContext.Request.Headers["User-Agent"]);
                    return Json(new { success = false, message = "الباركود غير صالح أو منتهي" });
                }

                // التحقق من الصلاحية الزمنية
                var timeCheck = await _qrScheduleService.IsTimeAllowed(user.Id, user.IsAdmin);
                if (!timeCheck.IsAllowed)
                {
                    await _qrScheduleService.LogViolation(user.Id, "QR", "OutsideSchedule",
                        HttpContext.Connection.RemoteIpAddress?.ToString(),
                        HttpContext.Request.Headers["User-Agent"]);
                    return Json(new { success = false, message = timeCheck.Reason });
                }

                // التحقق من ScheduleToken إذا وجد
                if (!string.IsNullOrEmpty(decryptResult.scheduleToken))
                {
                    var schedule = await _qrScheduleService.GetSchedule(user.Id);
                    if (schedule == null || schedule.ScheduleToken != decryptResult.scheduleToken)
                    {
                        await _qrScheduleService.LogViolation(user.Id, "QR", "WrongScheduleToken",
                            HttpContext.Connection.RemoteIpAddress?.ToString(),
                            HttpContext.Request.Headers["User-Agent"]);
                        return Json(new { success = false, message = "الباركود منتهي الصلاحية، يرجى إعادة توليده" });
                    }
                }

                _logger?.LogInformation("🔐 QR Login successful for user: {Username}", decryptResult.username);

                return Json(new
                {
                    success = true,
                    username = decryptResult.username,
                    password = decryptResult.password,
                    warning = timeCheck.Reason?.Contains("تبقى") == true ? timeCheck.Reason : null
                });
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error in DecryptQRData action");
                return Json(new { success = false, message = "خطأ داخلي في الخادم" });
            }
        }

        [HttpGet]
        public IActionResult ShowQRCodeModal(int id)
        {
            ViewBag.UserId = id;
            return PartialView("_QRCodeModal");
        }

        [HttpGet]
        public async Task<IActionResult> Suspended()
        {
            var suspendedUserId = HttpContext.Session.GetInt32("SuspendedUserId");

            if (!suspendedUserId.HasValue)
            {
                return RedirectToAction("Login");
            }

            var user = await _context.Users.FindAsync(suspendedUserId.Value);

            if (user == null || !user.IsSuspended)
            {
                HttpContext.Session.Remove("SuspendedUserId");
                return RedirectToAction("Login");
            }

            ViewBag.SuspensionMessage = user.SuspensionMessage ?? "حسابك معلق مؤقتاً. يرجى التواصل مع الإدارة.";
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmLogoutFromSuspension()
        {
            var suspendedUserId = HttpContext.Session.GetInt32("SuspendedUserId");

            if (suspendedUserId.HasValue)
            {
                var user = await _context.Users.FindAsync(suspendedUserId.Value);
                if (user != null)
                {
                    user.IsOnline = false;
                    user.LastLogout = DateTime.Now;
                    await _context.SaveChangesAsync();
                }
            }

            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var userId = GetCurrentUserId();
            var username = GetCurrentUsername();
            var sessionId = HttpContext.Session.GetInt32("CurrentSessionId");

            if (userId.HasValue)
            {
                var user = await _context.Users.FindAsync(userId.Value);
                if (user != null)
                {
                    var logoutTime = DateTime.Now;
                    var formattedTime = logoutTime.ToString("yyyy-MM-dd HH:mm:ss");

                    user.IsOnline = false;
                    user.LastLogout = logoutTime;
                    user.LastHeartbeat = null;
                    await _context.SaveChangesAsync();

                    await _notificationService.SendNotification(
                        user.Id,
                        "🔒 تسجيل خروج",
                        $"تم تسجيل خروجك من النظام في {formattedTime}",
                        NotificationType.Info,
                        null,
                        NotificationPriority.Low
                    );

                    if (!user.IsAdmin)
                    {
                        await _notificationService.SendToAdmins(
                            "🔒 مستخدم خرج من النظام",
                            $"📌 المستخدم: {user.Username}\n🕐 وقت الخروج: {formattedTime}",
                            NotificationType.Info,
                            "/Settings/Index",
                            NotificationPriority.Low
                        );
                    }
                }

                if (sessionId.HasValue)
                {
                    var session = await _context.UserSessions.FindAsync(sessionId.Value);
                    if (session != null && !session.LogoutTime.HasValue)
                    {
                        session.LogoutTime = DateTime.Now;
                        var duration = (session.LogoutTime.Value - session.LoginTime).TotalHours;
                        session.SessionDuration = (decimal)Math.Round(duration, 2);
                        await _context.SaveChangesAsync();
                    }
                }
            }

            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }

        public IActionResult TimeAttendance()
        {
            ViewBag.Username = GetCurrentUsername();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> CheckIn()
        {
            var userId = GetCurrentUserId();
            if (userId == null)
                return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

            var activeAttendance = await _context.UserAttendances
                .FirstOrDefaultAsync(a => a.UserId == userId && a.IsActive && !a.CheckOutTime.HasValue);

            if (activeAttendance != null)
                return Json(new { success = false, message = "يوجد حضور نشط بالفعل، يرجى تسجيل الخروج أولاً" });

            var attendance = new UserAttendance
            {
                UserId = userId.Value,
                CheckInTime = DateTime.Now,
                IsActive = true,
                CreatedBy = userId
            };

            _context.UserAttendances.Add(attendance);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "✅ تم تسجيل حضورك بنجاح", checkInTime = DateTime.Now.ToString("HH:mm:ss") });
        }

        [HttpPost]
        public async Task<IActionResult> CheckOut()
        {
            var userId = GetCurrentUserId();
            if (userId == null)
                return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

            var activeAttendance = await _context.UserAttendances.FirstOrDefaultAsync(a => a.UserId == userId && a.IsActive && !a.CheckOutTime.HasValue);
            if (activeAttendance == null)
                return Json(new { success = false, message = "لا يوجد حضور نشط لتسجيل الخروج" });

            activeAttendance.CheckOutTime = DateTime.Now;
            var hoursWorked = (activeAttendance.CheckOutTime.Value - activeAttendance.CheckInTime).TotalHours;
            activeAttendance.WorkHours = (decimal)Math.Round(hoursWorked, 2);
            activeAttendance.IsActive = false;

            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                message = $"✅ تم تسجيل انصرافك بنجاح (عملت {activeAttendance.WorkHours} ساعات)",
                hours = activeAttendance.WorkHours,
                checkOutTime = DateTime.Now.ToString("HH:mm:ss")
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetCurrentAttendanceStatus()
        {
            var userId = GetCurrentUserId();
            if (userId == null)
                return Json(new { success = false, isCheckedIn = false });

            var activeAttendance = await _context.UserAttendances
                .FirstOrDefaultAsync(a => a.UserId == userId && a.IsActive && !a.CheckOutTime.HasValue);

            return Json(new
            {
                success = true,
                isCheckedIn = activeAttendance != null,
                checkInTime = activeAttendance?.CheckInTime.ToString("HH:mm:ss")
            });
        }

        public IActionResult Register()
        {
            ModelState.Clear();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Register(string username, string password, string confirmPassword, string phone)
        {
            if (password != confirmPassword)
            {
                ViewBag.Error = "❌ كلمتا السر غير متطابقتين";
                return View();
            }

            if (!System.Text.RegularExpressions.Regex.IsMatch(phone, @"^01\d{9}$"))
            {
                ViewBag.Error = "❌ رقم الهاتف يجب أن يبدأ بـ 01 ويتكون من 11 رقم";
                return View();
            }

            bool exists = await _context.Users.AnyAsync(u =>
                (u.Username == username || u.Phone == phone) && !u.IsDeleted);

            if (exists)
            {
                ViewBag.Error = "❌ اسم المستخدم أو رقم الهاتف موجود مسبقاً";
                return View();
            }

            var user = new User
            {
                Username = username,
                Password = password,
                Phone = phone,
                IsApproved = false,
                IsBlocked = false,
                IsAdmin = false,
                IsOnline = false,
                CreatedDate = DateTime.Now,
                IsDeleted = false,
                IsSuspended = false,
                SuspensionMessage = null,
                IsActive = true
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            await _notificationService.SendNewUserRegistrationNotification(username, user.Id);

            await _notificationService.SendNotification(
                user.Id,
                "📝 حسابك قيد الموافقة",
                "تم إنشاء حسابك بنجاح. سيتم إعلامك فور الموافقة عليه من قبل الإدارة.",
                NotificationType.Info,
                "/Account/Login",
                NotificationPriority.Normal
            );

            ViewBag.Success = "✅ تم إنشاء الحساب بنجاح، بانتظار موافقة الإدارة";
            ModelState.Clear();
            return View();
        }

        private async Task<User?> GetCurrentUser()
        {
            var userId = GetCurrentUserId();
            if (userId.HasValue)
            {
                return await _context.Users.FindAsync(userId.Value);
            }
            return null;
        }
    }
}