using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class UserDeduction
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        public DateTime DeductionDate { get; set; }

        public decimal Amount { get; set; }

        [StringLength(500)]
        public string Reason { get; set; } = string.Empty;

        public int? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }

        [ForeignKey("CreatedBy")]
        public virtual User? Creator { get; set; }
    }
}