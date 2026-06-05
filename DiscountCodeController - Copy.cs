using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;
using MobileShopSystem.Services;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace MobileShopSystem.Controllers
{
    public class DiscountCodeController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly NotificationService _notificationService;

        public DiscountCodeController(AppDbContext context, IHttpContextAccessor httpContextAccessor, NotificationService notificationService)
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

        // عرض الصفحة الرئيسية
        public IActionResult Index()
        {
            return View();
        }

        // الحصول على جميع الأكواد
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            try
            {
                var codes = await _context.DiscountCodes
                    .OrderByDescending(c => c.CreatedAt)
                    .Select(c => new DiscountCodeViewModel
                    {
                        Id = c.Id,
                        Code = c.Code,
                        DiscountValue = c.DiscountValue,
                        DiscountType = c.DiscountType,
                        Reason = c.Reason,
                        StartDate = c.StartDate,
                        EndDate = c.EndDate,
                        MinimumOrderAmount = c.MinimumOrderAmount,
                        MaxDiscountAmount = c.MaxDiscountAmount,
                        MaxUsage = c.MaxUsage,
                        UsageCount = c.UsageCount,
                        IsActive = c.IsActive,
                        IsOneTimeUse = c.IsOneTimeUse,
                        Notes = c.Notes,
                        CreatedAt = c.CreatedAt,
                        LastUsedAt = c.LastUsedAt,
                        UsedBy = c.UsedBy,
                        InvoiceId = c.InvoiceId
                    })
                    .ToListAsync();
                return Json(new { success = true, codes = codes });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // إنشاء كود جديد
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateDiscountCodeViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                string code = model.Code;
                if (string.IsNullOrEmpty(code))
                {
                    code = GenerateRandomCode();
                }

                if (await _context.DiscountCodes.AnyAsync(c => c.Code == code))
                {
                    return Json(new { success = false, message = "كود الخصم موجود بالفعل" });
                }

                var discountCode = new DiscountCode
                {
                    Code = code,
                    DiscountValue = model.DiscountValue,
                    DiscountType = model.DiscountType,
                    Reason = model.Reason,
                    StartDate = model.StartDate,
                    EndDate = model.EndDate,
                    MinimumOrderAmount = model.MinimumOrderAmount,
                    MaxDiscountAmount = model.MaxDiscountAmount,
                    MaxUsage = model.MaxUsage,
                    IsOneTimeUse = model.IsOneTimeUse ?? true,
                    Notes = model.Notes,
                    IsActive = true,
                    UsageCount = 0,
                    CreatedAt = DateTime.Now,
                    CreatedBy = userId.Value
                };

                _context.DiscountCodes.Add(discountCode);
                await _context.SaveChangesAsync();

                // إشعار إضافة كود خصم جديد
                var discountText = model.DiscountType == "percentage" ? $"{model.DiscountValue}%" : $"{model.DiscountValue:N0} ج.م";
                await _notificationService.SendNewDiscountCodeNotification(code, model.DiscountValue, model.DiscountType, GetCurrentUsername());

                return Json(new
                {
                    success = true,
                    message = "تم إنشاء الكود بنجاح",
                    id = discountCode.Id,
                    code = discountCode.Code
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // تحديث كود
        [HttpPost]
        public async Task<IActionResult> Update([FromBody] UpdateDiscountCodeViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var existing = await _context.DiscountCodes.FindAsync(model.Id);
                if (existing == null)
                {
                    return Json(new { success = false, message = "الكود غير موجود" });
                }

                if (await _context.DiscountCodes.AnyAsync(c => c.Code == model.Code && c.Id != model.Id))
                {
                    return Json(new { success = false, message = "كود الخصم موجود بالفعل" });
                }

                existing.Code = model.Code;
                existing.DiscountValue = model.DiscountValue;
                existing.DiscountType = model.DiscountType;
                existing.Reason = model.Reason;
                existing.StartDate = model.StartDate;
                existing.EndDate = model.EndDate;
                existing.MinimumOrderAmount = model.MinimumOrderAmount;
                existing.MaxDiscountAmount = model.MaxDiscountAmount;
                existing.MaxUsage = model.MaxUsage;
                existing.IsOneTimeUse = model.IsOneTimeUse;
                existing.Notes = model.Notes;
                existing.UpdatedAt = DateTime.Now;
                existing.UpdatedBy = userId.Value;

                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "تم تحديث الكود بنجاح" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // تبديل حالة الكود
        [HttpPost]
        public async Task<IActionResult> ToggleStatus(int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var code = await _context.DiscountCodes.FindAsync(id);
                if (code == null)
                {
                    return Json(new { success = false, message = "الكود غير موجود" });
                }

                code.IsActive = !code.IsActive;
                code.UpdatedAt = DateTime.Now;
                code.UpdatedBy = userId.Value;

                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "تم تغيير حالة الكود بنجاح" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // حذف كود
        [HttpDelete]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var code = await _context.DiscountCodes.FindAsync(id);
                if (code == null)
                {
                    return Json(new { success = false, message = "الكود غير موجود" });
                }

                _context.DiscountCodes.Remove(code);
                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "تم حذف الكود بنجاح" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // التحقق من صحة الكود للاستخدام في عملية البيع
        [HttpGet]
        public async Task<IActionResult> ValidateCode(string code, decimal orderAmount = 0)
        {
            try
            {
                if (string.IsNullOrEmpty(code))
                    return Json(new { success = false, valid = false, message = "الرجاء إدخال الكود" });

                var discountCode = await _context.DiscountCodes
                    .FirstOrDefaultAsync(c => c.Code == code && c.IsActive);

                if (discountCode == null)
                {
                    return Json(new { success = false, valid = false, message = "الكود غير صالح" });
                }

                var now = DateTime.Now;
                if (discountCode.StartDate > now)
                {
                    return Json(new { success = false, valid = false, message = $"لم يبدأ صلاحية الكود بعد. يبدأ في {discountCode.StartDate:yyyy/MM/dd}" });
                }

                if (discountCode.EndDate < now)
                {
                    return Json(new { success = false, valid = false, message = $"انتهت صلاحية الكود في {discountCode.EndDate:yyyy/MM/dd}" });
                }

                if (discountCode.MaxUsage.HasValue && discountCode.UsageCount >= discountCode.MaxUsage.Value)
                {
                    return Json(new { success = false, valid = false, message = "تم استخدام هذا الكود بالكامل" });
                }

                if (discountCode.IsUsed)
                {
                    return Json(new { success = false, valid = false, message = "تم استخدام هذا الكود بالفعل" });
                }

                if (orderAmount <= 0)
                {
                    return Json(new { success = false, valid = false, message = "لا توجد عناصر للبيع" });
                }

                if (discountCode.MinimumOrderAmount.HasValue && orderAmount < discountCode.MinimumOrderAmount.Value)
                {
                    return Json(new
                    {
                        success = false,
                        valid = false,
                        message = $"الحد الأدنى للطلب هو {discountCode.MinimumOrderAmount.Value:N0} جنيه",
                        minAmount = discountCode.MinimumOrderAmount.Value
                    });
                }

                decimal discountAmount = 0;
                string discountType = discountCode.DiscountType;
                decimal discountValue = discountCode.DiscountValue;

                if (discountCode.DiscountType == "percentage")
                {
                    discountAmount = orderAmount * discountCode.DiscountValue / 100;
                    if (discountCode.MaxDiscountAmount.HasValue && discountAmount > discountCode.MaxDiscountAmount.Value)
                    {
                        discountAmount = discountCode.MaxDiscountAmount.Value;
                        discountType = "fixed";
                        discountValue = discountCode.MaxDiscountAmount.Value;
                    }
                }
                else // fixed
                {
                    discountAmount = discountCode.DiscountValue;
                    if (discountAmount > orderAmount)
                    {
                        discountAmount = orderAmount;
                    }
                }

                return Json(new
                {
                    success = true,
                    valid = true,
                    discountAmount = discountAmount,
                    discountType = discountType,
                    discountValue = discountValue,
                    discountCodeId = discountCode.Id,
                    code = discountCode.Code,
                    message = $"تم تطبيق الخصم بنجاح: {(discountCode.DiscountType == "percentage" ? discountCode.DiscountValue + "%" : discountCode.DiscountValue + " ج.م")}",
                    originalAmount = orderAmount,
                    newAmount = orderAmount - discountAmount
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, valid = false, message = ex.Message });
            }
        }

        // استخدام الكود (تسجيل الاستخدام بعد عملية البيع)
        [HttpPost]
        public async Task<IActionResult> UseCode([FromBody] UseCodeRequest request)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var discountCode = await _context.DiscountCodes
                    .FirstOrDefaultAsync(c => c.Code == request.Code && c.IsActive);

                if (discountCode == null)
                {
                    return Json(new { success = false, message = "الكود غير صالح" });
                }

                var now = DateTime.Now;
                if (discountCode.StartDate > now || discountCode.EndDate < now)
                {
                    return Json(new { success = false, message = "انتهت صلاحية الكود" });
                }

                if (discountCode.MaxUsage.HasValue && discountCode.UsageCount >= discountCode.MaxUsage.Value)
                {
                    return Json(new { success = false, message = "تم استخدام هذا الكود بالكامل" });
                }

                if (discountCode.IsUsed)
                {
                    return Json(new { success = false, message = "تم استخدام هذا الكود بالفعل" });
                }

                discountCode.UsageCount++;
                discountCode.LastUsedAt = now;
                discountCode.UsedBy = userId.Value;
                discountCode.InvoiceId = request.InvoiceId;
                discountCode.UpdatedAt = now;
                discountCode.UpdatedBy = userId.Value;
                discountCode.IsUsed = true;
                discountCode.UsedAt = now;
                discountCode.SaleNumber = request.SaleNumber;

                await _context.SaveChangesAsync();

                // إشعار استخدام كود خصم
                await _notificationService.SendDiscountCodeUsedNotification(request.Code, GetCurrentUsername(), request.SaleNumber);

                return Json(new { success = true, message = "تم استخدام الكود بنجاح" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // إنشاء كود عشوائي
        private string GenerateRandomCode()
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ0123456789";
            var random = new Random();
            string code;
            do
            {
                code = new string(Enumerable.Repeat(chars, 8)
                    .Select(s => s[random.Next(s.Length)]).ToArray());
            } while (_context.DiscountCodes.Any(c => c.Code == code));
            return code;
        }
    }

    // ========== ViewModels ==========
    public class DiscountCodeViewModel
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public decimal DiscountValue { get; set; }
        public string DiscountType { get; set; }
        public string? Reason { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal? MinimumOrderAmount { get; set; }
        public decimal? MaxDiscountAmount { get; set; }
        public int? MaxUsage { get; set; }
        public int UsageCount { get; set; }
        public bool IsActive { get; set; }
        public bool IsOneTimeUse { get; set; }
        public string? Notes { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? LastUsedAt { get; set; }
        public int? UsedBy { get; set; }
        public int? InvoiceId { get; set; }
    }

    public class CreateDiscountCodeViewModel
    {
        public string Code { get; set; }
        public decimal DiscountValue { get; set; }
        public string DiscountType { get; set; }
        public string? Reason { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal? MinimumOrderAmount { get; set; }
        public decimal? MaxDiscountAmount { get; set; }
        public int? MaxUsage { get; set; }
        public bool? IsOneTimeUse { get; set; }
        public string? Notes { get; set; }
    }

    public class UpdateDiscountCodeViewModel
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public decimal DiscountValue { get; set; }
        public string DiscountType { get; set; }
        public string? Reason { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal? MinimumOrderAmount { get; set; }
        public decimal? MaxDiscountAmount { get; set; }
        public int? MaxUsage { get; set; }
        public bool IsOneTimeUse { get; set; }
        public string? Notes { get; set; }
    }

    // نموذج لطلب استخدام الكود
    public class UseCodeRequest
    {
        public string Code { get; set; }
        public int InvoiceId { get; set; }
        public string SaleNumber { get; set; }
    }
}