using System.Globalization;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Pages;

internal static class ExpenseUi
{
    public static Color Ink => EditorialUi.Ink;
    public static Color Muted => EditorialUi.Muted;
    public static Color Gold => EditorialUi.Gold;
    public static Color Paper => EditorialUi.Paper;
    public static bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    public static string T(string es, string en) => English ? en : es;
    public static string GroupTitle(bool byDay) => byDay ? T("Por día", "By day") : T("Por categoría", "By category");
    public static string Category(ExpenseCategory category) => category switch
    {
        ExpenseCategory.Food => T("Comidas", "Food"), ExpenseCategory.Drinks => T("Café y bebidas", "Drinks"),
        ExpenseCategory.Transport => T("Transporte", "Transport"), ExpenseCategory.Accommodation => T("Alojamiento", "Lodging"),
        ExpenseCategory.Flights => T("Vuelos", "Flights"), ExpenseCategory.Activities => T("Actividades", "Activities"),
        ExpenseCategory.Shopping => T("Compras", "Shopping"), _ => T("Otros", "Other")
    };
    public static string Icon(ExpenseCategory category) => $"expense_{category.ToString().ToLowerInvariant()}.svg";
    public static string Money(decimal value, string currency) =>
        $"{value.ToString("N" + ExpensePolicy.Digits(currency), CultureInfo.CurrentCulture)} {(currency == "JPY" ? "¥" : currency)}";
    public static Label Text(string text, double size = 14, bool title = false)
    {
        var label = EditorialUi.Text(text, size);
        if (title) { label.FontFamily = "serif"; label.TextColor = Ink; label.LineHeight = 1.05; }
        return label;
    }
    public static Border Card(View content) => EditorialUi.Card(content);
    public static Button IconButton(string source, string description, Func<Task> action)
    {
        var button = Button("", action);
        button.ImageSource = source;
        button.WidthRequest = 48; button.HeightRequest = 48; button.Padding = 12;
        SemanticProperties.SetDescription(button, description);
        ToolTipProperties.SetText(button, description);
        return button;
    }
    public static Button Button(string text, Func<Task> action, bool primary = false)
    {
        var button = new Button { Text = text,
            Style = (Style)Application.Current!.Resources[primary ? "KyotoPrimary" : "KyotoTextAction"] };
        button.Clicked += async (_, _) =>
        {
            if (!button.IsEnabled) return;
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
