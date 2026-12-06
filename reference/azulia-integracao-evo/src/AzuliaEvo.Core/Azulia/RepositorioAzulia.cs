using System.Globalization;
using System.Text.Json;
using AzuliaEvo.Core.Conciliacao;
using static AzuliaEvo.Core.Azulia.ClienteSupabase;

namespace AzuliaEvo.Core.Azulia;

/// <summary>
/// Leitura e escrita no Supabase do Azulia, com <c>service_role</c>.
/// </summary>
/// <remarks>
/// <b>Toda consulta filtra por <c>school_id</c>.</b> A service role ignora o RLS,
/// então a fronteira entre escolas é feita aqui, à mão — o mesmo cuidado que a
/// Edge Function da Pacto toma.
/// </remarks>
public sealed class RepositorioAzulia(ClienteSupabase sb) : IRepositorioEvo, IRepositorioAlunos
{
    // Mesmos placeholders da Pacto: `students.guardian_*` é NOT NULL, e a EVO nem
    // sempre tem responsável cadastrado.
    internal const string ResponsavelPadrao = "Responsável não informado (EVO)";
    internal const string TelefonePadrao = "Não informado (EVO)";
    internal const string EmailPadrao = "nao-informado@evo.importado";

    /// <summary>Os textos e nomes da EVO nas operações que a Tecnofit também usa.</summary>
    internal static readonly Fornecedor Evo = new(
        Nome: "EVO",
        OrigemPresenca: "evo_turnstile",
        OrigemNotificacao: "evo_reconciliacao",
        ResponsavelPadrao: ResponsavelPadrao,
        TelefonePadrao: TelefonePadrao,
        EmailPadrao: EmailPadrao,
        TabelaMapa: "evo_student_map",
        ColunaIdMapa: "evo_id_member");

    private static readonly TimeSpan JanelaAgregacao = TimeSpan.FromMinutes(15);

    // ── school_evo_sync ───────────────────────────────────────────────────────

    public Task<Resultado<ConfigEscolaEvo?>> ObterConfigAsync(Guid schoolId, CancellationToken ct) =>
        sb.PrimeiroAsync<ConfigEscolaEvo>($"school_evo_sync?school_id=eq.{V(schoolId)}&select=*", ct);

    public async Task<Resultado<Nada>> AtualizarConfigAsync(
        Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        // Upsert: a primeira configuração (antes mesmo da credencial) cria a linha.
        // `merge-duplicates` só atualiza as colunas presentes no corpo.
        var corpo = new Dictionary<string, object?>(campos)
        {
            ["school_id"] = schoolId,
            ["updated_at"] = DateTimeOffset.UtcNow,
        };

        var r = await sb.InserirAsync<JsonElement>("school_evo_sync", corpo, ct, onConflict: "school_id", mesclarDuplicado: true);
        return r.Ok ? Resultado.Ok() : Resultado.Falha(r.Erro);
    }

    public async Task<Resultado<Nada>> GravarCredencialAsync(
        Guid schoolId, string dns, long? branchId, string? branchName, string secret, CancellationToken ct)
    {
        var r = await sb.RpcAsync(
            "evo_set_credential",
            new Dictionary<string, object?>
            {
                ["p_school_id"] = schoolId,
                ["p_dns"] = dns,
                ["p_branch_id"] = branchId,
                ["p_branch_name"] = branchName,
                ["p_secret"] = secret,
            },
            ct);

        return r.Ok ? Resultado.Ok() : Resultado.Falha("cofre: " + r.Erro);
    }

    public async Task<Resultado<string>> ObterSecretAsync(Guid schoolId, CancellationToken ct)
    {
        var r = await sb.RpcAsync("evo_get_credential", new Dictionary<string, object?> { ["p_school_id"] = schoolId }, ct);
        if (!r.Ok)
        {
            return Resultado<string>.Falha("cofre: " + r.Erro);
        }

        return r.Valor.ValueKind == JsonValueKind.String && r.Valor.GetString() is { Length: > 0 } s
            ? s
            : Resultado<string>.Falha("secret key da EVO não encontrada no cofre — cadastre a credencial");
    }

    public async Task<Resultado<Nada>> ReservarRequisicoesAsync(
        Guid schoolId, int quantidade, int? limiteDia, int? limiteMes, CancellationToken ct)
    {
        var r = await sb.RpcAsync(
            "evo_reservar_requisicoes",
            new Dictionary<string, object?>
            {
                ["p_school_id"] = schoolId,
                ["p_quantidade"] = quantidade,
                ["p_limite_dia"] = limiteDia,
                ["p_limite_mes"] = limiteMes,
            },
            ct);

        if (!r.Ok)
        {
            return Resultado.Falha("cota: " + r.Erro);
        }

        var ok = r.Valor.ValueKind == JsonValueKind.Object && r.Valor.TryGetProperty("ok", out var o) && o.GetBoolean();
        if (ok)
        {
            return Resultado.Ok();
        }

        var motivo = r.Valor.ValueKind == JsonValueKind.Object && r.Valor.TryGetProperty("motivo", out var m) ? m.GetString() : null;
        return Resultado.Falha(motivo switch
        {
            "cota_dia" => "a cota diária da API EVO desta academia acabou — tenta de novo amanhã",
            "cota_mes" => "a cota mensal da API EVO desta academia acabou — volta no primeiro dia do mês",
            { } outro => outro,
            null => "cota da API EVO recusada",
        });
    }

    // ── evo_webhook_tokens ────────────────────────────────────────────────────

    private const string ColunasToken = "id,school_id,token_prefix,created_at,revoked_at,grace_until,evo_webhook_id";

    /// <summary>Os que valem agora: não revogados e, se em rotação, dentro da graça.</summary>
    public Task<Resultado<List<TokenWebhook>>> ListarTokensVivosAsync(Guid schoolId, CancellationToken ct)
    {
        var agora = V(DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        return sb.SelecionarAsync<TokenWebhook>(
            $"evo_webhook_tokens?school_id=eq.{V(schoolId)}&revoked_at=is.null&or=(grace_until.is.null,grace_until.gt.{agora})" +
            $"&order=created_at.desc&select={ColunasToken}",
            ct);
    }

    public async Task<Resultado<TokenWebhook>> InserirTokenAsync(
        Guid schoolId, string sha256, string prefixo, Guid? criadoPor, CancellationToken ct)
    {
        var r = await sb.InserirAsync<TokenWebhook>(
            "evo_webhook_tokens?select=" + ColunasToken,
            new Dictionary<string, object?>
            {
                ["school_id"] = schoolId,
                ["token_sha256"] = sha256,
                ["token_prefix"] = prefixo,
                ["created_by"] = criadoPor,
            },
            ct);

        return r.Ok && r.Valor.Count == 1 ? r.Valor[0] : Resultado<TokenWebhook>.Falha(r.Ok ? "evo_webhook_tokens: insert sem retorno" : r.Erro);
    }

    public Task<Resultado<Nada>> AtualizarTokensVivosAsync(
        Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct, string? filtro = null) =>
        sb.AtualizarAsync(
            $"evo_webhook_tokens?school_id=eq.{V(schoolId)}&revoked_at=is.null" + (filtro is null ? string.Empty : "&" + filtro),
            campos,
            ct);

    public Task<Resultado<Nada>> AtualizarTokenAsync(Guid tokenId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct) =>
        sb.AtualizarAsync($"evo_webhook_tokens?id=eq.{V(tokenId)}", campos, ct);

    public Task<Resultado<TokenWebhook?>> ResolverTokenAsync(string sha256, CancellationToken ct) =>
        sb.PrimeiroAsync<TokenWebhook>($"evo_webhook_tokens?token_sha256=eq.{V(sha256)}&select={ColunasToken}", ct);

    // ── evo_webhook_events ────────────────────────────────────────────────────

    public async Task<Resultado<bool>> RegistrarEventoAsync(EventoEvo evento, JsonElement? corpo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(evento);

        var linha = new Dictionary<string, object?>
        {
            ["school_id"] = evento.SchoolId,
            ["origin"] = evento.Origin,
            ["event_type"] = Cortar(evento.EventType, 120),
            ["external_id"] = evento.ExternalId,
            ["student_name"] = Cortar(evento.StudentName, 200),
            ["student_id"] = evento.StudentId,
            ["status"] = evento.Status,
            ["detail"] = Cortar(evento.Detail, 1000),
            ["token_id"] = evento.TokenId,
            ["entry_key"] = evento.EntryKey,
        };

        var r = await sb.InserirAsync<EventoEvo>(
            "evo_webhook_events", linha, ct, onConflict: "school_id,entry_key", ignorarDuplicado: true);
        if (!r.Ok)
        {
            return r.PropagarFalha<bool>();
        }

        if (r.Valor.Count == 0)
        {
            return false; // chave de passagem repetida: já estava no log
        }

        if (corpo is { } bruto)
        {
            // O corpo bruto vai para a tabela fechada. Se falhar, o evento já está
            // registrado — perder o corpo é aceitável, perder o evento não.
            await sb.InserirAsync<JsonElement>(
                "evo_webhook_event_payloads",
                new Dictionary<string, object?> { ["event_id"] = r.Valor[0].Id, ["payload"] = bruto },
                ct);
        }

        return true;
    }

    public async Task<Resultado<bool>> PassagemJaRegistradaAsync(Guid schoolId, string chave, CancellationToken ct)
    {
        var r = await sb.ContarAsync($"evo_webhook_events?school_id=eq.{V(schoolId)}&entry_key=eq.{V(chave)}&select=id", ct);
        return r.Ok ? r.Valor > 0 : r.PropagarFalha<bool>();
    }

    public Task<Resultado<List<EventoEvo>>> ListarEventosAsync(Guid schoolId, int limite, CancellationToken ct) =>
        sb.SelecionarAsync<EventoEvo>(
            $"evo_webhook_events?school_id=eq.{V(schoolId)}&order=received_at.desc&limit={limite}" +
            "&select=id,school_id,received_at,origin,event_type,external_id,student_name,student_id,status,detail,entry_key",
            ct);

    // ── evo_sync_runs ─────────────────────────────────────────────────────────

    public async Task<Resultado<Guid>> AbrirRodadaAsync(Guid schoolId, string tipo, Guid? criadoPor, CancellationToken ct)
    {
        var r = await sb.InserirAsync<RodadaEvo>(
            "evo_sync_runs",
            new Dictionary<string, object?>
            {
                ["school_id"] = schoolId,
                ["kind"] = tipo,
                ["status"] = "running",
                ["created_by"] = criadoPor,
            },
            ct);

        return r.Ok && r.Valor.Count == 1 ? r.Valor[0].Id : Resultado<Guid>.Falha(r.Ok ? "evo_sync_runs: insert sem retorno" : r.Erro);
    }

    public Task<Resultado<Nada>> FecharRodadaAsync(Guid rodadaId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        var corpo = new Dictionary<string, object?>(campos) { ["finished_at"] = DateTimeOffset.UtcNow };
        return sb.AtualizarAsync($"evo_sync_runs?id=eq.{V(rodadaId)}", corpo, ct);
    }

    public Task<Resultado<List<RodadaEvo>>> ListarRodadasAsync(Guid schoolId, int limite, CancellationToken ct) =>
        sb.SelecionarAsync<RodadaEvo>(
            $"evo_sync_runs?school_id=eq.{V(schoolId)}&order=started_at.desc&limit={limite}" +
            "&select=id,school_id,kind,status,started_at,finished_at,listed_count,created_count,deactivated_count," +
            "unchanged_count,ignored_count,applied,message,api_calls",
            ct);

    // ── evo_student_map ───────────────────────────────────────────────────────

    public async Task<Resultado<Dictionary<long, Guid>>> CarregarMapaAsync(Guid schoolId, CancellationToken ct)
    {
        var r = await sb.SelecionarTudoAsync<LinhaMapa>(
            $"evo_student_map?school_id=eq.{V(schoolId)}&select=evo_id_member,azulia_student_id&order=id", ct);
        return r.Ok
            ? r.Valor.GroupBy(m => m.EvoIdMember).ToDictionary(g => g.Key, g => g.First().AzuliaStudentId)
            : r.PropagarFalha<Dictionary<long, Guid>>();
    }

    public async Task<Resultado<Nada>> GravarVinculoAsync(
        Guid schoolId, long idMember, Guid studentId, long? idMemberMembership, CancellationToken ct)
    {
        var r = await sb.InserirAsync<JsonElement>(
            "evo_student_map",
            new Dictionary<string, object?>
            {
                ["school_id"] = schoolId,
                ["evo_id_member"] = idMember,
                ["azulia_student_id"] = studentId,
                ["evo_id_member_membership"] = idMemberMembership,
                ["synced_at"] = DateTimeOffset.UtcNow,
            },
            ct,
            onConflict: "school_id,evo_id_member",
            mesclarDuplicado: true);

        return r.Ok ? Resultado.Ok() : Resultado.Falha(r.Erro);
    }

    // ── varreduras dos workers ────────────────────────────────────────────────

    private const string ComEscola = "select=*,schools!inner(name,integration_vendor,is_active)" +
        "&schools.integration_vendor=eq.evo&schools.is_active=eq.true&secret_id=not.is.null";

    public Task<Resultado<List<ConfigEscolaEvo>>> ListarParaReconciliacaoAsync(CancellationToken ct) =>
        sb.SelecionarTudoAsync<ConfigEscolaEvo>(
            $"school_evo_sync?{ComEscola}&reconciliation_active=eq.true&paused_at=is.null&order=school_id", ct);

    public Task<Resultado<List<ConfigEscolaEvo>>> ListarParaPollingAsync(CancellationToken ct) =>
        sb.SelecionarTudoAsync<ConfigEscolaEvo>(
            $"school_evo_sync?{ComEscola}&turnstile_active=eq.true&access_mode=eq.polling&order=school_id", ct);

    // ── escola, admin ─────────────────────────────────────────────────────────

    public Task<Resultado<EscolaAzulia?>> ObterEscolaAsync(Guid schoolId, CancellationToken ct) =>
        sb.PrimeiroAsync<EscolaAzulia>($"schools?id=eq.{V(schoolId)}&select=id,name,integration_vendor,is_active", ct);

    public async Task<Resultado<bool>> EhAdminAzuliaAsync(Guid userId, CancellationToken ct)
    {
        var r = await sb.ContarAsync($"azulia_admins?id=eq.{V(userId)}&select=id", ct);
        return r.Ok ? r.Valor > 0 : r.PropagarFalha<bool>();
    }

    // ── alunos ────────────────────────────────────────────────────────────────

    public async Task<Resultado<List<AlunoLocal>>> CarregarAlunosAsync(Guid schoolId, CancellationToken ct)
    {
        var r = await sb.SelecionarTudoAsync<AlunoBruto>(
            $"students?school_id=eq.{V(schoolId)}&external_id=not.is.null&order=id" +
            "&select=id,external_id,full_name,is_active,academic_levels(is_adult)," +
            "enrollments(status,class_groups(audience))",
            ct);

        if (!r.Ok)
        {
            return r.PropagarFalha<List<AlunoLocal>>();
        }

        return r.Valor
            .Where(a => !string.IsNullOrWhiteSpace(a.ExternalId))
            .Select(a => new AlunoLocal(a.Id, a.ExternalId!.Trim(), a.FullName, a.IsActive ?? false, Publico(a)))
            .ToList();
    }

    /// <summary>
    /// Adulto ou criança, com a mesma precedência da Pacto: a turma da matrícula
    /// ativa manda (o público da turma); sem ela, o nível do aluno.
    /// </summary>
    private static bool? Publico(AlunoBruto a)
    {
        bool? adulto = a.AcademicLevels?.IsAdult;

        var ativa = a.Enrollments?.FirstOrDefault(e => e.Status == "active");
        if (ativa?.ClassGroups is { } turma)
        {
            adulto = turma.Audience switch
            {
                "adult" => true,
                "child" => false,
                _ => adulto,
            };
        }

        return adulto;
    }

    public Task<Resultado<int>> ContarAlunosAtivosAsync(Guid schoolId, CancellationToken ct) =>
        sb.ContarAsync($"students?school_id=eq.{V(schoolId)}&is_active=eq.true&select=id", ct);

    public async Task<Resultado<TurmasDeEspera>> ObterTurmasDeEsperaAsync(Guid schoolId, CancellationToken ct)
    {
        async Task<Resultado<Guid>> Uma(string tipo, string rotulo)
        {
            var r = await sb.SelecionarAsync<LinhaId>(
                $"class_groups?school_id=eq.{V(schoolId)}&is_holding_class=eq.true&holding_kind=eq.{tipo}" +
                "&is_active=eq.true&audience=eq.child&select=id",
                ct);

            if (!r.Ok)
            {
                return r.PropagarFalha<Guid>();
            }

            return r.Valor.Count == 1
                ? r.Valor[0].Id
                : Resultado<Guid>.Falha($"esperava 1 turma \"{rotulo}\" infantil nesta escola, achou {r.Valor.Count}");
        }

        var retencao = await Uma("pending_distribution", "de espera");
        if (!retencao.Ok)
        {
            return retencao.PropagarFalha<TurmasDeEspera>();
        }

        var inativos = await Uma("inactive", "Inativos");
        return inativos.Ok ? new TurmasDeEspera(retencao.Valor, inativos.Valor) : inativos.PropagarFalha<TurmasDeEspera>();
    }

    public Task<Resultado<Guid>> CriarAlunoAsync(Guid schoolId, AlunoACriar novo, Guid turmaRetencao, CancellationToken ct) =>
        CriarAlunoAsync(schoolId, novo, turmaRetencao, Evo, ct);

    internal async Task<Resultado<Guid>> CriarAlunoAsync(
        Guid schoolId, AlunoACriar novo, Guid turmaRetencao, Fornecedor f, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(novo);
        ArgumentNullException.ThrowIfNull(f);
        var a = novo.Aluno;
        var data = novo.DataMatricula.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var r = await sb.RpcAsync(
            "create_student_with_enrollment",
            new Dictionary<string, object?>
            {
                ["p_student"] = new Dictionary<string, object?>
                {
                    ["school_id"] = schoolId,
                    ["full_name"] = a.Nome,
                    ["birth_date"] = a.Nascimento?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["gender"] = a.Sexo,
                    ["guardian_name"] = a.ResponsavelNome ?? f.ResponsavelPadrao,
                    ["guardian_phone"] = a.Telefone ?? f.TelefonePadrao,
                    ["guardian_email"] = a.Email ?? f.EmailPadrao,
                    ["enrollment_date"] = data,
                    ["external_id"] = a.IdMember.ToString(CultureInfo.InvariantCulture),
                    ["is_active"] = true,
                },
                ["p_class_group_id"] = turmaRetencao,
                ["p_enrolled_at"] = data,
            },
            ct);

        if (!r.Ok)
        {
            return r.PropagarFalha<Guid>();
        }

        return r.Valor.ValueKind == JsonValueKind.String && Guid.TryParse(r.Valor.GetString(), out var id)
            ? id
            : Resultado<Guid>.Falha("create_student_with_enrollment não devolveu o id do aluno");
    }

    /// <summary>
    /// Desativa e move para "Inativos". Espelha <c>aplicarPlano</c> da Pacto linha a
    /// linha — inclusive mover no máximo UMA matrícula ativa — com uma correção:
    /// se o aluno já tem matrícula em "Inativos" (foi desativado e reativado antes),
    /// mover outra para lá violaria <c>UNIQUE (class_group_id, student_id)</c>; nesse
    /// caso as ativas só mudam de status.
    /// </summary>
    public async Task<Resultado<Nada>> DesativarAlunoAsync(Guid schoolId, Guid studentId, Guid turmaInativos, CancellationToken ct)
    {
        var agora = DateTimeOffset.UtcNow;
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var r = await sb.AtualizarAsync(
            $"students?id=eq.{V(studentId)}&school_id=eq.{V(schoolId)}",
            new Dictionary<string, object?> { ["is_active"] = false, ["inactive_since"] = agora },
            ct);
        if (!r.Ok)
        {
            return r;
        }

        var ativas = await sb.SelecionarAsync<LinhaId>(
            $"enrollments?student_id=eq.{V(studentId)}&status=eq.active&order=enrolled_at.desc&select=id", ct);
        if (!ativas.Ok)
        {
            return Resultado.Falha(ativas.Erro);
        }

        var jaEmInativos = await sb.ContarAsync(
            $"enrollments?student_id=eq.{V(studentId)}&class_group_id=eq.{V(turmaInativos)}&select=id", ct);
        if (!jaEmInativos.Ok)
        {
            return Resultado.Falha(jaEmInativos.Erro);
        }

        var ids = ativas.Valor.Select(e => e.Id).ToList();

        if (ids.Count > 0 && jaEmInativos.Valor == 0)
        {
            r = await sb.AtualizarAsync(
                $"enrollments?id=eq.{V(ids[0])}",
                new Dictionary<string, object?> { ["class_group_id"] = turmaInativos, ["status"] = "inactive" },
                ct);
            if (!r.Ok)
            {
                return r;
            }

            ids.RemoveAt(0);
        }

        if (ids.Count > 0)
        {
            r = await sb.AtualizarAsync(
                $"enrollments?id=in.({string.Join(',', ids.Select(i => V(i)))})",
                new Dictionary<string, object?> { ["status"] = "inactive" },
                ct);
            if (!r.Ok)
            {
                return r;
            }
        }

        if (ativas.Valor.Count == 0 && jaEmInativos.Valor == 0)
        {
            var ins = await sb.InserirAsync<JsonElement>(
                "enrollments",
                new Dictionary<string, object?>
                {
                    ["student_id"] = studentId,
                    ["class_group_id"] = turmaInativos,
                    ["status"] = "inactive",
                    ["enrolled_at"] = hoje,
                },
                ct);
            if (!ins.Ok)
            {
                return Resultado.Falha(ins.Erro);
            }
        }

        return await sb.AtualizarAsync(
            $"student_class_history?student_id=eq.{V(studentId)}&ended_at=is.null",
            new Dictionary<string, object?> { ["ended_at"] = agora },
            ct);
    }

    // ── catraca ───────────────────────────────────────────────────────────────

    public Task<Resultado<AlunoDaCatraca?>> ResolverAlunoAsync(Guid schoolId, long idMember, CancellationToken ct) =>
        ResolverAlunoAsync(schoolId, idMember, Evo, ct);

    internal async Task<Resultado<AlunoDaCatraca?>> ResolverAlunoAsync(Guid schoolId, long idMember, Fornecedor f, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(f);
        var membro = idMember.ToString(CultureInfo.InvariantCulture);

        var porMapa = await sb.SelecionarAsync<LinhaMapaComAluno>(
            $"{f.TabelaMapa}?school_id=eq.{V(schoolId)}&{f.ColunaIdMapa}=eq.{membro}" +
            "&select=azulia_student_id,students(id,full_name,is_active)&limit=1",
            ct);
        if (!porMapa.Ok)
        {
            return porMapa.PropagarFalha<AlunoDaCatraca?>();
        }

        if (porMapa.Valor.FirstOrDefault()?.Students is { } s)
        {
            return new AlunoDaCatraca(s.Id, s.FullName, s.IsActive ?? false);
        }

        var porExterno = await sb.SelecionarAsync<AlunoBruto>(
            $"students?school_id=eq.{V(schoolId)}&external_id=eq.{membro}&select=id,full_name,is_active&limit=2", ct);
        if (!porExterno.Ok)
        {
            return porExterno.PropagarFalha<AlunoDaCatraca?>();
        }

        // Dois alunos com o mesmo identificador: não adivinhar qual passou.
        return porExterno.Valor.Count == 1
            ? new AlunoDaCatraca(porExterno.Valor[0].Id, porExterno.Valor[0].FullName, porExterno.Valor[0].IsActive ?? false)
            : Resultado<AlunoDaCatraca?>.Sucesso(null);
    }

    public Task<Resultado<JsonElement>> RegistrarPresencaAsync(
        Guid schoolId, Guid studentId, DateOnly data, TimeOnly hora, object detalhe, CancellationToken ct) =>
        RegistrarPresencaAsync(schoolId, studentId, data, hora, detalhe, Evo, ct);

    internal Task<Resultado<JsonElement>> RegistrarPresencaAsync(
        Guid schoolId, Guid studentId, DateOnly data, TimeOnly hora, object detalhe, Fornecedor f, CancellationToken ct) =>
        sb.RpcAsync(
            "register_turnstile_attendance",
            new Dictionary<string, object?>
            {
                ["p_school_id"] = schoolId,
                ["p_student_id"] = studentId,
                // Texto, não DateTime: hora de parede, sem fuso (ver a migration da catraca).
                ["p_entrada_date"] = data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["p_entrada_time"] = hora.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                ["p_detail"] = detalhe,
                ["p_source"] = f.OrigemPresenca,
            },
            ct);

    // ── notificações ──────────────────────────────────────────────────────────

    /// <summary>
    /// Avisa gestores e coordenadores que há alunos na fila de alocação. Agregada
    /// numa janela de 15 minutos, como na Pacto, para não virar enxurrada.
    /// </summary>
    public Task NotificarChegadaAsync(Guid schoolId, int quantidade, CancellationToken ct) =>
        NotificarChegadaAsync(schoolId, quantidade, Evo, ct);

    internal async Task NotificarChegadaAsync(Guid schoolId, int quantidade, Fornecedor f, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(f);
        var membros = await sb.SelecionarAsync<LinhaUsuario>(
            $"school_members?school_id=eq.{V(schoolId)}&is_active=eq.true&role=in.(manager,coordinator)&select=user_id", ct);
        if (!membros.Ok)
        {
            return;
        }

        var desde = (DateTimeOffset.UtcNow - JanelaAgregacao).ToString("o", CultureInfo.InvariantCulture);

        foreach (var m in membros.Valor)
        {
            var existente = await sb.PrimeiroAsync<LinhaNotificacao>(
                $"notifications?user_id=eq.{V(m.UserId)}&school_id=eq.{V(schoolId)}&type=eq.students_pending_allocation" +
                $"&read_at=is.null&created_at=gte.{V(desde)}&order=created_at.desc&select=id,data",
                ct);

            if (existente.Ok && existente.Valor is { } n)
            {
                var antes = n.Data is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty("quantidade", out var q) && q.TryGetInt32(out var qi) ? qi : 0;
                var total = antes + quantidade;
                await sb.AtualizarAsync(
                    $"notifications?id=eq.{V(n.Id)}",
                    new Dictionary<string, object?>
                    {
                        ["message"] = $"{total} alunos chegaram da {f.Nome} e estão na fila de alocação.",
                        ["data"] = new Dictionary<string, object?> { ["quantidade"] = total, ["origem"] = f.OrigemNotificacao },
                    },
                    ct);
            }
            else
            {
                await sb.InserirAsync<JsonElement>(
                    "notifications",
                    new Dictionary<string, object?>
                    {
                        ["user_id"] = m.UserId,
                        ["school_id"] = schoolId,
                        ["type"] = "students_pending_allocation",
                        ["title"] = "Novos alunos aguardando turma",
                        ["message"] = quantidade == 1
                            ? $"1 aluno chegou da {f.Nome} e está na fila de alocação."
                            : $"{quantidade} alunos chegaram da {f.Nome} e estão na fila de alocação.",
                        ["data"] = new Dictionary<string, object?> { ["quantidade"] = quantidade, ["origem"] = f.OrigemNotificacao },
                    },
                    ct);
            }
        }
    }

    /// <summary>A Trava B pegou: todo admin Azulia fica sabendo.</summary>
    public Task NotificarPausaAsync(Guid schoolId, string nomeEscola, string motivo, CancellationToken ct) =>
        NotificarPausaAsync(schoolId, nomeEscola, motivo, Evo, ct);

    internal async Task NotificarPausaAsync(Guid schoolId, string nomeEscola, string motivo, Fornecedor f, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(f);
        var admins = await sb.SelecionarAsync<LinhaId>("azulia_admins?select=id", ct);
        if (!admins.Ok)
        {
            return;
        }

        foreach (var a in admins.Valor)
        {
            await sb.InserirAsync<JsonElement>(
                "notifications",
                new Dictionary<string, object?>
                {
                    ["user_id"] = a.Id,
                    ["school_id"] = schoolId,
                    ["type"] = "integration_paused",
                    ["title"] = $"Integração {f.Nome} pausada — {nomeEscola}",
                    ["message"] = motivo,
                    ["data"] = new Dictionary<string, object?> { ["origem"] = f.OrigemNotificacao },
                },
                ct);
        }
    }

    private static string? Cortar(string? s, int max) => s is null || s.Length <= max ? s : s[..max];

    // ── linhas cruas ──────────────────────────────────────────────────────────

    private sealed record LinhaId(Guid Id);

    private sealed record LinhaUsuario(Guid UserId);

    private sealed record LinhaMapa(long EvoIdMember, Guid AzuliaStudentId);

    private sealed record LinhaNotificacao(Guid Id, JsonElement? Data);

    private sealed record LinhaMapaComAluno(Guid AzuliaStudentId, AlunoBruto? Students);

    private sealed record NivelBruto(bool IsAdult);

    // Desde 2026-11-03 a turma não tem nível no Azulia; o público é dela (`audience`).
    private sealed record TurmaBruta(string? Audience);

    private sealed record MatriculaBruta(string? Status, TurmaBruta? ClassGroups);

    private sealed record AlunoBruto
    {
        public Guid Id { get; init; }

        public string? ExternalId { get; init; }

        public string FullName { get; init; } = string.Empty;

        public bool? IsActive { get; init; }

        public NivelBruto? AcademicLevels { get; init; }

        public List<MatriculaBruta>? Enrollments { get; init; }
    }
}

/// <summary>
/// O que muda de um sistema de gestão para outro nas operações de aluno que EVO e
/// Tecnofit compartilham: os placeholders de responsável, a origem gravada na
/// presença, o texto das notificações e a tabela do mapa de identidade.
/// </summary>
internal sealed record Fornecedor(
    string Nome,
    string OrigemPresenca,
    string OrigemNotificacao,
    string ResponsavelPadrao,
    string TelefonePadrao,
    string EmailPadrao,
    string TabelaMapa,
    string ColunaIdMapa);
