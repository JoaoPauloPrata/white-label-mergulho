using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Evo;
using static AzuliaEvo.Tests.Montar;

namespace AzuliaEvo.Tests;

public class PlanejadorTests
{
    private static readonly DateOnly Hoje = new(2026, 10, 6);

    private static PlanoSincronizacao Rodar(
        IReadOnlyList<AlunoEvo> evo,
        IReadOnlyList<Core.Azulia.AlunoLocal>? locais = null,
        Dictionary<long, Guid>? mapa = null,
        FiltroIdade? filtro = null,
        bool completa = true) =>
        Planejador.Montar(evo, locais ?? [], mapa ?? [], filtro ?? FiltroIdade.Desligado, Hoje, completa);

    [Fact]
    public void Renovacao_de_contrato_nao_duplica_nem_desativa()
    {
        // FUNC-33 na Pacto: casar pelo contrato fez a renovação criar um duplicado
        // E desativar o original na mesma rodada. Aqui a identidade é a pessoa.
        var id = Guid.NewGuid();
        var plano = Rodar(
            [Aluno(500, contrato: 2222)], // contrato novo
            [Local(id, 500)],
            new() { [500] = id });

        Assert.Empty(plano.Criar);
        Assert.Empty(plano.Desativar);
        Assert.Equal(1, plano.SemMudanca);
    }

    [Fact]
    public void Aluno_novo_ativo_e_criado_e_inativo_e_ignorado()
    {
        var plano = Rodar([Aluno(1), Aluno(2, ativo: false)]);

        Assert.Single(plano.Criar);
        Assert.Equal(1, plano.Criar[0].Aluno.IdMember);
        Assert.Equal(1, plano.Ignorados[Planejador.IgnoradoInativo]);
    }

    [Fact]
    public void Contrato_cancelado_na_EVO_desativa_por_status()
    {
        var id = Guid.NewGuid();
        var plano = Rodar([Aluno(9, ativo: false)], [Local(id, 9)], new() { [9] = id });

        var d = Assert.Single(plano.Desativar);
        Assert.Equal(id, d.StudentId);
        Assert.Equal(MotivosDesativacao.Status, d.Motivo);
    }

    [Fact]
    public void Aluno_com_external_id_sem_vinculo_ganha_vinculo_e_nao_e_recriado()
    {
        // Auto-cura: veio de planilha com external_id = idMember, nunca teve mapa.
        var id = Guid.NewGuid();
        var plano = Rodar([Aluno(42)], [Local(id, 42)]);

        Assert.Empty(plano.Criar);
        var v = Assert.Single(plano.Vinculos);
        Assert.Equal((42L, id), (v.IdMember, v.StudentId));
    }

    [Fact]
    public void External_id_com_zeros_a_esquerda_tambem_casa()
    {
        var id = Guid.NewGuid();
        var local = new Core.Azulia.AlunoLocal(id, "00042", "Fulano", true, false);

        var plano = Rodar([Aluno(42)], [local]);

        Assert.Empty(plano.Criar);
        Assert.Single(plano.Vinculos);
    }

    [Fact]
    public void Identificador_repetido_no_Azulia_nao_cria_nem_adivinha()
    {
        var plano = Rodar([Aluno(42)], [Local(Guid.NewGuid(), 42), Local(Guid.NewGuid(), 42)]);

        Assert.Empty(plano.Criar);
        Assert.Empty(plano.Vinculos);
        Assert.Equal(1, plano.Ignorados[Planejador.IgnoradoAmbiguo]);
    }

    [Fact]
    public void Rodada_incremental_nunca_desativa_por_ausencia()
    {
        // A incremental só vê quem MUDOU. Ler o resto como "sumiu" desativaria a
        // escola inteira na primeira rodada.
        var id = Guid.NewGuid();
        var plano = Rodar([], [Local(id, 7)], new() { [7] = id }, completa: false);

        Assert.Empty(plano.Desativar);
    }

    [Fact]
    public void Varredura_completa_desativa_ausente_gerenciado()
    {
        var id = Guid.NewGuid();
        var plano = Rodar([], [Local(id, 7)], new() { [7] = id }, completa: true);

        var d = Assert.Single(plano.Desativar);
        Assert.Equal(MotivosDesativacao.Ausente, d.Motivo);
    }

    [Fact]
    public void Ausente_sem_vinculo_EVO_nunca_e_desativado()
    {
        // Escola que veio da Pacto: external_id é matrícula da Pacto. A EVO não ter
        // essa pessoa não quer dizer que ela saiu da academia.
        var plano = Rodar([], [Local(Guid.NewGuid(), 123456)], completa: true);

        Assert.Empty(plano.Desativar);
    }

    [Fact]
    public void Adulto_ausente_nunca_e_desativado()
    {
        // FUNC-29: a linha de adultos não foi lançada.
        var id = Guid.NewGuid();
        var plano = Rodar([], [Local(id, 7, adulto: true)], new() { [7] = id }, completa: true);

        Assert.Empty(plano.Desativar);
        Assert.Equal(0, plano.AtivosGerenciados);
    }

    [Fact]
    public void Publico_indefinido_nunca_e_desativado_por_ausencia()
    {
        var id = Guid.NewGuid();
        var plano = Rodar([], [Local(id, 7, adulto: null)], new() { [7] = id }, completa: true);

        Assert.Empty(plano.Desativar);
    }

    [Fact]
    public void Filtro_de_idade_so_vale_para_matricula_nova()
    {
        var id = Guid.NewGuid();
        var filtro = new FiltroIdade(true, 10);

        var plano = Rodar(
            [
                Aluno(1, nascimento: new DateOnly(2010, 1, 1)), // 16 anos, novo → ignorado
                Aluno(2, nascimento: new DateOnly(2010, 1, 1)), // 16 anos, já existe → intocado
            ],
            [Local(id, 2)],
            new() { [2] = id },
            filtro);

        Assert.Empty(plano.Criar);
        Assert.Empty(plano.Desativar);
        Assert.Equal(1, plano.SemMudanca);
        Assert.Equal(1, plano.Ignorados[Planejador.IgnoradoAcimaDaIdade]);
    }

    [Fact]
    public void Filtro_de_idade_ignora_quem_nao_tem_nascimento()
    {
        var aluno = Aluno(1) with { Nascimento = null };
        var plano = Rodar([aluno], filtro: new FiltroIdade(true, 10));

        Assert.Empty(plano.Criar);
        Assert.Equal(1, plano.Ignorados[Planejador.IgnoradoSemNascimento]);
    }

    [Fact]
    public void Idade_exatamente_no_limite_entra()
    {
        var plano = Rodar([Aluno(1, nascimento: new DateOnly(2016, 10, 6))], filtro: new FiltroIdade(true, 10));

        Assert.Single(plano.Criar);
    }

    [Fact]
    public void Inativo_no_Azulia_que_voltou_na_EVO_nao_e_recriado_nem_reativado()
    {
        var id = Guid.NewGuid();
        var plano = Rodar([Aluno(5)], [Local(id, 5, ativo: false)], new() { [5] = id });

        Assert.Empty(plano.Criar);
        Assert.Empty(plano.Desativar);
        Assert.Equal(1, plano.SemMudanca);
    }

    [Fact]
    public void Mesma_pessoa_duas_vezes_conta_uma()
    {
        var plano = Rodar([Aluno(1), Aluno(1)]);

        Assert.Single(plano.Criar);
        Assert.Equal(1, plano.Listados);
    }

    [Fact]
    public void Data_de_matricula_futura_vira_hoje()
    {
        var aluno = Aluno(1) with { InicioContrato = Hoje.AddDays(10) };
        var plano = Rodar([aluno]);

        Assert.Equal(Hoje, plano.Criar[0].DataMatricula);
    }

    [Theory]
    [InlineData(10, 2, 20, false)] // 20% exatamente no limite: segue
    [InlineData(10, 3, 20, true)]  // 30%: pausa
    [InlineData(100, 21, 20, true)] // 21%: pausa
    [InlineData(100, 20, 20, false)]
    public void Trava_B_pega_acima_do_limite_e_nao_no_limite(int ativos, int desativar, int limite, bool pausa)
    {
        var locais = Enumerable.Range(1, ativos).Select(i => Local(Guid.NewGuid(), i)).ToList();
        var mapa = locais.ToDictionary(l => long.Parse(l.ExternalId, System.Globalization.CultureInfo.InvariantCulture), l => l.Id);
        var presentes = locais.Skip(desativar).Select(l => Aluno(long.Parse(l.ExternalId, System.Globalization.CultureInfo.InvariantCulture))).ToList();

        var plano = Rodar(presentes, locais, mapa, completa: true);

        Assert.Equal(desativar, plano.Desativar.Count);
        Assert.Equal(pausa, plano.AvaliarTravaB(limite) is not null);
    }

    [Fact]
    public void Trava_B_nao_divide_por_zero()
    {
        var plano = Rodar([Aluno(1)]);
        Assert.Null(plano.AvaliarTravaB(20));
    }

    [Fact]
    public void Lista_vazia_da_EVO_numa_varredura_completa_e_barrada_pela_trava_B()
    {
        // Se a EVO devolver "ninguém" (escopo errado, filtro errado), a completa
        // leria 100% de ausentes. A Trava B existe para isto.
        var locais = Enumerable.Range(1, 5).Select(i => Local(Guid.NewGuid(), i)).ToList();
        var mapa = locais.ToDictionary(l => long.Parse(l.ExternalId, System.Globalization.CultureInfo.InvariantCulture), l => l.Id);

        var plano = Rodar([], locais, mapa, completa: true);

        Assert.Equal(5, plano.Desativar.Count);
        Assert.NotNull(plano.AvaliarTravaB(20));
    }
}
