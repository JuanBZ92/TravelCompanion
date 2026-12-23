using System.Globalization;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

// Async callbacks can still have the culture captured before the language switch.
internal static class ExpenseText
{
    public static CultureInfo Culture => LocalizationResourceManager.Instance.CurrentCulture;
    public static string Choose(string es, string en) => Culture.TwoLetterISOLanguageName == "es" ? es : en;
    public static string Add => Choose("+ Agregar gasto", "+ Add expense");
    public static string Retry => Choose("Reintentar", "Retry");
    public static string Total(bool daily) => daily
        ? Choose("Total del día", "Day total") : Choose("Total del viaje", "Trip total");

    public static string Category(ExpenseCategory category) => category switch
    {
        ExpenseCategory.Food => Choose("Comida", "Food"), ExpenseCategory.Drinks => Choose("Café y bebidas", "Drinks"),
        ExpenseCategory.Transport => Choose("Transporte", "Transport"), ExpenseCategory.Accommodation => Choose("Alojamiento", "Lodging"),
        ExpenseCategory.Flights => Choose("Vuelos", "Flights"), ExpenseCategory.Activities => Choose("Actividades", "Activities"),
        ExpenseCategory.Shopping => Choose("Compras", "Shopping"), _ => Choose("Otros", "Other")
    };

    public static string Day(DateOnly date) => date.ToString(Choose("d MMMM", "MMMM d"), Culture);
    public static string Money(decimal value, string currency) =>
        $"{value.ToString("N" + ExpensePolicy.Digits(currency), Culture)} {currency}";
    public static string Amount(decimal value, string currency) => currency == "JPY"
        ? $"¥ {value.ToString("N0", Culture)}" : Money(value, currency);
}
