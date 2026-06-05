using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;
using MobileShopSystem.Services;
using MobileShopSystem.ViewModels;
using System.Text.Json;

namespace MobileShopSystem.Controllers
{
    public class SalesController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly NotificationService _notificationService;

        public SalesController(AppDbContext context, IHttpContextAccessor httpContextAccessor, NotificationService notificationService)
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

        private bool IsAdmin()
        {
            return _httpContextAccessor.HttpContext?.Session.GetString("IsAdmin") == "True";
        }

        // الحصول على الشيفت النشط الحالي
        private DailyClosing? GetCurrentActiveShift()
        {
            return _context.DailyClosings
                .FirstOrDefault(d => d.Status == "نشط" && !d.IsDeleted);
        }

        // ===== صفحة البيع الرئيسية =====
        public IActionResult Index()
        {
            ViewBag.Username = GetCurrentUsername();
            return View();
        }

        // ===== ✅ البحث عن جهاز صيانة في نقطة البيع (بـ DeviceCode) =====
        [HttpGet]
        public async Task<IActionResult> SearchRepairDeviceInPOS(string deviceCode)
        {
            try
            {
                if (string.IsNullOrEmpty(deviceCode))
                    return Json(new { success = false, message = "الرجاء إدخال كود الجهاز" });

                deviceCode = deviceCode.Trim();

                var device = await _context.RepairDevices
                    .AsNoTracking()
                    .Include(d => d.Technician)
                    .FirstOrDefaultAsync(d => d.DeviceCode == deviceCode && !d.IsDeleted);

                if (device == null)
                    return Json(new { success = false, message = "❌ لا يوجد جهاز بهذا الكود" });

                if (!device.FinalCost.HasValue || device.FinalCost.Value <= 0)
                {
                    return Json(new
                    {
                        success = false,
                        message = "⚠️ هذا الجهاز في الصيانة ولم يتم تحديد سعر نهائي له بعد"
                    });
                }

                if (device.Status == "تم التسليم")
                {
                    return Json(new
                    {
                        success = false,
                        message = "✅ هذا الجهاز تم تسليمه بالفعل للعميل"
                    });
                }

                decimal amountToPay = device.FinalCost.Value - device.AdvancePayment;
                if (amountToPay < 0) amountToPay = 0;

                string defect = string.IsNullOrEmpty(device.ReportedIssue) ? "بدون عيب محدد" :
                    (device.ReportedIssue.Length > 50 ? device.ReportedIssue.Substring(0, 50) + "..." : device.ReportedIssue);

                var result = new
                {
                    success = true,
                    message = "✅ تم العثور على الجهاز",
                    repairDeviceId = device.Id,
                    deviceCode = device.DeviceCode,
                    deviceName = $"{device.DeviceBrand} {device.DeviceModel}",
                    customerName = device.CustomerName,
                    customerPhone = device.CustomerPhone,
                    reportedIssue = defect,
                    status = device.Status ?? "مستلم",
                    finalCost = device.FinalCost.Value,
                    advancePayment = device.AdvancePayment,
                    amountToPay = amountToPay,
                    remainingAmount = device.RemainingAmount,
                    lastUpdate = device.UpdatedAt?.ToString("yyyy-MM-dd HH:mm") ?? device.ReceivedDate.ToString("yyyy-MM-dd HH:mm"),
                    technicianName = device.Technician?.Username ?? "غير معين"
                };

                return Json(result);
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        // ===== البحث عن منتج أو جهاز بالسيريال =====
        [HttpGet]
        public async Task<IActionResult> SearchItem(string serial)
        {
            if (string.IsNullOrEmpty(serial)) return Json(new { success = false, message = "الرجاء إدخال سيريال" });

            var product = await _context.Products.FirstOrDefaultAsync(p => p.SerialNumber == serial);
            if (product != null)
            {
                if (product.Quantity <= 0)
                {
                    return Json(new
                    {
                        success = false,
                        message = "هذا المنتج نفد من المخزون",
                        type = "منتج",
                        name = product.Name,
                        price = product.SalePrice,
                        productId = product.Id,
                        quantity = product.Quantity
                    });
                }
                return Json(new
                {
                    success = true,
                    type = "منتج",
                    name = product.Name,
                    price = product.SalePrice,
                    productId = product.Id,
                    quantity = product.Quantity,
                    warning = product.Quantity <= 3 ? $"تحذير: الكمية المتبقية {product.Quantity} فقط" : null
                });
            }

            var device = await _context.Devices.FirstOrDefaultAsync(d => d.Serial == serial);
            if (device != null)
            {
                return Json(new
                {
                    success = true,
                    type = "جهاز",
                    name = device.Name,
                    price = device.SalePrice,
                    deviceId = device.Id,
                    quantity = 1,
                    warning = (string?)null
                });
            }

            return Json(new { success = false, message = "لا يوجد منتج أو جهاز بهذا السيريال" });
        }

        // ===== إضافة عنصر إلى قائمة البيع المؤقتة =====
        [HttpPost]
        public IActionResult AddItem([FromBody] SaleItemViewModel item)
        {
            var session = _httpContextAccessor.HttpContext?.Session;
            if (session == null)
                return Json(new { success = false, message = "جلسة غير صالحة" });

            var itemsJson = session.GetString("CurrentSaleItems") ?? "[]";
            var items = JsonSerializer.Deserialize<List<SaleItemViewModel>>(itemsJson) ?? new List<SaleItemViewModel>();

            items.Add(new SaleItemViewModel
            {
                Id = items.Count + 1,
                ItemName = item.ItemName,
                ItemPrice = item.ItemPrice,
                SaleTypeName = item.SaleTypeName,
                ProductId = item.ProductId,
                DeviceId = item.DeviceId,
                IsRepairDevice = item.IsRepairDevice,
                RepairDeviceId = item.RepairDeviceId ?? item.DeviceId
            });

            session.SetString("CurrentSaleItems", JsonSerializer.Serialize(items));
            return Json(new { success = true, items = items });
        }

        // ===== حذف عنصر من قائمة البيع المؤقتة =====
        [HttpPost]
        public IActionResult RemoveItem([FromBody] RemoveItemViewModel model)
        {
            var session = _httpContextAccessor.HttpContext?.Session;
            if (session == null)
                return Json(new { success = false, message = "جلسة غير صالحة" });

            var itemsJson = session.GetString("CurrentSaleItems") ?? "[]";
            var items = JsonSerializer.Deserialize<List<SaleItemViewModel>>(itemsJson) ?? new List<SaleItemViewModel>();

            var itemToRemove = items.FirstOrDefault(i => i.Id == model.Id);
            if (itemToRemove != null)
            {
                items.Remove(itemToRemove);
                for (int i = 0; i < items.Count; i++)
                    items[i].Id = i + 1;
            }
            session.SetString("CurrentSaleItems", JsonSerializer.Serialize(items));
            return Json(new { success = true, items = items });
        }

        // ===== الحصول على قائمة البيع المؤقتة =====
        [HttpGet]
        public IActionResult GetCurrentItems()
        {
            var session = _httpContextAccessor.HttpContext?.Session;
            if (session == null)
                return Json(new { items = new List<SaleItemViewModel>() });

            var itemsJson = session.GetString("CurrentSaleItems") ?? "[]";
            var items = JsonSerializer.Deserialize<List<SaleItemViewModel>>(itemsJson) ?? new List<SaleItemViewModel>();
            return Json(new { items = items });
        }

        // ===== إتمام عملية البيع =====
        [HttpPost]
        public async Task<IActionResult> CompleteSale([FromBody] CompleteSaleViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var session = _httpContextAccessor.HttpContext?.Session;
                if (session == null)
                    return Json(new { success = false, message = "جلسة غير صالحة" });

                var itemsJson = session.GetString("CurrentSaleItems") ?? "[]";
                var items = JsonSerializer.Deserialize<List<SaleItemViewModel>>(itemsJson) ?? new List<SaleItemViewModel>();
                if (!items.Any()) return Json(new { success = false, message = "لا توجد عناصر للبيع" });

                decimal originalTotalAmount = items.Sum(i => i.ItemPrice);
                decimal discountAmount = model.DiscountAmount ?? 0;
                decimal totalAfterDiscount = originalTotalAmount - discountAmount;

                if (model.PaidAmount < totalAfterDiscount)
                    return Json(new { success = false, message = "المبلغ المدفوع أقل من المبلغ الكلي بعد الخصم" });

                decimal remainingAmount = model.PaidAmount - totalAfterDiscount;

                var productItems = items.Where(i => i.ProductId.HasValue && !i.IsRepairDevice).ToList();
                foreach (var item in productItems)
                {
                    var product = await _context.Products.FindAsync(item.ProductId);
                    if (product == null)
                        return Json(new { success = false, message = $"المنتج {item.ItemName} غير موجود" });
                    if (product.Quantity <= 0) return Json(new { success = false, message = $"المنتج {item.ItemName} نفد من المخزون" });
                }

                string saleNumber = "INV-" + DateTime.Now.ToString("yyyyMMddHHmmssfff");

                var sale = new Sale
                {
                    SaleNumber = saleNumber,
                    UserId = userId.Value,
                    TotalAmount = originalTotalAmount,
                    PaidAmount = model.PaidAmount,
                    RemainingAmount = remainingAmount,
                    SaleDate = DateTime.Now,
                    Notes = model.Notes,
                    DiscountCode = model.DiscountCode,
                    DiscountType = model.DiscountType,
                    DiscountValue = model.DiscountValue,
                    DiscountAmount = discountAmount,
                    TotalAfterDiscount = totalAfterDiscount,
                    PaymentMethod = model.PaymentMethod ?? "نقدي",
                    CustomPaymentMethod = model.CustomPaymentMethod
                };

                // ربط العملية بالشيفت النشط
                var activeShift = GetCurrentActiveShift();
                if (activeShift != null)
                {
                    sale.ShiftId = activeShift.Id;
                    sale.ShiftNumber = activeShift.ShiftNumber;
                }

                _context.Sales.Add(sale);
                await _context.SaveChangesAsync();

                // ===== إشعار عملية بيع جديدة =====
                await _notificationService.SendNewSaleNotification(sale.Id, sale.SaleNumber, sale.TotalAfterDiscount ?? sale.TotalAmount, GetCurrentUsername());

                var warnings = new List<string>();
                foreach (var item in items)
                {
                    var saleItem = new SaleItem
                    {
                        SaleId = sale.Id,
                        SaleTypeId = item.SaleTypeName == "رصيد" ? 1 : 2,
                        ItemName = item.ItemName,
                        ItemPrice = item.ItemPrice,
                        ProductId = item.ProductId,
                        DeviceId = item.DeviceId
                    };
                    _context.SaleItems.Add(saleItem);

                    if (item.ProductId.HasValue && !item.IsRepairDevice)
                    {
                        var product = await _context.Products.FindAsync(item.ProductId);
                        if (product != null)
                        {
                            product.Quantity -= 1;
                            if (product.Quantity <= 3 && product.Quantity > 0) warnings.Add($"تحذير: المنتج {product.Name} تبقت منه {product.Quantity} قطع فقط");
                            else if (product.Quantity == 0)
                                warnings.Add($"تنبيه: المنتج {product.Name} نفد من المخزون");
                        }
                    }

                    if (item.IsRepairDevice && item.RepairDeviceId.HasValue)
                    {
                        var repairDevice = await _context.RepairDevices.FindAsync(item.RepairDeviceId.Value);
                        if (repairDevice != null && repairDevice.Status != "تم التسليم")
                        {
                            repairDevice.Status = "تم التسليم";
                            repairDevice.DeliveredDate = DateTime.Now;
                            repairDevice.UpdatedAt = DateTime.Now;
                            repairDevice.UpdatedBy = userId;
                            repairDevice.SaleNumber = saleNumber;
                            repairDevice.SaleId = sale.Id;

                            var history = new RepairStatusHistory
                            {
                                DeviceId = repairDevice.Id,
                                OldStatus = repairDevice.Status,
                                NewStatus = "تم التسليم",
                                ChangedBy = userId.Value,
                                ChangedAt = DateTime.Now,
                                Notes = $"تم تسليم الجهاز عبر نقطة البيع. الفاتورة: {saleNumber}"
                            };
                            _context.RepairStatusHistories.Add(history);
                        }
                    }
                }
                await _context.SaveChangesAsync();

                var saleData = new
                {
                    saleNumber = sale.SaleNumber,
                    totalAmount = sale.TotalAmount,
                    paidAmount = sale.PaidAmount,
                    remainingAmount = sale.RemainingAmount,
                    discountAmount = discountAmount,
                    discountCode = model.DiscountCode,
                    paymentMethod = sale.PaymentMethod,
                    customPaymentMethod = sale.CustomPaymentMethod,
                    saleDate = sale.SaleDate,
                    userName = GetCurrentUsername(),
                    items = items.Select(i => new
                    {
                        itemName = i.ItemName,
                        itemPrice = i.ItemPrice,
                        saleTypeName = i.SaleTypeName
                    }).ToList()
                };

                session.Remove("CurrentSaleItems");

                return Json(new
                {
                    success = true,
                    message = "تمت عملية البيع بنجاح",
                    saleNumber = saleNumber,
                    sale = saleData,
                    warnings = warnings
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        // ===== باقي الدوال =====

        [HttpGet]
        public async Task<IActionResult> SearchSaleForReturn(string saleNumber)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });
            if (string.IsNullOrEmpty(saleNumber))
                return Json(new { success = false, message = "الرجاء إدخال رقم العملية" });
            var sale = await _context.Sales
                .Include(s => s.User)
                .Include(s => s.SaleItems).ThenInclude(si => si.SaleType)
                .FirstOrDefaultAsync(s => s.SaleNumber == saleNumber && !s.IsDeleted && !s.IsReturned);

            if (sale == null)
                return Json(new { success = false, message = "لا توجد عملية بهذا الرقم أو تم إرجاعها بالفعل" });

            var today = DateTime.Today;
            if (sale.SaleDate.Date != today)
            {
                return Json(new
                {
                    success = false,
                    message = $"❌ هذه العملية مؤرخة في {sale.SaleDate:yyyy/MM/dd} وليس اليوم",
                    saleDate = sale.SaleDate.ToString("yyyy/MM/dd"),
                    saleDateFull = sale.SaleDate.ToString("yyyy/MM/dd HH:mm"),
                    userName = sale.User?.Username ?? "غير معروف",
                    notToday = true
                });
            }

            if (sale.UserId != userId && !IsAdmin())
            {
                return Json(new
                {
                    success = false,
                    message = $"❌ لا يمكنك إرجاع هذه العملية لأنها تمت بواسطة المستخدم {sale.User?.Username ?? "غير معروف"}. يرجى الاتصال بالمشرف.",
                    userName = sale.User?.Username ?? "غير معروف",
                    notSameUser = true
                });
            }

            var saleData = new
            {
                sale.Id,
                sale.SaleNumber,
                sale.TotalAmount,
                sale.PaidAmount,
                sale.RemainingAmount,
                sale.TotalAfterDiscount,
                sale.DiscountAmount,
                sale.DiscountCode,
                sale.PaymentMethod,
                sale.CustomPaymentMethod,
                SaleDate = sale.SaleDate.ToString("yyyy/MM/dd HH:mm"),
                UserName = sale.User?.Username ?? "غير معروف",
                Items = sale.SaleItems.Select(i => new
                {
                    i.ItemName,
                    i.ItemPrice,
                    SaleTypeName = i.SaleType?.Name ?? "",
                    i.ProductId,
                    i.DeviceId
                }).ToList()
            };
            return Json(new { success = true, sale = saleData });
        }

        [HttpGet]
        public async Task<IActionResult> GetTodaySales(string? date)
        {
            var userId = GetCurrentUserId();
            if (userId == null)
                return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

            DateTime targetDate;
            if (!string.IsNullOrEmpty(date) && DateTime.TryParse(date, out DateTime parsedDate))
            {
                targetDate = parsedDate.Date;
            }
            else
            {
                targetDate = DateTime.Today;
            }

            var startDate = targetDate;
            var endDate = targetDate.AddDays(1);

            var sales = await _context.Sales
                .Include(s => s.User)
                .Include(s => s.SaleItems).ThenInclude(si => si.SaleType)
                .Where(s => s.UserId == userId &&
                            s.SaleDate >= startDate &&
                            s.SaleDate < endDate &&
                            !s.IsDeleted)
                .OrderByDescending(s => s.SaleDate)
                .Select(s => new
                {
                    Id = s.Id,
                    SaleNumber = s.SaleNumber,
                    UserName = s.User != null ? s.User.Username : "Unknown",
                    TotalAmount = s.TotalAmount,
                    PaidAmount = s.PaidAmount,
                    RemainingAmount = s.RemainingAmount,
                    TotalAfterDiscount = s.TotalAfterDiscount,
                    DiscountAmount = s.DiscountAmount ?? 0,
                    DiscountCode = s.DiscountCode,
                    PaymentMethod = s.PaymentMethod,
                    CustomPaymentMethod = s.CustomPaymentMethod,
                    SaleDate = s.SaleDate,
                    IsDeleted = s.IsDeleted,
                    IsModified = s.IsModified,
                    IsReturned = s.IsReturned,
                    ModifiedBy = s.ModifiedBy.HasValue ? _context.Users.Where(u => u.Id == s.ModifiedBy).Select(u => u.Username).FirstOrDefault() : null,
                    ModifiedAt = s.ModifiedAt,
                    Items = s.SaleItems.Select(i => new
                    {
                        Id = i.Id,
                        ItemName = i.ItemName,
                        ItemPrice = i.ItemPrice,
                        SaleTypeName = i.SaleType != null ? i.SaleType.Name : "",
                        ProductId = i.ProductId,
                        DeviceId = i.DeviceId
                    }).ToList()
                }).ToListAsync();

            return Json(new { success = true, sales = sales });
        }

        [HttpGet]
        public async Task<IActionResult> GetSaleForEdit(int id)
        {
            var userId = GetCurrentUserId();
            if (userId == null)
                return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

            var sale = await _context.Sales
                .Include(s => s.SaleItems).ThenInclude(si => si.SaleType)
                .FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId && !s.IsDeleted && !s.IsReturned);

            if (sale == null)
                return Json(new { success = false, message = "العملية غير موجودة" });

            int modificationCount = 0;
            if (!IsAdmin())
            {
                modificationCount = await _context.SaleModificationLogs
                    .CountAsync(l => l.SaleId == sale.Id && l.ModificationType == "تعديل");
            }

            var saleData = new
            {
                sale.Id,
                sale.SaleNumber,
                sale.TotalAmount,
                sale.PaidAmount,
                sale.RemainingAmount,
                sale.TotalAfterDiscount,
                sale.DiscountAmount,
                sale.DiscountCode,
                sale.PaymentMethod,
                sale.CustomPaymentMethod,
                sale.SaleDate,
                sale.Notes,
                sale.IsModified,
                modificationCount,
                Items = sale.SaleItems.Select(i => new SaleItemViewModel
                {
                    Id = i.Id,
                    ItemName = i.ItemName,
                    ItemPrice = i.ItemPrice,
                    SaleTypeName = i.SaleType != null ? i.SaleType.Name : "",
                    ProductId = i.ProductId,
                    DeviceId = i.DeviceId
                }).ToList()
            };
            return Json(new { success = true, sale = saleData, isAdmin = IsAdmin() });
        }

        [HttpPost]
        public IActionResult LoadItemsForEdit([FromBody] LoadItemsViewModel model)
        {
            var session = _httpContextAccessor.HttpContext?.Session;
            if (session == null)
                return Json(new { success = false, message = "جلسة غير صالحة" });

            for (int i = 0; i < model.Items.Count; i++)
                model.Items[i].Id = i + 1;

            session.SetString("CurrentSaleItems", JsonSerializer.Serialize(model.Items));
            return Json(new { success = true, items = model.Items });
        }

        [HttpPost]
        public async Task<IActionResult> EditSale([FromBody] EditSaleViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var sale = await _context.Sales
                    .Include(s => s.SaleItems).ThenInclude(si => si.SaleType)
                    .FirstOrDefaultAsync(s => s.Id == model.SaleId);

                if (sale == null)
                    return Json(new { success = false, message = "العملية غير موجودة" });
                if (sale.UserId != userId && !IsAdmin()) return Json(new { success = false, message = "لا يمكنك تعديل عملية لم تقم بها" });
                if (sale.IsReturned)
                    return Json(new { success = false, message = "لا يمكن تعديل عملية تم إرجاعها" });

                decimal oldTotal = sale.TotalAmount;
                decimal oldPaid = sale.PaidAmount;

                if (!IsAdmin())
                {
                    var previousModifications = await _context.SaleModificationLogs
                        .CountAsync(l => l.SaleId == sale.Id && l.ModificationType == "تعديل");
                    if (previousModifications >= 1)
                        return Json(new { success = false, message = "لا يمكن تعديل العملية أكثر من مرة يرجي الاتصال بالمشرف " });

                    var newTotal = model.Items.Sum(i => i.ItemPrice);
                    var oldItemsList = sale.SaleItems.Select(i => new { i.ItemName, i.ItemPrice }).OrderBy(x => x.ItemName).ToList();
                    var newItemsList = model.Items.Select(i => new { i.ItemName, i.ItemPrice }).OrderBy(x => x.ItemName).ToList();
                    var itemsChanged = !oldItemsList.SequenceEqual(newItemsList);
                    var totalsChanged = oldTotal != newTotal || oldPaid != model.PaidAmount;
                    if (!itemsChanged && !totalsChanged)
                        return Json(new { success = true, message = "لم يتم إجراء أي تغييرات", noChanges = true });
                }

                if (!sale.IsModified)
                {
                    sale.OriginalTotalAmount = sale.TotalAmount;
                    sale.OriginalPaidAmount = sale.PaidAmount;
                    sale.OriginalRemainingAmount = sale.RemainingAmount;
                }

                var oldItemsForLog = sale.SaleItems.Select(i => new SaleItemReportViewModel
                {
                    ItemName = i.ItemName,
                    ItemPrice = i.ItemPrice,
                    SaleTypeName = i.SaleType?.Name ?? ""
                }).ToList();

                var newItemsForLog = model.Items.Select(i => new SaleItemReportViewModel
                {
                    ItemName = i.ItemName,
                    ItemPrice = i.ItemPrice,
                    SaleTypeName = i.SaleTypeName
                }).ToList();

                _context.SaleItems.RemoveRange(sale.SaleItems);
                foreach (var item in model.Items)
                {
                    var saleItem = new SaleItem
                    {
                        SaleId = sale.Id,
                        SaleTypeId = item.SaleTypeName == "رصيد" ? 1 : 2,
                        ItemName = item.ItemName,
                        ItemPrice = item.ItemPrice,
                        ProductId = item.ProductId,
                        DeviceId = item.DeviceId
                    };
                    _context.SaleItems.Add(saleItem);
                }
                decimal totalAmount = model.Items.Sum(i => i.ItemPrice);
                sale.TotalAmount = totalAmount;
                sale.PaidAmount = model.PaidAmount;
                sale.RemainingAmount = model.PaidAmount - totalAmount;
                sale.IsModified = true;
                sale.ModifiedBy = userId;
                sale.ModifiedAt = DateTime.Now;
                sale.Notes = model.Notes;

                if (!string.IsNullOrEmpty(model.PaymentMethod))
                {
                    sale.PaymentMethod = model.PaymentMethod;
                    sale.CustomPaymentMethod = model.CustomPaymentMethod;
                }

                var log = new SaleModificationLog
                {
                    SaleId = sale.Id,
                    ModifiedBy = userId.Value,
                    ModificationType = "تعديل",
                    OldTotalAmount = sale.OriginalTotalAmount ?? totalAmount,
                    NewTotalAmount = totalAmount,
                    OldPaidAmount = sale.OriginalPaidAmount ?? sale.PaidAmount,
                    NewPaidAmount = model.PaidAmount,
                    OldItemsJson = JsonSerializer.Serialize(oldItemsForLog),
                    NewItemsJson = JsonSerializer.Serialize(newItemsForLog)
                };
                _context.SaleModificationLogs.Add(log);
                await _context.SaveChangesAsync();

                // ===== إشعار تعديل عملية بيع =====
                await _notificationService.SendSaleModifiedNotification(sale.Id, sale.SaleNumber, oldTotal, totalAmount, GetCurrentUsername());

                return Json(new { success = true, message = "تم تعديل العملية بنجاح" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpPost]
        public IActionResult ClearSession()
        {
            var session = _httpContextAccessor.HttpContext?.Session;
            if (session != null)
                session.Remove("CurrentSaleItems");
            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> ReturnSale([FromBody] ReturnSaleViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var sale = await _context.Sales
                    .Include(s => s.SaleItems)
                    .FirstOrDefaultAsync(s => s.Id == model.SaleId);

                if (sale == null)
                    return Json(new { success = false, message = "العملية غير موجودة" });
                if (sale.IsReturned)
                    return Json(new { success = false, message = "هذه العملية تم إرجاعها بالفعل" });

                var today = DateTime.Today;
                if (sale.SaleDate.Date != today && !IsAdmin())
                    return Json(new { success = false, message = "لا يمكن إرجاع عمليات من أيام سابقة، يرجى التواصل مع المشرف" });
                if (sale.UserId != userId && !IsAdmin())
                    return Json(new { success = false, message = "لا يمكنك إرجاع عملية لم تقم بها" });

                var productsRestored = new List<string>();
                foreach (var item in sale.SaleItems)
                {
                    if (item.ProductId.HasValue)
                    {
                        var product = await _context.Products.FindAsync(item.ProductId);
                        if (product != null)
                        {
                            product.Quantity += 1;
                            productsRestored.Add($"{product.Name} (الكمية الجديدة: {product.Quantity})");
                        }
                    }

                    if (item.DeviceId.HasValue)
                    {
                        var repairDevice = await _context.RepairDevices.FindAsync(item.DeviceId.Value);
                        if (repairDevice != null)
                        {
                            repairDevice.Status = "تم الاصلاح";
                            repairDevice.DeliveredDate = null;
                            repairDevice.UpdatedAt = DateTime.Now;
                            repairDevice.UpdatedBy = userId;
                            repairDevice.SaleNumber = null;
                            repairDevice.SaleId = null;
                            productsRestored.Add($"جهاز الصيانة {repairDevice.DeviceCode} تم إرجاعه");
                        }
                    }
                }

                string returnNumber = "RET-" + DateTime.Now.ToString("yyyyMMddHHmmssfff");
                var saleReturn = new SaleReturn
                {
                    SaleId = sale.Id,
                    ReturnNumber = returnNumber,
                    ReturnDate = DateTime.Now,
                    ReturnedBy = userId.Value,
                    Reason = model.Reason,
                    OriginalTotalAmount = sale.TotalAmount,
                    OriginalPaidAmount = sale.PaidAmount,
                    OriginalRemainingAmount = sale.RemainingAmount
                };
                _context.SaleReturns.Add(saleReturn);

                sale.IsReturned = true;
                sale.ReturnedAt = DateTime.Now;
                sale.ReturnedBy = userId;

                var log = new SaleModificationLog
                {
                    SaleId = sale.Id,
                    ModifiedBy = userId.Value,
                    ModificationType = "مرتجع",
                    OldTotalAmount = sale.TotalAmount,
                    NewTotalAmount = 0,
                    OldPaidAmount = sale.PaidAmount,
                    NewPaidAmount = 0
                };
                _context.SaleModificationLogs.Add(log);
                await _context.SaveChangesAsync();

                // ===== إشعار إرجاع عملية بيع =====
                await _notificationService.SendSaleReturnedNotification(sale.Id, sale.SaleNumber, GetCurrentUsername());

                var message = "✅ تم إرجاع العملية بنجاح";
                if (productsRestored.Any())
                    message += " وتم إعادة الكميات التالية: " + string.Join("، ", productsRestored);
                return Json(new { success = true, message = message, returnNumber = returnNumber });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> SoftDeleteSale([FromBody] DeleteSaleViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var sale = await _context.Sales
                    .Include(s => s.SaleItems).FirstOrDefaultAsync(s => s.Id == model.Id);

                if (sale == null)
                    return Json(new { success = false, message = "العملية غير موجودة" });
                if (sale.UserId != userId && !IsAdmin())
                    return Json(new { success = false, message = "لا يمكنك حذف عملية لم تقم بها" });
                if (sale.IsReturned)
                    return Json(new { success = false, message = "لا يمكن حذف عملية تم إرجاعها" });

                var productRestored = new List<string>();
                foreach (var item in sale.SaleItems)
                {
                    if (item.ProductId.HasValue)
                    {
                        var product = await _context.Products.FindAsync(item.ProductId);
                        if (product != null)
                        {
                            product.Quantity += 1;
                            productRestored.Add($"{product.Name} (الكمية الجديدة: {product.Quantity})");
                        }
                    }
                }

                var oldData = JsonSerializer.Serialize(new
                {
                    sale.Id,
                    sale.SaleNumber,
                    sale.TotalAmount,
                    sale.PaidAmount,
                    sale.RemainingAmount,
                    sale.DiscountCode,
                    sale.DiscountAmount,
                    sale.PaymentMethod,
                    sale.CustomPaymentMethod,
                    Items = sale.SaleItems.Select(i => new
                    {
                        i.ItemName,
                        i.ItemPrice,
                        SaleTypeName = i.SaleType?.Name ?? "",
                        i.ProductId,
                        i.DeviceId
                    }).ToList()
                });
                sale.IsDeleted = true;
                sale.DeletedBy = userId;
                sale.DeletedAt = DateTime.Now;

                var log = new SaleModificationLog
                {
                    SaleId = sale.Id,
                    ModifiedBy = userId.Value,
                    ModificationType = "حذف",
                    OldData = oldData
                };
                _context.SaleModificationLogs.Add(log);
                await _context.SaveChangesAsync();

                // ===== إشعار حذف عملية بيع =====
                await _notificationService.SendSaleDeletedNotification(sale.Id, sale.SaleNumber, GetCurrentUsername());

                var message = "تم حذف العملية بنجاح";
                if (productRestored.Any())
                    message += " وتم إعادة الكميات التالية: " + string.Join("، ", productRestored);
                return Json(new { success = true, message = message });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> DailyReports(DateTime? fromDate, DateTime? toDate, string? searchSaleNumber, string? userName)
        {
            if (!IsAdmin())
                return RedirectToAction("Login", "Account");

            if (!fromDate.HasValue) fromDate = DateTime.Today;
            if (!toDate.HasValue) toDate = DateTime.Today.AddDays(1).AddSeconds(-1);

            ViewBag.FromDate = fromDate.Value;
            ViewBag.ToDate = toDate.Value;
            ViewBag.SearchSaleNumber = searchSaleNumber;
            ViewBag.SelectedUser = userName;

            var query = _context.Sales
                .Include(s => s.User)
                .Include(s => s.SaleItems).ThenInclude(si => si.SaleType)
                .Where(s => s.SaleDate >= fromDate.Value && s.SaleDate <= toDate.Value);
            if (!string.IsNullOrEmpty(searchSaleNumber))
                query = query.Where(s => s.SaleNumber.Contains(searchSaleNumber));

            if (!string.IsNullOrEmpty(userName))
                query = query.Where(s => s.User != null && s.User.Username == userName);
            var sales = await query.OrderByDescending(s => s.SaleDate).ToListAsync();

            var cashMovements = await _context.CashMovements
                .Where(m => !m.IsDeleted && m.MovementDate.Date >= fromDate.Value.Date && m.MovementDate.Date <= toDate.Value.Date)
                .ToListAsync();

            var totalCashIn = cashMovements.Where(m => m.MovementType == "In").Sum(m => m.Amount);
            var totalCashOut = cashMovements.Where(m => m.MovementType == "Out").Sum(m => m.Amount);
            var netCashMovement = totalCashIn - totalCashOut;

            ViewBag.TotalCashIn = totalCashIn;
            ViewBag.TotalCashOut = totalCashOut;
            ViewBag.NetCashMovement = netCashMovement;

            var result = new List<SaleReportViewModel>();

            foreach (var sale in sales)
            {
                var modifications = await _context.SaleModificationLogs
                    .Where(l => l.SaleId == sale.Id)
                    .OrderByDescending(l => l.ModifiedAt)
                    .Select(l => new ModificationReportViewModel
                    {
                        ModifiedBy = _context.Users.Where(u => u.Id == l.ModifiedBy).Select(u => u.Username).FirstOrDefault() ?? "Unknown",
                        ModifiedAt = l.ModifiedAt,
                        ModificationType = l.ModificationType,
                        OldAmount = l.OldTotalAmount,
                        NewAmount = l.NewTotalAmount,
                        OldItems = new List<SaleItemReportViewModel>(),
                        NewItems = new List<SaleItemReportViewModel>()
                    }).ToListAsync();

                foreach (var mod in modifications)
                {
                    var logEntry = await _context.SaleModificationLogs
                        .FirstOrDefaultAsync(l => l.ModifiedAt == mod.ModifiedAt && l.SaleId == sale.Id);
                    if (logEntry != null)
                    {
                        if (!string.IsNullOrEmpty(logEntry.OldItemsJson))
                            mod.OldItems = JsonSerializer.Deserialize<List<SaleItemReportViewModel>>(logEntry.OldItemsJson) ?? new List<SaleItemReportViewModel>();
                        if (!string.IsNullOrEmpty(logEntry.NewItemsJson))
                            mod.NewItems = JsonSerializer.Deserialize<List<SaleItemReportViewModel>>(logEntry.NewItemsJson) ?? new List<SaleItemReportViewModel>();
                    }
                }

                var reportItem = new SaleReportViewModel
                {
                    Id = sale.Id,
                    SaleNumber = sale.SaleNumber,
                    UserName = sale.User != null ? sale.User.Username : "Unknown",
                    TotalAmount = sale.TotalAmount,
                    PaidAmount = sale.PaidAmount,
                    RemainingAmount = sale.RemainingAmount,
                    SaleDate = sale.SaleDate,
                    IsDeleted = sale.IsDeleted,
                    IsModified = sale.IsModified,
                    IsReturned = sale.IsReturned,
                    ReturnedAt = sale.ReturnedAt,
                    MachinesTotal = sale.SaleItems.Where(i => i.SaleTypeId == 1).Sum(i => i.ItemPrice),
                    OriginalTotalAmount = sale.OriginalTotalAmount ?? sale.TotalAmount,
                    OriginalPaidAmount = sale.OriginalPaidAmount ?? sale.PaidAmount,
                    OriginalRemainingAmount = sale.OriginalRemainingAmount ?? sale.RemainingAmount,
                    DiscountCode = sale.DiscountCode,
                    DiscountAmount = sale.DiscountAmount,
                    PaymentMethod = sale.PaymentMethod,
                    CustomPaymentMethod = sale.CustomPaymentMethod,
                    Items = sale.SaleItems.Select(i => new SaleItemReportViewModel
                    {
                        ItemName = i.ItemName,
                        ItemPrice = i.ItemPrice,
                        SaleTypeName = i.SaleType != null ? i.SaleType.Name : ""
                    }).ToList(),
                    Modifications = modifications
                };
                result.Add(reportItem);
            }
            return View(result);
        }

        [HttpGet]
        public async Task<IActionResult> SearchSaleByNumber(string saleNumber)
        {
            try
            {
                if (string.IsNullOrEmpty(saleNumber))
                    return Json(new { success = false, message = "الرجاء إدخال رقم العملية" });

                var sale = await _context.Sales
                    .Include(s => s.User)
                    .Include(s => s.SaleItems).ThenInclude(si => si.SaleType)
                    .FirstOrDefaultAsync(s => s.SaleNumber.Contains(saleNumber));
                if (sale == null)
                    return Json(new { success = false, message = "لم يتم العثور على العملية" });

                var saleData = new
                {
                    id = sale.Id,
                    saleNumber = sale.SaleNumber,
                    totalAmount = sale.TotalAmount,
                    paidAmount = sale.PaidAmount,
                    remainingAmount = sale.RemainingAmount,
                    totalAfterDiscount = sale.TotalAfterDiscount,
                    discountAmount = sale.DiscountAmount,
                    discountCode = sale.DiscountCode,
                    paymentMethod = sale.PaymentMethod,
                    customPaymentMethod = sale.CustomPaymentMethod,
                    saleDate = sale.SaleDate,
                    userName = sale.User?.Username ?? "Unknown",
                    isReturned = sale.IsReturned,
                    isDeleted = sale.IsDeleted,
                    isModified = sale.IsModified,
                    items = sale.SaleItems.Select(i => new
                    {
                        itemName = i.ItemName,
                        itemPrice = i.ItemPrice,
                        saleTypeName = i.SaleType?.Name ?? ""
                    }).ToList()
                };
                return Json(new { success = true, sale = saleData });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> RestoreSale([FromBody] RestoreSaleViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var sale = await _context.Sales
                    .Include(s => s.SaleItems)
                    .FirstOrDefaultAsync(s => s.Id == model.Id);

                if (sale == null) return Json(new { success = false, message = "العملية غير موجودة" });
                if (sale.UserId != userId && !IsAdmin())
                    return Json(new { success = false, message = "لا يمكنك استعادة عملية لم تقم بها" });
                if (sale.IsReturned) return Json(new { success = false, message = "لا يمكن استعادة عملية تم إرجاعها" });

                var insufficientProducts = new List<string>();
                foreach (var item in sale.SaleItems)
                {
                    if (item.ProductId.HasValue)
                    {
                        var product = await _context.Products.FindAsync(item.ProductId);
                        if (product == null)
                            insufficientProducts.Add($"{item.ItemName} (المنتج غير موجود)");
                        else if (product.Quantity <= 0)
                            insufficientProducts.Add($"{product.Name} (الكمية المتاحة: {product.Quantity})");
                    }
                }
                if (insufficientProducts.Any())
                {
                    return Json(new
                    {
                        success = false,
                        message = "لا يمكن استعادة العملية بسبب نقص الكميات التالية: " + string.Join("، ", insufficientProducts)
                    });
                }

                var productsDeducted = new List<string>();
                foreach (var item in sale.SaleItems)
                {
                    if (item.ProductId.HasValue)
                    {
                        var product = await _context.Products.FindAsync(item.ProductId);
                        if (product != null)
                        {
                            product.Quantity -= 1;
                            productsDeducted.Add($"{product.Name} (الكمية الجديدة: {product.Quantity})");
                        }
                    }
                }

                sale.IsDeleted = false;
                sale.DeletedBy = null;
                sale.DeletedAt = null;
                await _context.SaveChangesAsync();

                var message = "تم استعادة العملية بنجاح";
                if (productsDeducted.Any())
                    message += " وتم خصم الكميات التالية: " + string.Join("، ", productsDeducted);
                return Json(new { success = true, message = message });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var sale = await _context.Sales
                .Include(s => s.User)
                .Include(s => s.SaleItems).ThenInclude(si => si.SaleType)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (sale == null)
                return NotFound();

            string modifiedByName = null;
            if (sale.ModifiedBy.HasValue)
            {
                modifiedByName = await _context.Users
                    .Where(u => u.Id == sale.ModifiedBy)
                    .Select(u => u.Username)
                    .FirstOrDefaultAsync();
            }

            var modifications = await _context.SaleModificationLogs.Where(l => l.SaleId == sale.Id)
                .OrderByDescending(l => l.ModifiedAt)
                .Select(l => new ModificationReportViewModel
                {
                    ModifiedBy = _context.Users.Where(u => u.Id == l.ModifiedBy).Select(u => u.Username).FirstOrDefault() ?? "Unknown",
                    ModifiedAt = l.ModifiedAt,
                    ModificationType = l.ModificationType,
                    OldAmount = l.OldTotalAmount,
                    NewAmount = l.NewTotalAmount,
                    OldItems = new List<SaleItemReportViewModel>(),
                    NewItems = new List<SaleItemReportViewModel>()
                }).ToListAsync();

            foreach (var mod in modifications)
            {
                var logEntry = await _context.SaleModificationLogs
                    .FirstOrDefaultAsync(l => l.ModifiedAt == mod.ModifiedAt && l.SaleId == sale.Id);
                if (logEntry != null)
                {
                    if (!string.IsNullOrEmpty(logEntry.OldItemsJson))
                        mod.OldItems = JsonSerializer.Deserialize<List<SaleItemReportViewModel>>(logEntry.OldItemsJson);
                    if (!string.IsNullOrEmpty(logEntry.NewItemsJson))
                        mod.NewItems = JsonSerializer.Deserialize<List<SaleItemReportViewModel>>(logEntry.NewItemsJson);
                }
            }
            var viewModel = new SaleDetailsViewModel
            {
                Id = sale.Id,
                SaleNumber = sale.SaleNumber,
                UserName = sale.User != null ? sale.User.Username : "Unknown",
                TotalAmount = sale.TotalAmount,
                PaidAmount = sale.PaidAmount,
                RemainingAmount = sale.RemainingAmount,
                SaleDate = sale.SaleDate,
                IsDeleted = sale.IsDeleted,
                IsModified = sale.IsModified,
                IsReturned = sale.IsReturned,
                ReturnedAt = sale.ReturnedAt,
                ModifiedBy = modifiedByName,
                ModifiedAt = sale.ModifiedAt,
                Notes = sale.Notes,
                OriginalTotalAmount = sale.OriginalTotalAmount ?? sale.TotalAmount,
                OriginalPaidAmount = sale.OriginalPaidAmount ?? sale.PaidAmount,
                OriginalRemainingAmount = sale.OriginalRemainingAmount ?? sale.RemainingAmount,
                DiscountCode = sale.DiscountCode,
                DiscountAmount = sale.DiscountAmount,
                PaymentMethod = sale.PaymentMethod,
                CustomPaymentMethod = sale.CustomPaymentMethod,
                Items = sale.SaleItems.Select(i => new SaleItemDetailsViewModel
                {
                    ItemName = i.ItemName,
                    ItemPrice = i.ItemPrice,
                    SaleTypeName = i.SaleType != null ? i.SaleType.Name : ""
                }).ToList(),
                Modifications = modifications
            };
            var lastModification = await _context.SaleModificationLogs
                .Where(l => l.SaleId == sale.Id && l.ModificationType == "تعديل")
                .OrderByDescending(l => l.ModifiedAt)
                .FirstOrDefaultAsync();

            if (lastModification != null && lastModification.OldItemsJson != null)
            {
                var originalItems = JsonSerializer.Deserialize<List<SaleItemReportViewModel>>(lastModification.OldItemsJson);
                if (originalItems != null)
                {
                    viewModel.OriginalItems = originalItems.Select(i => new SaleItemDetailsViewModel
                    {
                        ItemName = i.ItemName,
                        ItemPrice = i.ItemPrice,
                        SaleTypeName = i.SaleTypeName
                    }).ToList();
                }
            }
            return View(viewModel);
        }

        [HttpPost]
        public async Task<IActionResult> AddCashMovement([FromBody] CashMovementViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                if (string.IsNullOrWhiteSpace(model.Description) || model.Amount <= 0)
                    return Json(new { success = false, message = "الرجاء إدخال الوصف والمبلغ بشكل صحيح" });

                var movement = new CashMovement
                {
                    MovementType = model.MovementType,
                    Description = model.Description.Trim(),
                    Amount = model.Amount,
                    PersonName = string.IsNullOrWhiteSpace(model.PersonName) ? null : model.PersonName.Trim(),
                    MovementDate = DateTime.Now,
                    UserId = userId.Value,
                    UserName = GetCurrentUsername(),
                    IsDeleted = false,
                    CreatedAt = DateTime.Now
                };

                var activeShift = GetCurrentActiveShift();
                if (activeShift != null)
                {
                    movement.ShiftId = activeShift.Id;
                    movement.ShiftNumber = activeShift.ShiftNumber;
                }

                _context.CashMovements.Add(movement);
                await _context.SaveChangesAsync();

                var message = model.MovementType == "In"
                    ? "✅ تم تسجيل حركة دخول بنجاح"
                    : "✅ تم تسجيل حركة خروج بنجاح";

                // ===== إشعار حركة نقدية جديدة =====
                await _notificationService.SendCashMovementAddedNotification(movement.Id, movement.MovementType, movement.Amount, movement.Description, movement.UserName);

                return Json(new
                {
                    success = true,
                    message = message,
                    id = movement.Id,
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
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> DeleteCashMovement(int id)
        {
            try
            {
                var userId = GetCurrentUserId();
                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                var movement = await _context.CashMovements.FindAsync(id);
                if (movement == null)
                    return Json(new { success = false, message = "الحركة غير موجودة" });

                movement.IsDeleted = true;
                await _context.SaveChangesAsync();

                // ===== إشعار حذف حركة نقدية =====
                await _notificationService.SendCashMovementDeletedNotification(id, GetCurrentUsername());

                return Json(new { success = true, message = "تم حذف الحركة بنجاح" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "حدث خطأ: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetCashMovements(DateTime? fromDate, DateTime? toDate, string? userName)
        {
            try
            {
                var query = _context.CashMovements
                    .Where(m => !m.IsDeleted)
                    .AsQueryable();

                if (fromDate.HasValue) query = query.Where(m => m.MovementDate.Date >= fromDate.Value.Date);
                if (toDate.HasValue) query = query.Where(m => m.MovementDate.Date <= toDate.Value.Date.AddDays(1).AddTicks(-1));
                if (!string.IsNullOrEmpty(userName)) query = query.Where(m => m.UserName == userName);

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
                        UserName = m.UserName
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
        public async Task<IActionResult> GetUsersForFilter()
        {
            var users = await _context.Users
                .Where(u => u.IsActive)
                .Select(u => u.Username)
                .Distinct()
                .ToListAsync();
            return Json(users);
        }
    }
}