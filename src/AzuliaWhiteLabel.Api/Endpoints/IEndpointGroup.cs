using System.Reflection;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>
/// A feature's endpoints. Implementations are discovered by <see cref="EndpointGroupExtensions.MapEndpoints"/>,
/// so adding a feature never touches Program.cs.
/// </summary>
public interface IEndpointGroup
{
    void Map(IEndpointRouteBuilder app);
}

public static class EndpointGroupExtensions
{
    public static IEndpointRouteBuilder MapEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        var groups = Assembly.GetExecutingAssembly().GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && t.IsAssignableTo(typeof(IEndpointGroup)))
            .Select(t => (IEndpointGroup)Activator.CreateInstance(t)!);

        foreach (var group in groups)
            group.Map(api);

        return app;
    }
}
