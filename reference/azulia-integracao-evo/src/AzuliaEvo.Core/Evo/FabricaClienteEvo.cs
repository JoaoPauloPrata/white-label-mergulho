using AzuliaEvo.Core.Azulia;
using Microsoft.Extensions.Logging;

namespace AzuliaEvo.Core.Evo;

/// <summary>Monta o cliente EVO de uma escola. Interface para os testes injetarem um falso.</summary>
public interface IFabricaClienteEvo
{
    /// <summary>Com a credencial que está no cofre.</summary>
    Task<Resultado<IClienteEvo>> CriarAsync(ConfigEscolaEvo config, PrioridadeCota prioridade, CancellationToken ct);

    /// <summary>
    /// Com uma credencial digitada agora na tela, ainda não gravada (descobrir
    /// unidades antes de salvar). A secret key só vive em memória durante a chamada.
    /// </summary>
    IClienteEvo CriarComCredencial(Guid schoolId, CredencialEvo credencial, string plano, PrioridadeCota prioridade);
}

/// <summary>
/// É aqui — e só aqui — que a secret key sai do cofre.
/// </summary>
public sealed class FabricaClienteEvo(
    Func<HttpClient> criarHttp,
    IRepositorioEvo repositorio,
    ILoggerFactory logs) : IFabricaClienteEvo
{
    public async Task<Resultado<IClienteEvo>> CriarAsync(ConfigEscolaEvo config, PrioridadeCota prioridade, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (!config.TemCredencial)
        {
            return Resultado<IClienteEvo>.Falha("cadastre o DNS da academia e a secret key da EVO primeiro");
        }

        var secret = await repositorio.ObterSecretAsync(config.SchoolId, ct);
        if (!secret.Ok)
        {
            return secret.PropagarFalha<IClienteEvo>();
        }

        var credencial = new CredencialEvo(config.ApiBaseUrl, config.EvoDns!, secret.Valor, config.EvoBranchId);
        return Resultado<IClienteEvo>.Sucesso(CriarComCredencial(config.SchoolId, credencial, config.ApiPlan, prioridade));
    }

    public IClienteEvo CriarComCredencial(Guid schoolId, CredencialEvo credencial, string plano, PrioridadeCota prioridade)
    {
        var (dia, mes) = PoliticaDeCota.Limites(plano, prioridade);

        return new ClienteEvo(
            criarHttp(),
            credencial,
            ct => repositorio.ReservarRequisicoesAsync(schoolId, 1, dia, mes, ct),
            logs.CreateLogger<ClienteEvo>());
    }
}
