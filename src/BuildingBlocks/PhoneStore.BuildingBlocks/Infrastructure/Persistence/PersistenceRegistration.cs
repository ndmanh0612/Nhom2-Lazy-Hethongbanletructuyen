using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Infrastructure.Audit;

namespace PhoneStore.BuildingBlocks.Infrastructure.Persistence;

public static class PersistenceRegistration
{
    public static IServiceCollection AddSharedPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Host=localhost;Port=5432;Database=phonestore_db;Username=postgres;Password=postgres";
        services.AddScoped<DbConnection>(_ => new NpgsqlConnection(connectionString));
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddScoped<ICheckoutTransaction, SharedDbTransaction>();
        services.AddPhoneStoreDbContext<AuditDbContext>("audit", audit: false);
        return services;
    }

    public static IServiceCollection AddPhoneStoreDbContext<T>(this IServiceCollection services, string schema, bool audit = true)
        where T : DbContext
    {
        services.AddDbContext<T>((provider, options) =>
        {
            options.UseNpgsql(provider.GetRequiredService<DbConnection>(),
                postgres => postgres.MigrationsHistoryTable("__EFMigrationsHistory", schema).CommandTimeout(15));
            if (audit && schema is "identity" or "catalog" or "ordering")
                options.AddInterceptors(provider.GetRequiredService<AuditSaveChangesInterceptor>());
        });
        services.AddScoped<DbContext>(provider => provider.GetRequiredService<T>());
        return services;
    }
}
