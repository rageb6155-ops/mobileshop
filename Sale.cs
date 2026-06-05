using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class Sale
    {

        // ========== خصائص ربط الشيفت ==========
        /// <summary>
        /// معرف الشيفت المرتبط بهذه العملية
        /// </summary>
        public int? ShiftId { get; set; }

        /// <summary>
        /// رقم الشيفت المرتبط بهذه العملية
        /// </summary>
        [MaxLength(50)]
        public string? ShiftNumber { get; set; }

        // العلاقة مع الشيفت
        [ForeignKey("ShiftId")]
        public virtual DailyClosing? Shift { get; set; }

        [Key]
        public int Id { get; set; }

        // ===== معلومات الإرجاع =====
        public bool IsReturned { get; set; } = false;
        public DateTime? ReturnedAt { get; set; }
        public int? ReturnedBy { get; set; }

        [ForeignKey("ReturnedBy")]
        public virtual User? Returner { get; set; }

        // ===== معلومات العملية =====
        [Required]
        [MaxLength(50)]
        public string SaleNumber { get; set; } = string.Empty;

        [Required]
        public int UserId { get; set; }

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }

        // ===== المبالغ =====
        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalAmount { get; set; }

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal PaidAmount { get; set; }

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal RemainingAmount { get; set; }

        // ===== التواريخ =====
        [Required]
        public DateTime SaleDate { get; set; } = DateTime.Now;

        // ===== الحذف =====
        public bool IsDeleted { get; set; } = false; public int? DeletedBy { get; set; }
        public DateTime? DeletedAt { get; set; }

        // ===== التعديل =====
        public bool IsModified { get; set; } = false;
        public int? ModifiedBy { get; set; }
        public DateTime? ModifiedAt { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        // ===== البيانات الأصلية (للتعديل) =====
        [Column(TypeName = "decimal(18,2)")]
        public decimal? OriginalTotalAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? OriginalPaidAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? OriginalRemainingAmount { get; set; }

        [MaxLength(500)]
        public string? ModificationNotes { get; set; }

        // ===== أكواد الخصم =====
        /// <summary>
        /// كود الخصم المستخدم (النص المكتوب)
        /// </summary>
        [MaxLength(50)]
        public string? DiscountCode { get; set; }

        /// <summary>
        /// معرف كود الخصم في جدول DiscountCodes (لربط العلاقة)
        /// </summary>
        public int? DiscountCodeId { get; set; }

        /// <summary>
        /// نوع الخصم: percentage (نسبة مئوية) أو fixed (قيمة ثابتة)
        /// </summary>
        [MaxLength(20)]
        public string? DiscountType { get; set; }

        /// <summary>
        /// قيمة الخصم الأصلية (10% أو 50 جنيه)
        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal? DiscountValue { get; set; }

        /// <summary>
        /// قيمة الخصم المحسوبة فعلياً بعد التطبيق        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal? DiscountAmount { get; set; }

        /// <summary>
        /// المجموع الكلي بعد تطبيق الخصم
        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal? TotalAfterDiscount { get; set; }

        // ===== طريقة الدفع =====
        /// <summary>
        /// طريقة الدفع: نقدي / فودافون كاش / انستا باي / يدوي
        /// </summary>
        [Required]
        [MaxLength(50)]
        public string PaymentMethod { get; set; } = "نقدي";

        /// <summary>
        /// طريقة دفع مخصصة (إذا اختار المستخدم "يدوي")
        /// </summary>
        [MaxLength(100)]
        public string? CustomPaymentMethod { get; set; }

        // ===== معلومات العميل والتقسيط =====
        public int? CustomerId { get; set; }
        public bool IsInstallment { get; set; } = false;
        public int? InstallmentCount { get; set; }
        public int? InstallmentPeriod { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? RemainingDebt { get; set; }

        // ===== العلاقات =====
        [ForeignKey("CustomerId")]
        public virtual Customer? Customer { get; set; }

        [ForeignKey("DiscountCodeId")]
        public virtual DiscountCode? DiscountCodeObj { get; set; }

        public virtual ICollection<SaleItem> SaleItems { get; set; } = new List<SaleItem>();
    }
}