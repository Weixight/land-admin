using System.Threading.RateLimiting;
using LandAdmin.Api.Endpoints;
using LandAdmin.Api.Access;
using LandAdmin.Application;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Companies;
using LandAdmin.Infrastructure;
using LandAdmin.Infrastructure.Seeding;

var builder = WebApplication.CreateBuilder(args);

// Composition root: the inner layers first, then what only the web host can provide.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<CurrentUser>());
builder.Services.AddSingleton(new SetupOptions(CodeRequired: !builder.Environment.IsDevelopment(), builder.Configuration["Setup:Code"]));
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.RateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimits:AuthPerMinute", 20),
            Window = TimeSpan.FromMinutes(1),
        }));
});

// Browser clients on other origins (none yet: the web app calls the API from its server).
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
{
    if (builder.Environment.IsDevelopment())
        p.SetIsOriginAllowed(origin => new Uri(origin).IsLoopback);
    else
        p.WithOrigins(allowedOrigins);
    p.AllowAnyHeader().AllowAnyMethod();
}));

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

app.UseCors();
app.UseAuthentication();
app.UseMiddleware<CurrentUserMiddleware>();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapAuthEndpoints();
app.MapCompanyEndpoints();
app.MapLandEndpoints();
app.MapFileEndpoints();
app.MapSalesEndpoints();

await DatabaseInitializer.InitializeAsync(app.Services);
app.Run();

public partial class Program;
