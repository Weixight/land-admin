using LandAdmin.Application.Common.Models;
using LandAdmin.Contracts;
using LandAdmin.Domain.Companies;

namespace LandAdmin.Application.Common;

internal static class Mapping
{
    public static CompanyDto ToDto(this Company c) => new(c.Name, c.LegalName);

    public static UserProfile ToProfile(this UserAccount u) =>
        new(u.Id, u.FullName, u.Email, u.PhoneNumber, u.PhoneConfirmed, u.KycStatus.ToString());
}
