using MarketLine.Data;
using MarketLine.Models;
using MarketLine.Recommendations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketLine.Services
{
    public class RecommendationService : IRecommendationService
    {
        private readonly MarketLineDbContext _context;
        private readonly IRecommendationCatalog _catalog;
        private readonly RecommendationOptions _options;
        private readonly ILogger<RecommendationService> _logger;

        public RecommendationService(
            MarketLineDbContext context,
            IRecommendationCatalog catalog,
            IOptions<RecommendationOptions> options,
            ILogger<RecommendationService> logger)
        {
            _context = context;
            _catalog = catalog;
            _options = options.Value;
            _logger = logger;
        }

        public async Task<RecommendationList> GetSimilarAsync(int productId, int? take = null)
        {
            var limit = _options.ClampTake(take);
            var response = new RecommendationList { ProductId = productId, Take = limit };
            if (productId <= 0)
            {
                return response;
            }

            var index = await GetIndexAsync();
            if (!index.Contains(productId))
            {
                return response;
            }

            response.Items = Map(index.SimilarTo(productId, limit));
            return response;
        }

        public async Task<RecommendationList> GetPersonalizedAsync(string userId, int? take = null)
        {
            var limit = _options.ClampTake(take);
            var response = new RecommendationList { UserId = userId, Take = limit };
            if (string.IsNullOrWhiteSpace(userId))
            {
                return response;
            }

            var weights = await BuildProfileWeightsAsync(userId);
            response.HasProfile = weights.Count > 0;
            if (!response.HasProfile)
            {
                return response;
            }

            var index = await GetIndexAsync();
            response.Items = Map(index.ForProfile(weights, limit));
            return response;
        }

        public async Task RecordViewAsync(string userId, int itemId)
        {
            if (string.IsNullOrWhiteSpace(userId) || itemId <= 0)
            {
                return;
            }

            var exists = await _context.Items.AsNoTracking().AnyAsync(item => item.id == itemId);
            if (!exists)
            {
                return;
            }

            _context.ProductViews.Add(new ProductView
            {
                UserId = userId,
                ItemId = itemId,
                ViewedAt = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();
        }

        public void Invalidate()
        {
            _catalog.Invalidate();
            _logger.LogInformation("Recommendation index invalidated.");
        }

        private async Task<ContentBasedIndex> GetIndexAsync()
        {
            if (_catalog.TryGet(out var cached))
            {
                return cached;
            }

            var items = await _context.Items
                .AsNoTracking()
                .Include(item => item.category)
                .WhereLive()
                .ToListAsync();

            var snapshots = items.Select(ToSnapshot).ToList();
            var index = ContentBasedIndex.Build(snapshots, _options);
            _logger.LogInformation("Built content-based recommendation index for {Count} live products.", snapshots.Count);
            return _catalog.Store(index);
        }

        private async Task<Dictionary<int, double>> BuildProfileWeightsAsync(string userId)
        {
            var weights = new Dictionary<int, double>();

            var purchases = await _context.OrderLines
                .AsNoTracking()
                .Where(line =>
                    line.Order != null
                    && line.Order.UserId == userId
                    && line.Order.Status != OrderStatuses.Cancelled
                    && line.ItemId > 0)
                .Select(line => new { line.ItemId, line.Quantity })
                .ToListAsync();

            foreach (var purchase in purchases)
            {
                var quantity = Math.Max(purchase.Quantity, 1);
                AddWeight(weights, purchase.ItemId, _options.PurchaseWeight * (1 + Math.Log(quantity)));
            }

            var wishlist = await _context.WishlistItems
                .AsNoTracking()
                .Where(item => item.UserId == userId)
                .Select(item => item.ItemId)
                .ToListAsync();

            foreach (var itemId in wishlist.Distinct())
            {
                AddWeight(weights, itemId, _options.WishlistWeight);
            }

            var views = await _context.ProductViews
                .AsNoTracking()
                .Where(view => view.UserId == userId)
                .OrderByDescending(view => view.ViewedAt)
                .Take(_options.MaxProfileViews * 3)
                .ToListAsync();

            foreach (var itemId in views.Select(view => view.ItemId).Distinct().Take(_options.MaxProfileViews))
            {
                var count = views.Count(view => view.ItemId == itemId);
                AddWeight(weights, itemId, _options.ViewWeight * Math.Min(count, 5));
            }

            return weights;
        }

        private static void AddWeight(Dictionary<int, double> weights, int itemId, double value)
        {
            if (itemId <= 0 || value <= 0)
            {
                return;
            }

            weights[itemId] = weights.GetValueOrDefault(itemId) + value;
        }

        private static RecommendationSnapshot ToSnapshot(Item item)
        {
            return new RecommendationSnapshot
            {
                Id = item.id,
                Name = item.name ?? string.Empty,
                Description = item.description,
                ImageUrl = item.imageUrl,
                Price = item.price,
                DiscountedPrice = item.DiscountedPrice,
                Category = item.category?.Name ?? string.Empty,
                Brand = item.Brand ?? string.Empty,
                Features = item.FeatureTags
            };
        }

        private static List<RecommendationItem> Map(IReadOnlyList<ScoredRecommendation> ranked)
        {
            return ranked.Select(entry => new RecommendationItem
            {
                ProductId = entry.Product.Id,
                Name = entry.Product.Name,
                ImageUrl = entry.Product.ImageUrl,
                Price = entry.Product.Price,
                DiscountedPrice = entry.Product.DiscountedPrice,
                Score = entry.Score,
                Reasons = entry.Reasons
            }).ToList();
        }
    }
}
