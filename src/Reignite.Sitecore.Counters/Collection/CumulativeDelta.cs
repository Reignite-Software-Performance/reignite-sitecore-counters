namespace Reignite.Sitecore.Counters.Collection
{
    /// <summary>
    /// Turns a cumulative counter (Sitecore's <c>AmountPerSecondCounter.Value</c>) into a per-tick delta.
    /// </summary>
    /// <remarks>
    /// The first observation is a baseline and yields 0: the lifetime total since app start is not
    /// "this tick". A value lower than the previous one means the counter was reset
    /// (<c>Counters.ResetOnStartup</c>, an admin reset); the new value is then the delta.
    /// </remarks>
    internal sealed class CumulativeDelta
    {
        private long? _last;

        public long Next(long current)
        {
            var last = _last;
            _last = current;

            if (last is null)
            {
                return 0;
            }

            return current >= last.Value ? current - last.Value : current;
        }
    }
}
