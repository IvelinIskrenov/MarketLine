using MarketLine.Models;

namespace MarketLine.Services
{
    public interface IRecommendationService
    {
        Task<RecommendationList> GetSimilarAsync(int productId, int? take = null);

        Task<RecommendationList> GetPersonalizedAsync(string userId, int? take = null);

        Task RecordViewAsync(string userId, int itemId);

        void Invalidate();
    }
}
