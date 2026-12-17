using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Threading;

namespace WinDock.Services;

/// <summary>
/// Uma ferramenta rodando em segundo plano (<see cref="ToolCommand.Background"/>): sem janela, com
/// o andamento resumido no cartão da chave de boca em vez do terminal. Nasceu para o <c>grun</c>
/// do usuário (09/12/2026), que atualiza a pasta de teste e para duas vezes esperando um "wq".
///
/// <para>O script conversa com a dock por linhas que começam com <see cref="Prefix"/>, seguido de
/// um JSON de uma linha. O resto da saída fica guardado para o "Ver saída".</para>
/// <code>
///   {"t":"secao","titulo":"Repositório"}                                  abre uma seção do cartão
///   {"t":"resumo","texto":"4 Commits Novos","estado":"ok"}                a frase da seção, sempre à vista
///   {"t":"linha","texto":"Financ\\Financ.exe","info":"Encerrado","estado":"ok"}   um detalhe, fechado
///   {"t":"progresso","texto":"Comparando","atual":200,"total":3400}       barra da seção
///   {"t":"pergunta","texto":"Copiar para o Bmsoft_Teste","resposta":"wq"} botão; o clique escreve a resposta na entrada
/// </code>
/// <para>Estado é ok, erro, aviso ou nota. Linha de erro abre os detalhes da seção sozinha. Um
/// script que não fala nada disso mostra só a última linha da saída, e no fim se deu certo pelo
/// código de saída.</para>
/// </summary>
public sealed class ToolJob : INotifyPropertyChanged
{
    /// <summary>O começo de uma linha que é conversa com a dock, e não saída para a pessoa ler.</summary>
    public const string Prefix = "##windock ";

    /// <summary>O "Ver saída" guarda as últimas linhas; a cópia do teste escreve centenas.</summary>
    private const int MaxOutputLines = 400;

    /// <summary>O código de saída que o <see cref="Process.Kill(bool)"/> deixa em quem ele encerra.</summary>
    private const int KilledCode = -1;

    private static readonly Regex Ansi = new(@"\x1B\[[0-?]*[ -/]*[@-~]|\x1B\][^\x07\x1B]*(\x07|\x1B\\)", RegexOptions.Compiled);

    private readonly Dispatcher _dispatcher;
    private readonly List<string> _output = new();
    private Process? _process;
    private string _answer = string.Empty;
    private bool _cancelled;

    public ToolJob(string name, string glyph, Brush fill, Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        Name = name;
        Glyph = glyph;
        Fill = fill;
    }

    public string Name { get; }
    public string Glyph { get; }
    public Brush Fill { get; }

    public ObservableCollection<ToolJobSection> Sections { get; } = new();

    /// <summary>Uma pergunta nova à espera do botão — a barra avisa se o cartão está fechado.</summary>
    public event Action<ToolJob>? Asked;

    /// <summary>O processo terminou, bem ou mal.</summary>
    public event Action<ToolJob>? Ended;

    private bool _running;
    public bool Running
    {
        get => _running;
        private set { if (Set(ref _running, value)) OnChanged(nameof(Idle)); }
    }

    public bool Idle => !_running;

    private bool _failed;
    public bool Failed { get => _failed; private set => Set(ref _failed, value); }

    private bool _sawError;
    private bool _wroteToStderr;
    /// <summary>
    /// Terminou sem nada para ler: cancelado por quem clicou ou saiu com 0, e sem nenhum erro
    /// mostrado — o resultado sai do cartão. O código não basta: o grun sai com 0 mesmo com erro de
    /// cópia, e o pwsh também quando o erro não interrompe o script.
    /// </summary>
    public bool Clean { get; private set; }

    private string _status = string.Empty;
    /// <summary>"Rodando…", "Esperando você", "Concluído às 10:12", "Falhou · código 1", "Cancelado".</summary>
    public string Status
    {
        get => _status;
        private set { if (Set(ref _status, value)) OnChanged(nameof(StatusFill)); }
    }

    public string StatusFill =>
        _failed ? "#FFFF6B6B" : _question.Length > 0 ? "#FFFFC857" : "#FF9D9D9D";

    private string _question = string.Empty;
    /// <summary>O texto do botão da pergunta em aberto; vazio quando o script não espera nada.</summary>
    public string Question
    {
        get => _question;
        private set
        {
            if (!Set(ref _question, value)) return;
            OnChanged(nameof(HasQuestion));
            OnChanged(nameof(StatusFill));
        }
    }

    public bool HasQuestion => _question.Length > 0;

    private string _lastLine = string.Empty;
    /// <summary>A última linha escrita — o andamento possível de um script que não fala com a dock.</summary>
    public string LastLine
    {
        get => _lastLine;
        private set { if (Set(ref _lastLine, value)) OnChanged(nameof(ShowLastLine)); }
    }

    public bool ShowLastLine => Sections.Count == 0 && _lastLine.Length > 0;

    /// <summary>A frase do balão: o resumo mais recente, ou a última linha.</summary>
    public string Headline =>
        Sections.Reverse().Select(s => s.Summary).FirstOrDefault(t => t.Length > 0) ?? _lastLine;

    public string Output => string.Join(Environment.NewLine, _output);
    public bool HasOutput => _output.Count > 0;

    private bool _showOutput;
    public bool ShowOutput
    {
        get => _showOutput;
        set { if (Set(ref _showOutput, value)) OnChanged(nameof(Output)); }
    }

    /// <summary>
    /// Liga o processo (<see cref="ToolsService.BackgroundStart"/> monta, com as saídas e a
    /// entrada redirecionadas); devolve o motivo quando não liga.
    /// </summary>
    public string? Start(ProcessStartInfo info)
    {
        var p = new Process { StartInfo = info, EnableRaisingEvents = true };

        p.OutputDataReceived += (_, e) => { if (e.Data is { } linha) Post(() => Feed(linha)); };
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { } linha) Post(() => { _wroteToStderr |= !string.IsNullOrWhiteSpace(linha); AddOutput(linha); });
        };

        // o fim só conta depois das últimas linhas, que chegam depois de o processo sair
        p.Exited += (_, _) => Task.Run(() =>
        {
            p.WaitForExit();
            var codigo = p.ExitCode;
            Post(() => End(codigo));
        });

        try
        {
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }
        catch (Exception ex)
        {
            Log.Write($"ferramenta {Name} em segundo plano não abriu", ex);
            p.Dispose();
            return ex.Message;
        }

        _process = p;
        Running = true;
        Status = "Rodando…";
        Log.Trace($"ferramenta em segundo plano: {Name} → {p.StartInfo.FileName} {p.StartInfo.Arguments}");
        return null;
    }

    /// <summary>O botão da pergunta: a resposta vai para a entrada do script, como se digitada.</summary>
    public void Answer()
    {
        if (!HasQuestion || _process is null) return;

        try
        {
            _process.StandardInput.WriteLine(_answer);
            _process.StandardInput.Flush();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Log.Write($"ferramenta {Name}: a resposta não chegou ao script", ex);
        }

        Question = string.Empty;
        if (_running) Status = "Rodando…";
    }

    /// <summary>O mesmo que o Ctrl+C no terminal: para o script e o que ele abriu, no ponto em que estiver.</summary>
    public void Cancel()
    {
        if (!_running || _process is null) return;
        _cancelled = true;
        try { _process.Kill(entireProcessTree: true); }
        catch (Exception ex) { Log.Write($"ferramenta {Name}: não deu para cancelar", ex); }
    }

    private void Post(Action acao) => _dispatcher.BeginInvoke(acao);

    private void Feed(string linha)
    {
        var i = linha.IndexOf(Prefix, StringComparison.Ordinal);

        // o pedaço antes do prefixo é o que o terminal tinha na linha sem quebra ("git pull…")
        if (i >= 0 && Apply(linha[(i + Prefix.Length)..]))
        {
            if (i > 0) AddOutput(linha[..i]);
            return;
        }

        AddOutput(linha);
    }

    private void AddOutput(string linha)
    {
        var limpa = Ansi.Replace(linha, "").TrimEnd();
        if (limpa.Length == 0 && (_output.Count == 0 || _output[^1].Length == 0)) return;

        _output.Add(limpa);
        if (_output.Count > MaxOutputLines) _output.RemoveAt(0);

        if (limpa.Length > 0) LastLine = limpa.Trim();
        if (_output.Count == 1) OnChanged(nameof(HasOutput));
        if (_showOutput) OnChanged(nameof(Output));
    }

    /// <summary>Uma linha do contrato. Falso quando não é JSON que a dock entende: vira saída comum.</summary>
    private bool Apply(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return false;

            string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            double N(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

            switch (S("t"))
            {
                case "secao":
                    Sections.Add(new ToolJobSection(S("titulo")));
                    OnChanged(nameof(ShowLastLine));
                    break;
                case "resumo":    Current().SetSummary(S("texto"), S("estado")); break;
                case "linha":     Current().AddLine(S("texto"), S("info"), S("estado")); break;
                case "progresso": Current().SetProgress(S("texto"), N("atual"), N("total")); break;
                case "pergunta":
                    _answer = S("resposta");
                    Question = S("texto").Length > 0 ? S("texto") : "Continuar";
                    Status = "Esperando você";
                    Asked?.Invoke(this);
                    break;
                default:
                    return false;
            }
            if (S("estado") == "erro") _sawError = true;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>A seção em curso; linha que chega antes de qualquer seção ganha uma sem título.</summary>
    private ToolJobSection Current()
    {
        if (Sections.Count == 0)
        {
            Sections.Add(new ToolJobSection(""));
            OnChanged(nameof(ShowLastLine));
        }
        return Sections[^1];
    }

    private void End(int codigo)
    {
        Question = string.Empty;
        foreach (var s in Sections) s.SetProgress("", 0, 0);

        // o clique não basta: o script pode ter saído sozinho antes dele, ou o Kill não ter conseguido
        var cancelado = _cancelled && codigo == KilledCode;
        // só em quem não usa o contrato: o git escreve o andamento na saída de erro, e quem usa diz os próprios erros
        var verSaida = codigo == 0 && _wroteToStderr && Sections.Count == 0;

        Failed = !cancelado && codigo != 0;
        Clean = !Failed && !_sawError && !verSaida;
        Status = cancelado ? "Cancelado"
               : Failed ? $"Falhou · código {codigo}"
               : $"Concluído às {DateTime.Now:HH:mm}{(verSaida ? " · veja a saída" : "")}";
        Running = false;

        if (Failed) Log.Write($"ferramenta {Name} em segundo plano saiu com o código {codigo}: {_lastLine}");
        else Log.Trace($"ferramenta {Name} em segundo plano: {Status}");

        _process?.Dispose();
        _process = null;
        Ended?.Invoke(this);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnChanged(name!);
        return true;
    }
}

/// <summary>Uma seção do cartão de uma ferramenta em segundo plano: título, resumo, barra e detalhes.</summary>
public sealed class ToolJobSection : INotifyPropertyChanged
{
    public ToolJobSection(string title) => Title = title;

    public string Title { get; }

    public ObservableCollection<ToolJobLine> Lines { get; } = new();
    public bool HasLines => Lines.Count > 0;

    private string _summary = string.Empty;
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private string _mark = string.Empty;
    /// <summary>O ✓, o ✗ ou o ! ao lado do título, pelo estado do resumo.</summary>
    public string Mark { get => _mark; private set => Set(ref _mark, value); }

    private string _markFill = ToolJobLine.Dim;
    public string MarkFill { get => _markFill; private set => Set(ref _markFill, value); }

    private string _summaryFill = ToolJobLine.Dim;
    public string SummaryFill { get => _summaryFill; private set => Set(ref _summaryFill, value); }

    private bool _expanded;
    public bool Expanded { get => _expanded; set => Set(ref _expanded, value); }

    private string _progressText = string.Empty;
    public string ProgressText { get => _progressText; private set => Set(ref _progressText, value); }

    private double _progressFraction;
    public double ProgressFraction { get => _progressFraction; private set => Set(ref _progressFraction, value); }

    private bool _hasProgress;
    public bool HasProgress { get => _hasProgress; private set => Set(ref _hasProgress, value); }

    internal void SetSummary(string texto, string estado)
    {
        var (marca, cor) = ToolJobLine.Look(estado);
        Summary = texto;
        Mark = marca;
        MarkFill = cor;
        SummaryFill = estado is "erro" or "aviso" ? cor : "#FFC8C8CC";
        HasProgress = false;   // o resumo é o fim da etapa: a barra já disse o que tinha a dizer
        if (estado == "erro") Expanded = HasLines;
    }

    internal void AddLine(string texto, string info, string estado)
    {
        Lines.Add(ToolJobLine.Of(texto, info, estado));
        if (Lines.Count == 1) OnChanged(nameof(HasLines));
        if (estado == "erro") Expanded = true;
    }

    internal void SetProgress(string texto, double atual, double total)
    {
        HasProgress = total > 0;
        ProgressFraction = total > 0 ? Math.Clamp(atual / total, 0, 1) : 0;
        ProgressText = total > 0 ? $"{texto} {atual:N0} de {total:N0}".Trim() : string.Empty;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnChanged(name!);
        return true;
    }
}

/// <summary>Um detalhe de seção: o texto, a informação à direita e a marca do estado.</summary>
public sealed record ToolJobLine(string Text, string Info, string Mark, string Fill, string TextFill, string InfoFill)
{
    internal const string Dim = "#FF8A8A8A";

    internal static ToolJobLine Of(string texto, string info, string estado)
    {
        var (marca, cor) = Look(estado);
        return new ToolJobLine(texto, info, marca, cor,
            estado == "nota" ? Dim : "#FFE8E8EA",
            estado is "erro" or "aviso" ? cor : Dim);
    }

    /// <summary>A marca e a cor de cada estado — o verde, o vermelho e o âmbar da barra.</summary>
    internal static (string Mark, string Fill) Look(string estado) => estado switch
    {
        "ok"    => ("", "#FF7FD18B"),
        "erro"  => ("", "#FFFF6B6B"),
        "aviso" => ("", "#FFFFC857"),
        _       => ("", Dim),
    };
}
