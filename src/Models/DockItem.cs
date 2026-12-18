using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using WinDock.Services;

namespace WinDock.Models;

/// <summary>
/// Um botao da dock: um app, com zero ou mais janelas abertas. Fixado, aberto, ou os dois.
///
/// A identidade (<see cref="Id"/>) e o AppUserModelID quando existe, senao o caminho do
/// executavel — e o que faz dois perfis do Chrome virarem dois botoes, como na barra de
/// tarefas. O alvo de lancamento (<see cref="LaunchPath"/>) e separado: costuma ser o .lnk
/// do atalho, que carrega os argumentos do perfil e o icone certo.
/// </summary>
public sealed class DockItem : INotifyPropertyChanged
{
    public string Id { get; }
    public string LaunchPath { get; private set; }
    public string LaunchArgs { get; private set; }

    private string _label;
    /// <summary>O nome automático: o do atalho, o do perfil do Chrome ou o do executável.</summary>
    public string Label { get => _label; private set => Set(ref _label, value); }

    private string _customName = string.Empty;
    /// <summary>O nome que a pessoa deu ao fixado (veja <see cref="PinnedApp.Name"/>); vazio, vale o automático.</summary>
    public string CustomName
    {
        get => _customName;
        set
        {
            value = value?.Trim() ?? string.Empty;
            if (_customName == value) return;
            _customName = value;
            OnChanged();
            OnChanged(nameof(Name));
            OnChanged(nameof(Tooltip));
        }
    }

    private BitmapSource? _icon;
    /// <summary>O que o botão mostra: o ícone do programa, ou o desenho (veja <see cref="UseDrawing"/>).</summary>
    public BitmapSource? Icon { get => _icon; private set => Set(ref _icon, value); }

    /// <summary>O ícone do programa, como o <see cref="IconService"/> o deu.</summary>
    private BitmapSource? _raw;

    /// <summary>
    /// Com os ícones desenhados ligados, a escolha deste botão (vazia = automático); desligados,
    /// nulo. Vale só enquanto ele está fixado.
    /// </summary>
    private DrawnIconChoice? _drawing;

    private bool _isDrawn;
    /// <summary>
    /// O botão mostra um desenho, ou o ícone de um G* sem a moldura dele: é o que acende a moldura
    /// no realce do mouse.
    /// </summary>
    public bool IsDrawn { get => _isDrawn; private set => Set(ref _isDrawn, value); }

    private bool _isPinned;
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value) return;
            _isPinned = value;
            OnChanged();
            Dress();
        }
    }

    private bool _isActive;
    /// <summary>Alguma janela deste app esta em primeiro plano.</summary>
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }

    private bool _startsRunning;
    /// <summary>
    /// Este botao abre o grupo dos apps que estao apenas abertos — e antes dele vai o traco
    /// que os separa dos fixados.
    ///
    /// Quem decide e a dock inteira, e nao o botao sozinho: depende de quem vem antes na
    /// lista. Veja <c>DockModel.MarkDivider</c>.
    /// </summary>
    public bool StartsRunning { get => _startsRunning; set => Set(ref _startsRunning, value); }

    private bool _isDragging;
    /// <summary>Esta sendo arrastado agora: o botao fica apagado no lugar de origem.</summary>
    public bool IsDragging { get => _isDragging; set => Set(ref _isDragging, value); }

    private bool _isLaunching;
    /// <summary>
    /// O clique pediu para abrir o programa e o Windows ainda não devolveu o processo.
    ///
    /// Quase sempre dura 15 ms e ninguém vê. Com um executável novo e sem assinatura dura mais de
    /// dez segundos (veja <c>WindowService.InBackground</c>), e nesse tempo a dock responde mas
    /// nada aparece: o ícone pulsa para dizer que o clique pegou, e outro clique nele não abre
    /// uma segunda cópia.
    /// </summary>
    public bool IsLaunching { get => _isLaunching; set => Set(ref _isLaunching, value); }

    private List<TaskWindow> _windows = new();
    public List<TaskWindow> Windows
    {
        get => _windows;
        set
        {
            // As mesmas janelas, com os mesmos títulos, não mudam nada na tela — e a dock se
            // atualiza de três em três segundos, mais a cada janela que nasce ou troca de nome em
            // qualquer programa. Sem esta pergunta, cada atualização refazia as bolinhas de todos
            // os botões: medido em 06/10/2026, mais da metade do tempo do Refresh era isso.
            if (_windows.SequenceEqual(value)) { _windows = value; return; }

            _windows = value;
            OnChanged(nameof(Windows));
            OnChanged(nameof(WindowCount));
            OnChanged(nameof(HasWindows));
            OnChanged(nameof(Indicators));
            OnChanged(nameof(Tooltip));
        }
    }

    public int WindowCount => _windows.Count;
    public bool HasWindows => _windows.Count > 0;

    /// <summary>Quantas bolinhas cabem embaixo do icone antes de virarem uma faixa so.</summary>
    private const int MaxIndicators = 4;

    /// <summary>Uma bolinha por janela aberta, como no Dash to Dock, ate o limite.</summary>
    public IReadOnlyList<TaskWindow> Indicators =>
        _windows.Count <= MaxIndicators ? _windows : _windows.Take(MaxIndicators).ToList();

    public string Tooltip => _windows.Count switch
    {
        0 => Name,
        1 when ChromeProfiles.ByAumid(Id) is not null => Name,
        1 => _windows[0].Title,
        _ => $"{Name} ({_windows.Count} janelas)"
    };

    /// <summary>
    /// O nome que a pessoa vê: na dica, na busca. O dado por ela vem primeiro. Num perfil do
    /// Chrome, o titulo da janela e o da aba — longo e sem dizer de qual perfil e (EV28) —, entao
    /// a dica fica so no app e no perfil.
    /// </summary>
    public string Name =>
        _customName.Length > 0 ? _customName
        : ChromeProfiles.ByAumid(Id) is { } p ? $"Chrome - {p.Name}"
        : Label;

    /// <summary>Indice da janela mostrada por ultimo, para alternar entre elas a cada clique.</summary>
    public int CycleIndex { get; set; }

    /// <summary>
    /// Imagem sobreposta ao canto do icone — hoje a foto do perfil do Chrome, quando o
    /// perfil nao tem atalho proprio para dar o icone completo.
    /// </summary>
    private BitmapSource? _overlay;
    public BitmapSource? Overlay { get => _overlay; private set => Set(ref _overlay, value); }

    public bool HasOverlay => _overlay is not null;

    /// <summary>Caminho da imagem sobreposta, para o config lembrar dela.</summary>
    public string OverlayPath { get; private set; }

    /// <param name="window">A janela aberta que trouxe o app para a dock, quando é o caso: é dela
    /// que vem o ícone se o executável não tiver desenho próprio (veja
    /// <see cref="IconService.ForApp"/>).</param>
    public DockItem(string id, string launchPath, string launchArgs, string label, bool pinned,
                    string overlayIcon = "", nint window = 0)
    {
        Id = id;
        LaunchPath = launchPath;
        LaunchArgs = launchArgs;
        _label = string.IsNullOrWhiteSpace(label) ? Path.GetFileNameWithoutExtension(launchPath) : label;
        _isPinned = pinned;
        _icon = _raw = IconService.ForApp(id, launchPath, window);
        OverlayPath = overlayIcon;
        // o icone do perfil do Chrome ja traz o avatar no canto: a foto por cima seria repetida
        _overlay = ChromeProfiles.ByAumid(id) is { IconPath.Length: > 0 } ? null : IconService.Image(overlayIcon);
    }

    /// <summary>
    /// Um item criado a partir de uma janela aberta comeca sem atalho; quando o atalho
    /// correspondente aparece (ou o usuario fixa), o alvo e o icone sao trocados.
    /// </summary>
    public void Retarget(string launchPath, string launchArgs, string? label = null)
    {
        if (string.Equals(LaunchPath, launchPath, StringComparison.OrdinalIgnoreCase)) return;

        LaunchPath = launchPath;
        LaunchArgs = launchArgs;
        if (!string.IsNullOrWhiteSpace(label)) Label = label;
        _raw = IconService.ForApp(Id, launchPath, _windows.Count > 0 ? _windows[0].Handle : 0);
        Dress();
    }

    /// <summary>
    /// Relê o ícone quando o arquivo de onde ele veio mudou. Um fixado é o mesmo objeto a sessão
    /// inteira: fechar e reabrir o programa não passa de novo pelo construtor.
    /// </summary>
    public void RefreshIcon()
    {
        if (!IconService.IsStale(Id, LaunchPath)) return;
        _raw = IconService.ForApp(Id, LaunchPath, _windows.Count > 0 ? _windows[0].Handle : 0);
        Dress();
    }

    /// <summary>Liga (com a escolha deste botão) ou desliga (nulo) o ícone desenhado.</summary>
    public void UseDrawing(DrawnIconChoice? escolha)
    {
        _drawing = escolha;
        Dress();
    }

    /// <summary>
    /// O desenho, quando ligado, fixado e conhecido; senão o ícone do programa — e, com os
    /// desenhos ligados, sem a moldura escura quando é um da família (GRepos, GTerm, GTest…). Sem
    /// isso eles eram os únicos da dock com um quadrado escuro atrás (16/11/2026). Um app instalado
    /// pelo Chrome com o ícone que ele gera (inicial num quadrado cinza) fica com o quadrado preto
    /// (17/12/2026).
    /// </summary>
    private void Dress()
    {
        var ligado = _drawing is not null && _isPinned;
        var desenho = ligado ? IconDrawing.Draw(Id, _drawing) : null;
        var semMoldura = ligado && desenho is null ? IconDrawing.Unframed(LaunchPath, _raw) : null;
        var noPreto = ligado && desenho is null && semMoldura is null && ChromeProfiles.IsAppAumid(Id)
            ? IconDrawing.OnBlack(_raw) : null;
        Icon = desenho ?? semMoldura ?? noPreto ?? _raw;
        IsDrawn = desenho is not null || semMoldura is not null;
    }

    /// <summary>
    /// Abrir por AppUserModelID (a pasta de aplicativos do shell) em vez de pelo caminho.
    ///
    /// E o unico jeito para os apps da Store, cujo executavel nem sempre pode ser chamado
    /// direto. Mas so vale quando o shell realmente conhece o ID: a janela de um perfil do
    /// Chrome tambem expoe um AUMID (<c>Chrome.UserData.Profile2</c>) que a pasta de
    /// aplicativos nao tem — abrir por ele nao fazia nada, e era esse o botao morto.
    ///
    /// Um atalho ou um argumento tambem tiram a duvida: o .lnk ja carrega o AUMID certo, e
    /// o lancamento por AUMID nao tem onde levar o <c>--profile-directory</c>.
    /// </summary>
    public bool IsStoreApp =>
        string.IsNullOrWhiteSpace(LaunchArgs) &&
        !LaunchPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) &&
        IconService.ShellExists(Id);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnChanged(name);
    }
}
