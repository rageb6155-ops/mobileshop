using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MobileShopSystem.Models
{
    public class DailyClosingMachine
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "يجب إدخال اسم الماكينة")]
        public string MachineName { get; set; } = "Unknown";

        [Required(ErrorMessage = "يجب إدخال رصيد الماكينة")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal Balance { get; set; } = 0m;

        // ✅ الرصيد الختامي (يتم إدخاله يدوياً عند إغلاق الشيفت)
        [Column(TypeName = "decimal(18,2)")]
        public decimal? EndBalance { get; set; }

        // ✅ المستهلك (يتم حسابه تلقائياً: الافتتاحي - الختامي)
        [Column(TypeName = "decimal(18,2)")]
        public decimal? Consumed { get; set; }

        [Required]
        public int DailyClosingId { get; set; }

        [ForeignKey("DailyClosingId")]
        public DailyClosing DailyClosing { get; set; } = null!;
    }
}