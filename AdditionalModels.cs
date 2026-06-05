using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class LoginAttempt
    {
        [Key]
        public int Id { get; set; }

        public string? IpAddress { get; set; }

        public string? Username { get; set; }

        public DateTime AttemptTime { get; set; } = DateTime.Now;

        public bool IsSuccess { get; set; } = false;
    }

    public class ActivityLog
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        [MaxLength(50)]
        public string Action { get; set; } = string.Empty;

        [MaxLength(50)]
        public string? EntityType { get; set; }

        public int? EntityId { get; set; }

        public string? OldData { get; set; }

        public string? NewData { get; set; }

        [MaxLength(45)]
        public string? IpAddress { get; set; }

        public string? UserAgent { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }
}