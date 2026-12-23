using CommunityToolkit.Mvvm.ComponentModel;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

internal readonly record struct JournalOpenRequest(bool Expenses, DateOnly? Date)
{
    public static JournalOpenRequest? From(IDictionary<string, object> query)
    {
        var date = query.TryGetValue("InitialDate", out var value) && value is DateOnly day ? day : (DateOnly?)null;
        if (query.TryGetValue("ShowExpenses", out var tab) && tab is bool expenses) return new(expenses, date);
        return date.HasValue ? new(false, date) : null;
    }
}

public sealed class JournalDay : ObservableObject
{
    public DateOnly Date { get; }
    public string City { get; }
    public int? Number { get; }
    public IReadOnlyList<JournalRow> Entries { get; }
    public IReadOnlyList<JournalThumbnail> Photos { get; }
    public JournalThumbnail? Cover => Photos.FirstOrDefault();
    public JournalThumbnail? Second => Photos.ElementAtOrDefault(1);
    public JournalThumbnail? Third => Photos.ElementAtOrDefault(2);
    public bool HasPhotos => Cover is not null;
    public bool HasSecond => Second is not null;
    public bool HasThird => Third is not null;
    public int SecondSpan => HasThird ? 1 : 2;
    public string PhotoCount => HasPhotos ? JournalText.Photos(Entries.Sum(row => row.Memory.Images.Length))
        : JournalText.Get("RevDiaryNoPhotos");
    public string Title
    {
        get
        {
            var culture = JournalText.Culture;
            var date = Date.ToString("dddd d", culture);
            date = culture.TextInfo.ToUpper(date[..1]) + date[1..];
            return string.IsNullOrWhiteSpace(City) ? date : $"{date}, {City}";
        }
    }
    public string Subtitle => Number is { } number
        ? JournalText.Format("RevDiaryDay", number, Date.ToString("MMM yyyy", JournalText.Culture))
        : Date.ToString("MMM yyyy", JournalText.Culture);
    public string AddDescription => JournalText.Format("RevDiaryWriteOn", Date.ToString("D", JournalText.Culture));

    internal void RefreshLabels()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(PhotoCount));
        OnPropertyChanged(nameof(AddDescription));
        foreach (var row in Entries) row.RefreshLabels();
    }

    private JournalDay(DateOnly date, string city, int? number, IReadOnlyList<JournalRow> entries)
    {
        Date = date;
        City = city;
        Number = number;
        Entries = entries;
        // Keep the original memory and viewer index, including a non-first cover.
        Photos = entries.SelectMany(row => row.Photos).Take(3).ToArray();
    }

    internal static IReadOnlyList<DateOnly> Range(TripScheduleDto? schedule, IEnumerable<DateOnly> personal)
    {
        var dates = personal.ToHashSet();
        if (schedule is not null)
            for (var day = schedule.StartsOn.DayNumber; day <= schedule.EndsOn.DayNumber; day++)
                dates.Add(DateOnly.FromDayNumber(day));
        return dates.Order().ToArray();
    }

    internal static IReadOnlyList<JournalDay> Build(TripScheduleDto? schedule, IReadOnlyList<JournalRow> entries,
        DateOnly? selected, IEnumerable<JournalDay> previous)
    {
        var rows = entries.ToLookup(row => row.Memory.Date);
        var activities = schedule?.Items.ToLookup(item => item.Date);
        var before = previous.ToDictionary(day => day.Date);
        IReadOnlyList<DateOnly> dates = selected.HasValue ? [selected.Value] : Range(schedule, rows.Select(g => g.Key));
        var days = new List<JournalDay>(dates.Count);
        foreach (var date in dates)
        {
            var memories = rows[date].ToArray();
            var city = activities?[date].Select(i => i.City).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))
                ?? memories.Select(row => row.Place).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c)) ?? "";
            int? number = schedule is not null && date >= schedule.StartsOn && date <= schedule.EndsOn
                ? date.DayNumber - schedule.StartsOn.DayNumber + 1 : null;
            if (before.TryGetValue(date, out var old) && old.City == city && old.Number == number
                && old.Entries.SequenceEqual(memories, ReferenceEqualityComparer.Instance)) days.Add(old);
            else days.Add(new(date, city, number, memories));
        }
        return days;
    }
}
