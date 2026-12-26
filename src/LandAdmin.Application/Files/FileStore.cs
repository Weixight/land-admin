using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Contracts;
using LandAdmin.Domain.Files;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Files;

public sealed record FileContent(string Name, string ContentType, byte[] Bytes);

/// <summary>
/// Uploaded scans and photos. They are kept in the database, so they follow the same estate separation and backups as
/// the records they belong to. There is no way to fetch one by its own id: it is read through its plan or payment.
/// </summary>
public sealed class FileStore(IApplicationDbContext db, ITenantContext tenant, ICurrentUser current)
{
    public async Task<Result<StoredFileDto>> AddAsync(string? name, byte[] content, CancellationToken ct)
    {
        if (current.UserId is not { } userId || tenant.TenantId is not { } tenantId) return Error.Unauthorized();
        if (content.Length == 0) return Error.Validation("file", "The file is empty.");
        if (content.Length > StoredFile.MaxBytes) return Error.Validation("file", $"The file can be up to {StoredFile.MaxBytes / 1024 / 1024} MB.");
        if (StoredFile.ContentTypeOf(content) is not { } type) return Error.Validation("file", "Upload a PDF, JPEG or PNG.");

        name = Path.GetFileName(name?.Replace('\\', '/'))?.Trim();
        if (string.IsNullOrEmpty(name)) name = "scan";
        var file = new StoredFile(tenantId, userId, name.Length > 200 ? name[^200..] : name, type, content);
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync(ct);
        return new StoredFileDto(file.Id, file.Name, file.ContentType, file.Length);
    }

    /// <summary>Only the person who uploaded a file can attach it, so an id can't be used to reach someone else's file.</summary>
    internal Task<bool> CanAttachAsync(Guid fileId, CancellationToken ct) =>
        db.StoredFiles.AnyAsync(f => f.Id == fileId && f.UploadedByUserId == current.UserId, ct);

    internal Task<StoredFileDto> DescribeAsync(Guid fileId, CancellationToken ct) =>
        db.StoredFiles.Where(f => f.Id == fileId).Select(f => new StoredFileDto(f.Id, f.Name, f.ContentType, f.Length)).SingleAsync(ct);

    internal async Task<FileContent> ReadAsync(Guid fileId, CancellationToken ct) =>
        await db.StoredFiles.Where(f => f.Id == fileId).Select(f => new FileContent(f.Name, f.ContentType, f.Content)).SingleAsync(ct);
}
