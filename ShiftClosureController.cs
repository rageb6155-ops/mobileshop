using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;
using MobileShopSystem.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace MobileShopSystem.Controllers
{
    public class ShiftClosureController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly NotificationService _notificationService;

        public ShiftClosureController(AppDbContext context, IHttpContextAccessor httpContextAccessor, NotificationService notificationService)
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

        private DailyClosing? GetActiveShift()
        {
            return _context.DailyClosings
                .Include(d => d.Machines)
                .FirstOrDefault(d => d.Status == "نشط" && !d.IsDeleted);
        }

        public IActionResult Index()
        {
            var username = GetCurrentUsername(); if (string.IsNullOrEmpty(username))
                return RedirectToAction("Login", "Account");

            var activeShift = GetActiveShift();
            ViewBag.ActiveShift = activeShift;
            ViewBag.HasActiveShift = activeShift != null;
            ViewBag.Username = username;
            ViewBag.IsAdmin = IsAdmin();

            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetShiftData(DateTime? date, int? shiftId)
        {
            try
            {
                var username = GetCurrentUsername();
                if (string.IsNullOrEmpty(username))
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                DailyClosing? closing = null;

                if (shiftId.HasValue && shiftId.Value > 0)
                {
                    closing = await _context.DailyClosings
                        .Include(d => d.Machines)
                        .FirstOrDefaultAsync(d => d.Id == shiftId.Value && !d.IsDeleted);
                }
                else if (date.HasValue)
                {
                    closing = await _context.DailyClosings
                        .Include(d => d.Machines)
                        .Where(d => d.ClosingDate.Date == date.Value.Date && !d.IsDeleted)
                        .OrderByDescending(d => d.Id)
                        .FirstOrDefaultAsync();
                }
                else
                {
                    closing = GetActiveShift();
                }

                if (closing == null)
                {
                    return Json(new { success = true, hasActiveShift = false, message = "لا يوجد شيفت نشط" });
                }

                var startDate = closing.ShiftStartTime ?? closing.ClosingDate;
                var endDate = closing.ShiftEndTime ?? DateTime.Now;
                var sales = await _context.Sales
                    .Where(s => s.SaleDate >= startDate && s.SaleDate <= endDate && !s.IsDeleted && !s.IsReturned)
                    .ToListAsync();

                var cashMovements = await _context.CashMovements
                    .Where(m => !m.IsDeleted && m.MovementDate >= startDate && m.MovementDate <= endDate)
                    .ToListAsync();

                var totalSales = sales.Sum(s => s.TotalAfterDiscount);
                var totalPaid = sales.Sum(s => s.PaidAmount);
                var totalRemaining = sales.Sum(s => s.RemainingAmount);
                var totalDiscount = sales.Sum(s => s.DiscountAmount);

                var totalCashIn = cashMovements.Where(m => m.MovementType == "In").Sum(m => m.Amount);
                var totalCashOut = cashMovements.Where(m => m.MovementType == "Out").Sum(m => m.Amount);
                var netCash = totalCashIn - totalCashOut;

                var openingCash = closing.CashLeft;
                var openingCoins = closing.CoinsAmount;
                var expectedCash = openingCash + openingCoins + totalSales + totalCashIn - totalCashOut;

                var userIds = sales.Select(s => s.UserId).Distinct().ToList();
                var users = await _context.Users
                    .Where(u => userIds.Contains(u.Id))
                    .Select(u => u.Username)
                    .ToListAsync();

                var machinesList = closing.Machines != null
                    ? closing.Machines.Select(m => (object)new { m.Id, m.MachineName, Balance = m.Balance }).ToList()
                    : new List<object>();

                var result = new
                {
                    success = true,
                    hasActiveShift = closing.Status == "نشط",
                    shift = new
                    {
                        closing.Id,
                        ShiftNumber = closing.ShiftNumber ?? ("SFT-" + closing.Id.ToString()),
                        Status = closing.Status ?? "نشط",
                        ShiftStartTime = closing.ShiftStartTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                        ShiftEndTime = closing.ShiftEndTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                        closing.CreatedBy,
                        closing.CreatedAt,
                        CashLeft = closing.CashLeft,
                        CoinsAmount = closing.CoinsAmount,
                        Machines = machinesList
                    },
                    totals = new
                    {
                        totalSales,
                        totalPaid,
                        totalRemaining,
                        totalDiscount,
                        totalCashIn,
                        totalCashOut,
                        netCash,
                        expectedCash,
                        salesCount = sales.Count,
                        movementsCount = cashMovements.Count,
                        users = users ?? new List<string>()
                    }
                };

                return Json(result);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in GetShiftData: {ex.Message}");
                return Json(new { success = false, message = "حدث خطأ أثناء تحميل البيانات: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> StartNewShift([FromBody] StartShiftViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                var username = GetCurrentUsername();

                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                if (model == null)
                    return Json(new { success = false, message = "البيانات المرسلة غير صالحة" });

                var activeShift = GetActiveShift();
                if (activeShift != null)
                {
                    return Json(new { success = false, message = "يوجد شيفت نشط بالفعل. قم بإغلاقه أولاً." });
                }

                var shiftNumber = "SFT-" + DateTime.Now.ToString("yyyyMMddHHmmss");

                var closing = new DailyClosing
                {
                    ShiftNumber = shiftNumber,
                    ShiftStartTime = DateTime.Now,
                    ClosingDate = DateTime.Now,
                    Status = "نشط",
                    CreatedBy = username,
                    CreatedAt = DateTime.Now,
                    IsDeleted = false,
                    IsEdited = false,
                    CashLeft = model.InitialCash ?? 0m,
                    CoinsAmount = model.InitialCoins ?? 0m
                };

                if (model.Machines != null && model.Machines.Any())
                {
                    foreach (var machine in model.Machines.Where(m => !string.IsNullOrWhiteSpace(m.MachineName)))
                    {
                        closing.Machines.Add(new DailyClosingMachine
                        {
                            MachineName = machine.MachineName,
                            Balance = machine.Balance
                        });
                    }
                }

                _context.DailyClosings.Add(closing);
                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "تم بدء الشيفت الجديد بنجاح", shiftId = closing.Id, shiftNumber = shiftNumber });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in StartNewShift: {ex.Message}");
                return Json(new { success = false, message = "حدث خطأ أثناء بدء الشيفت: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetCurrentShiftDataForClosure()
        {
            try
            {
                var activeShift = GetActiveShift();
                if (activeShift == null)
                {
                    return Json(new { success = false, message = "لا يوجد شيفت نشط" });
                }

                var startDate = activeShift.ShiftStartTime ?? activeShift.ClosingDate;
                var endDate = DateTime.Now;

                var sales = await _context.Sales.Where(s => s.SaleDate >= startDate && s.SaleDate <= endDate && !s.IsDeleted && !s.IsReturned)
                    .ToListAsync();

                var cashMovements = await _context.CashMovements
                    .Where(m => !m.IsDeleted && m.MovementDate >= startDate && m.MovementDate <= endDate)
                    .ToListAsync();

                var totalSales = sales.Sum(s => s.TotalAfterDiscount);
                var totalPaid = sales.Sum(s => s.PaidAmount);
                var totalRemaining = sales.Sum(s => s.RemainingAmount);
                var totalDiscount = sales.Sum(s => s.DiscountAmount);

                var totalCashIn = cashMovements.Where(m => m.MovementType == "In").Sum(m => m.Amount);
                var totalCashOut = cashMovements.Where(m => m.MovementType == "Out").Sum(m => m.Amount);
                var netCash = totalCashIn - totalCashOut;

                var openingCash = activeShift.CashLeft;
                var openingCoins = activeShift.CoinsAmount;
                var expectedCash = openingCash + openingCoins + totalSales + totalCashIn - totalCashOut;

                var userIds = sales.Select(s => s.UserId).Distinct().ToList();
                var users = await _context.Users
                    .Where(u => userIds.Contains(u.Id))
                    .Select(u => u.Username)
                    .ToListAsync();

                var machinesList = activeShift.Machines != null
                    ? activeShift.Machines.Select(m => (object)new { m.Id, m.MachineName, OpeningBalance = m.Balance }).ToList()
                    : new List<object>();

                var result = new
                {
                    success = true,
                    shift = new
                    {
                        activeShift.Id,
                        ShiftNumber = activeShift.ShiftNumber ?? ("SFT-" + activeShift.Id.ToString()),
                        ShiftStartTime = activeShift.ShiftStartTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                        CashLeft = activeShift.CashLeft,
                        CoinsAmount = activeShift.CoinsAmount,
                        Machines = machinesList
                    },
                    totals = new
                    {
                        totalSales,
                        totalPaid,
                        totalRemaining,
                        totalDiscount,
                        totalCashIn,
                        totalCashOut,
                        netCash,
                        expectedCash,
                        salesCount = sales.Count,
                        movementsCount = cashMovements.Count,
                        users = users ?? new List<string>()
                    }
                };

                return Json(result);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in GetCurrentShiftDataForClosure: {ex.Message}");
                return Json(new { success = false, message = "حدث خطأ أثناء تحميل بيانات الإغلاق: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> CloseShift([FromBody] CloseShiftViewModel model)
        {
            try
            {
                var userId = GetCurrentUserId();
                var username = GetCurrentUsername();

                if (userId == null)
                    return Json(new { success = false, message = "يجب تسجيل الدخول أولاً" });

                if (model == null)
                    return Json(new { success = false, message = "البيانات المرسلة غير صالحة" });

                var activeShift = GetActiveShift();
                if (activeShift == null)
                {
                    return Json(new { success = false, message = "لا يوجد شيفت نشط للإغلاق" });
                }

                var startDate = activeShift.ShiftStartTime ?? activeShift.ClosingDate;
                var endDate = DateTime.Now;

                var sales = await _context.Sales
                    .Where(s => s.SaleDate >= startDate && s.SaleDate <= endDate && !s.IsDeleted && !s.IsReturned)
                    .ToListAsync();

                var cashMovements = await _context.CashMovements
                    .Where(m => !m.IsDeleted && m.MovementDate >= startDate && m.MovementDate <= endDate)
                    .ToListAsync();

                var totalSales = sales.Sum(s => s.TotalAfterDiscount);
                var totalPaid = sales.Sum(s => s.PaidAmount); var totalRemaining = sales.Sum(s => s.RemainingAmount);
                var totalDiscount = sales.Sum(s => s.DiscountAmount);

                var totalCashIn = cashMovements.Where(m => m.MovementType == "In").Sum(m => m.Amount);
                var totalCashOut = cashMovements.Where(m => m.MovementType == "Out").Sum(m => m.Amount);
                var netCash = totalCashIn - totalCashOut;

                var openingCash = activeShift.CashLeft;
                var openingCoins = activeShift.CoinsAmount;

                decimal totalMachineConsumption = 0m;
                if (model.Machines != null && activeShift.Machines != null)
                {
                    foreach (var machineInput in model.Machines)
                    {
                        var existingMachine = activeShift.Machines.FirstOrDefault(m => m.Id == machineInput.Id);
                        if (existingMachine != null && machineInput.EndBalance.HasValue)
                        {
                            decimal consumed = existingMachine.Balance - machineInput.EndBalance.Value;
                            existingMachine.EndBalance = machineInput.EndBalance.Value;
                            existingMachine.Consumed = consumed;
                            totalMachineConsumption += consumed;
                        }
                    }
                }

                var expectedCash = openingCash + openingCoins + totalSales + totalCashIn - totalCashOut + totalMachineConsumption;
                var physicalCash = model.PhysicalCash ?? 0m;
                var physicalCoins = model.PhysicalCoins ?? 0m;
                var actualCash = physicalCash + physicalCoins;
                var difference = actualCash - expectedCash;
                var differenceType = difference >= 0m ? "زيادة" : "عجز";

                activeShift.ShiftEndTime = DateTime.Now;
                activeShift.Status = "مغلق";
                activeShift.ClosedByUserId = userId.Value;
                activeShift.ClosedByUserName = username;
                activeShift.UpdatedAt = DateTime.Now;
                activeShift.TotalSales = totalSales;
                activeShift.TotalCashIn = totalCashIn;
                activeShift.TotalCashOut = totalCashOut;
                activeShift.NetCash = netCash;
                activeShift.TotalPhysical = actualCash;
                activeShift.Difference = Math.Abs((decimal)difference);
                activeShift.DifferenceType = differenceType;

                await _context.SaveChangesAsync();

                // ✅ إرسال إشعار تقفيل حساب للأدمن
                var shiftNumber = activeShift.ShiftNumber ?? ("SFT-" + activeShift.Id.ToString());
                // ✅ تحويل difference من decimal? إلى decimal
                var diffValue = difference ?? 0m;
                await _notificationService.SendShiftClosureNotification(activeShift.Id, shiftNumber, Math.Abs(diffValue), differenceType, username);
                var machinesReport = activeShift.Machines != null
                    ? activeShift.Machines.Select(m => (object)new { m.Id, m.MachineName, StartBalance = m.Balance, EndBalance = m.EndBalance, Consumed = m.Consumed }).ToList() : new List<object>();

                var usersList = sales.Select(s => s.User != null ? s.User.Username : "Unknown")
                                     .Where(u => !string.IsNullOrEmpty(u))
                                     .Distinct()
                                     .ToList();

                var reportData = new
                {
                    id = activeShift.Id,
                    shiftNumber = activeShift.ShiftNumber ?? ("SFT-" + activeShift.Id.ToString()),
                    shiftStartTime = activeShift.ShiftStartTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                    shiftEndTime = activeShift.ShiftEndTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                    openedBy = activeShift.CreatedBy,
                    closedBy = username,
                    totalSales = totalSales,
                    totalPaid = totalPaid,
                    totalRemaining = totalRemaining,
                    totalDiscount = totalDiscount,
                    totalCashIn = totalCashIn,
                    totalCashOut = totalCashOut,
                    netCash = netCash,
                    totalMachineConsumption = totalMachineConsumption,
                    openingCash = openingCash,
                    openingCoins = openingCoins,
                    expectedCash = expectedCash,
                    physicalCash = physicalCash,
                    physicalCoins = physicalCoins,
                    totalPhysical = actualCash,
                    difference = Math.Abs((decimal)difference),
                    differenceType = differenceType,
                    users = usersList,
                    machines = machinesReport
                };

                return Json(new { success = true, message = "تم إغلاق الشيفت بنجاح", reportData = reportData });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in CloseShift: {ex.Message}");
                return Json(new { success = false, message = "حدث خطأ أثناء إغلاق الشيفت: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetShiftHistory(DateTime? fromDate, DateTime? toDate)
        {
            try
            {
                var query = _context.DailyClosings.Include(d => d.Machines)
                    .Where(d => d.Status == "مغلق" && !d.IsDeleted)
                    .OrderByDescending(d => d.ShiftEndTime ?? d.ClosingDate)
                    .AsQueryable();

                if (fromDate.HasValue)
                    query = query.Where(d => (d.ShiftEndTime ?? d.ClosingDate).Date >= fromDate.Value.Date);

                if (toDate.HasValue)
                    query = query.Where(d => (d.ShiftEndTime ?? d.ClosingDate).Date <= toDate.Value.Date);

                var closingsData = await query.ToListAsync();

                var closings = closingsData.Select(d => new
                {
                    d.Id,
                    ShiftNumber = d.ShiftNumber ?? ("SFT-" + d.Id.ToString()),
                    ShiftStartTime = d.ShiftStartTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                    ShiftEndTime = d.ShiftEndTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                    d.CreatedBy,
                    ClosedByUserName = d.ClosedByUserName ?? d.CreatedBy,
                    d.Difference,
                    d.DifferenceType,
                    d.TotalPhysical,
                    Machines = d.Machines != null
                        ? d.Machines.Select(m => (object)new { m.MachineName, m.Balance, m.EndBalance, m.Consumed }).ToList()
                        : new List<object>()
                }).ToList();

                return Json(new { success = true, closings = closings });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in GetShiftHistory: {ex.Message}");
                return Json(new { success = false, message = "حدث خطأ أثناء تحميل السجل: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetShiftDetailsForPrint(int id)
        {
            try
            {
                var closing = await _context.DailyClosings
                    .Include(d => d.Machines)
                    .FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted);

                if (closing == null)
                    return Json(new { success = false, message = "لم يتم العثور على الشيفت" });
                var startDate = closing.ShiftStartTime ?? closing.ClosingDate;
                var endDate = closing.ShiftEndTime ?? closing.ClosingDate;

                var sales = await _context.Sales
                    .Where(s => s.SaleDate >= startDate && s.SaleDate <= endDate && !s.IsDeleted && !s.IsReturned)
                    .Select(s => new
                    {
                        s.SaleNumber,
                        TotalAfterDiscount = s.TotalAfterDiscount,
                        s.PaidAmount,
                        s.RemainingAmount,
                        s.SaleDate,
                        Username = s.User != null ? s.User.Username : "Unknown"
                    })
                    .ToListAsync();

                var cashMovements = await _context.CashMovements
                    .Where(m => !m.IsDeleted && m.MovementDate >= startDate && m.MovementDate <= endDate)
                    .ToListAsync();

                var totalSales = sales.Sum(s => s.TotalAfterDiscount);
                var totalCashIn = cashMovements.Where(m => m.MovementType == "In").Sum(m => m.Amount);
                var totalCashOut = cashMovements.Where(m => m.MovementType == "Out").Sum(m => m.Amount);
                var netCash = totalCashIn - totalCashOut;

                var openingCash = closing.CashLeft;
                var openingCoins = closing.CoinsAmount;
                var totalMachineConsumed = closing.Machines != null ? closing.Machines.Sum(m => m.Consumed ?? 0m) : 0m;
                var expectedCash = openingCash + openingCoins + totalSales + totalCashIn - totalCashOut + totalMachineConsumed;

                var actualCash = closing.TotalPhysical;
                var difference = closing.Difference;
                var differenceType = closing.DifferenceType ?? (difference >= 0m ? "زيادة" : "عجز");

                var machinesReport = closing.Machines != null
                    ? closing.Machines.Select(m => (object)new { m.Id, m.MachineName, StartBalance = m.Balance, EndBalance = m.EndBalance, Consumed = m.Consumed }).ToList()
                    : new List<object>();

                var result = new
                {
                    success = true,
                    shift = new
                    {
                        closing.Id,
                        ShiftNumber = closing.ShiftNumber ?? ("SFT-" + closing.Id.ToString()),
                        ShiftStartTime = closing.ShiftStartTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                        ShiftEndTime = closing.ShiftEndTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                        closing.CreatedBy,
                        ClosedByUserName = closing.ClosedByUserName ?? closing.CreatedBy,
                        CashLeft = closing.CashLeft,
                        CoinsAmount = closing.CoinsAmount,
                        totalSales = totalSales,
                        totalCashIn = totalCashIn,
                        totalCashOut = totalCashOut,
                        netCash = netCash,
                        expectedCash = expectedCash,
                        physicalCash = actualCash,
                        physicalCoins = openingCoins,
                        difference = Math.Abs((decimal)difference),
                        differenceType = differenceType,
                        Machines = machinesReport
                    },
                    sales = sales,
                    cashMovements = cashMovements.Select(m => new { m.MovementType, m.Description, m.Amount, m.PersonName, m.MovementDate, m.UserName }).ToList()
                };

                return Json(result);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in GetShiftDetailsForPrint: {ex.Message}");
                return Json(new { success = false, message = "حدث خطأ أثناء تحميل تفاصيل الشيفت: " + ex.Message });
            }
        }

        [HttpGet]
        public IActionResult CheckActiveShift()
        {
            try
            {
                var activeShift = GetActiveShift();
                return Json(new { hasActiveShift = activeShift != null, shiftId = activeShift?.Id, shiftNumber = activeShift?.ShiftNumber });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in CheckActiveShift: {ex.Message}");
                return Json(new { hasActiveShift = false, message = ex.Message });
            }
        }
    }

    public class StartShiftViewModel
    {
        public decimal? InitialCash { get; set; }
        public decimal? InitialCoins { get; set; }
        public List<MachineBalanceViewModel>? Machines { get; set; }
    }

    public class MachineBalanceViewModel
    {
        public int? Id { get; set; }
        public string MachineName { get; set; } = string.Empty;
        public decimal Balance { get; set; }
        public decimal? EndBalance { get; set; }
    }

    public class CloseShiftViewModel
    {
        public decimal? PhysicalCash { get; set; }
        public decimal? PhysicalCoins { get; set; }
        public List<MachineBalanceViewModel>? Machines { get; set; }
    }
}