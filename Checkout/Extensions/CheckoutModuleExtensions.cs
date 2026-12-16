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

        // Một lớp OrderService, ba interface: IOrderService (dùng chung), IPaymentService (nội bộ M2)
        services.AddScoped<OrderService>();
        services.AddScoped<IOrderService>(sp => sp.GetRequiredService<OrderService>());
        services.AddScoped<IPaymentService>(sp => sp.GetRequiredService<OrderService>());

        services.AddScoped<IEventService, EventService>();
        services.AddHostedService<ReservationExpiryService>();

        // Cổng thanh toán
        services.AddSingleton<IPaymentGateway, FakeGateway>();
        services.AddSingleton<VnPayGateway>();
        services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<VnPayGateway>());

        // Swagger UI = "giao diện dev"
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(c =>
            c.DocInclusionPredicate((_, api) => api.RelativePath?.StartsWith("api/") == true));

        // Bản dự phòng cho M3: nếu AddMyEventsModule (gọi sau) đăng ký QrService thật thì nó sẽ ghi đè
        services.TryAddScoped<IQrService, FakeQrService>();

        // ===== XÓA 2 DÒNG NÀY (M1 đã đăng ký bản thật trong AddAccountModule, gọi sau nên đang ghi đè) =====
        services.AddScoped<IEmailService, FakeEmailService>();
        services.AddScoped<IWaitingListService, FakeWaitingListService>();

        return services;
    }

    // Program.cs gọi 1 lần, đặt SAU app.UseAuthorization()
    public static WebApplication UseCheckoutModule(this WebApplication app)
    {
        // Swagger: Development thì mở, còn lại chỉ Admin
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/swagger")
                && !app.Environment.IsDevelopment() && !ctx.User.IsInRole("Admin"))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next();
        });
        app.UseSwagger();
        app.UseSwaggerUI(c => c.DocumentTitle = "Ticketly API");
        return app;
    }
}