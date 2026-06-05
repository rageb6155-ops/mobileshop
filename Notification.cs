using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public enum NotificationType
    {
        Info = 0,
        Success = 1,
        Warning = 2,
        Error = 3,
        Message = 4,
        Reminder = 5,
        Alert = 6
    }

    public enum NotificationPriority
    {
        Low = 0,
        Normal = 1,
        High = 2,
        Urgent = 3
    }

    public class Notification
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        [Required]
        [MaxLength(100)]
        public string Title { get; set; } = string.Empty;

        [Required]
        public string Message { get; set; } = string.Empty;

        public NotificationType Type { get; set; } = NotificationType.Info;

        public NotificationPriority Priority { get; set; } = NotificationPriority.Normal;

        public bool IsRead { get; set; } = false;

        public DateTime? ReadAt { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public string? Link { get; set; }

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }

    public class UserNotificationSetting
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        public bool EnableWhatsApp { get; set; } = true;

        public bool EnableEmail { get; set; } = false;

        public bool EnablePush { get; set; } = true;

        public bool EnableSound { get; set; } = true;

        public string? SelectedSound { get; set; } = "default";

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }
}