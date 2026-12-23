using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Pages;

internal static class ExpenseUi
{
    public static string T(string es, string en) => ExpenseText.Choose(es, en);
    public static string Category(ExpenseCategory category) => ExpenseText.Category(category);
    public static string Money(decimal value, string currency) => ExpenseText.Money(value, currency);
    public static Label Text(string text, double size = 14, bool title = false) =>
        title ? EditorialUi.Heading(text, size, size >= 30 ? SemanticHeadingLevel.Level1 : SemanticHeadingLevel.Level2)
            : EditorialUi.Text(text, size);
    public static Border Card(View content) => EditorialUi.Card(content);
    public static void StyleCurrency(Picker picker)
    {
        picker.MinimumHeightRequest = 48;
        picker.SetDynamicResource(Picker.TextColorProperty, "RevInk");
        picker.SetDynamicResource(Picker.TitleColorProperty, "RevMuted");
    }

    public static void ApplyIcon(Button button, ExpenseIcon icon) =>
        button.SetAppTheme<ImageSource>(Microsoft.Maui.Controls.Button.ImageSourceProperty, icon.Day, icon.Night);

    public static Button IconButton(ExpenseIcon icon, string description, Func<Task> action)
    {
        var save = icon == ExpenseIcon.Save;
        var button = Button("", action, save);
        ApplyIcon(button, icon);
        button.WidthRequest = button.HeightRequest = save ? 56 : 48;
        button.CornerRadius = save ? 28 : 24;
        button.Padding = save ? 16 : 12;
        SemanticProperties.SetDescription(button, description);
        ToolTipProperties.SetText(button, description);
        return button;
    }
    public static Button Button(string text, Func<Task> action, bool primary = false)
    {
        var button = new Button { Text = text };
        button.SetDynamicResource(VisualElement.StyleProperty, primary ? "RevPrimary" : "RevTextButton");
        button.Clicked += async (_, _) =>
        {
            button.IsEnabled = false;
            try { await action(); }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Services.ClientDiagnostics.Record("expense_action_failed", exception: error);
                await Shell.Current.DisplayAlertAsync(T("Gastos", "Expenses"), error is ArgumentException or InvalidOperationException
                    ? error.Message : T("No pudimos completar la acción. Tus cambios locales se conservan.", "Could not complete the action. Local changes are retained."), "OK");
            }
            finally { button.IsEnabled = true; }
        };
        return button;
    }
}
