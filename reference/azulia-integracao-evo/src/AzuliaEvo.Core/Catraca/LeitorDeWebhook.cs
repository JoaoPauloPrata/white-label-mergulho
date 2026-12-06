using System.Text.Json;
using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Core.Catraca;

/// <summary>
/// Lê o corpo de um webhook da EVO procurando passagens na catraca.
/// </summary>
/// <remarks>
/// O swagger da EVO não documenta o corpo que o webhook entrega, nem qual
/// <c>eventType</c> corresponde à catraca. Este leitor é tolerante de propósito:
/// aceita a passagem na raiz, numa lista ou dentro de um envelope
/// (<c>data</c>, <c>entry</c>…), desde que tenha data legível. O que não tiver
/// formato de passagem não é descartado — vai ao log com o tipo do evento, para a
/// fase de escuta mostrar o que a EVO realmente manda.
/// </remarks>
public static class LeitorDeWebhook
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly string[] Envelopes = ["data", "entry", "entries", "payload", "body", "content", "items"];

    public static string TipoDoEvento(JsonElement corpo)
    {
        if (corpo.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in corpo.EnumerateObject())
            {
                if (p.Name.Equals("eventType", StringComparison.OrdinalIgnoreCase) ||
                    p.Name.Equals("event", StringComparison.OrdinalIgnoreCase) ||
                    p.Name.Equals("type", StringComparison.OrdinalIgnoreCase))
                {
                    if (p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() is { Length: > 0 } t)
                    {
                        return t.Length > 120 ? t[..120] : t;
                    }
                }
            }
        }

        return "desconhecido";
    }

    public static IReadOnlyList<EvoEntrada> Passagens(JsonElement corpo)
    {
        var resultado = new List<EvoEntrada>();
        Coletar(corpo, resultado, profundidade: 0);
        return resultado;
    }

    private static void Coletar(JsonElement no, List<EvoEntrada> saida, int profundidade)
    {
        if (profundidade > 3)
        {
            return;
        }

        switch (no.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in no.EnumerateArray())
                {
                    Coletar(item, saida, profundidade + 1);
                }

                break;

            case JsonValueKind.Object:
                if (PareceUmaPassagem(no))
                {
                    var entrada = no.Deserialize<EvoEntrada>(Json);
                    if (entrada?.Date is not null)
                    {
                        saida.Add(entrada);
                    }

                    return;
                }

                foreach (var p in no.EnumerateObject())
                {
                    if (Envelopes.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        Coletar(p.Value, saida, profundidade + 1);
                    }
                }

                break;
        }
    }

    private static bool PareceUmaPassagem(JsonElement obj)
    {
        bool temData = false, temPessoa = false;
        foreach (var p in obj.EnumerateObject())
        {
            if (p.Name.Equals("date", StringComparison.OrdinalIgnoreCase))
            {
                temData = true;
            }
            else if (p.Name.Equals("idMember", StringComparison.OrdinalIgnoreCase) ||
                     p.Name.Equals("idProspect", StringComparison.OrdinalIgnoreCase) ||
                     p.Name.Equals("idEmployee", StringComparison.OrdinalIgnoreCase))
            {
                temPessoa = true;
            }
        }

        return temData && temPessoa;
    }
}
