using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class DailyClosing
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "يجب إدخال تاريخ الإغلاق")]
        public DateTime ClosingDate { get; set; } = DateTime.Now;

        [Required(ErrorMessage = "يجب إدخال الرصيد النقدي")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal CashLeft { get; set; } = 0m;

        [Required(ErrorMessage = "يجب إدخال قيمة الفضة")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal CoinsAmount { get; set; } = 0m;

        [Required]
        public string CreatedBy { get; set; } = "Unknown";

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public string? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public bool IsDeleted { get; set; } = false;
        public bool IsEdited { get; set; } = false;

        public string? PreviousDataJson { get; set; }

        [NotMapped]
        public DailyClosingSnapshot? PreviousData
        {
            get => !string.IsNullOrEmpty(PreviousDataJson)
                   ? JsonSerializer.Deserialize<DailyClosingSnapshot>(PreviousDataJson)
                   : null;
            set => PreviousDataJson = value != null ? JsonSerializer.Serialize(value) : null;
        }

        // ========== خصائص نظام الشيفتات ==========
        [MaxLength(50)]
        public string? ShiftNumber { get; set; }

        public DateTime? ShiftStartTime { get; set; }
        public DateTime? ShiftEndTime { get; set; }
        [MaxLength(50)]
        public string? Status { get; set; } = "نشط";

        // ========== إحصائيات الشيفت ==========
        [Column(TypeName = "decimal(18,2)")]
        public decimal? TotalSales { get; set; } = 0m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal? TotalCashIn { get; set; } = 0m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal? TotalCashOut { get; set; } = 0m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal? NetCash { get; set; } = 0m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal? TotalPhysical { get; set; } = 0m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Difference { get; set; } = 0m;

        [MaxLength(20)]
        public string? DifferenceType { get; set; }

        // ========== معلومات الإغلاق ==========
        public int? ClosedByUserId { get; set; }

        [MaxLength(100)]
        public string? ClosedByUserName { get; set; }

        [MaxLength(500)]
        public string? UsersInShift { get; set; }

        // ========== خصائص التعديلات اليدوية ==========
        [Column(TypeName = "decimal(18,2)")]
        public decimal? ManualCashAdjustment { get; set; } = 0m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal? ManualCoinsAdjustment { get; set; } = 0m;

        [MaxLength(500)]
        public string? ManualAdjustmentReason { get; set; }

        public DateTime? LastManualAdjustmentAt { get; set; }

        [MaxLength(100)]
        public string? LastManualAdjustmentBy { get; set; }
        [NotMapped]
        public decimal AdjustedCashLeft => CashLeft + (ManualCashAdjustment ?? 0m);

        [NotMapped]
        public decimal AdjustedCoinsAmount => CoinsAmount + (ManualCoinsAdjustment ?? 0m);

        // Navigation property
        public ICollection<DailyClosingMachine> Machines { get; set; } = new List<DailyClosingMachine>();
    }

    public class DailyClosingSnapshot
    {
        public decimal CashLeft { get; set; }
        public decimal CoinsAmount { get; set; }
        public List<DailyClosingMachine> Machines { get; set; } = new List<DailyClosingMachine>();
    }
}