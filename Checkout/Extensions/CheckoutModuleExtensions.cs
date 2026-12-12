using Checkout.BackgroundServices;
using Checkout.Services;

namespace Checkout.Extensions;

public static class CheckoutModuleExtensions
{
    public static IServiceCollection AddCheckoutModule(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<BookingOptions>(config.GetSection(BookingOptions.Section));
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IEventService, EventService>();
        services.AddHostedService<ReservationExpiryService>();

        // ===== XÓA 2 DÒNG NÀY KHI MERGE (M1 đăng ký bản thật) =====
        services.AddScoped<IEmailService, FakeEmailService>();
        services.AddScoped<IWaitingListService, FakeWaitingListService>();

        return services;
    }
}