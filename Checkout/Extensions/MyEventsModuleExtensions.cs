using Checkout.Services;

namespace Checkout.Extensions;

public static class MyEventsModuleExtensions
{
    public static IServiceCollection AddMyEventsModule(this IServiceCollection services)
    {
        services.AddScoped<IEventOwnershipService, EventOwnershipService>();
        services.AddScoped<IMyEventService, MyEventService>();
        services.AddScoped<ICheckInService, CheckInService>();
        services.AddScoped<IQrService, QrService>();
        services.AddScoped<IEventReportService, EventReportService>();
        services.AddScoped<IEventStaffService, EventStaffService>();
        return services;
    }
}