using System.Text;

namespace MarketLine.Recommendations
{
    public static class ProductText
    {
        private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
        {
            "и", "за", "със", "съ", "с", "на", "от", "до", "във", "в", "въ", "при", "без",
            "по", "към", "като", "или", "но", "да", "не", "си", "се", "ще", "е", "са",
            "този", "тази", "това", "тези", "всеки", "всяка", "тип", "бр", "the", "and",
            "with", "for", "from", "this", "that", "a", "an", "of", "to", "in", "on",
            "mg", "ml", "gb", "ram"
        };

        private static readonly string[] StemSuffixes =
        {
            "ирането", "иране", "иращ", "ацията", "ация", "овете", "ове"
        };

        public static List<string> Tokenize(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return new List<string>();
            }

            var tokens = new List<string>();
            var builder = new StringBuilder();
            foreach (var character in text.Trim().ToLowerInvariant())
            {
                if (char.IsLetter(character) || char.IsDigit(character))
                {
                    builder.Append(character);
                    continue;
                }

                AddToken(tokens, builder);
            }

            AddToken(tokens, builder);
            return tokens;
        }

        public static string PriceBand(decimal price, decimal lowCut, decimal highCut)
        {
            if (price <= lowCut)
            {
                return "low";
            }

            if (price >= highCut)
            {
                return "high";
            }

            return "mid";
        }

        public static (decimal LowCut, decimal HighCut) PriceCuts(IReadOnlyList<decimal> prices)
        {
            if (prices.Count == 0)
            {
                return (0m, 0m);
            }

            var ordered = prices.OrderBy(price => price).ToList();
            var low = ordered[Math.Max(0, ordered.Count / 3)];
            var high = ordered[Math.Min(ordered.Count - 1, (ordered.Count * 2) / 3)];
            if (high < low)
            {
                high = low;
            }

            return (low, high);
        }

        private static void AddToken(List<string> tokens, StringBuilder builder)
        {
            if (builder.Length == 0)
            {
                return;
            }

            var raw = builder.ToString();
            builder.Clear();
            if (raw.Length < 2 || StopWords.Contains(raw))
            {
                return;
            }

            var stemmed = Stem(raw);
            if (stemmed.Length < 2 || StopWords.Contains(stemmed))
            {
                return;
            }

            tokens.Add(stemmed);
        }

        private static string Stem(string token)
        {
            foreach (var suffix in StemSuffixes)
            {
                if (token.Length - suffix.Length >= 4
                    && token.EndsWith(suffix, StringComparison.Ordinal))
                {
                    return token[..^suffix.Length];
                }
            }

            return token;
        }
    }
}
