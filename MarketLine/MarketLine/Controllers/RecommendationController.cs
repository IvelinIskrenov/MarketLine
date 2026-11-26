using System.Security.Claims;
using MarketLine.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketLine.Controllers
{
    [Route("api")]
    public class RecommendationController : Controller
    {
        private readonly IRecommendationService _recommendations;
        private readonly IItemService _items;
        private readonly ILogger<RecommendationController> _logger;

        public RecommendationController(
            IRecommendationService recommendations,
            IItemService items,
            ILogger<RecommendationController> logger)
        {
            _recommendations = recommendations;
            _items = items;
            _logger = logger;
        }

        [HttpGet("products/{productId:int}/similar")]
        public async Task<IActionResult> Similar(int productId, int take = 10)
        {
            if (productId <= 0)
            {
                return BadRequest(new { error = "A valid product id is required." });
            }

            var item = await _items.GetByIdAsync(productId);
            if (item == null || (!item.IsLive && !User.IsInRole("Admin") && !User.IsInRole("admin")))
            {
                return NotFound();
            }

            var result = await _recommendations.GetSimilarAsync(productId, take);
            return Json(result);
        }

        [Authorize]
        [HttpGet("recommendations")]
        public async Task<IActionResult> ForCurrentUser(int take = 10)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized();
            }

            var result = await _recommendations.GetPersonalizedAsync(userId, take);
            return Json(result);
        }

        [Authorize]
        [HttpGet("users/{userId}/recommendations")]
        public async Task<IActionResult> ForUser(string userId, int take = 10)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return BadRequest(new { error = "A valid user id is required." });
            }

            var currentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isAdmin = User.IsInRole("Admin") || User.IsInRole("admin");
            if (!isAdmin && !string.Equals(currentId, userId, StringComparison.Ordinal))
            {
                _logger.LogWarning("Blocked personalized recommendation request for another user.");
                return Forbid();
            }

            var result = await _recommendations.GetPersonalizedAsync(userId, take);
            return Json(result);
        }
    }
}
