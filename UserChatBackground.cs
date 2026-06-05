using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class UserChatBackground
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        [MaxLength(50)]
        public string BackgroundTheme { get; set; } = "default";

        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }

    public static class BackgroundThemes
    {
        public const string Default = "default";
        public const string Dark = "dark";
        public const string Light = "light";
        public const string Nature = "nature";
        public const string Ocean = "ocean";
        public const string Sunset = "sunset";

        public static readonly Dictionary<string, string> Styles = new()
        {
            [Default] = "linear-gradient(135deg, #667eea20 0%, #764ba220 100%)",
            [Dark] = "#1a1a2e",
            [Light] = "#f0f2f5",
            [Nature] = "url('/images/nature-bg.jpg')",
            [Ocean] = "url('/images/ocean-bg.jpg')",
            [Sunset] = "url('/images/sunset-bg.jpg')"
        };
    }
}