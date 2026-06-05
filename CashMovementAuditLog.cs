using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    [Table("CashMovementAuditLogs")]
    public class CashMovementAuditLog
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int MovementId { get; set; }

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
        public DateTime MovementDate { get; set; }

        [Required]
        public int UserId { get; set; }

        [Required]
        [StringLength(100)]
        public string UserName { get; set; } = string.Empty;

        public string? OldDataJson { get; set; }

        public string? NewDataJson { get; set; }

        public string? ChangesDescription { get; set; }

        [Required]
        public DateTime ModifiedAt { get; set; } = DateTime.Now;

        [Required]
        public int ModifiedByUserId { get; set; }

        [Required]
        [StringLength(100)]
        public string ModifiedByUserName { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Notes { get; set; }
    }
}