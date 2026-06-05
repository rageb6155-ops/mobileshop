using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class ChatRating
    {
        [Key]
        public int Id { get; set; }

        public int ChatId { get; set; }

        public int UserId { get; set; }

        [Range(1, 5)]
        public int Rating { get; set; }

        [MaxLength(1000)]
        public string? Comment { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("ChatId")]
        public virtual Chat? Chat { get; set; }

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }
}