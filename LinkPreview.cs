using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class LinkPreview
    {
        [Key]
        public int Id { get; set; }

        [MaxLength(1000)]
        [Required]
        public string Url { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Title { get; set; }

        [MaxLength(1000)]
        public string? Description { get; set; }

        [MaxLength(1000)]
        public string? Image { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public DateTime LastUsedAt { get; set; } = DateTime.Now;

        // ===== الخصائص الجديدة =====
        [MaxLength(200)]
        public string? Domain { get; set; }

        [MaxLength(500)]
        public string? Favicon { get; set; }
    }
}