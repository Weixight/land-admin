using LandAdmin.Api.Common;
using LandAdmin.Api.Access;
using LandAdmin.Application.Files;
using LandAdmin.Domain.Files;
using LandAdmin.Domain.Companies;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Api.Endpoints;

internal static class FileEndpoints
{
    // A little more than the largest file, for the form around it.
    private const long MaxRequestBytes = StoredFile.MaxBytes + 64 * 1024;

    public static void MapFileEndpoints(this IEndpointRouteBuilder app)
    {
        // Upload first, then name the file's id when importing a plan or recording a payment.
        // No antiforgery token: callers send a bearer token, which a browser never attaches by itself.
        app.MapPost("/api/files", async (IFormFile file, FileStore files, CancellationToken ct) =>
            {
                using var content = new MemoryStream();
                await file.CopyToAsync(content, ct);
                return (await files.AddAsync(file.FileName, content.ToArray(), ct)).ToHttp();
            })
            .WithTags("Files").RequireAuthorization().DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
            .RequireRole(CompanyRole.SurveyOfficer, CompanyRole.GisOfficer, CompanyRole.EstateManager, CompanyRole.Administrator);
    }

    public static IResult ToDownload(this FileContent file) => Results.File(file.Bytes, file.ContentType, file.Name);
}
