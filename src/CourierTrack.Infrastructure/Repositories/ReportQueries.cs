using CourierTrack.Application;
using CourierTrack.Application.Abstractions;
using CourierTrack.Application.Services;
using CourierTrack.Domain;
using CourierTrack.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CourierTrack.Infrastructure.Repositories;

/// <summary>Reads backed by SQL objects: the failed-delivery view and the timeline stored procedure.</summary>
public sealed class ReportQueries(CourierDbContext db) : IReportQueries
{
    public async Task<IReadOnlyList<FailedDeliveryRow>> GetFailedDeliveriesAsync(DateTime from, DateTime to, int? hubId, CancellationToken ct = default)
    {
        var rows = await db.FailedDeliveryReport.AsNoTracking()
            .Where(r => r.AttemptedAt >= from && r.AttemptedAt < to && (hubId == null || r.HubId == hubId))
            .OrderByDescending(r => r.AttemptedAt)
            .ToListAsync(ct);

        return rows.Select(r => new FailedDeliveryRow(r.AwbNumber, r.ReceiverName, r.ReceiverPhone, r.HubCode, r.HubCity,
            r.AttemptNumber, r.AttemptedAt, TrackingService.Humanize(r.FailureReason.ToString())!, r.AgentName, r.Notes)).ToList();
    }

    public async Task<IReadOnlyList<TimelineRow>> GetTimelineAsync(string awb, CancellationToken ct = default)
        => await db.Database
            .SqlQuery<TimelineRow>($"EXEC dbo.usp_GetShipmentTimeline @AwbNumber = {awb}")
            .ToListAsync(ct);

    public async Task<DashboardStats> GetStatsAsync(CancellationToken ct = default)
    {
        var today = DateTime.UtcNow.Date;
        var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var s = db.Shipments.AsNoTracking();

        return new DashboardStats(
            await s.CountAsync(ct),
            await s.CountAsync(x => x.Status == ShipmentStatus.InTransit || x.Status == ShipmentStatus.AtHub || x.Status == ShipmentStatus.PickedUp, ct),
            await s.CountAsync(x => x.Status == ShipmentStatus.OutForDelivery, ct),
            await db.DeliveryAttempts.CountAsync(a => a.Outcome == AttemptOutcome.Delivered && a.AttemptedAt >= today, ct),
            await db.DeliveryAttempts.CountAsync(a => a.Outcome == AttemptOutcome.Failed && a.AttemptedAt >= today, ct),
            await s.Where(x => x.CreatedAt >= monthStart && x.Status != ShipmentStatus.Cancelled).SumAsync(x => (decimal?)x.Price, ct) ?? 0m);
    }
}
