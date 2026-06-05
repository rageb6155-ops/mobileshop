using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    [Table("CashMovements")]
    public class CashMovement
    {

        // ========== خصائص ربط الشيفت ==========
        /// <summary>
        /// معرف الشيفت المرتبط بهذه الحركة
        /// </summary>
        public int? ShiftId { get; set; }

        /// <summary>
        /// رقم الشيفت المرتبط بهذه الحركة
        /// </summary>
        [StringLength(50)]
        public string? ShiftNumber { get; set; }

        [Key]
        public int Id { get; set; }

        [Required]
        [StringLength(10)]
        public string MovementType { get; set; } = string.Empty;

        [Required]
        [StringLength(500)]
        public string Description { get; set; } = string.Empty;

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [StringLength(200)]
        public string? PersonName { get; set; }

        [Required]
        public DateTime MovementDate { get; set; } = DateTime.Now;

        [Required]
        public int UserId { get; set; }

        [Required]
        [StringLength(100)]
        public string UserName { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public DateTime? UpdatedAt { get; set; }

        public bool IsDeleted { get; set; } = false;

        public DateTime? DeletedAt { get; set; }

        public int? DeletedBy { get; set; }
    }
}