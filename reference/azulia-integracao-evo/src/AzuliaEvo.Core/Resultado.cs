using System.Diagnostics.CodeAnalysis;

namespace AzuliaEvo.Core;

/// <summary>
/// Sucesso com valor, ou falha com um motivo legível — sem exceção.
/// </summary>
/// <remarks>
/// <para>
/// Falha de rede ou de HTTP é <b>valor de retorno</b>, não exceção, e isso é o que
/// sustenta a Trava A: uma varredura que perdeu uma página devolve falha, e o
/// compilador obriga o chamador a decidir o que fazer com ela. Uma lista parcial
/// tratada como completa seria lida como "esses alunos saíram da academia" e
/// desativaria gente em massa.
/// </para>
/// <para>
/// O <see cref="Erro"/> é texto para uma pessoa — o admin na tela ou o suporte no
/// log. Nunca carrega PII nem segredo.
/// </para>
/// </remarks>
public readonly struct Resultado<T>
{
    private readonly T? _valor;

    private Resultado(bool ok, T? valor, string? erro)
    {
        Ok = ok;
        _valor = valor;
        Erro = erro ?? string.Empty;
    }

    [MemberNotNullWhen(true, nameof(Valor))]
    public bool Ok { get; }

    public T? Valor => Ok ? _valor : default;

    public string Erro { get; }

    public static Resultado<T> Sucesso(T valor) => new(true, valor, null);

    public static Resultado<T> Falha(string erro) => new(false, default, erro);

    /// <summary>Repassa a falha para outro tipo de resultado.</summary>
    public Resultado<TOutro> PropagarFalha<TOutro>() => Resultado<TOutro>.Falha(Erro);

    public static implicit operator Resultado<T>(T valor) => Sucesso(valor);
}

/// <summary>Valor vazio, para <see cref="Resultado{T}"/> de operações sem retorno.</summary>
public readonly record struct Nada
{
    public static readonly Nada Valor;
}

public static class Resultado
{
    public static Resultado<Nada> Ok() => Resultado<Nada>.Sucesso(Nada.Valor);

    public static Resultado<Nada> Falha(string erro) => Resultado<Nada>.Falha(erro);
}
