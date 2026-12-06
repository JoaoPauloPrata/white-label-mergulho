using System.Globalization;
using System.Text.Json;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Catraca;
using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Core.Tecnofit;

/// <summary>
/// Transforma UMA passagem na catraca da Tecnofit em presença — ou num registro no
/// log dizendo exatamente por que não. O espelho de <see cref="ProcessadorDeAcesso"/>.
/// </summary>
/// <remarks>
/// <b>Nunca cria aluno.</b> Na Pacto o webhook criou 451 alunos indevidos. Quem decide
/// que alguém é aluno da natação é a conciliação, que vê a base inteira. Pessoa
/// desconhecida aqui vira <c>ignored</c>, e só.
/// </remarks>
public sealed class ProcessadorDeAcessoTecnofit(IRepositorioTecnofit repo)
{
    public async Task<string> ProcessarAsync(
        ConfigEscolaTecnofit cfg, AcessoEvo acesso, string origem, JsonElement? corpo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        ArgumentNullException.ThrowIfNull(acesso);

        // O polling relê janelas sobrepostas: a mesma passagem chega de novo.
        var ja = await repo.PassagemJaRegistradaAsync(cfg.SchoolId, acesso.Chave, ct);
        if (ja.Ok && ja.Valor)
        {
            return StatusEvento.Duplicado;
        }

        var (status, detalhe, aluno) = await DecidirAsync(cfg, acesso, ct);

        await repo.RegistrarEventoAsync(
            new EventoTecnofit
            {
                SchoolId = cfg.SchoolId,
                Origin = origem,
                EventType = "turnstile",
                ExternalId = acesso.IdMember?.ToString(CultureInfo.InvariantCulture),
                StudentName = aluno?.Nome ?? acesso.Nome,
                StudentId = aluno?.Id,
                Status = status,
                Detail = detalhe,
                EntryKey = acesso.Chave,
            },
            corpo,
            ct);

        return status;
    }

    private async Task<(string Status, string Detalhe, AlunoDaCatraca? Aluno)> DecidirAsync(
        ConfigEscolaTecnofit cfg, AcessoEvo acesso, CancellationToken ct)
    {
        // A allowlist roda SEMPRE, mesmo na fase de escuta: o veredito vai para o log.
        var veredito = FrequenciasLiberadas.Avaliar(acesso, out var motivo);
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

        var resolvido = await repo.ResolverAlunoAsync(cfg.SchoolId, acesso.IdMember!.Value, ct);
        if (!resolvido.Ok)
        {
            return (StatusEvento.Erro, $"{quando} — {resolvido.Erro}", null);
        }

        if (resolvido.Valor is not { } aluno)
        {
            return (StatusEvento.Ignorado,
                $"{quando} — cliente da Tecnofit sem aluno no Azulia (a catraca não cria aluno; a conciliação diária decide)",
                null);
        }

        if (!aluno.Ativo)
        {
            return (StatusEvento.Ignorado, $"{quando} — aluno inativo no Azulia", aluno);
        }

        var detalhe = new Dictionary<string, object?>
        {
            ["hora"] = acesso.Hora.ToString("HH:mm", CultureInfo.InvariantCulture),
            ["meio"] = acesso.Tipo,
        };

        var r = await repo.RegistrarPresencaAsync(cfg.SchoolId, aluno.Id, acesso.Data, acesso.Hora, detalhe, ct);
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

/// <summary>
/// Lê a catraca da Tecnofit por polling (<c>GET /v1/attendances?type=turnstile</c>).
/// </summary>
/// <remarks>
/// <para>
/// A Tecnofit tem API de webhook, mas a documentação não diz qual evento corresponde
/// à catraca nem como a assinatura HMAC chega no cabeçalho. Enquanto isso não for
/// confirmado com o suporte, a catraca é lida por polling — que é documentado.
/// </para>
/// <para>
/// <c>/v1/attendances</c> filtra por DATA, não por hora. A leitura pede os dias da
/// janela e descarta aqui o que é anterior à marca-d'água (menos 10 minutos de
/// sobreposição, para pegar passagem registrada com atraso). A repetição que a
/// sobreposição causa é barrada pela chave de passagem.
/// </para>
/// <para>
/// A marca-d'água só avança se a leitura inteira deu certo. Falhou no meio, a
/// próxima relê a mesma janela.
/// </para>
/// </remarks>
public sealed class ServicoDePollingTecnofit(
    IRepositorioTecnofit repo,
    IFabricaClienteTecnofit fabrica,
    ProcessadorDeAcessoTecnofit processador,
    TimeProvider tempo)
{
    internal static readonly TimeSpan Sobreposicao = TimeSpan.FromMinutes(10);

    /// <summary>Depois de um fim de semana sem leitura, não voltar mais que isto.</summary>
    internal static readonly TimeSpan JanelaMaxima = TimeSpan.FromDays(3);

    public async Task<ResultadoLeitura> LerAsync(ConfigEscolaTecnofit cfg, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cfg);

        var ate = Relogio.AgoraParede(tempo);
        var de = cfg.LastAttendancesReadUntil is { } marca
            ? marca - Sobreposicao
            : ate - TimeSpan.FromMinutes(cfg.PollingIntervalMinutes);
        if (ate - de > JanelaMaxima)
        {
            de = ate - JanelaMaxima;
        }

        var clienteR = await fabrica.CriarAsync(cfg, ct);
        if (!clienteR.Ok)
        {
            return new ResultadoLeitura { Erro = clienteR.Erro, De = de, Ate = ate };
        }

        var frequencias = await clienteR.Valor.ListarCatracaAsync(DateOnly.FromDateTime(de), DateOnly.FromDateTime(ate), ct);

        // Registrar a tentativa mesmo em falha: é o que a tela mostra como "última leitura".
        if (!frequencias.Ok)
        {
            await repo.AtualizarConfigAsync(cfg.SchoolId, new Dictionary<string, object?> { ["last_polled_at"] = tempo.GetUtcNow() }, ct);
            return new ResultadoLeitura { Erro = frequencias.Erro, De = de, Ate = ate };
        }

        var unidade = EvoMapeador.Normalizar(cfg.TecnofitCompanyName);
        var porStatus = new Dictionary<string, int>();
        var lidas = 0;

        var acessos = frequencias.Valor
            // Com chave de rede, a frequência de outra unidade não é desta escola.
            // A resposta só traz o NOME da empresa; sem nome, fica.
            .Where(f => unidade.Length == 0 || f.Company?.Name is not { Length: > 0 } nome || EvoMapeador.Normalizar(nome) == unidade)
            .Select(f => (Frequencia: f, Acesso: TecnofitMapeador.ParaAcesso(f)))
            .Where(x => x.Acesso is null || EmJanela(x.Acesso, de, ate))
            .OrderBy(x => x.Acesso?.Data).ThenBy(x => x.Acesso?.Hora)
            .ToList();

        foreach (var (frequencia, acesso) in acessos)
        {
            string status;
            var corpo = JsonSerializer.SerializeToElement(frequencia);

            if (acesso is null)
            {
                await repo.RegistrarEventoAsync(
                    new EventoTecnofit
                    {
                        SchoolId = cfg.SchoolId,
                        Origin = OrigensAcesso.Polling,
                        EventType = "turnstile",
                        ExternalId = frequencia.Customer?.Id?.ToString(CultureInfo.InvariantCulture),
                        StudentName = frequencia.Customer?.Name,
                        Status = StatusEvento.Erro,
                        Detail = $"frequência sem data legível (\"{frequencia.Checkin?.CreatedAt}\")",
                    },
                    corpo,
                    ct);
                status = StatusEvento.Erro;
            }
            else
            {
                status = await processador.ProcessarAsync(cfg, acesso, OrigensAcesso.Polling, corpo, ct);
            }

            lidas++;
            porStatus[status] = porStatus.TryGetValue(status, out var n) ? n + 1 : 1;
        }

        await repo.AtualizarConfigAsync(
            cfg.SchoolId,
            new Dictionary<string, object?>
            {
                ["last_attendances_read_until"] = Parede.Texto(ate),
                ["last_polled_at"] = tempo.GetUtcNow(),
            },
            ct);

        return new ResultadoLeitura { Ok = true, Lidas = lidas, PorStatus = porStatus, De = de, Ate = ate };
    }

    private static bool EmJanela(AcessoEvo a, DateTime de, DateTime ate)
    {
        var instante = a.Data.ToDateTime(a.Hora);
        return instante >= de && instante <= ate;
    }

    /// <summary>Dentro da janela de horário e com o intervalo vencido desde a última leitura.</summary>
    public static bool DeveLer(ConfigEscolaTecnofit cfg, DateTime agoraParede, DateTimeOffset agoraUtc)
    {
        ArgumentNullException.ThrowIfNull(cfg);

        var hora = TimeOnly.FromDateTime(agoraParede);
        if (hora < cfg.PollingWindowStart || hora > cfg.PollingWindowEnd)
        {
            return false;
        }

        return cfg.LastPolledAt is not { } ultima ||
               agoraUtc - ultima >= TimeSpan.FromMinutes(cfg.PollingIntervalMinutes);
    }
}
