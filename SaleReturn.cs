using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class SaleReturn
    {
        [Key]
        public int Id { get; set; }

        public int SaleId { get; set; }

        [Required]
        [StringLength(50)]
        public string ReturnNumber { get; set; } = null!;

        public DateTime ReturnDate { get; set; }

        public int ReturnedBy { get; set; }

        [StringLength(500)]
        public string? Reason { get; set; }

        public decimal OriginalTotalAmount { get; set; }

        public decimal OriginalPaidAmount { get; set; }

        public decimal OriginalRemainingAmount { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        // Navigation Properties
        [ForeignKey("SaleId")]
        public virtual Sale? Sale { get; set; }

        [ForeignKey("ReturnedBy")]
        public virtual User? Returner { get; set; }
    }
}