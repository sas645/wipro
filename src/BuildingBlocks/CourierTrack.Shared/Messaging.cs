using System.Net.Http.Json;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CourierTrack.Shared;

public interface IEventBus
{
    Task PublishAsync<T>(string topic, T message, CancellationToken ct = default) where T : class;
}

/// <summary>Azure Service Bus publisher (topic + subscriptions = pub/sub).</summary>
public sealed class ServiceBusEventBus(ServiceBusClient client, ILogger<ServiceBusEventBus> logger) : IEventBus, IAsyncDisposable
{
    private readonly Dictionary<string, ServiceBusSender> _senders = new();

    public async Task PublishAsync<T>(string topic, T message, CancellationToken ct = default) where T : class
    {
        if (!_senders.TryGetValue(topic, out var sender))
            _senders[topic] = sender = client.CreateSender(topic);

        var msg = new ServiceBusMessage(BinaryData.FromObjectAsJson(message))
        {
            ContentType = "application/json",
            Subject = typeof(T).Name,
            MessageId = (message as ParcelScanned)?.EventId.ToString() ?? Guid.NewGuid().ToString()
        };
        await sender.SendMessageAsync(msg, ct);
        logger.LogInformation("Published {Type} to {Topic}", typeof(T).Name, topic);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var s in _senders.Values) await s.DisposeAsync();
    }
}

/// <summary>
/// Local-dev stand-in for Service Bus: POSTs the event to each subscriber's /internal/events endpoint.
/// Same interface, so swapping to Service Bus is configuration only (ServiceBus:ConnectionString).
/// </summary>
public sealed class HttpFanoutEventBus(IHttpClientFactory http, IConfiguration config, ILogger<HttpFanoutEventBus> logger) : IEventBus
{
    public async Task PublishAsync<T>(string topic, T message, CancellationToken ct = default) where T : class
    {
        if (topic != Topics.ParcelEvents)
        {
            logger.LogInformation("{Topic} is a Service Bus queue for Azure Functions; skipped in local fan-out mode", topic);
            return;
        }
        var subscribers = config.GetSection("EventBus:Subscribers").Get<string[]>() ?? [];
        foreach (var url in subscribers)
        {
            try
            {
                var client = http.CreateClient("eventbus");
                client.DefaultRequestHeaders.Remove(InternalKey.Header);
                client.DefaultRequestHeaders.Add(InternalKey.Header, config[InternalKey.ConfigKey]);
                var res = await client.PostAsJsonAsync($"{url.TrimEnd('/')}/internal/events/{typeof(T).Name}", message, ct);
                res.EnsureSuccessStatusCode();
            }
            catch (Exception ex)
            {
                // At-least-once is Service Bus's job; in dev we log and carry on so booking never fails because a consumer is down.
                logger.LogWarning(ex, "Could not deliver {Type} to {Url}", typeof(T).Name, url);
            }
        }
    }
}

public static class InternalKey
{
    public const string Header = "X-Internal-Key";
    public const string ConfigKey = "Internal:ApiKey";
}

/// <summary>Background worker that pumps a Service Bus subscription into a handler delegate.</summary>
public sealed class ServiceBusSubscriber<T>(
    ServiceBusClient client,
    IServiceScopeFactory scopes,
    string topic,
    string subscription,
    Func<IServiceProvider, T, CancellationToken, Task> handler,
    ILogger<ServiceBusSubscriber<T>> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var processor = client.CreateProcessor(topic, subscription, new ServiceBusProcessorOptions { MaxConcurrentCalls = 4, AutoCompleteMessages = false });
        processor.ProcessMessageAsync += async args =>
        {
            var message = args.Message.Body.ToObjectFromJson<T>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            using var scope = scopes.CreateScope();
            await handler(scope.ServiceProvider, message, args.CancellationToken);
            await args.CompleteMessageAsync(args.Message, args.CancellationToken);
        };
        processor.ProcessErrorAsync += args =>
        {
            logger.LogError(args.Exception, "Service Bus error on {Topic}/{Sub}", topic, subscription);
            return Task.CompletedTask;
        };
        await processor.StartProcessingAsync(stoppingToken);
        try { await Task.Delay(Timeout.Infinite, stoppingToken); } catch (OperationCanceledException) { }
        await processor.StopProcessingAsync();
    }
}

public static class MessagingExtensions
{
    /// <summary>Service Bus when a connection string is configured (from Key Vault in Azure), HTTP fan-out otherwise.</summary>
    public static IServiceCollection AddEventBus(this IServiceCollection services, IConfiguration config)
    {
        var cs = config["ServiceBus:ConnectionString"];
        if (!string.IsNullOrWhiteSpace(cs))
        {
            services.AddSingleton(new ServiceBusClient(cs));
            services.AddSingleton<IEventBus, ServiceBusEventBus>();
        }
        else
        {
            services.AddHttpClient("eventbus");
            services.AddSingleton<IEventBus, HttpFanoutEventBus>();
        }
        return services;
    }

    /// <summary>Registers a subscription consumer when Service Bus is configured.</summary>
    public static IServiceCollection AddSubscriber<T>(this IServiceCollection services, IConfiguration config, string topic, string subscription,
        Func<IServiceProvider, T, CancellationToken, Task> handler)
    {
        var cs = config["ServiceBus:ConnectionString"];
        if (string.IsNullOrWhiteSpace(cs)) return services;
        services.AddSingleton(_ => new ServiceBusClient(cs));
        services.AddHostedService(sp => new ServiceBusSubscriber<T>(
            sp.GetRequiredService<ServiceBusClient>(), sp.GetRequiredService<IServiceScopeFactory>(),
            topic, subscription, handler, sp.GetRequiredService<ILogger<ServiceBusSubscriber<T>>>()));
        return services;
    }
}
