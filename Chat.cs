using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public enum ChatType
    {
        Private = 0,
        Group = 1
    }

    public class Chat
    {
        [Key]
        public int Id { get; set; }

        [MaxLength(100)]
        public string? Name { get; set; }

        public ChatType Type { get; set; } = ChatType.Private;

        public int CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; }

        // رسالة مثبتة
        public int? PinnedMessageId { get; set; }

        [MaxLength(500)]
        public string? PinnedMessageText { get; set; }

        [MaxLength(100)]
        public string? PinnedMessageSender { get; set; }

        public DateTime? PinnedMessageAt { get; set; }

        // ===== أعمدة الحذف الجديدة =====
        public DateTime? DeletedAt { get; set; }
        public int? DeletedBy { get; set; }

        [ForeignKey("CreatedBy")]
        public virtual User? Creator { get; set; }

        public virtual ICollection<ChatMember> Members { get; set; } = new List<ChatMember>();
        public virtual ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
    }
}