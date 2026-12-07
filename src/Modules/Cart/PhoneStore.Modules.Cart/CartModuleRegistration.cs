using PhoneStore.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Contracts.Cart;
using PhoneStore.Modules.Cart.Application.Services;
using PhoneStore.Modules.Cart.Infrastructure.Persistence;
using PhoneStore.Modules.Cart.Infrastructure.Repositories;

namespace PhoneStore.Modules.Cart;

public static class CartModuleRegistration
{
    public static IServiceCollection AddCartModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPhoneStoreDbContext<CartDbContext>(CartDbContext.Schema);

        services.AddScoped<ICartRepository, CartRepository>();
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<ICartContract, CartContract>();

        return services;
    }
}
