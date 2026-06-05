using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;
using MobileShopSystem.Services;
using MobileShopSystem.ViewModels;
using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace MobileShopSystem.Controllers
{
    public class CashMovementController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly NotificationService _notificationService;

        public CashMovementController(AppDbContext context, IHttpContextAccessor httpContextAccessor, NotificationService notificationService)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
            _notificationService = notificationService;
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

        private bool IsCurrentUserAdmin()
        {
            var isAdmin = _httpContextAccessor.HttpContext?.Session.GetString("IsAdmin");
            return isAdmin == "True";
        }

        // الحصول على الشيفت النشط الحالي
        private DailyClosing? GetCurrentActiveShift()
        {
            return _context.DailyClosings
                .FirstOrDefault(d => d.Status == "نشط" && !d.IsDeleted);
        }

        public IActionResult Index()
        {
            ViewBag.FromDate = DateTime.Today;
            ViewBag.ToDate = DateTime.Today;
            ViewBag.SelectedUser = "";
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetMovements(DateTime? fromDate, DateTime? toDate, string? userName, string? movementType, bool? includeDeleted = false)
        {
            try
            {
                var query = _context.CashMovements.AsQueryable();

                if (includeDeleted != true)
                {
                    query = query.Where(m => !m.IsDeleted);
                }

                if (fromDate.HasValue)
                    query = query.Where(m => m.MovementDate.Date >= fromDate.Value.Date);

                if (toDate.HasValue)
                    query = query.Where(m => m.MovementDate.Date <= toDate.Value.Date);

                if (!string.IsNullOrEmpty(movementType))
                {
                    query = query.Where(m => m.MovementType == movementType);
                }

                if (!string.IsNullOrEmpty(userName))
                {
                    query = query.Where(m => m.UserName == userName);
                }
                else if (!IsCurrentUserAdmin())
                {
                    var currentUser = GetCurrentUsername();
                    if (!string.IsNullOrEmpty(currentUser) && currentUser != "Unknown")
                    {
                        query = query.Where(m => m.UserName == currentUser);
                    }
                }

                var movements = await query
                    .OrderByDescending(m => m.MovementDate)
                    .Select(m => new CashMovementReportViewModel
                    {
                        Id = m.Id,
                        MovementType = m.MovementType,
                        Description = m.Description,
                        Amount = m.Amount,
                        PersonName = m.PersonName,
                        MovementDate = m.MovementDate,
                        UserName = m.UserName,
                        IsDeleted = m.IsDeleted,
                        DeletedAt = m.DeletedAt,
                        CreatedAt = m.CreatedAt,
                        UpdatedAt = m.UpdatedAt
                    })
                    .ToListAsync();

                var totalIn = movements.Where(m => m.MovementType == "In").Sum(m => m.Amount);
                var totalOut = movements.Where(m => m.MovementType == "Out").Sum(m => m.Amount);
                var net = totalIn - totalOut;

                return Json(new
                {
                    success = true,
                    movements = movements,
                    totalIn = totalIn,
                    totalOut = totalOut,
                    net = net
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetDeletedMovements(DateTime? fromDate, DateTime? toDate, string? userName)
        {
            try
            {
                var query = _context.CashMovements
                    .Where(m => m.IsDeleted)
                    .AsQueryable();

                if (fromDate.HasValue)
                    query = query.Where(m => m.MovementDate.Date >= fromDate.Value.Date);

                if (toDate.HasValue)
                    query = query.Where(m => m.MovementDate.Date <= toDate.Value.Date);

                if (!string.IsNullOrEmpty(userName))
                    query = query.Where(m => m.UserName == userName);
                else if (!IsCurrentUserAdmin())
                {
                    var currentUser = GetCurrentUsername();
                    if (!string.IsNullOrEmpty(currentUser) && currentUser != "Unknown")
                    {
                        query = query.Where(m => m.UserName == currentUser);
                    }
                }

                var movements = await query
                    .OrderByDescending(m => m.MovementDate)
                    .Select(m => new CashMovementReportViewModel
                    {
                        Id = m.Id,
                        MovementType = m.MovementType,
                        Description = m.Description,
                        Amount = m.Amount,
                        PersonName = m.PersonName,
                        MovementDate = m.MovementDate,
                        UserName = m.UserName,
                        DeletedAt = m.DeletedAt
                    })
                    .ToListAsync();

                return Json(new { success = true, movements = movements });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> AddMovement([FromBody] CashMovementViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var movement = new CashMovement
                {
                    MovementType = model.MovementType,
                    Description = model.Description,
                    Amount = model.Amount,
                    PersonName = string.IsNullOrWhiteSpace(model.PersonName) ? null : model.PersonName,
                    MovementDate = DateTime.Now,
                    UserId = userId.Value,
                    UserName = GetCurrentUsername(),
                    IsDeleted = false,
                    CreatedAt = DateTime.Now
                };

                // ربط الحركة بالشيفت النشط
                var activeShift = GetCurrentActiveShift();
                if (activeShift != null)
                {
                    movement.ShiftId = activeShift.Id;
                    movement.ShiftNumber = activeShift.ShiftNumber;
                }

                _context.CashMovements.Add(movement);
                await _context.SaveChangesAsync();

                // إشعار حركة نقدية جديدة
                await _notificationService.SendCashMovementAddedNotification(movement.Id, movement.MovementType, movement.Amount, movement.Description, movement.UserName);

                return Json(new
                {
                    success = true,
                    message = model.MovementType == "In" ? "✅ تم تسجيل حركة دخول بنجاح" : "✅ تم تسجيل حركة خروج بنجاح",
                    id = movement.Id
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "خطأ: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> UpdateMovement(int id, [FromBody] CashMovementViewModel model)
        {
            try
            {
                var movement = await _context.CashMovements.FindAsync(id);
                if (movement == null)
                    return Json(new { success = false, message = "الحركة غير موجودة" });

                if (movement.IsDeleted)
                    return Json(new { success = false, message = "لا يمكن تعديل حركة محذوفة" });

                // حفظ البيانات القديمة
                var oldDataJson = JsonSerializer.Serialize(new
                {
                    movement.MovementType,
                    movement.Description,
                    movement.Amount,
                    movement.PersonName,
                    movement.MovementDate
                });

                var changes = new StringBuilder();

                if (movement.MovementType != model.MovementType)
                    changes.AppendLine($"نوع الحركة: {(movement.MovementType == "In" ? "داخل" : "خارج")} → {(model.MovementType == "In" ? "داخل" : "خارج")}");

                if (movement.Description != model.Description)
                    changes.AppendLine($"الوصف: {movement.Description} → {model.Description}");

                if (movement.Amount != model.Amount)
                    changes.AppendLine($"المبلغ: {movement.Amount} → {model.Amount}");

                if (movement.PersonName != model.PersonName)
                    changes.AppendLine($"اسم الشخص: {(movement.PersonName ?? "فارغ")} → {(model.PersonName ?? "فارغ")}");

                // تحديث البيانات
                movement.MovementType = model.MovementType;
                movement.Description = model.Description;
                movement.Amount = model.Amount;
                movement.PersonName = string.IsNullOrWhiteSpace(model.PersonName) ? null : model.PersonName;
                movement.UpdatedAt = DateTime.Now;

                var newDataJson = JsonSerializer.Serialize(new
                {
                    movement.MovementType,
                    movement.Description,
                    movement.Amount,
                    movement.PersonName,
                    movement.MovementDate
                });

                await _context.SaveChangesAsync();

                // إشعار تعديل حركة نقدية
                await _notificationService.SendCashMovementModifiedNotification(movement.Id, GetCurrentUsername(), changes.ToString());

                // إنشاء سجل التعديل
                var auditLog = new CashMovementAuditLog
                {
                    MovementId = movement.Id,
                    MovementType = movement.MovementType,
                    Description = movement.Description,
                    Amount = movement.Amount,
                    PersonName = movement.PersonName,
                    MovementDate = movement.MovementDate,
                    UserId = movement.UserId,
                    UserName = movement.UserName,
                    OldDataJson = oldDataJson,
                    NewDataJson = newDataJson,
                    ChangesDescription = changes.ToString(),
                    ModifiedAt = DateTime.Now,
                    ModifiedByUserId = GetCurrentUserId() ?? 0,
                    ModifiedByUserName = GetCurrentUsername()
                };

                _context.CashMovementAuditLogs.Add(auditLog);
                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "✅ تم تحديث الحركة بنجاح", changes = changes.ToString() });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "خطأ: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> DeleteMovement(int id)
        {
            try
            {
                var movement = await _context.CashMovements.FindAsync(id);
                if (movement == null)
                    return Json(new { success = false, message = "الحركة غير موجودة" });

                movement.IsDeleted = true;
                movement.DeletedAt = DateTime.Now;
                movement.DeletedBy = GetCurrentUserId();

                await _context.SaveChangesAsync();

                // إشعار حذف حركة نقدية
                await _notificationService.SendCashMovementDeletedNotification(id, GetCurrentUsername());

                return Json(new { success = true, message = "✅ تم نقل الحركة إلى الأرشيف بنجاح", id = id });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> RestoreMovement(int id)
        {
            try
            {
                var movement = await _context.CashMovements.FindAsync(id);
                if (movement == null)
                    return Json(new { success = false, message = "الحركة غير موجودة" });

                movement.IsDeleted = false;
                movement.DeletedAt = null;
                movement.DeletedBy = null;
                movement.UpdatedAt = DateTime.Now;

                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "✅ تم استعادة الحركة بنجاح" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> PermanentDeleteMovement(int id)
        {
            try
            {
                if (!IsCurrentUserAdmin())
                    return Json(new { success = false, message = "غير مصرح لك بالحذف النهائي" });

                var movement = await _context.CashMovements.FindAsync(id);
                if (movement == null)
                    return Json(new { success = false, message = "الحركة غير موجودة" });

                _context.CashMovements.Remove(movement);
                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "✅ تم الحذف النهائي بنجاح" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> SearchMovementByCode(string code)
        {
            try
            {
                if (string.IsNullOrEmpty(code))
                    return Json(new { success = false, message = "الرجاء إدخال رقم البحث" });

                code = code.Trim();

                // إزالة بادئة CM- إذا كانت موجودة (بأحرف كبيرة أو صغيرة)
                if (code.ToUpper().StartsWith("CM-"))
                {
                    code = code.Substring(3);
                }

                // محاولة تحويل الرقم إلى int
                if (!int.TryParse(code, out int searchId))
                {
                    return Json(new { success = false, message = "❌ رقم الحركة غير صالح" });
                }

                // البحث برقم الحركة
                var movement = await _context.CashMovements
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.Id == searchId && !m.IsDeleted);

                if (movement != null)
                {
                    return Json(new
                    {
                        success = true,
                        movement = new
                        {
                            movement.Id,
                            movement.MovementType,
                            movement.Description,
                            movement.Amount,
                            movement.PersonName,
                            movement.MovementDate,
                            movement.UserName
                        }
                    });
                }

                return Json(new { success = false, message = "❌ لا توجد حركة بهذا الرقم" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetMovementAuditLogs(int movementId)
        {
            try
            {
                var logs = await _context.CashMovementAuditLogs
                    .Where(l => l.MovementId == movementId)
                    .OrderByDescending(l => l.ModifiedAt)
                    .Select(l => new
                    {
                        l.Id,
                        l.ChangesDescription,
                        l.ModifiedAt,
                        l.ModifiedByUserName,
                        l.OldDataJson,
                        l.NewDataJson
                    })
                    .ToListAsync();

                return Json(new { success = true, logs = logs });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetUsers()
        {
            var users = await _context.Users.Where(u => u.IsActive)
                .Select(u => u.Username)
                .Distinct()
                .ToListAsync();
            return Json(users);
        }
    }

    public class CashMovementViewModel
    {
        public string MovementType { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string? PersonName { get; set; }
    }

    public class CashMovementReportViewModel
    {
        public int Id { get; set; }
        public string MovementType { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string? PersonName { get; set; }
        public DateTime MovementDate { get; set; }
        public string UserName { get; set; } = string.Empty;
        public bool IsDeleted { get; set; }
        public DateTime? DeletedAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}