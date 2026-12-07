namespace PhoneStore.Modules.Catalog.Application.Services;

/// <summary>
/// Lịch flash sale giống Shopee: 6 khung giờ mỗi ngày (giờ Việt Nam, UTC+7, không có giờ mùa hè),
/// mỗi khung kéo dài đến khung kế tiếp.
/// </summary>
public static class FlashSaleSchedule
{
    public static readonly int[] SlotHours = [0, 9, 12, 15, 18, 21];

    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public record Occurrence(int SlotHour, DateOnly SaleDate, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    public static bool IsValidSlot(int hour) => Array.IndexOf(SlotHours, hour) >= 0;

    public static Occurrence Current(DateTimeOffset now)
    {
        var local = now.ToOffset(VietnamOffset);
        var hour = SlotHours.Last(h => h <= local.Hour);
        return At(DateOnly.FromDateTime(local.DateTime), hour);
    }

    /// <summary>Khung ngay sau <paramref name="occurrence"/>.</summary>
    public static Occurrence Next(Occurrence occurrence)
    {
        var local = occurrence.EndsAt.ToOffset(VietnamOffset);
        return At(DateOnly.FromDateTime(local.DateTime), local.Hour);
    }

    public static Occurrence At(DateOnly date, int hour)
    {
        var start = new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, 0)), VietnamOffset);
        var index = Array.IndexOf(SlotHours, hour);
        var end = index + 1 < SlotHours.Length
            ? new DateTimeOffset(date.ToDateTime(new TimeOnly(SlotHours[index + 1], 0)), VietnamOffset)
            : new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), VietnamOffset);
        return new Occurrence(hour, date, start, end);
    }
}
