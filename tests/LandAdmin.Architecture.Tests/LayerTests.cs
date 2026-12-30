using System.Reflection;

namespace LandAdmin.Architecture.Tests;

/// <summary>
/// Enforces the onion: dependencies point inward only.
/// Domain ← Application ← Infrastructure, with the API and the web app on the outside.
/// </summary>
public sealed class LayerTests
{
    private static readonly Assembly Domain = typeof(Domain.Common.Entity).Assembly;
    private static readonly Assembly Application = typeof(Application.DependencyInjection).Assembly;
    private static readonly Assembly Infrastructure = typeof(Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly Contracts = typeof(Contracts.CompanyDto).Assembly;
    private static readonly Assembly Api = Assembly.Load("LandAdmin.Api");
    private static readonly Assembly Web = Assembly.Load("LandAdmin.Web");

    private static string[] References(Assembly a) => a.GetReferencedAssemblies().Select(r => r.Name!).ToArray();

    private static string[] OurReferences(Assembly a) => References(a).Where(n => n.StartsWith("LandAdmin.")).Order().ToArray();

    [Fact]
    public void Domain_depends_on_no_other_layer() => Assert.Empty(OurReferences(Domain));

    [Fact]
    public void Domain_does_not_use_entity_framework_or_aspnet()
    {
        var refs = References(Domain);
        Assert.DoesNotContain(refs, n => n.StartsWith("Microsoft.EntityFrameworkCore") || n.StartsWith("Microsoft.AspNetCore"));
    }

    [Fact]
    public void Contracts_depend_on_nothing_of_ours() => Assert.Empty(OurReferences(Contracts));

    [Fact]
    public void Application_depends_only_on_domain_and_contracts() =>
        Assert.Equal(["LandAdmin.Contracts", "LandAdmin.Domain"], OurReferences(Application));

    [Fact]
    public void Application_does_not_use_aspnet_identity_or_the_sql_server_provider()
    {
        var refs = References(Application);
        Assert.DoesNotContain(refs, n => n.StartsWith("Microsoft.AspNetCore"));
        Assert.DoesNotContain(refs, n => n.StartsWith("Microsoft.EntityFrameworkCore.SqlServer"));
        Assert.DoesNotContain(refs, n => n.Contains("IdentityModel"));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_api_or_web() =>
        Assert.DoesNotContain(OurReferences(Infrastructure), n => n is "LandAdmin.Api" or "LandAdmin.Web" or "LandAdmin.Client");

    [Fact]
    public void Only_the_composition_root_of_the_api_uses_infrastructure()
    {
        // The API's endpoints, filters and middleware work through Application services. Program.cs
        // (top-level statements, compiled into the Program type) is the one place that may register Infrastructure.
        var offenders = Api.GetTypes()
            .Where(t => t.Namespace?.StartsWith("LandAdmin.Api") == true)
            .Where(t => UsesTypesFrom(t, Infrastructure))
            .Select(t => t.FullName)
            .ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void Web_app_talks_to_the_api_only_through_the_client() =>
        Assert.Equal(["LandAdmin.Client", "LandAdmin.Contracts"], OurReferences(Web));

    [Fact]
    public void Infrastructure_adapters_are_internal()
    {
        var publicAdapters = Infrastructure.GetExportedTypes()
            .Where(t => t.GetInterfaces().Any(i => i.Assembly == Application))
            .Where(t => t.Name != "LandAdminDbContext") // EF tooling and the seeder need the context itself
            .Select(t => t.FullName)
            .ToList();
        Assert.Empty(publicAdapters);
    }

    private static bool UsesTypesFrom(Type type, Assembly assembly)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        IEnumerable<Type> used =
            type.GetFields(all).Select(f => f.FieldType)
                .Concat(type.GetProperties(all).Select(p => p.PropertyType))
                .Concat(type.GetMethods(all).SelectMany(m => m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType)))
                .Concat(type.GetConstructors(all).SelectMany(c => c.GetParameters().Select(p => p.ParameterType)));
        return used.SelectMany(Flatten).Any(t => t.Assembly == assembly);
    }

    private static IEnumerable<Type> Flatten(Type t) =>
        t.IsGenericType ? t.GetGenericArguments().SelectMany(Flatten).Append(t) : t.HasElementType ? Flatten(t.GetElementType()!) : [t];
}
