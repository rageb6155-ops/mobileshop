using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class ScheduledMessage
    {
        [Key]
        public int Id { get; set; }

        public int ChatId { get; set; }

        public int SenderId { get; set; }

        [Required]
        public string Message { get; set; } = string.Empty;

        public DateTime SendAt { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public bool IsSent { get; set; } = false;

        [ForeignKey("ChatId")]
        public virtual Chat? Chat { get; set; }

        [ForeignKey("SenderId")]
        public virtual User? Sender { get; set; }
    }
}