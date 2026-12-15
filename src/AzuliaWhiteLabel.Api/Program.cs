using System.Net;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Auth;
using AzuliaWhiteLabel.Api.Configuration;
using AzuliaWhiteLabel.Api.Endpoints;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Api.Tenancy;
using AzuliaWhiteLabel.Application;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;

DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddSupabaseAuthentication(builder.Configuration);

builder.Services.AddScoped<RequestTenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<RequestTenantContext>());
builder.Services.AddScoped<RequestSchoolScope>();
builder.Services.AddScoped<ISchoolScope>(sp => sp.GetRequiredService<RequestSchoolScope>());

// The frontend (Next.js) proxies /api on each client's host and sends that host in X-Forwarded-Host.
// Forwarded headers are honored only from trusted proxies: loopback by default, plus ReverseProxy:KnownProxies.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    foreach (var proxy in builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
        options.KnownProxies.Add(IPAddress.Parse(proxy));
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

builder.Services.AddOpenApi();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseCors(FrontendCorsPolicy);
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>(); // before authorization: membership needs the tenant
app.UseAuthorization();
app.UseMiddleware<AccessMiddleware>(); // role, school and permission of the endpoint's access policy

if (app.Environment.IsDevelopment())
    app.MapOpenApi().AllowWithoutTenant().AllowAnonymous();

app.MapHealthChecks("/health").AllowWithoutTenant().AllowAnonymous();
app.MapEndpoints();

app.Run();

public partial class Program;
