using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Tests;

public class AcessosLiberadosTests
{
    private static AcessoEvo Acesso(string? sentido, long? membro = 5, string? bloqueio = null) => new()
    {
        IdMember = membro,
        Data = new DateOnly(2026, 10, 6),
        Hora = new TimeOnly(8, 10),
        Sentido = sentido,
        MotivoBloqueio = bloqueio,
        Chave = "k",
    };

    [Theory]
    [InlineData("Entry")]
    [InlineData("entrada")]
    [InlineData("Acesso autorizado")] // o texto que a Pacto mandava e a comparação solta recusou
    public void Entrada_conhecida_vale(string sentido) =>
        Assert.Equal(VereditoAcesso.Liberado, AcessosLiberados.Avaliar(Acesso(sentido), out _));

    [Theory]
    [InlineData("Exit")]
    [InlineData("Saída")]
    [InlineData("SAIDA")]
    public void Saida_e_reconhecida_com_e_sem_acento(string sentido) =>
        Assert.Equal(VereditoAcesso.Saida, AcessosLiberados.Avaliar(Acesso(sentido), out _));

    [Fact]
    public void Bloqueio_vence_mesmo_com_sentido_de_entrada()
    {
        var v = AcessosLiberados.Avaliar(Acesso("Entry", bloqueio: "Inadimplente"), out var detalhe);

        Assert.Equal(VereditoAcesso.Bloqueado, v);
        Assert.Contains("Inadimplente", detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public void Passagem_sem_idMember_nao_e_aluno()
    {
        // Prospect e funcionário vêm com idMember nulo. Virar presença seria o
        // espelho do defeito que criou 451 alunos indevidos na Pacto.
        Assert.Equal(VereditoAcesso.NaoEhAluno, AcessosLiberados.Avaliar(Acesso("Entry", membro: null), out _));
    }

    [Fact]
    public void Vocabulario_novo_nao_vira_presenca_e_vai_cru_para_o_log()
    {
        var v = AcessosLiberados.Avaliar(Acesso("Liberação manual pela recepção"), out var detalhe);

        Assert.Equal(VereditoAcesso.VocabularioDesconhecido, v);
        Assert.Contains("Liberação manual pela recepção", detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_sentido_nenhum_nao_vira_presenca() =>
        Assert.Equal(VereditoAcesso.VocabularioDesconhecido, AcessosLiberados.Avaliar(Acesso(null), out _));
}
