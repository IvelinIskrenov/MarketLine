using System.Net;
using System.Net.Http.Json;
using MarketLine.Data;
using MarketLine.Models;
using MarketLine.Recommendations;
using MarketLine.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MarketLine.Tests
{
    public class RecommendationTests : IClassFixture<MarketLineFactory>
    {
        private readonly MarketLineFactory _factory;

        public RecommendationTests(MarketLineFactory factory)
        {
            _factory = factory;
        }

        [Fact]
        public void Tokenizer_IgnoresStopWordsAndMissingText()
        {
            Assert.Empty(ProductText.Tokenize(null));
            Assert.Empty(ProductText.Tokenize("   "));
            Assert.Empty(ProductText.Tokenize("и за с the"));
            Assert.Contains("хидрат", ProductText.Tokenize("Хидратиращ крем"));
            Assert.Contains("крем", ProductText.Tokenize("Хидратиращ крем"));
        }

        [Fact]
        public void Index_HandlesEmptyCatalogAndMissingAttributes()
        {
            var options = new RecommendationOptions();
            var empty = ContentBasedIndex.Build(Array.Empty<RecommendationSnapshot>(), options);
            Assert.Empty(empty.SimilarTo(1, 10));

            var sparse = ContentBasedIndex.Build(
                new[]
                {
                    new RecommendationSnapshot { Id = 1, Name = "Крем", Price = 10, DiscountedPrice = 10 },
                    new RecommendationSnapshot { Id = 2, Name = "Крем две", Price = 12, DiscountedPrice = 12 }
                },
                options);

            var similar = sparse.SimilarTo(1, 10);
            Assert.DoesNotContain(similar, item => item.Product.Id == 1);
            Assert.Equal(similar.Count, similar.Select(item => item.Product.Id).Distinct().Count());
        }

        [Fact]
        public void Index_RanksSameCategoryHigherAndExcludesSource()
        {
            var options = new RecommendationOptions();
            var index = ContentBasedIndex.Build(
                new[]
                {
                    Face("1", "Хидратиращ крем за лице", "DermaLine", "Хидратация, За лице", 24.90m),
                    Face("2", "Крем за хидратиране", "AquaDerm", "Хидратация, За лице", 16.50m),
                    Face("3", "Серум с витамин C", "GlowLab", "Серум, За лице", 36.90m),
                    Supplement("4", "Витамин C 1000 mg", "VitaPlus", "Имунитет", 15.90m),
                    Phone("5", "iPhone 18 Pro", "Apple", "OLED, 5G", 2499m)
                },
                options);

            var similar = index.SimilarTo(1, 10);
            Assert.DoesNotContain(similar, item => item.Product.Id == 1);
            Assert.Equal(similar.Count, similar.Select(item => item.Product.Id).Distinct().Count());
            Assert.Equal("Крем за хидратиране", similar[0].Product.Name);
            Assert.True(similar[0].Score >= similar[^1].Score);
            Assert.DoesNotContain(similar.Take(2), item => item.Product.Name == "iPhone 18 Pro");
            Assert.Contains(similar[0].Reasons, reason => reason.Type == "category" && reason.Value == "Лице");
        }

        [Fact]
        public void Index_IdenticalVectorsHaveScoreOne()
        {
            var options = new RecommendationOptions { MinScore = 0 };
            var cloneA = Face("1", "Един и същ крем", "SameBrand", "Хидратация", 20m);
            var cloneB = Face("2", "Един и същ крем", "SameBrand", "Хидратация", 20m);
            var index = ContentBasedIndex.Build(new[] { cloneA, cloneB }, options);
            var similar = index.SimilarTo(1, 1);
            Assert.Single(similar);
            Assert.InRange(similar[0].Score, 0.99, 1.01);
        }

        [Fact]
        public async Task SimilarApi_ReturnsRankedLiveProducts()
        {
            var client = _factory.CreateAppClient();
            var cream = await FindItemAsync("Хидратиращ крем за лице");

            var missing = await client.GetAsync("/api/products/999999/similar");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

            var invalid = await client.GetAsync("/api/products/0/similar");
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

            var response = await client.GetAsync("/api/products/" + cream.id + "/similar?take=10");
            response.EnsureSuccessStatusCode();
            var payload = await response.Content.ReadFromJsonAsync<RecommendationList>();
            Assert.NotNull(payload);
            Assert.Equal(cream.id, payload.ProductId);
            Assert.NotEmpty(payload.Items);
            Assert.DoesNotContain(payload.Items, item => item.ProductId == cream.id);
            Assert.Equal(payload.Items.Count, payload.Items.Select(item => item.ProductId).Distinct().Count());
            Assert.Contains(payload.Items, item => item.Name == "Крем за хидратиране");
            Assert.DoesNotContain(payload.Items.Take(3), item => item.Name == "iPhone 18 Pro");
            Assert.All(payload.Items, item =>
            {
                Assert.False(string.IsNullOrWhiteSpace(item.Name));
                Assert.True(item.Score > 0);
                Assert.True(item.Price > 0);
            });
            Assert.True(payload.Items[0].Score >= payload.Items[^1].Score);
        }

        [Fact]
        public async Task Details_ShowsSimilarProductsWithoutTheCurrentItem()
        {
            var client = _factory.CreateAppClient();
            var cream = await FindItemAsync("Хидратиращ крем за лице");
            var response = await client.GetAsync("/Item/Details/" + cream.id);
            response.EnsureSuccessStatusCode();
            var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

            Assert.Contains("Подобни продукти", html);
            Assert.Contains("Крем за хидратиране", html);
            Assert.DoesNotContain("/Item/Details/" + cream.id + "\" class=\"text-decoration-none text-dark\">Хидратиращ крем за лице", html);
        }

        [Fact]
        public async Task PersonalizedApi_UsesPurchasesAndBlocksOtherUsers()
        {
            var anonymous = _factory.CreateAppClient();
            var anonymousResponse = await anonymous.GetAsync("/api/recommendations");
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

            await SeedPurchaseAsync(MarketLineFactory.CustomerEmail, "Витамин C 1000 mg", 2);

            var client = await LoginAsync(MarketLineFactory.CustomerEmail, MarketLineFactory.CustomerPassword);
            using (var scope = _factory.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
                var customer = await users.FindByEmailAsync(MarketLineFactory.CustomerEmail);
                Assert.NotNull(customer);

                var forbidden = await client.GetAsync("/api/users/not-this-user/recommendations");
                Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

                var byUser = await client.GetAsync("/api/users/" + customer.Id + "/recommendations?take=10");
                byUser.EnsureSuccessStatusCode();
                var payload = await byUser.Content.ReadFromJsonAsync<RecommendationList>();
                Assert.NotNull(payload);
                Assert.True(payload.HasProfile);
                Assert.DoesNotContain(payload.Items, item => item.Name == "Витамин C 1000 mg");
                Assert.Contains(payload.Items, item => item.Name == "Омега-3 капсули");
            }

            var current = await client.GetAsync("/api/recommendations");
            current.EnsureSuccessStatusCode();
            var currentPayload = await current.Content.ReadFromJsonAsync<RecommendationList>();
            Assert.NotNull(currentPayload);
            Assert.Contains(currentPayload.Items, item => item.Name == "Омега-3 капсули");

            var catalog = await client.GetAsync("/Item");
            catalog.EnsureSuccessStatusCode();
            var catalogHtml = WebUtility.HtmlDecode(await catalog.Content.ReadAsStringAsync());
            Assert.Contains("Препоръчано за вас", catalogHtml);
            Assert.Contains("Омега-3 капсули", catalogHtml);
        }

        [Fact]
        public async Task Details_RecordsAuthenticatedProductView()
        {
            var cream = await FindItemAsync("Хидратиращ крем за лице");
            var client = await LoginAsync(MarketLineFactory.OtherEmail, MarketLineFactory.OtherPassword);
            var details = await client.GetAsync("/Item/Details/" + cream.id);
            details.EnsureSuccessStatusCode();

            using var scope = _factory.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var user = await users.FindByEmailAsync(MarketLineFactory.OtherEmail);
            var db = scope.ServiceProvider.GetRequiredService<MarketLineDbContext>();
            Assert.True(await db.ProductViews.AnyAsync(view => view.UserId == user!.Id && view.ItemId == cream.id));
        }

        [Fact]
        public async Task Service_RebuildsAfterProductChange()
        {
            using var scope = _factory.CreateScope();
            var items = scope.ServiceProvider.GetRequiredService<IItemService>();
            var recommendations = scope.ServiceProvider.GetRequiredService<IRecommendationService>();
            var cream = await FindItemAsync("Хидратиращ крем за лице");

            var before = await recommendations.GetSimilarAsync(cream.id, 10);
            Assert.DoesNotContain(before.Items, item => item.Name == "Тестов крем за лице");

            var created = new Item
            {
                name = "Тестов крем за лице",
                description = "Хидратиращ крем за лице за тестове на препоръки.",
                price = 19.90m,
                imageUrl = "https://example.com/test-cream.jpg",
                CategoryId = cream.CategoryId,
                stock_quantity = 5,
                Brand = "DermaLine",
                Features = "Хидратация, За лице, Дневен"
            };
            await items.CreateItemAsync(created);

            try
            {
                var after = await recommendations.GetSimilarAsync(cream.id, 10);
                Assert.Contains(after.Items, item => item.Name == "Тестов крем за лице");
            }
            finally
            {
                using var cleanup = _factory.CreateScope();
                var db = cleanup.ServiceProvider.GetRequiredService<MarketLineDbContext>();
                var leftover = await db.Items.FirstOrDefaultAsync(item => item.name == "Тестов крем за лице");
                if (leftover != null)
                {
                    await cleanup.ServiceProvider.GetRequiredService<IItemService>().DeleteItemAsync(leftover.id);
                }
            }
        }

        private async Task<HttpClient> LoginAsync(string email, string password)
        {
            var client = _factory.CreateAppClient();
            var token = await FormRequest.GetAntiForgeryTokenAsync(client, "/Account/Login");
            var response = await client.PostAsync("/Account/Login", FormRequest.Create(
                token,
                ("Email", email),
                ("Password", password),
                ("RememberMe", "false")));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            return client;
        }

        private async Task<Item> FindItemAsync(string name)
        {
            using var scope = _factory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MarketLineDbContext>();
            return await db.Items.AsNoTracking().FirstAsync(item => item.name == name);
        }

        private async Task SeedPurchaseAsync(string email, string itemName, int quantity)
        {
            using var scope = _factory.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var db = scope.ServiceProvider.GetRequiredService<MarketLineDbContext>();
            var owner = await users.FindByEmailAsync(email);
            Assert.NotNull(owner);
            var item = await db.Items.FirstAsync(current => current.name == itemName);

            db.Orders.Add(new Order
            {
                OrderNumber = "ML-REC-" + Guid.NewGuid().ToString("N")[..8],
                UserId = owner.Id,
                CreatedAt = DateTime.UtcNow,
                Status = OrderStatuses.Confirmed,
                PaymentStatus = PaymentStatuses.Pending,
                FirstName = owner.FirstName,
                LastName = owner.LastName,
                Email = owner.Email ?? email,
                Phone = "0888123456",
                Address = "ул. Препоръки 1",
                City = "София",
                PostalCode = "1000",
                Courier = "Спиди",
                DeliveryMethod = "до адрес",
                PaymentMethod = "наложен платеж",
                SubTotal = item.price * quantity,
                Shipping = 5.99m,
                Total = item.price * quantity + 5.99m,
                Lines =
                {
                    new OrderLine
                    {
                        ItemId = item.id,
                        Name = item.name!,
                        ImageUrl = item.imageUrl,
                        UnitPrice = item.price,
                        Quantity = quantity
                    }
                }
            });
            await db.SaveChangesAsync();
        }

        private static RecommendationSnapshot Face(string id, string name, string brand, string features, decimal price)
        {
            return Product(int.Parse(id), name, "Лек крем за лице.", brand, "Лице", features, price);
        }

        private static RecommendationSnapshot Supplement(string id, string name, string brand, string features, decimal price)
        {
            return Product(int.Parse(id), name, "Хранителна добавка.", brand, "Хранително добавки", features, price);
        }

        private static RecommendationSnapshot Phone(string id, string name, string brand, string features, decimal price)
        {
            return Product(int.Parse(id), name, "Смартфон с камера.", brand, "Смартфони", features, price);
        }

        private static RecommendationSnapshot Product(
            int id,
            string name,
            string description,
            string brand,
            string category,
            string features,
            decimal price)
        {
            return new RecommendationSnapshot
            {
                Id = id,
                Name = name,
                Description = description,
                ImageUrl = "/images/no-image.png",
                Price = price,
                DiscountedPrice = price,
                Brand = brand,
                Category = category,
                Features = features.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            };
        }
    }
}
