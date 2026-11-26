using System.ComponentModel.DataAnnotations;

namespace MarketLine.Models
{
    public class ProductView
    {
        public int Id { get; set; }

        [Required]
        public string UserId { get; set; } = string.Empty;

        public int ItemId { get; set; }

        public Item? Item { get; set; }

        public DateTime ViewedAt { get; set; } = DateTime.UtcNow;
    }
}
