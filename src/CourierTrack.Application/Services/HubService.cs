using CourierTrack.Application.Abstractions;
using CourierTrack.Domain.Entities;

namespace CourierTrack.Application.Services;

public interface IHubService
{
    Task<IReadOnlyList<Hub>> ListAsync(CancellationToken ct = default);
    Task<Hub?> FindServingAsync(string pincode, CancellationToken ct = default);
    Task<CsvImportResult> ImportCsvAsync(Stream csv, CancellationToken ct = default);
    Task<bool> CodeExistsAsync(string code, CancellationToken ct = default);
}

public sealed class HubService(IHubRepository hubs, IUnitOfWork uow, ICsvService csv) : IHubService
{
    public async Task<IReadOnlyList<Hub>> ListAsync(CancellationToken ct = default)
        => (await hubs.ListAsync(h => h.IsActive, ct)).OrderBy(h => h.City).ToList();

    public Task<Hub?> FindServingAsync(string pincode, CancellationToken ct = default)
        => hubs.FindServingPincodeAsync(pincode.Trim(), ct);

    public Task<bool> CodeExistsAsync(string code, CancellationToken ct = default)
        => hubs.AnyAsync(h => h.Code == code.Trim().ToUpper(), ct);

    /// <summary>File I/O: bulk-onboard hubs from a CSV upload. Bad rows are reported, not fatal.</summary>
    public async Task<CsvImportResult> ImportCsvAsync(Stream stream, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var rows = await csv.ReadAsync(stream, (cols, line) =>
        {
            if (cols.Length < 7) { errors.Add($"Line {line}: expected 7 columns, found {cols.Length}."); return null; }
            if (!double.TryParse(cols[5], System.Globalization.CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(cols[6], System.Globalization.CultureInfo.InvariantCulture, out var lng))
            { errors.Add($"Line {line}: latitude/longitude must be numbers."); return null; }
            if (cols[4].Length != 6 || !cols[4].All(char.IsDigit)) { errors.Add($"Line {line}: pincode must be 6 digits."); return null; }
            return new HubCsvRow(cols[0].ToUpperInvariant(), cols[1], cols[2], cols[3], cols[4], lat, lng);
        }, ct);

        var existing = (await hubs.ListAsync(null, ct)).Select(h => h.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fresh = rows.Where(r => existing.Add(r.Code)).ToList();

        await hubs.AddRangeAsync(fresh.Select(r => new Hub
        {
            Code = r.Code, Name = r.Name, City = r.City, State = r.State, Pincode = r.Pincode, Latitude = r.Latitude, Longitude = r.Longitude
        }), ct);
        await uow.SaveChangesAsync(ct);

        return new CsvImportResult(fresh.Count, rows.Count - fresh.Count + errors.Count, errors);
    }
}
