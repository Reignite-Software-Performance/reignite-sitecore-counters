using Microsoft.AspNetCore.Http;

namespace Reignite.Sitecore.Counters.RenderingHost.Page;

/// <summary>
/// The Layout Service time and error flag accumulated for ONE page request, kept in
/// <see cref="HttpContext.Items"/> under <see cref="ItemsKey"/>. The page middleware creates it;
/// the layout-handler decorator adds to it. Thread-safe: a page may fetch layouts in parallel.
/// </summary>
public sealed class PageLayoutTiming
{
    /// <summary>The <see cref="HttpContext.Items"/> key.</summary>
    public const string ItemsKey = "Reignite.Sitecore.Counters.RenderingHost.PageLayoutTiming";

    private long _layoutTicks;
    private int _layoutCalls;
    private int _hasLayoutErrors;

    /// <summary>Total Layout Service time spent by this request (summed across calls).</summary>
    public TimeSpan LayoutElapsed => TimeSpan.FromTicks(Interlocked.Read(ref _layoutTicks));

    /// <summary>Layout Service calls made by this request.</summary>
    public int LayoutCalls => Volatile.Read(ref _layoutCalls);

    /// <summary>True when any layout call returned errors or threw.</summary>
    public bool HasLayoutErrors => Volatile.Read(ref _hasLayoutErrors) != 0;

    /// <summary>The timing for <paramref name="context"/>, or null when the page middleware is not running.</summary>
    public static PageLayoutTiming? For(HttpContext? context) =>
        context?.Items.TryGetValue(ItemsKey, out var value) == true ? value as PageLayoutTiming : null;

    internal void AddLayoutCall(TimeSpan elapsed, bool failed)
    {
        Interlocked.Add(ref _layoutTicks, elapsed.Ticks);
        Interlocked.Increment(ref _layoutCalls);
        if (failed)
        {
            Volatile.Write(ref _hasLayoutErrors, 1);
        }
    }
}
