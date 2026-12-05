using CourierTrack.McpServer;

// M4: exposes CourierTrack REST endpoints as MCP tools so an AI agent (Microsoft Foundry, Copilot Studio,
// VS Code) can answer "Where is my parcel?" and reschedule a delivery.
//
// The server holds no credentials of its own. Calls go through the Ocelot gateway, and the caller's
// "Authorization: Bearer <customer JWT>" header is forwarded, so the agent can only see and change
// what that customer could in the app.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient(CourierTools.Gateway, c =>
{
    c.BaseAddress = new Uri(builder.Configuration["Gateway:BaseUrl"] ?? "http://localhost:5000");
    c.Timeout = TimeSpan.FromSeconds(15);
});

builder.Services
    .AddMcpServer(o => o.ServerInfo = new() { Name = "couriertrack", Version = "1.0.0" })
    .WithHttpTransport(o => o.Stateless = true)
    .WithTools<CourierTools>();

var app = builder.Build();

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

app.MapGet("/", () => Results.Text("CourierTrack MCP server. Endpoint: POST /mcp (Streamable HTTP). Tools: track_parcel, list_my_shipments, reschedule_delivery."));
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapMcp("/mcp");

app.Run();
