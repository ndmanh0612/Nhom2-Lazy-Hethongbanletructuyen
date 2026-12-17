using PhoneStore.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Contracts.Identity;
using PhoneStore.BuildingBlocks.Infrastructure.Identity;
using PhoneStore.Modules.Identity.Application.Services;
using PhoneStore.Modules.Identity.Infrastructure.Persistence;
using PhoneStore.Modules.Identity.Infrastructure.Services;

namespace PhoneStore.Modules.Identity;

public static class IdentityModuleRegistration
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPhoneStoreDbContext<IdentityDbContext>(IdentityDbContext.Schema);

        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddIdentityRateLimiting(configuration);

        // N2LHTBLTT-9: Phát JWT + lưu refresh token trong schema identity.
        services.AddSingleton(TimeProvider.System);
        services.AddMemoryCache();
        services.AddSingleton<SessionValidationCache>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<IRefreshTokenStore, RefreshTokenStore>();

        services.Configure<PasswordResetSmtpOptions>(configuration.GetSection(PasswordResetSmtpOptions.SectionName));
        services.AddScoped<IPasswordResetEmailSender, SmtpPasswordResetEmailSender>();

        services.AddScoped<IdentityService>();
        services.AddScoped<IIdentityService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddScoped<ICustomerContactContract, CustomerContactContract>();
        services.AddScoped<AccountRecoveryService>();
        services.Configure<RecoveryOptions>(configuration.GetSection("Recovery"));
        services.AddHttpClient("identity-sms").ConfigurePrimaryHttpMessageHandler(() =>
            new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<IRecoveryDelivery, RecoveryDelivery>();

        return services;
    }
}
