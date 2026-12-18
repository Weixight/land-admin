namespace LandAdmin.Domain.Tenancy;

public enum TenantKind
{
    /// <summary>A state ministry of lands: issues C of O, collects ground rent and fees.</summary>
    StateMinistry = 1,

    /// <summary>A private estate, family land holder or cooperative that allocates plots from a large parcel.</summary>
    PrivateEstate = 2,
}
