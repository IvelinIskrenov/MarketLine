using MarketLine.Models;

namespace MarketLine.Recommendations
{
    public sealed class RecommendationSnapshot
    {
        public int Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public string? Description { get; init; }

        public string? ImageUrl { get; init; }

        public decimal Price { get; init; }

        public decimal DiscountedPrice { get; init; }

        public string Category { get; init; } = string.Empty;

        public string Brand { get; init; } = string.Empty;

        public IReadOnlyList<string> Features { get; init; } = Array.Empty<string>();
    }

    public sealed class ScoredRecommendation
    {
        public RecommendationSnapshot Product { get; init; } = new();

        public double Score { get; init; }

        public List<RecommendationReason> Reasons { get; init; } = new();
    }

    public sealed class ContentBasedIndex
    {
        private readonly RecommendationOptions _options;
        private readonly List<IndexedProduct> _products;

        private ContentBasedIndex(RecommendationOptions options, List<IndexedProduct> products)
        {
            _options = options;
            _products = products;
        }

        public IReadOnlyList<RecommendationSnapshot> Products => _products.Select(product => product.Snapshot).ToList();

        public static ContentBasedIndex Build(
            IEnumerable<RecommendationSnapshot> products,
            RecommendationOptions options)
        {
            var snapshots = products
                .Where(product => product.Id > 0 && !string.IsNullOrWhiteSpace(product.Name))
                .GroupBy(product => product.Id)
                .Select(group => group.First())
                .ToList();

            var cuts = ProductText.PriceCuts(snapshots.Select(product => product.DiscountedPrice).ToList());
            var pending = snapshots.Select(snapshot => CreatePending(snapshot, options, cuts.LowCut, cuts.HighCut)).ToList();
            var documentCount = Math.Max(pending.Count, 1);
            var documentFrequency = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var product in pending)
            {
                foreach (var term in product.TermFrequency.Keys)
                {
                    documentFrequency[term] = documentFrequency.GetValueOrDefault(term) + 1;
                }
            }

            var indexed = new List<IndexedProduct>(pending.Count);
            foreach (var product in pending)
            {
                var vector = new Dictionary<string, float>(StringComparer.Ordinal);
                double length = 0;
                foreach (var (term, termFrequency) in product.TermFrequency)
                {
                    var idf = Math.Log((documentCount + 1.0) / (documentFrequency[term] + 1.0)) + 1.0;
                    var weight = (float)(termFrequency * idf);
                    vector[term] = weight;
                    length += weight * weight;
                }

                var norm = Math.Sqrt(length);
                if (norm > 0)
                {
                    foreach (var key in vector.Keys.ToList())
                    {
                        vector[key] = (float)(vector[key] / norm);
                    }
                }

                indexed.Add(new IndexedProduct
                {
                    Snapshot = product.Snapshot,
                    Vector = vector,
                    NameTokens = product.NameTokens,
                    DescriptionTokens = product.DescriptionTokens,
                    FeatureTags = product.FeatureTags,
                    PriceBand = product.PriceBand
                });
            }

            return new ContentBasedIndex(options, indexed);
        }

        public IReadOnlyList<ScoredRecommendation> SimilarTo(int productId, int take)
        {
            var source = _products.FirstOrDefault(product => product.Snapshot.Id == productId);
            if (source == null)
            {
                return Array.Empty<ScoredRecommendation>();
            }

            return Rank(source.Vector, take, excludeIds: new HashSet<int> { productId }, source);
        }

        public IReadOnlyList<ScoredRecommendation> ForProfile(
            IReadOnlyDictionary<int, double> itemWeights,
            int take)
        {
            var profile = new Dictionary<string, float>(StringComparer.Ordinal);
            var exclude = new HashSet<int>();
            foreach (var (itemId, weight) in itemWeights)
            {
                if (weight <= 0)
                {
                    continue;
                }

                var product = _products.FirstOrDefault(entry => entry.Snapshot.Id == itemId);
                if (product == null)
                {
                    continue;
                }

                exclude.Add(itemId);
                AddScaled(profile, product.Vector, weight);
            }

            if (profile.Count == 0)
            {
                return Array.Empty<ScoredRecommendation>();
            }

            Normalize(profile);
            return Rank(profile, take, exclude, source: null);
        }

        public bool Contains(int productId) => _products.Any(product => product.Snapshot.Id == productId);

        private IReadOnlyList<ScoredRecommendation> Rank(
            Dictionary<string, float> query,
            int take,
            HashSet<int> excludeIds,
            IndexedProduct? source)
        {
            if (take < 1 || query.Count == 0)
            {
                return Array.Empty<ScoredRecommendation>();
            }

            var ranked = new List<ScoredRecommendation>();
            var seen = new HashSet<int>();
            foreach (var candidate in _products)
            {
                var id = candidate.Snapshot.Id;
                if (!seen.Add(id) || excludeIds.Contains(id))
                {
                    continue;
                }

                var score = Dot(query, candidate.Vector);
                if (score < _options.MinScore)
                {
                    continue;
                }

                ranked.Add(new ScoredRecommendation
                {
                    Product = candidate.Snapshot,
                    Score = Math.Round(score, 4, MidpointRounding.AwayFromZero),
                    Reasons = Explain(source, candidate)
                });
            }

            return ranked
                .OrderByDescending(item => item.Score)
                .ThenBy(item => item.Product.Name, StringComparer.CurrentCultureIgnoreCase)
                .Take(take)
                .ToList();
        }

        private List<RecommendationReason> Explain(IndexedProduct? source, IndexedProduct candidate)
        {
            var reasons = new List<RecommendationReason>();
            if (source == null)
            {
                if (!string.IsNullOrWhiteSpace(candidate.Snapshot.Category))
                {
                    reasons.Add(new RecommendationReason { Type = "category", Value = candidate.Snapshot.Category });
                }

                if (!string.IsNullOrWhiteSpace(candidate.Snapshot.Brand))
                {
                    reasons.Add(new RecommendationReason { Type = "brand", Value = candidate.Snapshot.Brand });
                }

                foreach (var tag in candidate.FeatureTags.Take(3))
                {
                    reasons.Add(new RecommendationReason { Type = "feature", Value = tag });
                }

                return reasons;
            }

            if (NamesEqual(source.Snapshot.Category, candidate.Snapshot.Category))
            {
                reasons.Add(new RecommendationReason { Type = "category", Value = candidate.Snapshot.Category });
            }

            if (!string.IsNullOrWhiteSpace(source.Snapshot.Brand)
                && NamesEqual(source.Snapshot.Brand, candidate.Snapshot.Brand))
            {
                reasons.Add(new RecommendationReason { Type = "brand", Value = candidate.Snapshot.Brand });
            }

            foreach (var token in source.NameTokens.Intersect(candidate.NameTokens, StringComparer.Ordinal).Take(3))
            {
                reasons.Add(new RecommendationReason { Type = "name", Value = token });
            }

            foreach (var tag in source.FeatureTags.Intersect(candidate.FeatureTags, StringComparer.OrdinalIgnoreCase).Take(3))
            {
                reasons.Add(new RecommendationReason { Type = "feature", Value = tag });
            }

            var descriptionOverlap = source.DescriptionTokens
                .Intersect(candidate.DescriptionTokens, StringComparer.Ordinal)
                .Take(2)
                .ToList();
            foreach (var token in descriptionOverlap)
            {
                reasons.Add(new RecommendationReason { Type = "description", Value = token });
            }

            if (!string.IsNullOrWhiteSpace(source.PriceBand)
                && source.PriceBand == candidate.PriceBand)
            {
                reasons.Add(new RecommendationReason { Type = "price", Value = candidate.PriceBand });
            }

            return reasons;
        }

        private static PendingProduct CreatePending(
            RecommendationSnapshot snapshot,
            RecommendationOptions options,
            decimal lowCut,
            decimal highCut)
        {
            var nameTokens = ProductText.Tokenize(snapshot.Name);
            var descriptionTokens = ProductText.Tokenize(snapshot.Description);
            var categoryTokens = ProductText.Tokenize(snapshot.Category);
            var brandTokens = ProductText.Tokenize(snapshot.Brand);
            var featureTags = snapshot.Features
                .Where(tag => !string.IsNullOrWhiteSpace(tag))
                .Select(tag => tag.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var featureTokens = featureTags.SelectMany(ProductText.Tokenize).ToList();
            var priceBand = ProductText.PriceBand(snapshot.DiscountedPrice, lowCut, highCut);

            var termFrequency = new Dictionary<string, double>(StringComparer.Ordinal);
            AddTerms(termFrequency, nameTokens, options.NameWeight);
            AddTerms(termFrequency, descriptionTokens, options.DescriptionWeight);
            AddTerms(termFrequency, categoryTokens, options.CategoryWeight);
            AddTerms(termFrequency, brandTokens, options.BrandWeight);
            AddTerms(termFrequency, featureTokens, options.FeaturesWeight);
            if (options.PriceWeight > 0)
            {
                AddTerms(termFrequency, new[] { "цена_" + priceBand }, options.PriceWeight);
            }

            return new PendingProduct
            {
                Snapshot = snapshot,
                TermFrequency = termFrequency,
                NameTokens = nameTokens.ToHashSet(StringComparer.Ordinal),
                DescriptionTokens = descriptionTokens.ToHashSet(StringComparer.Ordinal),
                FeatureTags = featureTags,
                PriceBand = priceBand
            };
        }

        private static void AddTerms(Dictionary<string, double> target, IEnumerable<string> tokens, double weight)
        {
            if (weight <= 0)
            {
                return;
            }

            foreach (var token in tokens)
            {
                target[token] = target.GetValueOrDefault(token) + weight;
            }
        }

        private static void AddScaled(Dictionary<string, float> target, Dictionary<string, float> source, double weight)
        {
            foreach (var (term, value) in source)
            {
                target[term] = target.GetValueOrDefault(term) + (float)(value * weight);
            }
        }

        private static void Normalize(Dictionary<string, float> vector)
        {
            double length = 0;
            foreach (var value in vector.Values)
            {
                length += value * value;
            }

            var norm = Math.Sqrt(length);
            if (norm <= 0)
            {
                return;
            }

            foreach (var key in vector.Keys.ToList())
            {
                vector[key] = (float)(vector[key] / norm);
            }
        }

        private static double Dot(Dictionary<string, float> left, Dictionary<string, float> right)
        {
            var (smaller, larger) = left.Count <= right.Count ? (left, right) : (right, left);
            double sum = 0;
            foreach (var (term, value) in smaller)
            {
                if (larger.TryGetValue(term, out var other))
                {
                    sum += value * other;
                }
            }

            return sum;
        }

        private static bool NamesEqual(string? left, string? right)
        {
            return !string.IsNullOrWhiteSpace(left)
                && !string.IsNullOrWhiteSpace(right)
                && string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private sealed class PendingProduct
        {
            public RecommendationSnapshot Snapshot { get; init; } = new();

            public Dictionary<string, double> TermFrequency { get; init; } = new();

            public HashSet<string> NameTokens { get; init; } = new();

            public HashSet<string> DescriptionTokens { get; init; } = new();

            public List<string> FeatureTags { get; init; } = new();

            public string PriceBand { get; init; } = string.Empty;
        }

        private sealed class IndexedProduct
        {
            public RecommendationSnapshot Snapshot { get; init; } = new();

            public Dictionary<string, float> Vector { get; init; } = new();

            public HashSet<string> NameTokens { get; init; } = new();

            public HashSet<string> DescriptionTokens { get; init; } = new();

            public List<string> FeatureTags { get; init; } = new();

            public string PriceBand { get; init; } = string.Empty;
        }
    }
}
