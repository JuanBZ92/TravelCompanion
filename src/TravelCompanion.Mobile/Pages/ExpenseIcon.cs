using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Pages;

internal readonly record struct ExpenseIcon(string Day, string Night)
{
    private static ExpenseIcon Pair(string name) => new($"{name}.png", $"{name}_night.png");
    public static ExpenseIcon Category(ExpenseCategory category) => Pair("expense_" + category.ToString().ToLowerInvariant());
    public static ExpenseIcon Close => Pair("rev_close");
    public static ExpenseIcon Delete => Pair("rev_delete");
    public static ExpenseIcon Download => Pair("rev_download");
    public static ExpenseIcon Adjust => Pair("expense_adjust");
    public static ExpenseIcon Link => Pair("expense_link");
    // The primary action uses inverse ink on the dark day button and the gold night button.
    public static ExpenseIcon Save => new("rev_check_night.png", "rev_check.png");
}
