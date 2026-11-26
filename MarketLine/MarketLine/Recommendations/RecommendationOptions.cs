namespace MarketLine.Recommendations
{
    /// <summary>
    /// Field and interaction weights for the content-based engine.
    /// Category, name and description dominate because the catalog mixes
    /// cosmetics, supplements and electronics; brand and tags separate
    /// families such as VitaPlus or Razer without overpowering category.
    /// Price is a weak signal so an expensive laptop is not treated as
    /// similar to an expensive phone only because of the amount.
    /// </summary>
    public class RecommendationOptions
    {
        public const string Section = "Recommendations";

        public double CategoryWeight { get; set; } = 3.0;

        public double NameWeight { get; set; } = 3.0;

        public double DescriptionWeight { get; set; } = 2.0;

        public double BrandWeight { get; set; } = 2.0;

        public double FeaturesWeight { get; set; } = 2.0;

        public double PriceWeight { get; set; } = 0.5;

        public double PurchaseWeight { get; set; } = 3.0;

        public double WishlistWeight { get; set; } = 2.0;

        public double ViewWeight { get; set; } = 1.0;

        public double MinScore { get; set; } = 0.03;

        public int DefaultTake { get; set; } = 10;

        public int MaxTake { get; set; } = 20;

        public int MaxProfileViews { get; set; } = 20;

        public int ClampTake(int? take)
        {
            var value = take ?? DefaultTake;
            if (value < 1)
            {
                value = DefaultTake;
            }

            return Math.Min(value, MaxTake);
        }
    }
}
