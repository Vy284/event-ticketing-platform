using Checkout.BackgroundServices;
using Checkout.Services;

namespace Checkout.Extensions;

public static class AccountModuleExtensions
{
    // Gọi SAU AddCheckoutModule và AddMyEventsModule: đăng ký sau cùng sẽ thay các bản giả (Fake...) của M2.
    public static IServiceCollection AddAccountModule(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<EmailOptions>(config.GetSection(EmailOptions.Section));
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<IWaitingListService, WaitingListService>();
        services.AddHostedService<ReminderService>();
        return services;
    }
}
