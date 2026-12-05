namespace CourierTrack.Infrastructure.Data;

/// <summary>
/// Hand-written SQL Server objects deployed by the <c>SqlObjects</c> migration.
/// Kept as constants so the migration's Up/Down stay readable and the same text is reused in docs.
/// </summary>
public static class SqlObjects
{
    public const string FailedDeliveryView = """
        CREATE OR ALTER VIEW dbo.vw_FailedDeliveryReport AS
        SELECT  s.AwbNumber,
                s.ReceiverName,
                s.ReceiverPhone,
                h.Id            AS HubId,
                h.Code          AS HubCode,
                h.City          AS HubCity,
                a.AttemptNumber,
                a.AttemptedAt,
                a.FailureReason,
                u.FullName      AS AgentName,
                a.Notes
        FROM    dbo.DeliveryAttempts a
        JOIN    dbo.Shipments s ON s.Id = a.ShipmentId
        JOIN    dbo.Hubs h      ON h.Id = s.DestinationHubId
        LEFT JOIN dbo.Users u   ON u.Id = a.AgentId
        WHERE   a.Outcome = 2;   -- AttemptOutcome.Failed
        """;

    public const string TimelineProcedure = """
        CREATE OR ALTER PROCEDURE dbo.usp_GetShipmentTimeline
            @AwbNumber NVARCHAR(12)
        AS
        BEGIN
            SET NOCOUNT ON;
            SELECT  e.ScannedAt AS EventAt,
                    CASE e.ScanType WHEN 1 THEN 'Picked up' WHEN 2 THEN 'Hub inbound'
                                    WHEN 3 THEN 'Hub outbound' WHEN 4 THEN 'Out for delivery'
                                    ELSE 'Exception' END AS EventType,
                    h.Code AS HubCode, h.City AS HubCity, e.Remarks
            FROM    dbo.ScanEvents e
            JOIN    dbo.Parcels p   ON p.Id = e.ParcelId
            JOIN    dbo.Shipments s ON s.Id = p.ShipmentId
            JOIN    dbo.Hubs h      ON h.Id = e.HubId
            WHERE   s.AwbNumber = @AwbNumber
            UNION ALL
            SELECT  a.AttemptedAt,
                    CASE a.Outcome WHEN 1 THEN 'Delivered' ELSE 'Delivery failed' END,
                    h.Code, h.City, a.Notes
            FROM    dbo.DeliveryAttempts a
            JOIN    dbo.Shipments s ON s.Id = a.ShipmentId
            JOIN    dbo.Hubs h      ON h.Id = s.DestinationHubId
            WHERE   s.AwbNumber = @AwbNumber
            ORDER BY EventAt;
        END
        """;

    public const string ChargeableWeightFunction = """
        CREATE OR ALTER FUNCTION dbo.fn_ChargeableWeight
            (@WeightKg DECIMAL(8,2), @L DECIMAL(8,2), @W DECIMAL(8,2), @H DECIMAL(8,2))
        RETURNS DECIMAL(8,2)
        AS
        BEGIN
            DECLARE @vol DECIMAL(8,2) = (@L * @W * @H) / 5000.0;
            DECLARE @kg  DECIMAL(8,2) = CASE WHEN @vol > @WeightKg THEN @vol ELSE @WeightKg END;
            RETURN CEILING(@kg * 2) / 2.0;   -- round up to 0.5 kg slab
        END
        """;

    public const string StatusAuditTrigger = """
        CREATE OR ALTER TRIGGER dbo.trg_Shipments_StatusAudit
        ON dbo.Shipments
        AFTER INSERT, UPDATE
        AS
        BEGIN
            SET NOCOUNT ON;
            INSERT INTO dbo.ShipmentStatusHistory (ShipmentId, OldStatus, NewStatus, ChangedAt)
            SELECT  i.Id, d.Status, i.Status, SYSUTCDATETIME()
            FROM    inserted i
            LEFT JOIN deleted d ON d.Id = i.Id
            WHERE   d.Id IS NULL OR d.Status <> i.Status;
        END
        """;

    public const string DropAll = """
        DROP TRIGGER IF EXISTS dbo.trg_Shipments_StatusAudit;
        DROP FUNCTION IF EXISTS dbo.fn_ChargeableWeight;
        DROP PROCEDURE IF EXISTS dbo.usp_GetShipmentTimeline;
        DROP VIEW IF EXISTS dbo.vw_FailedDeliveryReport;
        """;
}
