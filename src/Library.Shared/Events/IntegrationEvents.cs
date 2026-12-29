using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Library.Shared.Events;

/// <summary>
/// A fact that one module publishes and other modules may react to.
/// Integration events live in a module's <c>Contracts</c> project so subscribers never see its internals.
/// </summary>
public interface IIntegrationEvent;

/// <summary>Observer: a module subscribes to another module's event by registering a handler.</summary>
public interface IIntegrationEventHandler<in TEvent> where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}

/// <summary>Mediator between publishers and subscribers, so modules never call each other's handlers directly.</summary>
public interface IEventBus
{
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : IIntegrationEvent;
}

/// <summary>
/// In-process bus: handlers run in the same request scope.
/// To split a module into its own service later, swap this for a message broker (RabbitMQ, Azure Service Bus)
/// plus an Outbox table, without touching publishers or handlers.
/// </summary>
internal sealed class InProcessEventBus(IServiceProvider services, ILogger<InProcessEventBus> logger) : IEventBus
{
    public async Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : IIntegrationEvent
    {
        foreach (var handler in services.GetServices<IIntegrationEventHandler<TEvent>>())
        {
            logger.LogInformation("Dispatching {Event} to {Handler}", typeof(TEvent).Name, handler.GetType().Name);
            await handler.HandleAsync(integrationEvent, cancellationToken);
        }
    }
}
