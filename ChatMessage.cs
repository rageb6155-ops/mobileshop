using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class ChatMessage
    {
        [Key]
        public int Id { get; set; }

        public int ChatId { get; set; }

        public int SenderId { get; set; }

        [Required]
        public string Message { get; set; } = string.Empty;

        [MaxLength(50)]
        public string MessageType { get; set; } = "text";

        public DateTime SentAt { get; set; }

        public bool IsRead { get; set; } = false;

        public DateTime? ReadAt { get; set; }

        [MaxLength(500)]
        public string? AttachmentUrl { get; set; }

        public bool IsDelivered { get; set; } = false;

        public DateTime? DeliveredAt { get; set; }

        public bool IsDeleted { get; set; } = false;

        public bool DeletedForEveryone { get; set; } = false;

        // ===== أعمدة الحذف المحلي الجديدة =====
        public int? DeletedByUserId { get; set; }
        public DateTime? DeletedAtLocal { get; set; }

        // ===== أعمدة حالة الإرسال الجديدة =====
        [MaxLength(50)]
        public string DeliveryStatus { get; set; } = "pending";

        // الرد على رسالة
        public int? ReplyToMessageId { get; set; }

        [MaxLength(500)]
        public string? ReplyToMessageText { get; set; }

        [MaxLength(100)]
        public string? ReplyToSenderName { get; set; }

        // التسجيل الصوتي
        [MaxLength(500)]
        public string? VoiceNoteUrl { get; set; }

        public int? VoiceNoteDuration { get; set; }

        [ForeignKey("ChatId")]
        public virtual Chat? Chat { get; set; }

        [ForeignKey("SenderId")]
        public virtual User? Sender { get; set; }

        [ForeignKey("ReplyToMessageId")]
        public virtual ChatMessage? ReplyToMessage { get; set; }

        public virtual ICollection<MessageReaction> Reactions { get; set; } = new List<MessageReaction>();
    }
}