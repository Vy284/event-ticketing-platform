using Checkout.BackgroundServices;
using Checkout.Services;
using Checkout.Services.Payment;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Checkout.Extensions;

public static class CheckoutModuleExtensions
{
    public static IServiceCollection AddCheckoutModule(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<BookingOptions>(config.GetSection(BookingOptions.Section));
        services.Configure<VnPayOptions>(config.GetSection(VnPayOptions.Section));

        // Một lớp OrderService, hai interface: IOrderService (dùng chung), IPaymentService (nội bộ M2)
        services.AddScoped<OrderService>();
        services.AddScoped<IOrderService>(sp => sp.GetRequiredService<OrderService>());
        services.AddScoped<IPaymentService>(sp => sp.GetRequiredService<OrderService>());

        services.AddScoped<IEventService, EventService>();
        services.AddHostedService<ReservationExpiryService>();

        // Cổng thanh toán
        services.AddSingleton<IPaymentGateway, FakeGateway>();
        services.AddSingleton<VnPayGateway>();
        services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<VnPayGateway>());

        // Bản dự phòng cho M3: nếu AddMyEventsModule (gọi sau) đăng ký QrService thật thì nó sẽ ghi đè
        services.TryAddScoped<IQrService, FakeQrService>();

        // ===== XÓA 2 DÒNG NÀY KHI MERGE (M1 đăng ký bản thật) =====
        services.AddScoped<IEmailService, FakeEmailService>();
        services.AddScoped<IWaitingListService, FakeWaitingListService>();

        return services;
    }
}