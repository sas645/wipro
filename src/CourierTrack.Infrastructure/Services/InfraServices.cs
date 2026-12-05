using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using CourierTrack.Application.Abstractions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;

namespace CourierTrack.Infrastructure.Services;

/// <summary>PBKDF2 hashing via ASP.NET Core Identity's battle-tested hasher (no home-grown crypto).</summary>
public sealed class PasswordService : IPasswordService
{
    private readonly PasswordHasher<object> _hasher = new();
    private static readonly object Subject = new();

    public string Hash(string password) => _hasher.HashPassword(Subject, password);

    public bool Verify(string hash, string password)
        => _hasher.VerifyHashedPassword(Subject, hash, password) != PasswordVerificationResult.Failed;
}

/// <summary>Dev storage: writes POD photos under wwwroot/uploads/pod.</summary>
public sealed class LocalFileStorage(IHostEnvironment env) : IFileStorage
{
    public async Task<string> SaveAsync(string fileName, Stream content, string contentType, CancellationToken ct = default)
    {
        var root = Path.Combine(env.ContentRootPath, "wwwroot", "uploads", "pod");
        Directory.CreateDirectory(root);
        var safe = Path.GetFileName(fileName);
        await using var file = File.Create(Path.Combine(root, safe));
        await content.CopyToAsync(file, ct);
        return $"/uploads/pod/{safe}";
    }
}

/// <summary>Cloud storage: Azure Blob. The connection string comes from Key Vault secret <c>Storage--ConnectionString</c>.</summary>
public sealed class BlobFileStorage(string connectionString, string container) : IFileStorage
{
    public async Task<string> SaveAsync(string fileName, Stream content, string contentType, CancellationToken ct = default)
    {
        var client = new BlobContainerClient(connectionString, container);
        await client.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);
        var blob = client.GetBlobClient(Path.GetFileName(fileName));
        await blob.UploadAsync(content, new BlobHttpHeaders { ContentType = contentType }, cancellationToken: ct);
        return blob.Uri.ToString();
    }
}
