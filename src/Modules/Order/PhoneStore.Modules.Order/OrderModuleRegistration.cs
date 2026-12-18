using PhoneStore.Modules.Order.Infrastructure.Outbox;
using PhoneStore.BuildingBlocks.Infrastructure.Email;
using PhoneStore.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.Modules.Order.Application.Authorization;
using PhoneStore.Modules.Order.Application.Services;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using PhoneStore.Modules.Order.Infrastructure.Repositories;
using PhoneStore.Modules.Order.Infrastructure.Services;
using PhoneStore.Modules.Order.Application.Payments;

namespace PhoneStore.Modules.Order;

public static class OrderModuleRegistration
{
    public static IServiceCollection AddOrderModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPhoneStoreDbContext<OrderDbContext>(OrderDbContext.Schema);
        services.AddOptions<BankTransferOptions>().Bind(configuration.GetSection(BankTransferOptions.SectionName))
            .Validate(options => options.IsValid(), "Payments:BankTransfer: thông tin tài khoản nhận QR không hợp lệ.")
            .ValidateOnStart();
        services.AddOptions<SePayOptions>().Bind(configuration.GetSection(SePayOptions.SectionName))
            .Validate(options => options.IsValid(), "Payments:SePay: API key không hợp lệ.")
            .ValidateOnStart();
        services.AddScoped<PaymentService>();

        services.Configure<SmtpEmailOptions>(configuration.GetSection(SmtpEmailOptions.SectionName));
        services.AddScoped<IOrderConfirmationEmailSender, SmtpOrderConfirmationEmailSender>();

        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<ICouponService, CouponService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<OutboxProcessor>();
        services.AddHostedService<OutboxWorker>();
        services.AddScoped<IReportingService, ReportingService>();

        // Kiểm quyền truy cập đơn hàng theo tài nguyên (chủ đơn / nhân viên).
        services.AddSingleton<IAuthorizationHandler, OrderAccessHandler>();

        return services;
    }
}
