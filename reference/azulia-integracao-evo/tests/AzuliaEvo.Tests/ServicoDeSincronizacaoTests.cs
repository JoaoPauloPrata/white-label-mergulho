using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using Microsoft.Extensions.Logging.Abstractions;
using static AzuliaEvo.Tests.Montar;

namespace AzuliaEvo.Tests;

public class ServicoDeSincronizacaoTests
{
    private readonly Guid _escola = Guid.NewGuid();
    private readonly BancoFalso _banco = new();
    private readonly EvoFalsa _evo = new();
    private readonly RelogioFixo _relogio = new(new DateTimeOffset(2026, 10, 6, 6, 20, 0, TimeSpan.Zero));

    public ServicoDeSincronizacaoTests()
    {
        _banco.Config = Config(_escola);
        _evo.Planos.Add(PlanoDeNatacao());
    }

    private ServicoDeSincronizacao Servico() =>
        new(_banco, _banco, new FabricaFalsa(_evo), _relogio, NullLogger<ServicoDeSincronizacao>.Instance);

    [Fact]
    public async Task Previa_nao_escreve_aluno_nenhum()
    {
        _evo.Membros.Add(Membro(1, "Ana"));
        var id = Guid.NewGuid();
        _banco.Alunos.Add(Local(id, 99));
        _banco.Mapa[99] = id;

        var r = await Servico().ExecutarAsync(_escola, ModoRodada.Previa, null, CancellationToken.None);

        Assert.Equal("ok", r.Status);
        Assert.False(r.Aplicada);
        Assert.Single(r.Plano!.Criar);
        Assert.Single(r.Plano.Desativar);
        Assert.Empty(_banco.Criados);
        Assert.Empty(_banco.Desativados);
        Assert.Empty(_banco.Vinculos);
        Assert.Equal(TiposRodada.Previa, _banco.RodadasAbertas.Single().Tipo);
    }

    [Fact]
    public async Task Carga_inicial_cria_e_grava_o_vinculo_de_cada_criado()
    {
        _evo.Membros.Add(Membro(1, "Ana"));
        _evo.Membros.Add(Membro(2, "Bia"));

        var r = await Servico().ExecutarAsync(_escola, ModoRodada.CargaInicial, null, CancellationToken.None);

        Assert.Equal("ok", r.Status);
        Assert.True(r.Aplicada);
        Assert.Equal(2, _banco.Criados.Count);
        Assert.Equal([1L, 2L], _banco.Vinculos.Select(v => v.IdMember).Order());
        Assert.Equal(2, _banco.Chegadas);
    }

    [Fact]
    public async Task Trava_A_listagem_incompleta_nao_aplica_nada()
    {
        _evo.FalhaMembros = "a EVO está indisponível agora (HTTP 503)";
        var id = Guid.NewGuid();
        _banco.Alunos.Add(Local(id, 5));
        _banco.Mapa[5] = id;

        var r = await Servico().ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("partial", r.Status);
        Assert.False(r.Aplicada);
        Assert.Empty(_banco.Desativados);
        Assert.Empty(_banco.Criados);
    }

    [Fact]
    public async Task Trava_B_pausa_notifica_e_nao_aplica_nada()
    {
        for (var i = 1; i <= 10; i++)
        {
            var id = Guid.NewGuid();
            _banco.Alunos.Add(Local(id, i));
            _banco.Mapa[i] = id;
        }

        // A EVO só devolve 7 dos 10: 30% "sumiram".
        for (var i = 4; i <= 10; i++)
        {
            _evo.Membros.Add(Membro(i, $"A{i}"));
        }

        var r = await Servico().ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("paused", r.Status);
        Assert.False(r.Aplicada);
        Assert.Empty(_banco.Desativados);
        Assert.Single(_banco.Pausas);
        Assert.Contains(_banco.AtualizacoesConfig, c => c.ContainsKey("paused_at"));
    }

    [Fact]
    public async Task Escopo_vazio_para_antes_de_varrer_alunos()
    {
        // Sem plano no escopo, uma completa leria "ninguém faz natação".
        _evo.Planos.Clear();
        var id = Guid.NewGuid();
        _banco.Alunos.Add(Local(id, 5));
        _banco.Mapa[5] = id;

        var r = await Servico().ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("error", r.Status);
        Assert.Empty(_evo.PedidosDeMembros);
        Assert.Empty(_banco.Desativados);
    }

    [Fact]
    public async Task Sem_grupo_marcado_nao_roda()
    {
        _banco.Config = _banco.Config! with { ActivityGroupIds = [], ActivityGroupNames = [] };

        var r = await Servico().ExecutarAsync(_escola, ModoRodada.Completa, null, CancellationToken.None);

        Assert.Equal("error", r.Status);
        Assert.Empty(_evo.PedidosDeMembros);
    }

    [Fact]
    public async Task Pausada_nao_roda_ate_retomar()
    {
        _banco.Config = _banco.Config! with { PausedAt = DateTimeOffset.UtcNow };

        var r = await Servico().ExecutarAsync(_escola, ModoRodada.Incremental, null, CancellationToken.None);

        Assert.Equal("error", r.Status);
        Assert.Empty(_banco.RodadasAbertas);
    }

    [Fact]
    public async Task Incremental_sem_rodada_anterior_vira_completa()
    {
        var r = await Servico().ExecutarAsync(_escola, ModoRodada.Incremental, null, CancellationToken.None);

        Assert.Equal(TiposRodada.VarreduraCompleta, _banco.RodadasAbertas.Single().Tipo);
        Assert.Null(Assert.Single(_evo.PedidosDeMembros));
        Assert.Equal("ok", r.Status);
    }

    [Fact]
    public async Task Incremental_pede_desde_a_vespera_da_ultima_rodada()
    {
        _banco.Config = _banco.Config! with { LastReconciliationAt = new DateTimeOffset(2026, 10, 5, 6, 20, 0, TimeSpan.Zero) };

        await Servico().ExecutarAsync(_escola, ModoRodada.Incremental, null, CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 10, 4), Assert.Single(_evo.PedidosDeMembros));
        Assert.Equal(TiposRodada.Reconciliacao, _banco.RodadasAbertas.Single().Tipo);
    }

    [Fact]
    public async Task Sem_turma_de_espera_nao_cria_aluno_em_lugar_errado()
    {
        _banco.Turmas = null;
        _evo.Membros.Add(Membro(1, "Ana"));

        var r = await Servico().ExecutarAsync(_escola, ModoRodada.CargaInicial, null, CancellationToken.None);

        Assert.Equal("error", r.Status);
        Assert.Empty(_banco.Criados);
    }

    [Fact]
    public async Task Rodada_fecha_com_contadores_e_requisicoes()
    {
        _evo.Membros.Add(Membro(1, "Ana"));

        var r = await Servico().ExecutarAsync(_escola, ModoRodada.CargaInicial, null, CancellationToken.None);

        var fechada = _banco.RodadasFechadas[r.RodadaId!.Value];
        Assert.Equal("ok", fechada["status"]);
        Assert.Equal(1, fechada["created_count"]);
        Assert.Equal(2, fechada["api_calls"]);
    }
}
