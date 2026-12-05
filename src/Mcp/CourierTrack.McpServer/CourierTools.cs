using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;

namespace CourierTrack.McpServer;

/// <summary>
/// Three tools over the gateway's REST API:
///   track_parcel        GET  /tracking/{awb}               (public)
///   list_my_shipments   GET  /shipments/mine               (customer JWT)
///   reschedule_delivery POST /shipments/{awb}/reschedule   (customer JWT)
/// Every tool returns a small JSON object with "ok" so the model can tell success from refusal.
/// </summary>
[McpServerToolType]
public sealed partial class CourierTools(IHttpClientFactory http, IHttpContextAccessor context, ILogger<CourierTools> log)
{
    public const string Gateway = "gateway";

    [GeneratedRegex("^CT[0-9]{10}$")]
    private static partial Regex AwbPattern();

    [McpServerTool(Name = "track_parcel", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Current status, location, expected delivery date and scan history of a parcel. Use when the customer asks where their parcel is and gives an AWB number.")]
    public async Task<object> TrackParcel(
        [Description("Air waybill number: CT followed by 10 digits, e.g. CT2491830572")] string awb,
        CancellationToken ct)
    {
        awb = Normalize(awb);
        if (!AwbPattern().IsMatch(awb)) return Fail("That is not a valid AWB. It looks like CT followed by 10 digits.");

        using var res = await Client().GetAsync($"/tracking/{awb}", ct);
        return await Relay(res, ct);
    }

    [McpServerTool(Name = "list_my_shipments", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the signed-in customer's shipments with status and promised date. Use when the customer asks about their parcel but does not know the AWB.")]
    public async Task<object> ListMyShipments(CancellationToken ct)
    {
        if (!HasUserToken()) return SignInRequired();
        using var res = await Client(forwardUser: true).GetAsync("/shipments/mine", ct);
        return await Relay(res, ct);
    }

    [McpServerTool(Name = "reschedule_delivery", Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Moves the delivery of the customer's own parcel to a new date (tomorrow up to 7 days ahead) and time slot. Confirm the date and slot with the customer before calling.")]
    public async Task<object> RescheduleDelivery(
        [Description("Air waybill number, CT followed by 10 digits")] string awb,
        [Description("New delivery date, yyyy-MM-dd")] string date,
        [Description("Morning (09-12), Afternoon (12-16) or Evening (16-20)")] string slot,
        CancellationToken ct)
    {
        awb = Normalize(awb);
        if (!AwbPattern().IsMatch(awb)) return Fail("That is not a valid AWB. It looks like CT followed by 10 digits.");
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", out var day)) return Fail("Date must be in yyyy-MM-dd format.");
        if (!Enum.TryParse<Slot>(slot, ignoreCase: true, out var s) || !Enum.IsDefined(s)) return Fail("Slot must be Morning, Afternoon or Evening.");
        if (!HasUserToken()) return SignInRequired();

        using var res = await Client(forwardUser: true).PostAsJsonAsync($"/shipments/{awb}/reschedule",
            new { date = day.ToDateTime(TimeOnly.MinValue), slot = s.ToString() }, ct);
        log.LogInformation("reschedule_delivery {Awb} -> {Date} {Slot}: {Status}", awb, day, s, (int)res.StatusCode);
        return await Relay(res, ct);
    }

    // ------------------------------------------------------------------ helpers

    private enum Slot { Morning = 1, Afternoon = 2, Evening = 3 }

    private HttpClient Client(bool forwardUser = false)
    {
        var client = http.CreateClient(Gateway);
        if (forwardUser && AuthenticationHeaderValue.TryParse(context.HttpContext?.Request.Headers.Authorization, out var auth))
            client.DefaultRequestHeaders.Authorization = auth;
        return client;
    }

    private bool HasUserToken() =>
        context.HttpContext?.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true;

    private static string Normalize(string awb) => (awb ?? string.Empty).Trim().Replace(" ", "").ToUpperInvariant();

    private static object Fail(string message) => new { ok = false, error = message };

    private static object SignInRequired() =>
        Fail("This needs the customer to be signed in. Ask them to sign in to CourierTrack, or use track_parcel with their AWB.");

    /// <summary>Turns the gateway response into {ok, data} or {ok:false, error} without leaking stack traces.</summary>
    private static async Task<object> Relay(HttpResponseMessage res, CancellationToken ct)
    {
        if (res.IsSuccessStatusCode)
            return new { ok = true, data = await res.Content.ReadFromJsonAsync<JsonElement>(ct) };

        var detail = await ProblemTitle(res, ct);
        return res.StatusCode switch
        {
            HttpStatusCode.NotFound => Fail("No parcel was found with that AWB."),
            HttpStatusCode.Unauthorized => SignInRequired(),
            HttpStatusCode.Forbidden => Fail("That parcel does not belong to the signed-in customer."),
            HttpStatusCode.TooManyRequests => Fail("Too many requests. Try again in a minute."),
            _ => Fail(detail ?? $"CourierTrack returned {(int)res.StatusCode}.")
        };
    }

    private static async Task<string?> ProblemTitle(HttpResponseMessage res, CancellationToken ct)
    {
        try
        {
            var problem = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (problem.TryGetProperty("detail", out var d) && d.GetString() is { Length: > 0 } detail) return detail;
            if (problem.TryGetProperty("title", out var t)) return t.GetString();
        }
        catch (JsonException) { }
        return null;
    }
}
