using AzuliaEvo.Core.Evo;
using static AzuliaEvo.Tests.Montar;

namespace AzuliaEvo.Tests;

public class EvoMapeadorTests
{
    private static readonly HashSet<long> Escopo = [PlanoNatacao];

    [Theory]
    [InlineData("2026-09-30T07:45:12", 2026, 9, 30, 7, 45, 12)]
    [InlineData("2026-09-30T07:45:12.987", 2026, 9, 30, 7, 45, 12)]
    [InlineData("2026-09-30 07:45", 2026, 9, 30, 7, 45, 0)]
    [InlineData("30/09/2026 07:45:12", 2026, 9, 30, 7, 45, 12)]
    public void Hora_da_catraca_e_lida_como_esta_escrita(string bruto, int a, int m, int d, int h, int min, int s)
    {
        var (data, hora) = EvoMapeador.LerDataHora(bruto)!.Value;

        Assert.Equal(new DateOnly(a, m, d), data);
        Assert.Equal(new TimeOnly(h, min, s), hora);
    }

    [Theory]
    [InlineData("2026-09-30T07:45:12Z")]
    [InlineData("2026-09-30T07:45:12-03:00")]
    [InlineData("2026-09-30T07:45:12+00:00")]
    public void Sufixo_de_fuso_e_ignorado_e_a_hora_nao_se_desloca(string bruto)
    {
        // Converter para UTC desloca a aula em 3 horas: `class_schedules.start_time`
        // é hora de parede e o Supabase roda em UTC.
        var (_, hora) = EvoMapeador.LerDataHora(bruto)!.Value;
        Assert.Equal(new TimeOnly(7, 45, 12), hora);
    }

    [Fact]
    public void Passagem_depois_da_meia_noite_nao_volta_um_dia()
    {
        var (data, hora) = EvoMapeador.LerDataHora("2026-10-01T00:15:00")!.Value;
        Assert.Equal(new DateOnly(2026, 10, 1), data);
        Assert.Equal(new TimeOnly(0, 15), hora);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ontem")]
    [InlineData("2026-13-40T00:00:00")]
    public void Data_ilegivel_vira_nulo(string? bruto) => Assert.Null(EvoMapeador.LerDataHora(bruto));

    [Fact]
    public void Nascimento_nao_troca_de_dia()
    {
        var aluno = EvoMapeador.ParaAluno(Membro(1, "Ana", nascimento: "2018-05-10T00:00:00-03:00"), Escopo)!;
        Assert.Equal(new DateOnly(2018, 5, 10), aluno.Nascimento);
    }

    [Fact]
    public void Membro_sem_contrato_no_escopo_nao_e_aluno_da_natacao()
    {
        Assert.Null(EvoMapeador.ParaAluno(Membro(1, "Ana", plano: PlanoMusculacao), Escopo));
    }

    [Fact]
    public void Contrato_de_natacao_cancelado_vence_o_membro_ativo()
    {
        // Em dia na musculação, natação cancelada: não é aluno ativo desta escola.
        var membro = Membro(1, "Ana", ativo: false) with { MembershipStatus = "Active", Status = "Active" };
        var aluno = EvoMapeador.ParaAluno(membro, Escopo)!;

        Assert.False(aluno.Ativo);
    }

    [Fact]
    public void Contrato_vigente_vence_um_cancelado_antigo()
    {
        var membro = Membro(1, "Ana") with
        {
            Memberships =
            [
                new EvoContratoDoMembro { IdMembership = PlanoNatacao, IdMemberMembership = 1, MembershipStatus = "Canceled", CancelDate = "2025-01-01" },
                new EvoContratoDoMembro { IdMembership = PlanoNatacao, IdMemberMembership = 2, MembershipStatus = "Active" },
            ],
        };

        var aluno = EvoMapeador.ParaAluno(membro, Escopo)!;

        Assert.True(aluno.Ativo);
        Assert.Equal(2, aluno.IdMemberMembership);
    }

    [Theory]
    [InlineData("Active", true)]
    [InlineData("Ativo", true)]
    [InlineData("Férias", true)]
    [InlineData("FERIAS", true)]
    [InlineData("On vacation", true)]
    [InlineData("Canceled", false)]
    [InlineData("Expired", false)]
    [InlineData("Situação nova que ninguém viu", false)]
    public void Situacao_e_allowlist_com_e_sem_acento(string situacao, bool ativo)
    {
        var membro = Membro(1, "Ana") with
        {
            Memberships = [new EvoContratoDoMembro { IdMembership = PlanoNatacao, MembershipStatus = situacao }],
        };

        Assert.Equal(ativo, EvoMapeador.ParaAluno(membro, Escopo)!.Ativo);
    }

    [Fact]
    public void Telefone_do_responsavel_vence_o_do_aluno()
    {
        var membro = Membro(1, "Ana") with
        {
            Contacts = [new EvoContato { Phone = "71 1111-1111" }],
            Responsibles = [new EvoResponsavel { Name = "Mãe", Cellphone = "71 9999-9999", Email = "mae@x.com" }],
        };

        var aluno = EvoMapeador.ParaAluno(membro, Escopo)!;

        Assert.Equal("71 9999-9999", aluno.Telefone);
        Assert.Equal("mae@x.com", aluno.Email);
        Assert.Equal("Mãe", aluno.ResponsavelNome);
    }

    [Theory]
    [InlineData("Male", "M")]
    [InlineData("F", "F")]
    [InlineData("Feminino", "F")]
    [InlineData("Outro", null)]
    [InlineData(null, null)]
    public void Sexo_desconhecido_vira_nulo_e_nao_palpite(string? bruto, string? esperado)
    {
        var aluno = EvoMapeador.ParaAluno(Membro(1, "Ana") with { Gender = bruto }, Escopo)!;
        Assert.Equal(esperado, aluno.Sexo);
    }

    [Fact]
    public void Planos_dos_grupos_resolve_o_escopo()
    {
        var planos = new[]
        {
            PlanoDeNatacao(),
            new EvoPlano { IdMembership = PlanoMusculacao, ActivitiesGroups = [new EvoGrupoAtividade { IdGroupActivity = 99 }] },
            new EvoPlano { IdMembership = 81 }, // sem activitiesGroups (faltou showActivitiesGroups)
        };

        Assert.Equal([PlanoNatacao], EvoMapeador.PlanosDosGrupos(planos, [GrupoNatacao]));
    }

    [Fact]
    public void Chave_da_passagem_e_estavel_e_distingue_catraca()
    {
        var e = new EvoEntrada { IdMember = 5, Date = "2026-10-06T08:10:00", IdTurnstile = 1, EntryAction = "Entry" };

        var a = EvoMapeador.ParaAcesso(e)!;
        var b = EvoMapeador.ParaAcesso(e with { })!;
        var c = EvoMapeador.ParaAcesso(e with { IdTurnstile = 2 })!;

        Assert.Equal(a.Chave, b.Chave);
        Assert.NotEqual(a.Chave, c.Chave);
    }

    [Fact]
    public void Passagem_de_prospect_fica_sem_idMember()
    {
        var acesso = EvoMapeador.ParaAcesso(new EvoEntrada { IdProspect = 9, Date = "2026-10-06T08:10:00" })!;

        Assert.Null(acesso.IdMember);
        Assert.True(acesso.EhVisitanteOuFuncionario);
    }

    [Fact]
    public void Catalogo_agrupa_atividades_pelo_grupo_e_esconde_inativas()
    {
        var grupos = EvoMapeador.GruposDoCatalogo(
        [
            new EvoAtividade { IdActivity = 1, Name = "Natação Infantil", IdActivityGroup = 7, ActivityGroup = "Natação" },
            new EvoAtividade { IdActivity = 2, Name = "Natação Bebê", IdActivityGroup = 7, ActivityGroup = "Natação" },
            new EvoAtividade { IdActivity = 3, Name = "Spinning", IdActivityGroup = 8, ActivityGroup = "Bike", Inactive = true },
        ]);

        var g = Assert.Single(grupos);
        Assert.Equal((7L, "Natação", 2), (g.Id, g.Nome, g.Atividades));
    }
}
