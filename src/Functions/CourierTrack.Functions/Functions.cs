using System.Net.Http.Json;
using System.Text.Json;
using CourierTrack.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;

namespace CourierTrack.Functions;

public sealed record StaleShipment(string AwbNumber, string Status, string Origin, string Destination, string Receiver, decimal Price, DateTime PromisedDate, DateTime? RescheduledFor);
public sealed record RescheduleInput(string AwbNumber, string ReceiverPhone, string DestinationCity);

/// <summary>
/// TIMER TRIGGER (M2): every hour, find parcels that have not moved for 48 hours and raise an ops alert.
/// </summary>
public sealed class StaleShipmentSweeper(IHttpClientFactory http, ILogger<StaleShipmentSweeper> logger)
{
    [Function(nameof(StaleShipmentSweeper))]
    public async Task Run([TimerTrigger("0 0 * * * *")] TimerInfo timer, CancellationToken ct)
    {
        var client = http.CreateClient("shipment");
        var stale = await client.GetFromJsonAsync<List<StaleShipment>>("/internal/shipments/stale?hours=48", ct) ?? [];
        foreach (var s in stale)
            logger.LogWarning("STUCK PARCEL {Awb} ({Origin} -> {Destination}) still {Status}", s.AwbNumber, s.Origin, s.Destination, s.Status);
        logger.LogInformation("Stale sweep complete: {Count} parcel(s) need attention. Next run {Next}", stale.Count, timer.ScheduleStatus?.Next);
    }
}

/// <summary>
/// DURABLE FUNCTION (M2): when a delivery fails, give the customer 48 hours to reschedule.
/// Queue trigger (Service Bus "delivery-failed") -> orchestrator -> waits for "CustomerRescheduled" OR a 48 h durable timer.
/// If the timer wins, the parcel is sent back to the origin hub.
/// </summary>
public static class RescheduleWorkflow
{
    public const string RescheduledEvent = "CustomerRescheduled";

    [Function(nameof(StartOnDeliveryFailed))]
    public static async Task StartOnDeliveryFailed(
        [ServiceBusTrigger(Topics.DeliveryFailedQueue, Connection = "ServiceBus")] string body,
        [DurableClient] DurableTaskClient client,
        FunctionContext ctx)
    {
        var e = JsonSerializer.Deserialize<ParcelScanned>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var input = new RescheduleInput(e.AwbNumber, e.ReceiverPhone, e.DestinationCity);
        // Instance id = AWB, so a second failure does not start a duplicate workflow.
        var existing = await client.GetInstanceAsync(e.AwbNumber);
        if (existing is { RuntimeStatus: OrchestrationRuntimeStatus.Running or OrchestrationRuntimeStatus.Pending }) return;
        await client.ScheduleNewOrchestrationInstanceAsync(nameof(RescheduleOrchestrator), input, new StartOrchestrationOptions(e.AwbNumber));
        ctx.GetLogger(nameof(StartOnDeliveryFailed)).LogInformation("Reschedule workflow started for {Awb}", e.AwbNumber);
    }

    [Function(nameof(RescheduleOrchestrator))]
    public static async Task<string> RescheduleOrchestrator([OrchestrationTrigger] TaskOrchestrationContext context)
    {
        var input = context.GetInput<RescheduleInput>()!;
        await context.CallActivityAsync(nameof(SendRescheduleLink), input);

        using var cts = new CancellationTokenSource();
        var deadline = context.CurrentUtcDateTime.AddHours(48);
        var timer = context.CreateTimer(deadline, cts.Token);
        var rescheduled = context.WaitForExternalEvent<string>(RescheduledEvent);

        var winner = await Task.WhenAny(rescheduled, timer);
        if (winner == rescheduled)
        {
            cts.Cancel();
            return $"Customer rescheduled to {rescheduled.Result}";
        }

        await context.CallActivityAsync(nameof(ReturnToOrigin), input.AwbNumber);
        return "No response in 48 h - returned to origin";
    }

    [Function(nameof(SendRescheduleLink))]
    public static void SendRescheduleLink([ActivityTrigger] RescheduleInput input, FunctionContext ctx)
        => ctx.GetLogger(nameof(SendRescheduleLink)).LogInformation(
            "SMS to {Phone}: we missed you in {City}. Reschedule {Awb} at /track/{Awb} within 48 hours.",
            input.ReceiverPhone, input.DestinationCity, input.AwbNumber, input.AwbNumber);

    [Function(nameof(ReturnToOrigin))]
    public static async Task ReturnToOrigin([ActivityTrigger] string awb, FunctionContext ctx)
    {
        var http = (IHttpClientFactory)ctx.InstanceServices.GetService(typeof(IHttpClientFactory))!;
        var res = await http.CreateClient("shipment").PostAsync($"/internal/shipments/{awb}/return-to-origin", null);
        res.EnsureSuccessStatusCode();
    }

    /// <summary>Called by the Shipment service (or the M4 agent) after a reschedule, to stop the 48 h timer.</summary>
    [Function(nameof(NotifyRescheduled))]
    public static async Task<IActionResult> NotifyRescheduled(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "reschedule/{awb}")] HttpRequest req,
        string awb,
        [DurableClient] DurableTaskClient client)
    {
        var date = await new StreamReader(req.Body).ReadToEndAsync();
        await client.RaiseEventAsync(awb, RescheduledEvent, string.IsNullOrWhiteSpace(date) ? "a new date" : date);
        return new AcceptedResult();
    }
}
