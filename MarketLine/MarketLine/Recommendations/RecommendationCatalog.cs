namespace MarketLine.Recommendations
{
    public interface IRecommendationCatalog
    {
        bool TryGet(out ContentBasedIndex index);

        ContentBasedIndex Store(ContentBasedIndex index);

        void Invalidate();
    }

    public sealed class RecommendationCatalog : IRecommendationCatalog
    {
        private readonly object _sync = new();
        private ContentBasedIndex? _index;
        private int _version;
        private int _indexVersion = int.MinValue;

        public bool TryGet(out ContentBasedIndex index)
        {
            lock (_sync)
            {
                if (_index != null && _indexVersion == _version)
                {
                    index = _index;
                    return true;
                }
            }

            index = null!;
            return false;
        }

        public ContentBasedIndex Store(ContentBasedIndex index)
        {
            lock (_sync)
            {
                _index = index;
                _indexVersion = _version;
                return index;
            }
        }

        public void Invalidate()
        {
            Interlocked.Increment(ref _version);
        }
    }
}
