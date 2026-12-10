using AzuliaWhiteLabel.Api.Configuration;
using AzuliaWhiteLabel.Api.Endpoints;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Infrastructure;

DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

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

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors(FrontendCorsPolicy);

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapHealthChecks("/health");
app.MapEndpoints();

app.Run();

public partial class Program;
