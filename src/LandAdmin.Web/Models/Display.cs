using LandAdmin.Contracts;

namespace LandAdmin.Web.Models;

public static class RoleLabels
{
    public static readonly string[] Staff =
        [RoleNames.SurveyOfficer, RoleNames.GisOfficer, RoleNames.EstateManager, RoleNames.Approver, RoleNames.Administrator];

    public static string For(string role) => role switch
    {
        RoleNames.LandOwner => "Land owner",
        RoleNames.SurveyOfficer => "Survey officer",
        RoleNames.GisOfficer => "GIS officer",
        RoleNames.EstateManager => "Estate manager",
        _ => role,
    };

    public static string Icon(string role) => role switch
    {
        RoleNames.Administrator => "bi-shield-lock",
        RoleNames.Approver => "bi-patch-check",
        RoleNames.SurveyOfficer or RoleNames.Surveyor => "bi-rulers",
        RoleNames.GisOfficer => "bi-map",
        RoleNames.EstateManager => "bi-buildings",
        RoleNames.Lawyer => "bi-briefcase",
        RoleNames.LandOwner => "bi-house-check",
        _ => "bi-person",
    };
}

/// <summary>Small formatting helpers shared by the views.</summary>
public static class Display
{
    public static string Kind(TenantDto t) => t.Kind == "PrivateEstate" ? "Private estate" : "State ministry";

    public static string KindIcon(TenantDto t) => t.Kind == "PrivateEstate" ? "bi-buildings" : "bi-bank";

    public static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpperInvariant(),
            _ => (parts[0][..1] + parts[^1][..1]).ToUpperInvariant(),
        };
    }

    /// <summary>"NotStarted" becomes "not started".</summary>
    public static string Kyc(string status) =>
        System.Text.RegularExpressions.Regex.Replace(status, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();

    public static string FirstName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;

    public static string Greeting(DateTimeOffset now) => now.Hour switch { < 12 => "Good morning", < 17 => "Good afternoon", _ => "Good evening" };

    /// <summary>An audit entry as a sentence, for example "granted Estate manager".</summary>
    public static string Describe(AuditEntryDto e) => e.Action switch
    {
        "tenant.created" => "created this workspace",
        "member.role_granted" => $"granted the {RoleLabels.For(e.Remarks ?? "")} role",
        "member.role_revoked" => $"removed the {RoleLabels.For(e.Remarks ?? "")} role",
        "member.joined" => $"joined as {RoleLabels.For(e.Remarks ?? "")}",
        "settings.plot_sizes_changed" => $"changed the plot sizes: {e.Remarks}",
        "land.added" => $"added the land {e.Remarks}",
        "land.allotted" => $"allotted {e.Remarks}",
        "survey.submitted" => $"sent a survey of {e.Remarks}",
        "survey.signed" => $"signed the survey of {e.Remarks}",
        "survey.returned" => $"returned the survey of {e.Remarks}",
        _ => e.Action.Replace('.', ' ').Replace('_', ' '),
    };

    public static string ActionIcon(AuditEntryDto e) => e.Action switch
    {
        "tenant.created" => "bi-stars",
        "member.role_granted" => "bi-person-plus",
        "member.role_revoked" => "bi-person-dash",
        "member.joined" => "bi-box-arrow-in-right",
        "settings.plot_sizes_changed" or "land.allotted" => "bi-bounding-box",
        "land.added" => "bi-geo-alt",
        "survey.submitted" or "survey.signed" or "survey.returned" => "bi-rulers",
        _ => "bi-clock-history",
    };

    public static string Ago(DateTimeOffset when, DateTimeOffset now)
    {
        var d = now - when;
        if (d < TimeSpan.FromMinutes(1)) return "just now";
        if (d < TimeSpan.FromHours(1)) return $"{(int)d.TotalMinutes} min ago";
        if (d < TimeSpan.FromDays(1)) return $"{(int)d.TotalHours} h ago";
        if (d < TimeSpan.FromDays(7)) return $"{(int)d.TotalDays} d ago";
        return when.ToString("d MMM yyyy");
    }
}
