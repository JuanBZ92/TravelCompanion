namespace TravelCompanion.Mobile.Services;

/// <summary>Reveals room for suggestions without aligning the input to the top.</summary>
internal sealed class SuggestionInputScroller(ScrollView scroll)
{
    private Entry? _entry;
    private View? _content;
    private Thickness _originalPadding;
    private double _bottomSpace;
    private int _generation;

    public void Focus(object? sender, FocusEventArgs args)
    {
        Stop();
        if (sender is not Entry entry) return;
        _entry = entry;
        entry.Unfocused += OnUnfocused;
        scroll.SizeChanged += OnLayoutChanged;
        _content = scroll.Content;
        if (_content is { } content) content.SizeChanged += OnLayoutChanged;
        if (_content is Layout layout) _originalPadding = layout.Padding;
        RequestAdjustment();
    }

    public void Refresh() => RequestAdjustment();

    public void Stop()
    {
        ++_generation;
        if (_entry is { } entry) entry.Unfocused -= OnUnfocused;
        scroll.SizeChanged -= OnLayoutChanged;
        if (_content is { } content) content.SizeChanged -= OnLayoutChanged;
        if (_content is Layout layout && _bottomSpace > 0) layout.Padding = _originalPadding;
        _bottomSpace = 0;
        _content = null;
        _entry = null;
    }

    private void OnUnfocused(object? sender, FocusEventArgs args) => Stop();
    private void OnLayoutChanged(object? sender, EventArgs args) => RequestAdjustment();

    private void RequestAdjustment()
    {
        if (_entry is null) return;
        var generation = ++_generation;
        // Wait for the keyboard and suggestion rows to finish changing the viewport.
        scroll.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(300), async () =>
        {
            if (generation != _generation || _entry is not { IsFocused: true } entry
                || scroll.Handler is null || scroll.Height <= 0) return;
            var top = entry.Y;
            Element? parent = entry.Parent;
            while (parent is VisualElement visual && parent != scroll.Content)
            {
                top += visual.Y;
                parent = visual.Parent;
            }
            if (parent != scroll.Content) return;
            var viewport = scroll.Height;
#if ANDROID
            viewport = Platforms.Android.SuggestionViewport.VisibleHeight(scroll);
#endif
            var target = SuggestionScrollOffset.Calculate(scroll.ScrollY, viewport, top, entry.Height);
            if (_content is Layout layout)
            {
                var bottomSpace = SuggestionScrollOffset.RequiredBottomSpace(
                    scroll.Height, target, layout.DesiredSize.Height - _bottomSpace);
                if (Math.Abs(bottomSpace - _bottomSpace) > 1)
                {
                    // A field near the end needs real content below it; ScrollToAsync otherwise clamps.
                    _bottomSpace = bottomSpace;
                    layout.Padding = new Thickness(_originalPadding.Left, _originalPadding.Top,
                        _originalPadding.Right, _originalPadding.Bottom + bottomSpace);
                    // Bound layouts can absorb padding without firing SizeChanged.
                    // Give the native scroll range a layout pass in either case.
                    await Task.Yield();
                    if (generation != _generation || scroll.Handler is null || !entry.IsFocused) return;
                }
            }
            if (Math.Abs(target - scroll.ScrollY) > 1)
            {
                try { await scroll.ScrollToAsync(0, target, true); }
                catch (ObjectDisposedException) { /* The page closed during the animation. */ }
            }
        });
    }
}
