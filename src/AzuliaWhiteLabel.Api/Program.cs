using System.Net;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Auth;
using AzuliaWhiteLabel.Api.Configuration;
using AzuliaWhiteLabel.Api.Endpoints;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Api.Mcp;
using AzuliaWhiteLabel.Api.Tenancy;
using AzuliaWhiteLabel.Application;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Infrastructure;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;

DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddSupabaseAuthentication(builder.Configuration);

builder.Services.AddScoped<RequestTenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<RequestTenantContext>());
builder.Services.AddScoped<AzuliaWhiteLabel.Application.Platform.ITenantContextSetter>(sp => sp.GetRequiredService<RequestTenantContext>());
builder.Services.AddScoped<RequestSchoolScope>();
builder.Services.AddScoped<ISchoolScope>(sp => sp.GetRequiredService<RequestSchoolScope>());

// The frontend (Next.js) proxies /api on each client's host and sends that host in X-Forwarded-Host.
// Forwarded headers are honored only from trusted proxies: loopback by default, plus ReverseProxy:KnownProxies (single
// addresses) and ReverseProxy:KnownNetworks (CIDR ranges, e.g. the Fly.io proxy, which connects from its private network).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    foreach (var proxy in builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
        options.KnownProxies.Add(IPAddress.Parse(proxy));
    foreach (var network in builder.Configuration.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [])
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
});

var errorMessages = ErrorMessageCatalog.Load();
builder.Services.AddSingleton(errorMessages);
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    // Unhandled exceptions: generic PT-BR text, no internals in the response.
    if (context.ProblemDetails.Status >= StatusCodes.Status500InternalServerError)
    {
        context.ProblemDetails.Title = errorMessages.Resolve(GeneralErrors.Unexpected.Code);
        context.ProblemDetails.Detail = null;
    }
});

const string FrontendCorsPolicy = "Frontend";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy(FrontendCorsPolicy, policy => policy
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

// Anonymous endpoints that take a code (invitation, password reset): few attempts per client IP.
var codeAttempts = builder.Configuration.GetValue("RateLimits:CodeAttempts", 10);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(InvitationEndpoints.CodeAttemptsPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = codeAttempts, Window = TimeSpan.FromMinutes(5) }));
});

builder.Services.AddOpenApi();
builder.Services.AddPlatformMcp();

var app = builder.Build();

app.UseForwardedHeaders();
// The API answers JSON and files, never pages: no sniffing, framing or referrer. HTTPS is forced by the Fly proxy.
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next(context);
});
if (!app.Environment.IsDevelopment())
    app.UseHsts();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseCors(FrontendCorsPolicy);
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>(); // before authorization: membership needs the tenant
app.UseAuthorization();
app.UseMiddleware<AccessMiddleware>(); // role, school and permission of the endpoint's access policy
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
    app.MapOpenApi().AllowWithoutTenant().AllowAnonymous();

app.MapHealthChecks("/health").AllowWithoutTenant().AllowAnonymous();
app.MapEndpoints();
app.MapPlatformMcp();

app.Run();

public partial class Program;
