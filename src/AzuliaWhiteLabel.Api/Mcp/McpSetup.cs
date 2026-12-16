using AzuliaWhiteLabel.Api.Access;
using ModelContextProtocol.Protocol;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>
/// MCP server of the platform (task 151): Streamable HTTP at <c>/api/mcp</c> on each client's host, stateless (every
/// request stands alone, so any API instance answers it). Authentication and tenant are the API's own: a personal
/// access token (or a session) of a member of the host's tenant.
/// </summary>
internal static class McpSetup
{
    public const string Route = "/api/mcp";

    private const string Instructions = """
        This server acts as the signed-in user on one client (school network) of a white-label platform for swimming and
        diving schools, with exactly that user's permissions. Texts shown to people are in Brazilian Portuguese.
        - Start with get_my_context: it tells who the user is and which schools (with ids, roles and permissions) they
          can work on. Operations marked "school" need one of those school ids.
        - Brand customization (client admins): get_branding, update_brand_identity, set_module_labels, set_terms,
          upload_brand_asset, remove_brand_asset. Read get_branding before changing anything.
        - Everything else in the web interface: list_api_operations to find the operation, then call_api.
        - Errors come back with the message the interface would show; explain them to the user in their language.
        """;

    public static IServiceCollection AddPlatformMcp(this IServiceCollection services)
    {
        services.AddHttpClient(ApiLoopback.ClientName, (sp, client) => client.BaseAddress = ApiLoopback.BaseAddress(sp));
        services.AddHttpClient(SafeImageDownloader.ClientName, client => client.Timeout = TimeSpan.FromSeconds(20))
            .ConfigurePrimaryHttpMessageHandler(SafeImageDownloader.CreateHandler);
        services.AddScoped<ApiLoopback>();
        services.AddScoped<SafeImageDownloader>();

        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "azulia-whitelabel", Title = "Plataforma", Version = "1.0.0" };
                options.ServerInstructions = Instructions;
            })
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<ApiTools>()
            .WithTools<BrandingTools>();

        return services;
    }

    /// <summary>Same fallback authorization as every endpoint (authenticated member of the host's tenant).</summary>
    public static void MapPlatformMcp(this IEndpointRouteBuilder app)
        => app.MapMcp(Route).RequireMember().WithTags("Mcp");
}
