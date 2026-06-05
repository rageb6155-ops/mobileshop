using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class ChatMember
    {
        [Key]
        public int Id { get; set; }

        public int ChatId { get; set; }

        public int UserId { get; set; }

        public DateTime JoinedAt { get; set; }

        public DateTime? LastSeenAt { get; set; }

        public bool IsPinned { get; set; } = false;

        // كتم المستخدم في المجموعة
        public bool IsMuted { get; set; } = false;
        public DateTime? MutedUntil { get; set; }

        // ===== أعمدة الحذف الجديدة =====
        public DateTime? DeletedAt { get; set; }
        public int? DeletedBy { get; set; }

        [ForeignKey("ChatId")]
        public virtual Chat? Chat { get; set; }

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }
}