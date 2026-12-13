namespace AlertHub.Core.Model;

public sealed class OfficeHours
{
    public OfficeHours(string timezone, TimeOnly start, TimeOnly end, IReadOnlySet<DayOfWeek> days)
    {
        Timezone = timezone;
        Start = start;
        End = end;
        Days = days;
    }

    public string Timezone { get; }

    public TimeOnly Start { get; }

    public TimeOnly End { get; }

    public IReadOnlySet<DayOfWeek> Days { get; }

    public bool IsWithin(DateTimeOffset instant)
    {
        var local = TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(Timezone));
        if (!Days.Contains(local.DayOfWeek))
        {
            return false;
        }

        var time = TimeOnly.FromDateTime(local.DateTime);
        return time >= Start && time < End;
    }
}
