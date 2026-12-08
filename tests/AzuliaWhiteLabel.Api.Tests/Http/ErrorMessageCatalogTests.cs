using System.Reflection;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Api.Tests.Http;

public class ErrorMessageCatalogTests
{
    private readonly ErrorMessageCatalog _catalog = ErrorMessageCatalog.Load();

    /// <summary>Every <see cref="Error"/> declared as a static field in Domain or Application has PT-BR text.</summary>
    [Fact]
    public void Every_declared_error_code_has_a_message()
    {
        Assembly[] assemblies =
        [
            typeof(Error).Assembly,
            typeof(AzuliaWhiteLabel.Application.DependencyInjection).Assembly
        ];

        var declaredCodes = assemblies
            .SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f.FieldType.IsAssignableTo(typeof(Error)))
            .Select(f => ((Error)f.GetValue(null)!).Code)
            .Where(code => code.Length > 0)
            .Distinct();

        var missing = declaredCodes.Where(code => _catalog.TryResolve(code) is null).ToList();

        Assert.True(missing.Count == 0, $"Missing PT-BR messages for: {string.Join(", ", missing)}");
    }

    [Fact]
    public void Unknown_code_falls_back_to_generic_message()
    {
        Assert.Equal(_catalog.Resolve(GeneralErrors.Unexpected.Code), _catalog.Resolve("Nope.Unknown"));
    }
}
