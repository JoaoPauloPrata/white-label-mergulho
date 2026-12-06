using System.Globalization;
using System.Text.Json;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Core.Catraca;

public static class OrigensAcesso
{
    public const string Webhook = "webhook";
    public const string Polling = "polling";
}

/// <summary>
/// Transforma UMA passagem na catraca em presença — ou num registro no log
/// dizendo exatamente por que não.
/// </summary>
/// <remarks>
/// <para>
/// Webhook e polling produzem o mesmo <see cref="AcessoEvo"/> e passam por aqui. Um
/// caminho só: na Pacto, dois caminhos com a mesma regra divergiram em produção
/// (FUNC-34).
/// </para>
/// <para>
/// <b>Nunca cria aluno.</b> Na Pacto o webhook criou 451 alunos indevidos numa
/// escola — 401 deles porque cada passagem de alguém desconhecido virava aluno
/// novo. Quem decide que alguém é aluno da natação é a conciliação, que vê a base
/// inteira. Pessoa desconhecida aqui vira <c>ignored</c>, e só.
/// </para>
/// </remarks>
public sealed class ProcessadorDeAcesso(IRepositorioEvo evo, IRepositorioAlunos alunos)
{
    public async Task<string> ProcessarAsync(
        ConfigEscolaEvo cfg,
        AcessoEvo acesso,
        string origem,
        Guid? tokenId,
        JsonElement? corpo,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        ArgumentNullException.ThrowIfNull(acesso);

        // O polling relê janelas sobrepostas: a mesma passagem chega de novo.
        var ja = await evo.PassagemJaRegistradaAsync(cfg.SchoolId, acesso.Chave, ct);
        if (ja.Ok && ja.Valor)
        {
            return StatusEvento.Duplicado;
        }

        var (status, detalhe, aluno) = await DecidirAsync(cfg, acesso, ct);

        await evo.RegistrarEventoAsync(
            new EventoEvo
            {
                SchoolId = cfg.SchoolId,
                Origin = origem,
                EventType = "entry",
                ExternalId = acesso.IdMember?.ToString(CultureInfo.InvariantCulture),
                StudentName = aluno?.Nome ?? acesso.Nome,
                StudentId = aluno?.Id,
                Status = status,
                Detail = detalhe,
                TokenId = tokenId,
                EntryKey = acesso.Chave,
            },
            corpo,
            ct);

        return status;
    }

    private async Task<(string Status, string Detalhe, AlunoDaCatraca? Aluno)> DecidirAsync(
        ConfigEscolaEvo cfg, AcessoEvo acesso, CancellationToken ct)
    {
        // A allowlist roda SEMPRE, mesmo na fase de escuta: o veredito vai para o
        // log, e é lendo esse log que a lista de vocabulário é preenchida.
        var veredito = AcessosLiberados.Avaliar(acesso, out var motivo);
        var quando = string.Create(CultureInfo.InvariantCulture, $"{acesso.Data:dd/MM/yyyy} {acesso.Hora:HH:mm}");

        if (veredito != VereditoAcesso.Liberado)
        {
            return (StatusEvento.Ignorado, $"{quando} — {motivo}", null);
        }

        if (!cfg.AutoAttendanceActive)
        {
            return (StatusEvento.Ignorado, $"{quando} — escuta: presença automática desligada ({motivo})", null);
        }

        if (cfg.EstaPausada)
        {
            return (StatusEvento.Ignorado, $"{quando} — integração pausada pela trava de segurança", null);
        }

        var resolvido = await alunos.ResolverAlunoAsync(cfg.SchoolId, acesso.IdMember!.Value, ct);
        if (!resolvido.Ok)
        {
            return (StatusEvento.Erro, $"{quando} — {resolvido.Erro}", null);
        }

        if (resolvido.Valor is not { } aluno)
        {
            return (StatusEvento.Ignorado,
                $"{quando} — pessoa da EVO sem aluno no Azulia (a catraca não cria aluno; a conciliação diária decide)",
                null);
        }

        if (!aluno.Ativo)
        {
            return (StatusEvento.Ignorado, $"{quando} — aluno inativo no Azulia", aluno);
        }

        var detalhe = new Dictionary<string, object?>
        {
            ["hora"] = acesso.Hora.ToString("HH:mm", CultureInfo.InvariantCulture),
            ["coletor"] = acesso.Coletor,
            ["meio"] = acesso.Tipo,
        };

        var r = await alunos.RegistrarPresencaAsync(cfg.SchoolId, aluno.Id, acesso.Data, acesso.Hora, detalhe, ct);
        if (!r.Ok)
        {
            return (StatusEvento.Erro, $"{quando} — {r.Erro}", aluno);
        }

        var situacao = r.Valor.ValueKind == JsonValueKind.Object && r.Valor.TryGetProperty("situacao", out var s)
            ? s.GetString()
            : null;

        return situacao switch
        {
            "registrada" => (StatusEvento.Processado, $"{quando} — presença em {Texto(r.Valor, "turma")} ({Texto(r.Valor, "inicio")})", aluno),
            "ja_marcado" => (StatusEvento.Duplicado, $"{quando} — já havia presença nesta aula", aluno),
            "sem_turma" => (StatusEvento.Ignorado, $"{quando} — sem_turma: aluno só em turma de espera", aluno),
            "turma_sem_aula" => (StatusEvento.Ignorado, $"{quando} — turma_sem_aula: nenhuma aula da turma neste dia", aluno),
            "fora_da_janela" => (StatusEvento.Ignorado, $"{quando} — fora_da_janela: nenhuma aula entre 30 min antes do início e o fim", aluno),
            _ => (StatusEvento.Erro, $"{quando} — resposta inesperada da presença: {situacao ?? "vazia"}", aluno),
        };
    }

    private static string Texto(JsonElement obj, string campo) =>
        obj.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "?";
}
