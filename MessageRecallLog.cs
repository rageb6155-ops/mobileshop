using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    [Table("MessageRecallLogs")]
    public class MessageRecallLog
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int MessageId { get; set; }

        [Required]
        public int RecalledBy { get; set; }

        public DateTime RecalledAt { get; set; } = DateTime.Now;

        [MaxLength(500)]
        public string? Reason { get; set; }

        [ForeignKey("MessageId")]
        public virtual ChatMessage? Message { get; set; }

        [ForeignKey("RecalledBy")]
        public virtual User? Recaller { get; set; }
    }
}