using System.Text.Json;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Catraca;
using AzuliaEvo.Core.Evo;
using static AzuliaEvo.Tests.Montar;

namespace AzuliaEvo.Tests;

public class CatracaTests
{
    private readonly Guid _escola = Guid.NewGuid();
    private readonly BancoFalso _banco = new();
    private readonly Guid _aluno = Guid.NewGuid();

    public CatracaTests()
    {
        _banco.Config = Config(_escola) with { TurnstileActive = true, AutoAttendanceActive = true };
        _banco.AlunosDaCatraca[5] = new AlunoDaCatraca(_aluno, "Ana", true);
    }

    private ProcessadorDeAcesso Processador() => new(_banco, _banco);

    private static AcessoEvo Passagem(long? membro = 5, string sentido = "Entry", string hora = "08:10") => new()
    {
        IdMember = membro,
        Data = new DateOnly(2026, 10, 6),
        Hora = TimeOnly.Parse(hora, System.Globalization.CultureInfo.InvariantCulture),
        Sentido = sentido,
        Chave = $"m{membro}|2026-10-06T{hora}|1",
    };

    [Fact]
    public async Task Passagem_liberada_de_aluno_conhecido_vira_presenca()
    {
        var status = await Processador().ProcessarAsync(_banco.Config!, Passagem(), OrigensAcesso.Polling, null, null, CancellationToken.None);

        Assert.Equal(StatusEvento.Processado, status);
        var p = Assert.Single(_banco.Presencas);
        Assert.Equal((_aluno, new TimeOnly(8, 10)), (p.StudentId, p.Hora));
    }

    [Fact]
    public async Task Pessoa_desconhecida_e_ignorada_e_nunca_vira_aluno()
    {
        // Na Pacto o webhook criou 451 alunos indevidos. Aqui a catraca não tem
        // como criar: só registra o evento.
        var status = await Processador().ProcessarAsync(_banco.Config!, Passagem(membro: 999, hora: "08:11"), OrigensAcesso.Webhook, null, null, CancellationToken.None);

        Assert.Equal(StatusEvento.Ignorado, status);
        Assert.Empty(_banco.Criados);
        Assert.Empty(_banco.Presencas);
        Assert.Contains("não cria aluno", _banco.Eventos.Single().Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fase_de_escuta_grava_tudo_e_nao_decide_nada()
    {
        _banco.Config = _banco.Config! with { AutoAttendanceActive = false };

        var status = await Processador().ProcessarAsync(_banco.Config, Passagem(), OrigensAcesso.Polling, null, null, CancellationToken.None);

        Assert.Equal(StatusEvento.Ignorado, status);
        Assert.Empty(_banco.Presencas);
        Assert.Contains("escuta", _banco.Eventos.Single().Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Vocabulario_desconhecido_vai_cru_para_o_log_mesmo_na_escuta()
    {
        _banco.Config = _banco.Config! with { AutoAttendanceActive = false };

        await Processador().ProcessarAsync(_banco.Config, Passagem(sentido: "Giro liberado"), OrigensAcesso.Polling, null, null, CancellationToken.None);

        Assert.Contains("Giro liberado", _banco.Eventos.Single().Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mesma_passagem_duas_vezes_entra_uma()
    {
        var p = Processador();
        await p.ProcessarAsync(_banco.Config!, Passagem(), OrigensAcesso.Polling, null, null, CancellationToken.None);
        var segunda = await p.ProcessarAsync(_banco.Config!, Passagem(), OrigensAcesso.Polling, null, null, CancellationToken.None);

        Assert.Equal(StatusEvento.Duplicado, segunda);
        Assert.Single(_banco.Presencas);
        Assert.Single(_banco.Eventos);
    }

    [Fact]
    public async Task Integracao_pausada_nao_marca_presenca()
    {
        _banco.Config = _banco.Config! with { PausedAt = DateTimeOffset.UtcNow };

        var status = await Processador().ProcessarAsync(_banco.Config, Passagem(), OrigensAcesso.Polling, null, null, CancellationToken.None);

        Assert.Equal(StatusEvento.Ignorado, status);
        Assert.Empty(_banco.Presencas);
    }

    [Theory]
    [InlineData("sem_turma", StatusEvento.Ignorado)]
    [InlineData("turma_sem_aula", StatusEvento.Ignorado)]
    [InlineData("fora_da_janela", StatusEvento.Ignorado)]
    [InlineData("ja_marcado", StatusEvento.Duplicado)]
    [InlineData("algo_novo", StatusEvento.Erro)]
    public async Task Resposta_da_RPC_vira_status_especifico(string situacao, string esperado)
    {
        _banco.SituacaoPresenca = situacao;

        var status = await Processador().ProcessarAsync(_banco.Config!, Passagem(), OrigensAcesso.Polling, null, null, CancellationToken.None);

        Assert.Equal(esperado, status);
    }

    [Fact]
    public async Task Aluno_inativo_no_Azulia_nao_ganha_presenca()
    {
        _banco.AlunosDaCatraca[5] = new AlunoDaCatraca(_aluno, "Ana", false);

        var status = await Processador().ProcessarAsync(_banco.Config!, Passagem(), OrigensAcesso.Polling, null, null, CancellationToken.None);

        Assert.Equal(StatusEvento.Ignorado, status);
        Assert.Empty(_banco.Presencas);
    }

    [Theory]
    [InlineData(5, 30, false)]   // antes da janela
    [InlineData(6, 0, true)]
    [InlineData(22, 0, true)]
    [InlineData(22, 1, false)]   // depois da janela
    public void Polling_respeita_a_janela_de_horario(int h, int m, bool deve)
    {
        var cfg = Config(_escola) with { PollingWindowStart = new TimeOnly(6, 0), PollingWindowEnd = new TimeOnly(22, 0) };
        Assert.Equal(deve, ServicoDePolling.DeveLer(cfg, new DateTime(2026, 10, 6, h, m, 0), DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Polling_respeita_o_intervalo()
    {
        var agora = new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero);
        var cfg = Config(_escola) with { PollingIntervalMinutes = 60, LastPolledAt = agora.AddMinutes(-59) };

        Assert.False(ServicoDePolling.DeveLer(cfg, new DateTime(2026, 10, 6, 9, 0, 0), agora));
        Assert.True(ServicoDePolling.DeveLer(cfg with { LastPolledAt = agora.AddMinutes(-60) }, new DateTime(2026, 10, 6, 9, 0, 0), agora));
    }

    [Fact]
    public async Task Polling_le_desde_a_marca_dagua_com_sobreposicao_e_avanca_a_marca()
    {
        var evo = new EvoFalsa();
        evo.Entradas.Add(new EvoEntrada { IdMember = 5, Date = "2026-10-06T08:10:00", EntryAction = "Entry", IdTurnstile = 1 });
        evo.Entradas.Add(new EvoEntrada { IdProspect = 9, Date = "2026-10-06T08:12:00", EntryAction = "Entry", IdTurnstile = 1 });

        _banco.Config = _banco.Config! with { LastEntriesReadUntil = new DateTime(2026, 10, 6, 8, 0, 0) };
        var relogio = new RelogioFixo(new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero)); // 09:00 em São Paulo

        var r = await new ServicoDePolling(_banco, new FabricaFalsa(evo), Processador(), relogio)
            .LerAsync(_banco.Config, Core.PrioridadeCota.Rotina, CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(2, r.Lidas);
        Assert.Equal(new DateTime(2026, 10, 6, 7, 50, 0), r.De);
        Assert.Equal(new DateTime(2026, 10, 6, 9, 0, 0), r.Ate);
        Assert.Single(_banco.Presencas);
        Assert.Contains(_banco.AtualizacoesConfig, c => (string?)c.GetValueOrDefault("last_entries_read_until") == "2026-10-06T09:00:00");
    }

    [Fact]
    public void Leitor_de_webhook_acha_passagem_na_raiz_em_lista_e_em_envelope()
    {
        var raiz = JsonSerializer.SerializeToElement(new { idMember = 1, date = "2026-10-06T08:00:00" });
        var lista = JsonSerializer.SerializeToElement(new[] { new { idMember = 1, date = "2026-10-06T08:00:00" }, new { idMember = 2, date = "2026-10-06T08:01:00" } });
        var envelope = JsonSerializer.SerializeToElement(new { eventType = "Entry", data = new { idMember = 3, date = "2026-10-06T08:00:00" } });

        Assert.Single(LeitorDeWebhook.Passagens(raiz));
        Assert.Equal(2, LeitorDeWebhook.Passagens(lista).Count);
        Assert.Single(LeitorDeWebhook.Passagens(envelope));
        Assert.Equal("Entry", LeitorDeWebhook.TipoDoEvento(envelope));
    }

    [Fact]
    public void Evento_de_cadastro_nao_e_lido_como_passagem()
    {
        // `CreateMember` traz idMember mas não traz `date` de passagem.
        var cadastro = JsonSerializer.SerializeToElement(new { eventType = "CreateMember", data = new { idMember = 1, firstName = "Ana" } });

        Assert.Empty(LeitorDeWebhook.Passagens(cadastro));
    }
}
