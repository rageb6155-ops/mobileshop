using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class DiscountCode
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [StringLength(50)]
        public string Code { get; set; } = string.Empty;

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal DiscountValue { get; set; }

        [Required]
        [StringLength(20)]
        public string DiscountType { get; set; } = "percentage";

        [StringLength(500)]
        public string? Reason { get; set; }

        [Required]
        public DateTime StartDate { get; set; }

        [Required]
        public DateTime EndDate { get; set; }

        public int UsageCount { get; set; } = 0;

        public int? MaxUsage { get; set; }

        public bool IsOneTimeUse { get; set; } = true;

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public DateTime? LastUsedAt { get; set; }

        // ===== تغيير UsedBy من string إلى int? =====
        public int? UsedBy { get; set; }  // أصبح int لتتناسب مع User.Id

        public int? InvoiceId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? MinimumOrderAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? MaxDiscountAmount { get; set; }

        [StringLength(1000)]
        public string? Notes { get; set; }

        // ===== الحقول الجديدة =====
        public int? CreatedBy { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; } = false;
        public DateTime? DeletedAt { get; set; }
        public int? DeletedBy { get; set; }
        public bool IsUsed { get; set; } = false;
        public DateTime? UsedAt { get; set; }

        [StringLength(50)]
        public string? SaleNumber { get; set; }

        // ===== العلاقات (الآن كلها int مع int) =====
        [ForeignKey("CreatedBy")]
        public virtual User? CreatedByUser { get; set; }

        [ForeignKey("UpdatedBy")]
        public virtual User? UpdatedByUser { get; set; }

        [ForeignKey("DeletedBy")]
        public virtual User? DeletedByUser { get; set; }

        [ForeignKey("UsedBy")]
        public virtual User? UsedByUser { get; set; }
    }
}