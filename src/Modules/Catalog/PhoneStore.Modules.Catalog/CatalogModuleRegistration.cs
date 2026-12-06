using PhoneStore.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Contracts.Catalog;
using PhoneStore.Modules.Catalog.Application.Services;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;

namespace PhoneStore.Modules.Catalog;

public static class CatalogModuleRegistration
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPhoneStoreDbContext<CatalogDbContext>(CatalogDbContext.Schema);

        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IEngagementService, EngagementService>();
        services.AddScoped<IProductPricingContract, ProductPricingContract>();
        services.AddScoped<IFlashSaleService, FlashSaleService>();
        services.AddScoped<IFlashSaleContract, FlashSaleContract>();

        return services;
    }
}
