namespace PhoneStore.IntegrationTests;

/// <summary>
/// Sinh số điện thoại di động hợp lệ và không trùng nhau: số điện thoại tài khoản là duy nhất trong DB.
/// </summary>
internal static class TestPhone
{
    private static int _counter;

    public static string Next() => "09" + (10_000_000 + Interlocked.Increment(ref _counter)).ToString("D8");
}
