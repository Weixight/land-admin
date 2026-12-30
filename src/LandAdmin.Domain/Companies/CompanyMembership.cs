using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Companies;

/// <summary>One role that one user holds in the company.</summary>
public sealed class CompanyMembership : Entity
{
    private CompanyMembership() { }

    public CompanyMembership(Guid userId, CompanyRole role, Guid? grantedByUserId)
    {
        UserId = userId;
        Role = role;
        GrantedByUserId = grantedByUserId;
    }

    public Guid UserId { get; private set; }
    public CompanyRole Role { get; private set; }
    public Guid? GrantedByUserId { get; private set; }
}
