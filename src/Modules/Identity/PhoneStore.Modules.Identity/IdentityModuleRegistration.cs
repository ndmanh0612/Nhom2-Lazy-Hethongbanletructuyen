using PhoneStore.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Application;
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

        // N2LHTBLTT-9: Phát JWT + lưu refresh token trong schema identity.
        services.AddSingleton(TimeProvider.System);
        services.AddMemoryCache();
        services.AddSingleton<SessionValidationCache>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<IRefreshTokenStore, RefreshTokenStore>();

        services.Configure<PasswordResetSmtpOptions>(configuration.GetSection(PasswordResetSmtpOptions.SectionName));
        services.AddScoped<IPasswordResetEmailSender, SmtpPasswordResetEmailSender>();

        services.AddScoped<IIdentityService, IdentityService>();

        return services;
    }
}
