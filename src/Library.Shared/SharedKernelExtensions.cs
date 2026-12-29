using Library.Shared.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Library.Shared;

public static class SharedKernelExtensions
{
    public static IServiceCollection AddSharedKernel(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IEventBus, InProcessEventBus>();
        return services;
    }

    /// <summary>Current UTC time as a <see cref="DateTime"/>, the type stored by every module.</summary>
    public static DateTime UtcNow(this TimeProvider clock) => clock.GetUtcNow().UtcDateTime;
}
