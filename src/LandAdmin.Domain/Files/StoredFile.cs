using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Files;

/// <summary>A scan, photo or PDF someone uploaded: a paper survey plan, or the evidence of a payment.</summary>
public sealed class StoredFile : Entity, ITenantOwned
{
    public const int MaxBytes = 15 * 1024 * 1024;

    private StoredFile() { }

    /// <param name="contentType">Worked out from the content by <see cref="ContentTypeOf"/>, not taken from the sender.</param>
    public StoredFile(Guid tenantId, Guid uploadedByUserId, string name, string contentType, byte[] content)
    {
        TenantId = tenantId;
        UploadedByUserId = uploadedByUserId;
        Name = name;
        ContentType = contentType;
        Content = content;
        Length = content.Length;
    }

    public Guid TenantId { get; private set; }
    public Guid UploadedByUserId { get; private set; }
    public string Name { get; private set; } = "";
    public string ContentType { get; private set; } = "";
    public int Length { get; private set; }
    public byte[] Content { get; private set; } = [];

    /// <summary>Recognises PDF, JPEG and PNG by their first bytes. Null for anything else.</summary>
    public static string? ContentTypeOf(ReadOnlySpan<byte> content) =>
        content.StartsWith("%PDF-"u8) ? "application/pdf"
        : content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "image/png"
        : null;
}
