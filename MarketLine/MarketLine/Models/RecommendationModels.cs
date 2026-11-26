using System.Text.Json.Serialization;

namespace MarketLine.Models
{
    public class RecommendationReason
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;

        [JsonPropertyName("value")]
        public string Value { get; set; } = string.Empty;
    }

    public class RecommendationItem
    {
        [JsonPropertyName("productId")]
        public int ProductId { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("imageUrl")]
        public string? ImageUrl { get; set; }

        [JsonPropertyName("price")]
        public decimal Price { get; set; }

        [JsonPropertyName("discountedPrice")]
        public decimal DiscountedPrice { get; set; }

        [JsonPropertyName("score")]
        public double Score { get; set; }

        [JsonPropertyName("reasons")]
        public List<RecommendationReason> Reasons { get; set; } = new();
    }

    public class RecommendationList
    {
        [JsonPropertyName("productId")]
        public int? ProductId { get; set; }

        [JsonPropertyName("userId")]
        public string? UserId { get; set; }

        [JsonPropertyName("take")]
        public int Take { get; set; }

        [JsonPropertyName("hasProfile")]
        public bool HasProfile { get; set; }

        [JsonPropertyName("items")]
        public List<RecommendationItem> Items { get; set; } = new();
    }
}
