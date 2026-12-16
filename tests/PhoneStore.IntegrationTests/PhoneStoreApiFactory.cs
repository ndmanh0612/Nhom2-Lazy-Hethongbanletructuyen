using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using PhoneStore.Modules.Identity.Infrastructure.Services;

namespace PhoneStore.IntegrationTests;

/// <summary>
/// N2LHTBLTT-24 / N2LHTBLTT-38: Test host dùng PostgreSQL thật (docker `phonestore-postgres`).
///
/// Một database riêng (tên sinh ngẫu nhiên) được tạo trước khi chạy và xoá sau khi chạy.
/// Migration được áp dụng TRƯỚC khi host khởi động, vì Program.cs seed dữ liệu
/// ngay khi app chạy ở môi trường Development.
///
/// Vì connection string được override bằng biến môi trường (global), factory này
/// phải được dùng chung cho toàn bộ test class — xem <see cref="ApiTestCollection"/>.
/// </summary>
public class PhoneStoreApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _databaseName;
    private readonly string _adminConnectionString;
    private readonly string _testConnectionString;

    /// <summary>Chuỗi kết nối DB test (đủ mật khẩu) cho test cần tự tạo DbContext riêng.</summary>
    public string TestConnectionString => _testConnectionString;

    public PhoneStoreApiFactory()
    {
        _databaseName = $"phonestore_test_{Guid.NewGuid():N}";
        _adminConnectionString = Environment.GetEnvironmentVariable("PHONESTORE_TEST_ADMIN_CONNECTION")
            ?? "Host=localhost;Port=5433;Database=postgres;Username=postgres;Password=postgres";
        _testConnectionString = BuildTestConnectionString(_adminConnectionString, _databaseName);

        // Program.cs đọc connection string NGAY khi đăng ký DbContext, tức là trước khi
        // ConfigureWebHost của WebApplicationFactory được áp dụng. Vì vậy phải override
        // qua biến môi trường (Configuration mặc định đọc EnvironmentVariables).
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", _testConnectionString);
    }

    /// <summary>
    /// Dựng connection string trỏ tới database test, giữ nguyên host/port/user/pass
    /// của connection string quản trị.
    ///
    /// N2LHTBLTT-39: trước đây port bị hardcode 5433 nên CI (GitHub Actions dùng port
    /// chuẩn 5432) không kết nối được. Giờ suy ra port từ connection string quản trị
    /// để cùng một bộ test chạy được ở local (5433) và CI (5432).
    /// </summary>
    private static string BuildTestConnectionString(string adminConnectionString, string databaseName)
    {
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(adminConnectionString)
        {
            Database = databaseName,
        };

        return builder.ConnectionString;
    }

    public string DatabaseName => _databaseName;

    async Task IAsyncLifetime.InitializeAsync()
    {
        await CreateDatabaseAsync();
        await DatabaseMigrator.MigrateAsync(_testConnectionString);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        // Giải phóng host trước, rồi xoá database.
        await base.DisposeAsync();
        await DropDatabaseAsync();
    }

    private async Task CreateDatabaseAsync()
    {
        await using var connection = new Npgsql.NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task DropDatabaseAsync()
    {
        await using var connection = new Npgsql.NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            $"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureServices(services =>
        {
            services.Configure<PhoneStore.Modules.Order.Application.Payments.BankTransferOptions>(options =>
            {
                options.Enabled = true;
                options.BankBin = "970422";
                options.BankName = "TEST BANK";
                options.AccountNumber = "0123456789";
                options.AccountName = "TEST ACCOUNT";
            });
            services.AddScoped<MediatR.INotificationHandler<PhoneStore.BuildingBlocks.Contracts.Order.OrderCancelled>, FailOnceOrderCancelledHandler>();
            services.AddControllers().AddApplicationPart(typeof(SecurityProbeController).Assembly);
        });
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["RateLimiting:LoginPermitLimit"] = "10000",
                ["RateLimiting:AnonymousPermitLimit"] = "10000",
                ["RateLimiting:UserPermitLimit"] = "10000"
            }));
        builder.ConfigureServices(services => services.PostConfigure<IdentityRateLimitOptions>(options => options.PermitLimit = 10000));
    }
}

/// <summary>
/// Collection dùng chung để toàn bộ integration test dùng một host và một database,
/// tránh việc các factory khác nhau ghi đè connection string toàn cục.
/// </summary>
[CollectionDefinition(ApiTestCollection.Name)]
public sealed class ApiTestCollection : ICollectionFixture<PhoneStoreApiFactory>
{
    public const string Name = "PhoneStore API";
}
