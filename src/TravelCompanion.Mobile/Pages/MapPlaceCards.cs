using TravelCompanion.Mobile.ViewModels;
using static TravelCompanion.Mobile.Pages.EditorialUi;

namespace TravelCompanion.Mobile.Pages;

// Inline cards share the existing sheet, so a swipe never replaces the map or its camera.
internal static class MapPlaceCards
{
    internal static View Create<T>(IReadOnlyList<T> rows, int selected, Func<T, string> title,
        Func<T, string> subtitle, Func<T, Task> open, Action close)
    {
        var index = Math.Max(0, selected);
        var content = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(12, 0) };
        var name = Heading("", 22, SemanticHeadingLevel.Level2);
        var meta = Text("", 14);
        var detail = Button(TextResource("MapDetailsAction"), () => open(rows[index]));
        var actions = new Grid { ColumnDefinitions = { new(48), new(48), new(GridLength.Star), new(48) } };
        var previous = Icon("rev_chevron.png", TextResource("UxPreviousPlace"), () => Move(-1));
        var next = Icon("rev_chevron.png", TextResource("UxNextPlace"), () => Move(1));
        var exit = Icon("rev_close.png", TextResource("ExploreClose"), () => { close(); return Task.CompletedTask; });
        previous.Rotation = 180;
        foreach (var arrow in new[] { previous, next })
            arrow.SetAppTheme<ImageSource>(ImageButton.SourceProperty, "rev_chevron.png", "rev_chevron_night.png");
        exit.SetAppTheme<ImageSource>(ImageButton.SourceProperty, "rev_close.png", "rev_close_night.png");
        actions.Add(previous);
        actions.Add(next, 1);
        actions.Add(exit, 3);
        content.Add(actions);
        content.Add(name);
        content.Add(meta);
        content.Add(detail);
        foreach (var direction in new[] { SwipeDirection.Left, SwipeDirection.Right })
        {
            var swipe = new SwipeGestureRecognizer { Direction = direction };
            swipe.Swiped += (_, _) => Move(direction == SwipeDirection.Left ? 1 : -1);
            content.GestureRecognizers.Add(swipe);
        }
        Move(0);
        return Card(new ScrollView { Content = content }, 6);

        Task Move(int delta)
        {
            index = MarkerZoom.Step(index, delta, rows.Count);
            name.Text = title(rows[index]);
            meta.Text = subtitle(rows[index]);
            SemanticProperties.SetDescription(detail, $"{detail.Text} · {name.Text}");
            return Task.CompletedTask;
        }
    }
}
