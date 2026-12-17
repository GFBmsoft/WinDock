using System.Windows.Media.Imaging;

namespace WinDock.Services;

/// <summary>
/// Um ícone da bandeja, do jeito que o Windows o mostra agora.
///
/// A <see cref="Position"/> é o lugar dele no painel de ícones ocultos — é por ela que o
/// clique encontra o botão de volta, já que os botões de lá não têm identificador nenhum.
/// </summary>
public sealed record TrayIcon(int Position, string Name, BitmapSource? Image, string Signature = "",
                             string Alias = "")
{
    /// <summary>
    /// O que a pessoa lê: o apelido dela, se houver, senão o nome que veio do Windows.
    ///
    /// O apelido é um campo à parte, e <b>não</b> uma troca do <see cref="Name"/>, porque o
    /// nome é a identidade usada para reachar o botão na hora do clique — o
    /// <c>Find</c> confere se o botão naquela posição ainda é o mesmo comparando o nome
    /// montado pela mesma regra da leitura. Trocar o <c>Name</c> pelo apelido fazia essa
    /// conferência falhar sempre, e o clique era recusado em silêncio: o ícone batizado
    /// deixava de abrir o programa.
    /// </summary>
    public string Label => !string.IsNullOrWhiteSpace(Alias) ? Alias
                         : string.IsNullOrWhiteSpace(Name) ? "Ícone da bandeja"
                         : Name;

    /// <summary>
    /// O programa dono, quando o ícone veio direto dele (<see cref="TrayHost"/>). Nulo quando veio
    /// da leitura do painel do Windows, que não diz de quem é cada botão.
    /// </summary>
    internal TrayOwner? Owner { get; init; }

    /// <summary>
    /// O lado do desenho no cartão: 16, o do Windows. O recorte do painel traz 2 px de margem em
    /// volta do ícone, e por isso ocupa 20 para o desenho sair do mesmo tamanho.
    /// </summary>
    public double Side => Owner is null ? 20 : 16;

    /// <summary>
    /// O nome que a automação dá ao botão repete a dica de mouse ("AnyDesk - pronto AnyDesk
    /// - pronto / 1 sessões") porque junta o rótulo e o tooltip. Aqui fica só uma vez.
    /// </summary>
    internal static string CleanName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;

        var parts = name.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(Deduplicate)
                        .Distinct(StringComparer.CurrentCultureIgnoreCase);

        return string.Join(" — ", parts).Trim();
    }

    /// <summary>
    /// Tira a metade repetida de um rótulo colado nele mesmo: o botão do AnyDesk chega como
    /// "AnyDesk - pronto AnyDesk - pronto".
    ///
    /// A limpeza é por pedaço, e não no texto já juntado: com a segunda linha no fim
    /// ("… — 1 sessões") as duas metades deixam de ser iguais e a repetição passava batida.
    /// </summary>
    private static string Deduplicate(string text)
    {
        var half = text.Length / 2;
        return text.Length > 3 && text.Length % 2 == 1 && text[half] == ' ' &&
               text[..half].Equals(text[(half + 1)..], StringComparison.CurrentCultureIgnoreCase)
               ? text[..half]
               : text;
    }
}

/// <summary>
/// O endereço de um ícone: a janela do programa, o número que ele deu ao ícone, a mensagem em que
/// quer ouvir os cliques e a versão do protocolo (0, 3 ou 4).
/// </summary>
internal sealed record TrayOwner(nint Window, uint Id, uint Message, uint Version);
