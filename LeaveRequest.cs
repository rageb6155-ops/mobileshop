using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class LeaveRequest
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        public DateTime LeaveDate { get; set; }

        [StringLength(50)]
        public string LeaveType { get; set; } = string.Empty; // إجازة، مرض، غياب بدون إذن، تأخير

        [StringLength(500)]
        public string? Reason { get; set; }

        [StringLength(50)]
        public string Status { get; set; } = "pending"; // pending, approved, rejected

        public int? ApprovedBy { get; set; }

        public DateTime? ApprovedAt { get; set; }

        public int? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }

        [ForeignKey("ApprovedBy")]
        public virtual User? Approver { get; set; }

        [ForeignKey("CreatedBy")]
        public virtual User? Creator { get; set; }
    }
}