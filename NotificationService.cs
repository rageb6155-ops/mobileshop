using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;

namespace MobileShopSystem.Services
{
    public class NotificationService
    {
        private readonly AppDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public NotificationService(AppDbContext context, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task SendNotification(int userId, string title, string message, NotificationType type, string? link = null, NotificationPriority priority = NotificationPriority.Normal)
        {
            var notification = new Notification
            {
                UserId = userId,
                Title = title,
                Message = message,
                Type = type,
                Priority = priority,
                CreatedAt = DateTime.Now,
                IsRead = false,
                Link = link
            };

            _context.Notifications.Add(notification);
            await _context.SaveChangesAsync();
        }

        public async Task<List<object>> GetUserNotifications(int userId, int take = 50, bool unreadOnly = false)
        {
            var query = _context.Notifications
                .Where(n => n.UserId == userId);

            if (unreadOnly)
            {
                query = query.Where(n => !n.IsRead);
            }

            // ✅ إرجاع كائنات بسيطة بدون دوائر
            var notifications = await query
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
                    n.Link
                })
                .ToListAsync();

            return notifications.Cast<object>().ToList();
        }

        public async Task<int> GetUnreadCount(int userId)
        {
            return await _context.Notifications
                .Where(n => n.UserId == userId && !n.IsRead)
                .CountAsync();
        }

        public async Task MarkAsRead(int notificationId, int userId)
        {
            var notification = await _context.Notifications
                .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId);

            if (notification != null && !notification.IsRead)
            {
                notification.IsRead = true;
                notification.ReadAt = DateTime.Now;
                await _context.SaveChangesAsync();
            }
        }

        public async Task MarkAllAsRead(int userId)
        {
            var notifications = await _context.Notifications
                .Where(n => n.UserId == userId && !n.IsRead)
                .ToListAsync();

            foreach (var notification in notifications)
            {
                notification.IsRead = true;
                notification.ReadAt = DateTime.Now;
            }

            await _context.SaveChangesAsync();
        }

        // ===== باقي دوال الإشعارات =====

        public async Task SendNewUserRegistrationNotification(string username, int userId)
        {
            await SendToAdmins(
                "📝 مستخدم جديد",
                $"قام {username} بإنشاء حساب جديد ويحتاج إلى الموافقة",
                NotificationType.Info,
                $"/Settings/Index?userId={userId}",
                NotificationPriority.High
            );
        }

        public async Task SendUserApprovedNotification(int userId, string username)
        {
            await SendNotification(
                userId,
                "✅ تم الموافقة على حسابك",
                $"مرحباً {username}، تم الموافقة على حسابك. يمكنك الآن تسجيل الدخول",
                NotificationType.Success,
                "/Account/Login",
                NotificationPriority.High
            );
        }

        public async Task SendUserBlockedNotification(int userId, string username, string blockedBy)
        {
            await SendNotification(
                userId,
                "🚫 تم حظر حسابك",
                $"تم حظر حسابك بواسطة {blockedBy}. للاستفسار، يرجى التواصل مع الإدارة",
                NotificationType.Warning,
                null,
                NotificationPriority.High
            );
        }

        public async Task SendUserUnblockedNotification(int userId, string username, string unblockedBy)
        {
            await SendNotification(
                userId,
                "✅ تم إلغاء حظر حسابك",
                $"تم إلغاء حظر حسابك بواسطة {unblockedBy}. يمكنك الآن تسجيل الدخول",
                NotificationType.Success,
                "/Account/Login",
                NotificationPriority.Normal
            );
        }

        public async Task SendUserSuspendedNotification(int userId, string username, string suspendedBy, string reason)
        {
            await SendNotification(
                userId,
                "⏸️ تم تعليق حسابك",
                $"تم تعليق حسابك بواسطة {suspendedBy}. السبب: {reason}",
                NotificationType.Warning,
                null,
                NotificationPriority.High
            );
        }

        public async Task SendUserUnsuspendedNotification(int userId, string username, string unsuspendedBy)
        {
            await SendNotification(
                userId,
                "▶️ تم إلغاء تعليق حسابك",
                $"تم إلغاء تعليق حسابك بواسطة {unsuspendedBy}. يمكنك الآن تسجيل الدخول",
                NotificationType.Success,
                "/Account/Login",
                NotificationPriority.Normal
            );
        }

        public async Task SendUserPromotedNotification(int userId, string username, string promotedBy)
        {
            await SendNotification(
                userId,
                "🎉 تمت ترقيتك إلى أدمن",
                $"تمت ترقيتك إلى مسؤول (أدمن) بواسطة {promotedBy}",
                NotificationType.Success,
                "/Settings/Index",
                NotificationPriority.High
            );
        }

        public async Task SendUserDemotedNotification(int userId, string username, string demotedBy)
        {
            await SendNotification(
                userId,
                "ℹ️ تم تنزيل صلاحيتك",
                $"تم تغيير صلاحيتك من أدمن إلى مستخدم عادي بواسطة {demotedBy}",
                NotificationType.Info,
                "/Settings/Index",
                NotificationPriority.Normal
            );
        }

        public async Task SendNewChatMessageNotification(int userId, int chatId, string senderName, string messagePreview, string chatName)
        {
            await SendNotification(
                userId,
                "💬 رسالة جديدة",
                $"{senderName} أرسل رسالة جديدة{(string.IsNullOrEmpty(chatName) ? "" : $" في {chatName}")}: {messagePreview}",
                NotificationType.Message,
                $"/Chat/Index?chatId={chatId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendToAdmins(string title, string message, NotificationType type, string? link = null, NotificationPriority priority = NotificationPriority.Normal)
        {
            var admins = await _context.Users
                .Where(u => u.IsAdmin && !u.IsDeleted && u.IsActive)
                .ToListAsync();

            foreach (var admin in admins)
            {
                await SendNotification(admin.Id, title, message, type, link, priority);
            }
        }

        public async Task SendNewDeviceNotification(string deviceName, string serial, decimal salePrice, string createdBy)
        {
            await SendToAdmins(
                "📱 جهاز جديد",
                $"تم إضافة جهاز جديد: {deviceName}\nالسيريال: {serial}\nسعر البيع: {salePrice} ج.م\nبواسطة: {createdBy}",
                NotificationType.Info,
                "/Devices/Index",
                NotificationPriority.Normal
            );
        }

        public async Task SendDeviceModifiedNotification(int deviceId, string deviceName, string modifiedBy)
        {
            await SendToAdmins(
                "✏️ تعديل جهاز",
                $"تم تعديل بيانات الجهاز: {deviceName}\nبواسطة: {modifiedBy}",
                NotificationType.Info,
                $"/Devices/Details/{deviceId}",
                NotificationPriority.Low
            );
        }

        public async Task SendNewProductNotification(string productName, string shortCode, decimal salePrice, string createdBy)
        {
            await SendToAdmins(
                "🛍️ منتج جديد",
                $"تم إضافة منتج جديد: {productName}\nالكود: {shortCode}\nسعر البيع: {salePrice} ج.م\nبواسطة: {createdBy}",
                NotificationType.Info,
                "/Products/Index",
                NotificationPriority.Normal
            );
        }

        public async Task SendProductDeletedNotification(string productName, string deletedBy)
        {
            await SendToAdmins(
                "🗑️ حذف منتج",
                $"تم حذف المنتج: {productName}\nبواسطة: {deletedBy}",
                NotificationType.Warning,
                "/Products/Index",
                NotificationPriority.Low
            );
        }

        public async Task SendLowStockNotification(string productName, int quantity, int productId)
        {
            await SendToAdmins(
                "⚠️ تنبيه مخزون",
                $"المنتج {productName} أصبحت كميته {quantity} فقط! يرجى إعادة التوريد",
                NotificationType.Warning,
                $"/Products/Details/{productId}",
                NotificationPriority.High
            );
        }

        public async Task SendNewDebtNotification(int customerId, string customerName, decimal amount, string createdBy)
        {
            await SendToAdmins(
                "💰 دين جديد",
                $"تم إضافة دين جديد للعميل {customerName} بقيمة {amount} ج.م\nبواسطة: {createdBy}",
                NotificationType.Info,
                $"/Customers/Details/{customerId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendInstallmentPaidNotification(int customerId, string customerName, int installmentNumber, decimal amount, string paidBy)
        {
            await SendToAdmins(
                "✅ دفع قسط",
                $"قام العميل {customerName} بدفع القسط رقم {installmentNumber} بقيمة {amount} ج.م\nبواسطة: {paidBy}",
                NotificationType.Success,
                $"/Customers/Details/{customerId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendOverdueInstallmentNotification(int customerId, string customerName, int installmentNumber, decimal amount, int overdueDays)
        {
            await SendToAdmins(
                "⚠️ قسط متأخر",
                $"العميل {customerName} لديه قسط متأخر رقم {installmentNumber} بقيمة {amount} ج.م منذ {overdueDays} يوماً",
                NotificationType.Warning,
                $"/Customers/Details/{customerId}",
                NotificationPriority.High
            );
        }

        public async Task SendCustomerAddedNotification(string customerName, string phone, string addedBy)
        {
            await SendToAdmins(
                "👤 عميل جديد",
                $"تم إضافة عميل جديد: {customerName}\nالهاتف: {phone}\nبواسطة: {addedBy}",
                NotificationType.Info,
                "/Customers/Index",
                NotificationPriority.Normal
            );
        }

        public async Task SendCustomerUpdatedNotification(int customerId, string customerName, string updatedBy)
        {
            await SendToAdmins(
                "✏️ تعديل عميل",
                $"تم تعديل بيانات العميل: {customerName}\nبواسطة: {updatedBy}",
                NotificationType.Info,
                $"/Customers/Details/{customerId}",
                NotificationPriority.Low
            );
        }

        public async Task SendCustomerDeletedNotification(string customerName, string deletedBy)
        {
            await SendToAdmins(
                "🗑️ حذف عميل",
                $"تم حذف العميل: {customerName}\nبواسطة: {deletedBy}",
                NotificationType.Warning,
                "/Customers/Index",
                NotificationPriority.Low
            );
        }

        public async Task SendNewEmployeeNotification(string employeeName, string phone, string addedBy)
        {
            await SendToAdmins(
                "👨‍💼 موظف جديد",
                $"تم إضافة موظف جديد: {employeeName}\nالهاتف: {phone}\nبواسطة: {addedBy}",
                NotificationType.Info,
                "/Employees/Index",
                NotificationPriority.Normal
            );
        }

        public async Task SendSalaryChangeNotification(int employeeId, string employeeName, decimal oldSalary, decimal newSalary, string reason, string changedBy)
        {
            await SendToAdmins(
                "💰 تغيير راتب",
                $"تم تغيير راتب الموظف {employeeName} من {oldSalary} إلى {newSalary} ج.م\nالسبب: {reason}\nبواسطة: {changedBy}",
                NotificationType.Info,
                $"/Employees/Details/{employeeId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendSalaryPaymentNotification(int employeeId, string employeeName, decimal amount, int month, int year, string paidBy)
        {
            await SendToAdmins(
                "💵 صرف راتب",
                $"تم صرف راتب الموظف {employeeName} بقيمة {amount} ج.م لشهر {month}/{year}\nبواسطة: {paidBy}",
                NotificationType.Success,
                $"/Employees/Details/{employeeId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendEmployeeTransactionNotification(int employeeId, string employeeName, string transactionType, decimal amount, string description, string createdBy)
        {
            var typeName = transactionType == "سلفة" ? "سلفة" : (transactionType == "مكافأة" ? "مكافأة" : "خصم");
            await SendToAdmins(
                $"💸 {typeName} للموظف",
                $"تم إضافة {typeName} للموظف {employeeName} بقيمة {amount} ج.م\nالبيان: {description}\nبواسطة: {createdBy}",
                NotificationType.Info,
                $"/Employees/Details/{employeeId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendNewRepairDeviceNotification(int deviceId, string deviceCode, string customerName, string deviceModel)
        {
            await SendToAdmins(
                "🔧 جهاز صيانة جديد",
                $"تم استلام جهاز صيانة جديد\nالكود: {deviceCode}\nالعميل: {customerName}\nالجهاز: {deviceModel}",
                NotificationType.Info,
                $"/Repair/Details/{deviceId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendRepairStatusChangedNotification(int deviceId, string deviceCode, string customerName, string oldStatus, string newStatus, string changedBy)
        {
            await SendToAdmins(
                "🔄 تغيير حالة صيانة",
                $"تم تغيير حالة جهاز الصيانة {deviceCode} للعميل {customerName}\nمن: {oldStatus}\nإلى: {newStatus}\nبواسطة: {changedBy}",
                NotificationType.Info,
                $"/Repair/Details/{deviceId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendNewSaleNotification(int saleId, string saleNumber, decimal totalAmount, string userName)
        {
            await SendToAdmins(
                "💵 عملية بيع جديدة",
                $"تمت عملية بيع جديدة\nرقم الفاتورة: {saleNumber}\nالمبلغ: {totalAmount} ج.م\nبواسطة: {userName}",
                NotificationType.Success,
                $"/Sales/Details/{saleId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendSaleModifiedNotification(int saleId, string saleNumber, decimal oldAmount, decimal newAmount, string modifiedBy)
        {
            await SendToAdmins(
                "✏️ تعديل فاتورة",
                $"تم تعديل الفاتورة {saleNumber}\nالمبلغ القديم: {oldAmount} ج.م\nالمبلغ الجديد: {newAmount} ج.م\nبواسطة: {modifiedBy}",
                NotificationType.Info,
                $"/Sales/Details/{saleId}",
                NotificationPriority.Low
            );
        }

        public async Task SendSaleReturnedNotification(int saleId, string saleNumber, string returnedBy)
        {
            await SendToAdmins(
                "🔄 إرجاع فاتورة",
                $"تم إرجاع الفاتورة {saleNumber}\nبواسطة: {returnedBy}",
                NotificationType.Warning,
                $"/Sales/Details/{saleId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendSaleDeletedNotification(int saleId, string saleNumber, string deletedBy)
        {
            await SendToAdmins(
                "🗑️ حذف فاتورة",
                $"تم حذف الفاتورة {saleNumber}\nبواسطة: {deletedBy}",
                NotificationType.Warning,
                $"/Sales/Details/{saleId}",
                NotificationPriority.Low
            );
        }

        public async Task SendCashMovementAddedNotification(int movementId, string movementType, decimal amount, string description, string userName)
        {
            var typeText = movementType == "In" ? "داخل" : "خارج";
            await SendToAdmins(
                $"💰 حركة نقدية {typeText}",
                $"تم إضافة حركة نقدية {typeText} بقيمة {amount} ج.م\nالبيان: {description}\nبواسطة: {userName}",
                NotificationType.Info,
                $"/CashMovement/Index?movementId={movementId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendCashMovementModifiedNotification(int movementId, string modifiedBy, string changes)
        {
            await SendToAdmins(
                "✏️ تعديل حركة نقدية",
                $"تم تعديل حركة نقدية رقم {movementId}\nالتغييرات: {changes}\nبواسطة: {modifiedBy}",
                NotificationType.Info,
                $"/CashMovement/Index?movementId={movementId}",
                NotificationPriority.Low
            );
        }

        public async Task SendCashMovementDeletedNotification(int movementId, string deletedBy)
        {
            await SendToAdmins(
                "🗑️ حذف حركة نقدية",
                $"تم حذف الحركة النقدية رقم {movementId}\nبواسطة: {deletedBy}",
                NotificationType.Warning,
                "/CashMovement/Index",
                NotificationPriority.Low
            );
        }

        public async Task SendShiftClosureNotification(int shiftId, string shiftNumber, decimal difference, string differenceType, string closedBy)
        {
            await SendToAdmins(
                "📊 إغلاق شيفت",
                $"تم إغلاق الشيفت {shiftNumber}\nالفرق: {difference} ج.م ({differenceType})\nبواسطة: {closedBy}",
                NotificationType.Info,
                $"/ShiftClosure/Details/{shiftId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendNewDiscountCodeNotification(string code, decimal discountValue, string discountType, string createdBy)
        {
            var discountText = discountType == "percentage" ? $"{discountValue}%" : $"{discountValue} ج.م";
            await SendToAdmins(
                "🏷️ كود خصم جديد",
                $"تم إنشاء كود خصم جديد: {code}\nالخصم: {discountText}\nبواسطة: {createdBy}",
                NotificationType.Info,
                "/DiscountCode/Index",
                NotificationPriority.Normal
            );
        }

        public async Task SendDiscountCodeUsedNotification(string code, string usedBy, string saleNumber)
        {
            await SendToAdmins(
                "🏷️ استخدام كود خصم",
                $"تم استخدام كود الخصم {code}\nبواسطة: {usedBy}\nفي الفاتورة: {saleNumber}",
                NotificationType.Info,
                "/DiscountCode/Index",
                NotificationPriority.Low
            );
        }

        public async Task SendNewShopRequestNotification(int requestId, string itemName, int quantity, int priority, string createdBy)
        {
            var priorityText = priority == 3 ? "عاجل" : (priority == 2 ? "مهم" : "عادي");
            await SendToAdmins(
                "🛒 طلب محل جديد",
                $"تم إضافة طلب محل جديد: {itemName}\nالكمية: {quantity}\nالأولوية: {priorityText}\nبواسطة: {createdBy}",
                NotificationType.Info,
                $"/ShopRequest/Details/{requestId}",
                priority == 3 ? NotificationPriority.High : NotificationPriority.Normal
            );
        }

        public async Task SendBulkWhatsAppNotification(int successCount, string sentBy)
        {
            await SendToAdmins(
                "📱 رسائل واتساب جماعية",
                $"تم إرسال {successCount} رسالة واتساب بنجاح\nبواسطة: {sentBy}",
                NotificationType.Success,
                "/Settings/Index",
                NotificationPriority.Low
            );
        }

        public async Task SendLeaveRequestNotification(int userId, string userName, DateTime leaveDate, string leaveType, string reason, string createdBy)
        {
            await SendToAdmins(
                "📅 طلب إجازة",
                $"تم تسجيل {leaveType} للموظف {userName}\nالتاريخ: {leaveDate:yyyy-MM-dd}\nالسبب: {reason}\nبواسطة: {createdBy}",
                NotificationType.Info,
                $"/Settings/AttendanceReport?userId={userId}",
                NotificationPriority.Normal
            );
        }

        public async Task SendReportExportedNotification(string reportName, string exportedBy, string format)
        {
            await SendToAdmins(
                "📄 تصدير تقرير",
                $"تم تصدير {reportName} بصيغة {format}\nبواسطة: {exportedBy}",
                NotificationType.Info,
                null,
                NotificationPriority.Low
            );
        }
    }
}