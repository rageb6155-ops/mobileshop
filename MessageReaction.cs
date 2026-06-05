using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class MessageReaction
    {
        [Key]
        public int Id { get; set; }

        public int MessageId { get; set; }

        public int UserId { get; set; }

        [MaxLength(10)]
        public string Reaction { get; set; } = string.Empty;

        public DateTime ReactedAt { get; set; } = DateTime.Now;

        [ForeignKey("MessageId")]
        public virtual ChatMessage? Message { get; set; }

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }

    public static class ReactionTypes
    {
        public const string Like = "👍";
        public const string Love = "❤️";
        public const string Laugh = "😂";
        public const string Wow = "😮";
        public const string Sad = "😢";
        public const string Angry = "😡";

        public static readonly List<string> All = new() { Like, Love, Laugh, Wow, Sad, Angry };
    }
}