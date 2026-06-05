using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class User
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        [StringLength(50)]
        public string Username { get; set; } = null!;

        [Required]
        [StringLength(100)]
        public string Password { get; set; } = null!;

        [Phone]
        [StringLength(20)]
        public string? Phone { get; set; }

        public bool IsAdmin { get; set; } = false;
        public bool IsApproved { get; set; } = false;

        public bool IsBlocked { get; set; } = false;

        public bool IsSuspended { get; set; } = false;

        [StringLength(500)]
        public string? SuspensionMessage { get; set; }

        public DateTime CreatedDate { get; set; } = DateTime.Now;

        public DateTime? LastLogin { get; set; }
        // أضف هذا السطر داخل class User
        [MaxLength(500)]
        public string? AvatarUrl { get; set; }
        public DateTime? LastLogout { get; set; }

        public bool IsOnline { get; set; } = false;

        public string? LogoutMessage { get; set; }

        // Soft Delete properties
        public bool IsDeleted { get; set; } = false;
        public DateTime? DeletedAt { get; set; }
        public int? DeletedBy { get; set; }

        // Activity tracking
        public bool IsActive { get; set; } = true;

        public DateTime? LastActivity { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public int? UpdatedBy { get; set; }

        // رمز الباركود الثابت
        [StringLength(500)]
        public string? QrToken { get; set; }

        // ✅ جديد: آخر نبض للجلسة
        public DateTime? LastHeartbeat { get; set; }

        // ✅ جديد: هل يتجاوز القيود الزمنية (للأدمن فقط)
        public bool BypassTimeRestrictions { get; set; } = false;

        // Navigation properties
        [ForeignKey("DeletedBy")]
        public virtual User? Deleter { get; set; }

        [ForeignKey("UpdatedBy")]
        public virtual User? Updater { get; set; }

        public virtual ICollection<CashMovement>? CashMovements { get; set; }

        public virtual ICollection<ChatMessage>? SentMessages { get; set; }
        public virtual ICollection<ChatMember>? ChatMemberships { get; set; }

        [MaxLength(50)]
        public string? DefaultChatBackground { get; set; } = "default";

        public virtual UserDoNotDisturb? DoNotDisturb { get; set; }
        public virtual UserChatBackground? ChatBackground { get; set; }

        public string GetLoginRestrictionReason()
        {
            if (!IsActive) return "الحساب غير نشط";
            if (IsDeleted) return "الحساب محذوف";
            if (!IsApproved) return "الحساب قيد الموافقة";
            if (IsBlocked) return "الحساب محظور";
            if (IsSuspended) return "الحساب معلق";
            return string.Empty;
        }

        public string GetStatusText()
        {
            if (!IsActive) return "غير نشط";
            if (IsDeleted) return "محذوف";
            if (!IsApproved) return "قيد الموافقة";
            if (IsBlocked) return "محظور";
            if (IsSuspended) return "معلق";
            if (IsOnline) return "متصل";
            return "غير متصل";
        }

        public string GetStatusColor()
        {
            if (!IsActive) return "#6c757d";
            if (IsDeleted || IsBlocked || IsSuspended) return "#dc3545";
            if (!IsApproved) return "#ffc107";
            if (IsOnline) return "#28a745";
            return "#6c757d";
        }
    }

    // ✅ جديد: جدول جداول الصلاحيات الزمنية
    public class QrSchedule
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        [StringLength(255)]
        public string ScheduleToken { get; set; } = null!;

        public TimeOnly? StartTime { get; set; }

        public TimeOnly? EndTime { get; set; }

        [StringLength(50)]
        public string? DaysOfWeek { get; set; } = "All";

        public bool IsActive { get; set; } = true;

        public int Version { get; set; } = 1;

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public DateTime? UpdatedAt { get; set; }

        public int? UpdatedBy { get; set; }

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }

        [ForeignKey("UpdatedBy")]
        public virtual User? Updater { get; set; }
    }

    // ✅ جديد: جدول تسجيل مخالفات الدخول
    public class LoginViolation
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        public DateTime AttemptTime { get; set; } = DateTime.Now;

        [StringLength(20)]
        public string AttemptType { get; set; } = null!; // 'QR' or 'Manual'

        [StringLength(100)]
        public string ViolationReason { get; set; } = null!;

        [StringLength(45)]
        public string? IpAddress { get; set; }

        [StringLength(500)]
        public string? UserAgent { get; set; }

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }
}