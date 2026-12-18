using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using WinDock.Services;
using static WinDock.Interop.Native;

namespace WinDock;

/// <summary>
/// Painel de preferencias. Escreve direto no DockConfig, que notifica a dock —
/// por isso cada slider ja aparece na tela enquanto esta sendo arrastado.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly DockConfig _config;

    /// <summary>Espelha <see cref="DockConfig.TilingExcludedApps"/> pra tela — uma lista comum
    /// não avisa a UI sozinha quando ganha ou perde item, só quando é trocada inteira.</summary>
    private readonly ObservableCollection<string> _excludedApps = new();

    /// <summary>O mesmo espelho para os tamanhos guardados por app.</summary>
    private readonly ObservableCollection<FloatingSizeRow> _floatingSizes = new();

    /// <summary>Se um item da barra aparece nela agora (veja <see cref="PanelWindow.IsOnBar"/>).</summary>
    private readonly Func<string, bool> _onBar;

    /// <param name="onBar">Sem barra, todo item conta como visível e as setas andam de um em um.</param>
    public SettingsWindow(DockConfig config, Func<string, bool>? onBar = null)
    {
        _config = config;
        _onBar = onBar ?? (_ => true);
        InitializeComponent();
        DataContext = config;

        foreach (var name in _config.TilingExcludedApps) _excludedApps.Add(name);
        LoadTrayNames();
        LoadBluetoothNames();
        LoadMediaApps();
        LoadPanelOrder();
        _config.PropertyChanged += OnConfigChanged;
        LoadAiAccounts();
        ToolsList.ItemsSource = _tools;
        foreach (var t in _config.Tools) Track(t);
        PlacesList.ItemsSource = _places;
        foreach (var p in _config.Places) TrackPlace(p);
        NotificationSourcesList.ItemsSource = _sources;
        foreach (var s in _config.NotificationSources) TrackSource(s);
        DrawnIconsList.ItemsSource = _drawings;
        LoadDrawnIcons();
        LoadPinnedNames();
        ExcludedAppsList.ItemsSource = _excludedApps;

        FloatingSizesList.ItemsSource = _floatingSizes;
        LoadFloatingSizes();

        HotkeysList.ItemsSource = _hotkeys;
        LoadHotkeys();
        HotkeyCatalog.StatesChanged += OnHotkeyStatesChanged;

        WallpaperList.ItemsSource = _wallpapers;
        LoadWallpapers();
        WallpaperService.StatusChanged += OnWallpaperStatus;
        OnWallpaperStatus();

        // o "iniciar com o Windows" mora no registro, nao no config.json.
        // A flag existe porque marcar a caixa dispara o mesmo evento do clique: sem ela,
        // so de abrir o painel a chave Run seria reescrita com o caminho do executavel
        // atual — e abrir o painel de uma copia (a de Debug, por exemplo) trocaria o que
        // sobe com o Windows sem ninguem ter pedido.
        _loading = true;
        StartupBox.IsChecked = StartupService.IsEnabled;
        _loading = false;

        SourceInitialized += OnSourceInitialized;

        // A lista de programas de mídia é a única que muda **enquanto** esta janela está aberta:
        // basta a pessoa dar play em algo. Sem isto ela teria de fechar e reabrir as opções pra
        // ver o programa aparecer — e, sem saber disso, concluiria que a captura não funciona.
        Activated += (_, _) => LoadMediaApps();

        // os fixados também mudam com a janela aberta: arrastar ou fixar na dock refaz a lista deles
        Activated += (_, _) => LoadDrawnIcons();
        Activated += (_, _) => LoadPinnedNames();

        // marcar aquele interruptor la embaixo faz o WPF rolar ate ele; o painel tem que
        // abrir no comeco, e nao no meio da lista
        Loaded += (_, _) => Scroller.ScrollToTop();
    }

    /// <summary>
    /// A barra de titulo e do Windows, nao do WPF: sem avisar o DWM ela viria branca em
    /// cima de um painel escuro.
    /// </summary>
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var dark = 1;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle,
                              DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
    }

    private bool _loading;

    /// <summary>Esc fecha o painel, como em qualquer caixa de diálogo do sistema.</summary>
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape)
        {
            Close();
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    private void OnStartupChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        StartupService.Set(StartupBox.IsChecked == true);
    }

    private void OnExcludedAppKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        AddExcludedApp();
        e.Handled = true;
    }

    private void OnAddExcludedApp(object sender, RoutedEventArgs e) => AddExcludedApp();

    /// <summary>Aceita três formas: o nome do executável ("mspaint.exe"), um AppUserModelID
    /// ("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App") e a classe de uma janela
    /// ("classe:OperationStatusWindow").
    ///
    /// O ".exe" só é completado na primeira: um AUMID sempre tem "!" no meio e uma classe vem com
    /// o prefixo — colar ".exe" em qualquer uma das duas produziria uma linha que nunca casa com
    /// nada, e a pessoa ficaria olhando para uma exceção que não faz efeito.</summary>
    private void AddExcludedApp()
    {
        var name = ExcludedAppBox.Text.Trim();
        if (name.Length == 0) return;

        if (!name.Contains('!') &&
            !name.StartsWith("classe:", StringComparison.OrdinalIgnoreCase) &&
            !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";

        ExcludedAppBox.Clear();
        if (_excludedApps.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase))) return;

        _excludedApps.Add(name);
        _config.TilingExcludedApps.Add(name);
        _config.NotifyTilingExcludedAppsChanged();
    }

    private void OnRemoveExcludedApp(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not string name) return;

        _excludedApps.Remove(name);
        _config.TilingExcludedApps.Remove(name);
        _config.NotifyTilingExcludedAppsChanged();
    }

    // ── ícones desenhados ────────────────────────────────────

    /// <summary>Uma linha por fixado, na ordem da dock (veja <see cref="DockConfig.DrawnIconChoices"/>).</summary>
    private readonly ObservableCollection<DrawnIconChoice> _drawings = new();

    /// <summary>
    /// Os fixados de agora, cada um com a escolha guardada ou uma nova, vazia, que só entra na
    /// config quando a pessoa mexer nela.
    /// </summary>
    private void LoadDrawnIcons()
    {
        foreach (var d in _drawings) d.PropertyChanged -= OnDrawingChanged;
        _drawings.Clear();

        foreach (var p in _config.Pinned)
        {
            var d = _config.DrawnIconChoices.FirstOrDefault(c => string.Equals(c.Key, p.Id, StringComparison.OrdinalIgnoreCase))
                    ?? new DrawnIconChoice { Key = p.Id };
            d.Name = p.Name.Length > 0 ? p.Name : AutoName(p);
            d.PropertyChanged += OnDrawingChanged;
            _drawings.Add(d);
        }
    }

    /// <summary>Desenho e cor mudam por clique: a dock troca na hora, e o "Automático" tira o fixado da lista.</summary>
    private void OnDrawingChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not DrawnIconChoice d ||
            e.PropertyName is not (nameof(DrawnIconChoice.Glyph) or nameof(DrawnIconChoice.Color))) return;

        var guardada = _config.DrawnIconChoices.Contains(d);
        if (d.IsEmpty && guardada) _config.DrawnIconChoices.Remove(d);
        else if (!d.IsEmpty && !guardada) _config.DrawnIconChoices.Add(d);

        _config.Save();
        _config.NotifyDrawnIconChoicesChanged();
    }

    // ── nomes dos fixados ────────────────────────────────────

    /// <summary>O nome que a dock dá sozinha a um fixado, quando ninguém deu outro.</summary>
    private static string AutoName(PinnedApp p) =>
        p.Label.Length > 0 ? p.Label : System.IO.Path.GetFileNameWithoutExtension(p.Path);

    /// <summary>
    /// Uma linha da lista "Nome de cada fixado", no molde do <see cref="BluetoothNameRow"/>: gravado
    /// a cada tecla, e apagar o texto volta ao nome automático. O fixado é achado pelo id a cada
    /// tecla, e não guardado: a dock refaz a lista <see cref="DockConfig.Pinned"/> a cada arraste.
    /// </summary>
    private sealed class PinnedNameRow(DockConfig config, PinnedApp pin) : System.ComponentModel.INotifyPropertyChanged
    {
        public string Id { get; } = pin.Id;

        /// <summary>O nome automático, por onde a pessoa acha o fixado (com o ícone ao lado).</summary>
        public string Auto { get; } = AutoName(pin);

        public System.Windows.Media.ImageSource? Icon { get; } = IconService.ForApp(pin.Id, pin.Path);

        private string _name = pin.Name;
        public string Name
        {
            get => _name;
            set
            {
                if (_name == value) return;
                _name = value;

                if (config.Pinned.FirstOrDefault(p => string.Equals(p.Id, Id, StringComparison.OrdinalIgnoreCase)) is { } atual)
                {
                    atual.Name = value.Trim();
                    config.Save();
                    config.NotifyPinnedChanged();
                }
                PropertyChanged?.Invoke(this, new(nameof(Name)));
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// Um campo por fixado, na ordem da dock. Só refaz quando os fixados mudaram: a janela chama
    /// isto a cada vez que volta à frente, e refazer à toa tiraria o foco de quem está digitando.
    /// </summary>
    private void LoadPinnedNames()
    {
        if (PinnedNamesList.ItemsSource is List<PinnedNameRow> atuais &&
            atuais.Select(r => r.Id).SequenceEqual(_config.Pinned.Select(p => p.Id))) return;

        PinnedNamesList.ItemsSource = _config.Pinned.Select(p => new PinnedNameRow(_config, p)).ToList();
    }

    // ── origens de notificação ───────────────────────────────

    /// <summary>Espelha <see cref="DockConfig.NotificationSources"/> para a tela.</summary>
    private readonly ObservableCollection<NotificationSource> _sources = new();

    /// <summary>Desenho, cor e as caixas mudam por clique: a barra fica sabendo na hora, como nas ferramentas.</summary>
    private void TrackSource(NotificationSource s)
    {
        s.PropertyChanged += OnSourceLookChanged;
        _sources.Add(s);
    }

    private void OnSourceLookChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(NotificationSource.Glyph) or nameof(NotificationSource.Color)
                              or nameof(NotificationSource.Show) or nameof(NotificationSource.Popup))) return;
        _config.Save();
        _config.NotifyNotificationSourcesChanged();
    }

    private void OnNotificationSourceRemove(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not NotificationSource s) return;

        s.PropertyChanged -= OnSourceLookChanged;
        _sources.Remove(s);
        _config.NotificationSources.Remove(s);
        _config.Save();
        _config.NotifyNotificationSourcesChanged();
    }

    // ── ferramentas ──────────────────────────────────────────

    /// <summary>Espelha <see cref="DockConfig.Tools"/> para a tela, como a lista de exceções do mosaico.</summary>
    private readonly ObservableCollection<ToolCommand> _tools = new();

    /// <summary>
    /// Devolve a lista da tela para a config e avisa a barra. Os campos escrevem direto no
    /// <see cref="ToolCommand"/> enquanto se digita; o cartão da barra só é refeito quando o
    /// campo perde o foco, e não a cada letra — cada refazer procura o ícone no disco.
    /// </summary>
    private void SaveTools()
    {
        _config.Tools = _tools.ToList();
        _config.NotifyToolsChanged();
    }

    private void OnToolEdited(object sender, RoutedEventArgs e) => SaveTools();

    /// <summary>
    /// Põe o comando na lista da tela. Desenho e cor mudam por clique no seletor, sem campo que
    /// perca o foco depois, então esses dois avisam a barra na hora.
    /// </summary>
    private void Track(ToolCommand t)
    {
        t.PropertyChanged += OnToolLookChanged;
        _tools.Add(t);
    }

    private void OnToolLookChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ToolCommand.Glyph) or nameof(ToolCommand.Color) or nameof(ToolCommand.Background)) SaveTools();
    }

    /// <summary>
    /// O "…" da linha: escolher o programa no disco em vez de digitar o caminho — foi um nome
    /// digitado errado (revo.exe no lugar de RevoUPort.exe) que motivou o botão. Caminho com
    /// espaço vai entre aspas, senão o primeiro pedaço viraria o programa e o resto argumento.
    /// Linha sem nome ganha a descrição do executável.
    /// </summary>
    private void OnToolBrowse(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ToolCommand t) return;

        var (atual, _) = AppCatalog.Split(Environment.ExpandEnvironmentVariables(t.Command.Trim()));
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Programa da ferramenta",
            Filter = "Programas, consoles e scripts|*.exe;*.msc;*.cpl;*.bat;*.cmd;*.ps1;*.lnk|Todos os arquivos|*.*"
        };
        try
        {
            var pasta = System.IO.Path.GetDirectoryName(atual);
            if (!string.IsNullOrEmpty(pasta) && System.IO.Directory.Exists(pasta)) dlg.InitialDirectory = pasta;
        }
        catch { /* comando que não é caminho */ }

        if (dlg.ShowDialog(this) != true) return;

        t.Command = dlg.FileName.Contains(' ') ? $"\"{dlg.FileName}\"" : dlg.FileName;
        if (string.IsNullOrWhiteSpace(t.Name))
        {
            string? descricao = null;
            try { descricao = System.Diagnostics.FileVersionInfo.GetVersionInfo(dlg.FileName).FileDescription; }
            catch { }
            t.Name = string.IsNullOrWhiteSpace(descricao)
                ? System.IO.Path.GetFileNameWithoutExtension(dlg.FileName)
                : descricao.Trim();
        }
        SaveTools();
    }

    private void OnToolAdd(object sender, RoutedEventArgs e)
    {
        Track(new ToolCommand());
        SaveTools();
    }

    private void OnToolRemove(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ToolCommand t) return;
        t.PropertyChanged -= OnToolLookChanged;
        _tools.Remove(t);
        SaveTools();
    }

    private void OnToolUp(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ToolCommand t) return;
        var i = _tools.IndexOf(t);
        if (i <= 0) return;
        _tools.Move(i, i - 1);
        SaveTools();
    }

    private void OnToolsDefaults(object sender, RoutedEventArgs e)
    {
        foreach (var velho in _tools) velho.PropertyChanged -= OnToolLookChanged;
        _tools.Clear();
        foreach (var t in DockConfig.DefaultTools()) Track(t);
        SaveTools();
    }

    // ── locais ───────────────────────────────────────────────

    /// <summary>Espelha <see cref="DockConfig.Places"/> para a tela — o mesmo caminho das ferramentas.</summary>
    private readonly ObservableCollection<PlaceEntry> _places = new();

    private void SavePlaces()
    {
        _config.Places = _places.ToList();
        _config.NotifyPlacesChanged();
    }

    private void OnPlaceEdited(object sender, RoutedEventArgs e) => SavePlaces();

    private void TrackPlace(PlaceEntry p)
    {
        p.PropertyChanged += OnPlaceLookChanged;
        _places.Add(p);
    }

    private void OnPlaceLookChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlaceEntry.Glyph) or nameof(PlaceEntry.Color)) SavePlaces();
    }

    /// <summary>O "…" da linha: escolher a pasta em vez de digitar. Linha sem nome ganha o da pasta.</summary>
    private void OnPlaceBrowse(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PlaceEntry p) return;

        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Pasta do local" };
        try
        {
            var atual = Environment.ExpandEnvironmentVariables(p.Path.Trim().Trim('"'));
            if (atual.Length > 0 && System.IO.Directory.Exists(atual)) dlg.InitialDirectory = atual;
        }
        catch { /* caminho torto */ }

        if (dlg.ShowDialog(this) != true) return;

        p.Path = dlg.FolderName;
        if (string.IsNullOrWhiteSpace(p.Name))
        {
            var nome = System.IO.Path.GetFileName(dlg.FolderName.TrimEnd('\\'));
            p.Name = string.IsNullOrEmpty(nome) ? dlg.FolderName : nome;   // a raiz de um disco não tem nome
        }
        SavePlaces();
    }

    private void OnPlaceAdd(object sender, RoutedEventArgs e)
    {
        TrackPlace(new PlaceEntry());
        SavePlaces();
    }

    private void OnPlaceRemove(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PlaceEntry p) return;
        p.PropertyChanged -= OnPlaceLookChanged;
        _places.Remove(p);
        SavePlaces();
    }

    private void OnPlaceUp(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PlaceEntry p) return;
        var i = _places.IndexOf(p);
        if (i <= 0) return;
        _places.Move(i, i - 1);
        SavePlaces();
    }

    private void OnPlacesDefaults(object sender, RoutedEventArgs e)
    {
        foreach (var velho in _places) velho.PropertyChanged -= OnPlaceLookChanged;
        _places.Clear();
        foreach (var p in PlacesService.Defaults()) TrackPlace(p);
        SavePlaces();
    }

    /// <summary>
    /// Rola até uma seção — as que os lápis dos cartões da barra e o Renomear da dock abrem. Com
    /// <paramref name="item"/>, põe o foco no campo daquele item: o lápis de um aparelho bluetooth
    /// chega com o campo dele pronto para digitar.
    /// </summary>
    internal void ShowSection(string section, string? item = null)
    {
        // a lista dos aparelhos é relida: a janela pode estar aberta desde antes de o aparelho
        // ser pareado, e aí o lápis dele chegaria a um cartão sem a linha dele
        if (section == "bluetooth") LoadBluetoothNames();
        if (section == "fixados") LoadPinnedNames();

        FrameworkElement? cartao = section switch
        {
            "ferramentas" => ToolsCard,
            "locais" => PlacesCard,
            "bluetooth" => BluetoothNamesCard,
            "fixados" => PinnedNamesCard,
            _ => null
        };
        if (cartao is null) return;

        // a página primeiro: com ela escondida o cartão não tem onde aparecer
        SelectPage(section == "fixados" ? PageDock : PageItems);

        // depois do layout: na janela recém-criada o cartão ainda não tem posição para rolar até ela
        Dispatcher.BeginInvoke(() =>
        {
            cartao.BringIntoView();
            if (item is not null && FieldOf(cartao, item) is { } campo)
            {
                campo.Focus();
                campo.SelectAll();
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>O campo de texto de um item dentro de um cartão, achado pelo <c>Tag</c> dele.</summary>
    private static System.Windows.Controls.TextBox? FieldOf(DependencyObject raiz, string item)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = System.Windows.Media.VisualTreeHelper.GetChild(raiz, i);
            if (filho is System.Windows.Controls.TextBox { Tag: string tag } campo && tag == item) return campo;
            if (FieldOf(filho, item) is { } achado) return achado;
        }
        return null;
    }

    // ── navegação ────────────────────────────────────────────

    /// <summary>Um item da coluna da esquerda foi escolhido: mostra a página dele, do topo.</summary>
    private void OnNav(object sender, RoutedEventArgs e)
    {
        // o primeiro item nasce marcado, e o Checked dele chega antes de as páginas existirem
        if (sender is not FrameworkElement { Tag: string nome } || PageDock is null) return;
        ShowPage(nome);
    }

    private void ShowPage(string nome)
    {
        if (nome == PageNotes.Name) LoadNotes();
        if (nome == PageWallpaper.Name) LoadWallpapers();   // a pasta pode ter ganhado arquivos

        foreach (var pagina in new[] { PageDock, PageBar, PageItems, PageTiling, PageWallpaper, PageGeneral, PageNotes })
            pagina.Visibility = pagina.Name == nome ? Visibility.Visible : Visibility.Collapsed;
        Scroller.ScrollToTop();
    }

    /// <summary>
    /// Monta as notas da versão na primeira vez que a página é aberta: são dezenas de cartões que
    /// quase ninguém olha a cada visita às Configurações, e não precisam pesar na abertura dela.
    /// </summary>
    private void LoadNotes()
    {
        if (NotesList.ItemsSource is not null) return;

        var notas = ReleaseNotes.All;
        NotesList.ItemsSource = notas;
        NotesCurrent.Text = notas.Count == 0
            ? "O histórico não veio junto com este executável."
            : $"Você está na {SelfUpdateService.CurrentVersion}. Da mais nova para a mais antiga.";
    }

    /// <summary>Escolhe a página por código, marcando também o item dela na coluna.</summary>
    private void SelectPage(FrameworkElement pagina)
    {
        foreach (var item in Nav.Children.OfType<System.Windows.Controls.RadioButton>())
            if (item.Tag as string == pagina.Name) item.IsChecked = true;
        ShowPage(pagina.Name);
    }

    // ── atalhos ──────────────────────────────────────────────

    private readonly ObservableCollection<HotkeyRow> _hotkeys = new();

    /// <summary>A troca feita por código na outra linha não pode disparar uma troca de volta.</summary>
    private bool _swappingHotkeys;

    private void LoadHotkeys()
    {
        _hotkeys.Clear();
        foreach (var info in HotkeyCatalog.All)
        {
            var row = new HotkeyRow(info, HotkeyCatalog.Of(_config.Hotkeys, info.Action));
            row.Changed += OnHotkeyRowChanged;
            _hotkeys.Add(row);
        }

        OnHotkeyStatesChanged();
    }

    /// <summary>
    /// Uma linha mudou de combinação. Se outra ação já usava a nova, as duas trocam de lugar — a
    /// outra fica com a que esta tinha — em vez de o painel aceitar duas ações na mesma tecla, em
    /// que só uma responderia. Salvar avisa a dock, que registra de novo na mesma hora e devolve o
    /// resultado de cada linha pelo <see cref="HotkeyCatalog.StatesChanged"/>.
    /// </summary>
    private void OnHotkeyRowChanged(HotkeyRow row, string anterior)
    {
        if (_swappingHotkeys) return;

        var combo = row.Combo;
        if (combo.Length > 0 && _hotkeys.FirstOrDefault(r => r != row && r.Combo == combo) is { } outra)
        {
            _swappingHotkeys = true;
            try { outra.SetCombo(anterior); }
            finally { _swappingHotkeys = false; }

            _config.Hotkeys[outra.Info.Action.ToString()] = outra.Combo;
        }

        _config.Hotkeys[row.Info.Action.ToString()] = combo;
        _config.NotifyHotkeysChanged();
        _config.Save();
    }

    private void OnResetHotkeys(object sender, RoutedEventArgs e)
    {
        _config.Hotkeys.Clear();
        _config.NotifyHotkeysChanged();
        _config.Save();
        LoadHotkeys();
    }

    private void OnHotkeyStatesChanged()
    {
        foreach (var row in _hotkeys) row.State = HotkeyCatalog.StateOf(row.Info.Action);
    }

    /// <summary>
    /// Uma linha do card de atalhos: a ação, a combinação escolhida em duas listas (modificador e
    /// letra, ou só o modificador nas de setas) e o que o Windows respondeu ao registrar.
    /// </summary>
    private sealed class HotkeyRow : System.ComponentModel.INotifyPropertyChanged
    {
        private const string Desligado = "Desligado";

        public HotkeyInfo Info { get; }
        public string Title => Info.Title;
        public string Caption => Info.Caption;
        public bool Arrows => Info.Arrows;
        public bool HasKey => !Info.Arrows;
        public IReadOnlyList<string> Modifiers { get; }
        public IReadOnlyList<string> Letters => HotkeyCatalog.Letters;

        private string _modifier;
        public string Modifier
        {
            get => _modifier;
            set
            {
                // o WPF manda null quando a lista é refeita: não é uma escolha
                if (value is null || value == _modifier) return;
                var antes = Combo;
                _modifier = value;
                OnChanged();
                OnChanged(nameof(KeyEnabled));
                Changed?.Invoke(this, antes);
            }
        }

        private string _letter;
        public string Letter
        {
            get => _letter;
            set
            {
                if (value is null || value == _letter) return;
                var antes = Combo;
                _letter = value;
                OnChanged();
                Changed?.Invoke(this, antes);
            }
        }

        public bool KeyEnabled => _modifier != Desligado;

        /// <summary>A combinação no formato do config: "Alt+Shift", "Alt+C" ou vazio.</summary>
        public string Combo =>
            _modifier == Desligado ? string.Empty
            : Arrows ? FromDisplay(_modifier)
            : $"{FromDisplay(_modifier)}+{_letter}";

        /// <summary>Mudou pela mão da pessoa (ou pela troca com outra linha); leva a combinação de
        /// antes, que é a que a outra linha recebe numa troca.</summary>
        public event Action<HotkeyRow, string>? Changed;

        public HotkeyRow(HotkeyInfo info, string combo)
        {
            Info = info;
            var oferecidos = info.Arrows ? HotkeyCatalog.ArrowModifiers : HotkeyCatalog.KeyModifiers;
            Modifiers = new[] { Desligado }.Concat(oferecidos.Select(ToDisplay)).ToList();
            (_modifier, _letter) = Split(combo, info);
        }

        public void SetCombo(string combo)
        {
            var antes = Combo;
            (_modifier, _letter) = Split(combo, Info);
            OnChanged(nameof(Modifier));
            OnChanged(nameof(Letter));
            OnChanged(nameof(KeyEnabled));
            Changed?.Invoke(this, antes);
        }

        /// <summary>Desligada, a ação guarda a letra do padrão na lista: religar volta nela, em vez
        /// de numa letra vazia que não registraria nada.</summary>
        private static (string Modifier, string Letter) Split(string combo, HotkeyInfo info)
        {
            var letraPadrao = info.Arrows ? string.Empty : info.Default[(info.Default.LastIndexOf('+') + 1)..];
            if (combo.Length == 0) return (Desligado, letraPadrao);
            if (info.Arrows) return (ToDisplay(combo), string.Empty);

            var corte = combo.LastIndexOf('+');
            return (ToDisplay(combo[..corte]), combo[(corte + 1)..]);
        }

        private HotkeyState _state;
        public HotkeyState State
        {
            set
            {
                _state = value;
                OnChanged(nameof(StatusText));
                OnChanged(nameof(StatusBrush));
            }
        }

        public string StatusText => _state switch
        {
            HotkeyState.Active => "● ativo",
            HotkeyState.InUse => "▲ em uso por outro programa — escolha outra combinação",
            HotkeyState.Duplicate => "▲ repete a combinação de outra ação",
            HotkeyState.TilingOff => "com o mosaico desligado, fica sem efeito",
            HotkeyState.TopBarOff => "com a barra superior desligada, fica sem efeito",
            _ => "desligado"
        };

        public System.Windows.Media.Brush StatusBrush => _state switch
        {
            HotkeyState.Active => (System.Windows.Media.Brush)Application.Current.Resources["FluentAccent"],
            HotkeyState.InUse or HotkeyState.Duplicate => Warning,
            _ => (System.Windows.Media.Brush)Application.Current.Resources["FluentTextDim"]
        };

        /// <summary>O amarelo de aviso do próprio Windows 11.</summary>
        private static readonly System.Windows.Media.Brush Warning = Frozen();

        private static System.Windows.Media.Brush Frozen()
        {
            var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFC, 0xE1, 0x00));
            brush.Freeze();
            return brush;
        }

        private static string ToDisplay(string combo) => combo.Replace("+", " + ");
        private static string FromDisplay(string text) => text.Replace(" + ", "+");

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        private void OnChanged([System.Runtime.CompilerServices.CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
    }

    // ── tamanho das janelas flutuantes ───────────────────────

    /// <summary>
    /// Uma linha da lista: a chave do app no config, e na tela o nome, o ícone e o tamanho já
    /// formatado. A chave é AUMID ou executável e não aparece — era o "Chrome.UserData.Profile1".
    /// </summary>
    private sealed record FloatingSizeRow(string Key, string Name, System.Windows.Media.Imaging.BitmapSource? Icon,
                                          string Size);

    /// <summary>
    /// Mostra o que o mosaico guardou sozinho, e é a única forma de desfazer sem editar o
    /// <c>config.json</c> na mão: redimensionar de novo só troca o tamanho por outro, nunca
    /// devolve o app ao padrão de 60% da tela.
    /// </summary>
    private void LoadFloatingSizes()
    {
        _floatingSizes.Clear();

        var linhas = _config.FloatingSizes
            .Select(p => new FloatingSizeRow(p.Key, AppCatalog.FriendlyName(p.Key), AppCatalog.Icon(p.Key),
                                             $"{p.Value.Width}×{p.Value.Height}"))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase);
        foreach (var linha in linhas) _floatingSizes.Add(linha);

        // a legenda do vazio some assim que existe um item: uma lista vazia sem explicação
        // parece defeito, e a mesma explicação sobrando embaixo de dez itens é ruído
        FloatingSizesEmpty.Visibility = _floatingSizes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnRemoveFloatingSize(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not FloatingSizeRow row) return;

        _config.FloatingSizes.Remove(row.Key);
        _config.Save();
        LoadFloatingSizes();
    }

    private void OnClearFloatingSizes(object sender, RoutedEventArgs e)
    {
        if (_config.FloatingSizes.Count == 0) return;

        _config.FloatingSizes.Clear();
        _config.Save();
        LoadFloatingSizes();
    }

    // ── ordem dos itens da barra ─────────────────────────────

    /// <summary>
    /// Uma linha da lista de ordem. A posição recomeça em cada canto, e a primeira de cada um não
    /// ganha a caixa "nova ilha" — ela sempre abre uma.
    ///
    /// O item ligado que não aparece na barra agora (a música parada, o pen-drive que saiu) sai
    /// apagado: é por ele que as setas passam direto (veja <see cref="MovePanelItem"/>), e sem a
    /// marca a linha pareceria pular duas de uma vez. O desligado nem entra na lista.
    /// </summary>
    private sealed record PanelOrderRow(int Position, string Key, string Name, bool StartsIsland, bool OnBar)
    {
        public bool IsFirst => Position == 1;
        public bool IsDivider => Key == PanelWindow.SideDivider;
        public bool IsItem => !IsDivider;
        public double Opacity => OnBar ? 1 : 0.5;
        public string? Hint => OnBar ? null : "Ligado, mas sem nada para mostrar na barra agora — as setas passam direto por ele";

        // Cada linha é ela mesma, e não o valor que carrega. A acessibilidade do WPF guarda uma
        // entrada por linha da lista, e com a igualdade de record a linha nova de cada seta caía
        // na entrada da velha, que já tinha saído da tela: depois de um clique, só as linhas
        // que mudaram continuavam ao alcance do leitor de tela (2 de 19, medido em 23/10/2026).
        public bool Equals(PanelOrderRow? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }

    /// <summary>A caixa "nova ilha" de um item: liga ou desliga a quebra dele, e a barra se refaz na hora.</summary>
    private void OnIslandBreak(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox caixa || caixa.Tag is not string chave) return;

        // Checked/Unchecked, e não Click: o Click não dispara quando a caixa é marcada por
        // automação (leitor de tela, teste). Em troca, eles disparam também quando a lista é
        // montada com a caixa já marcada — por isso só se avisa a barra se a quebra mudou.
        var tinha = _config.PanelIslandBreaks.Contains(chave, StringComparer.OrdinalIgnoreCase);
        var quer = caixa.IsChecked == true;
        if (tinha == quer) return;

        _config.PanelIslandBreaks.RemoveAll(k => string.Equals(k, chave, StringComparison.OrdinalIgnoreCase));
        if (quer) _config.PanelIslandBreaks.Add(chave);
        _config.NotifyPanelIslandBreaksChanged();
    }

    /// <summary>A ordem atual, com a divisória — a mesma conta que a barra faz ao desenhar.</summary>
    private List<string> CurrentPanelOrder() => PanelWindow.FullOrder(_config.PanelOrder);

    /// <summary>Os itens que a lista mostra agora, numa linha só — para saber se ela precisa ser refeita.</summary>
    private string _panelOrderShown = "";

    private string PanelOrderShown() =>
        string.Join(",", CurrentPanelOrder().Where(k => PanelWindow.IsTurnedOn(k, _config)));

    /// <summary>
    /// Ligar ou desligar um item (na página Itens da barra, ou o relógio no centro) põe ou tira a
    /// linha dele na hora. Só refaz quando o conjunto mudou: os controles deslizantes da barra
    /// também avisam, a cada passo do arraste.
    /// </summary>
    private void OnConfigChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName?.StartsWith("Panel", StringComparison.Ordinal) == true && PanelOrderShown() != _panelOrderShown)
            LoadPanelOrder();

        switch (e.PropertyName)
        {
            case nameof(DockConfig.WallpaperFolder):
            case nameof(DockConfig.WallpaperKind):
                LoadWallpapers();
                break;
            case nameof(DockConfig.WallpaperCurrent):
                SelectCurrentWallpaper();
                break;
        }
    }

    // ── papel de parede ──────────────────────────────────────

    private readonly ObservableCollection<WallpaperChoice> _wallpapers = new();
    private bool _loadingWallpapers;

    /// <summary>Os arquivos da pasta que entram, com o atual marcado.</summary>
    private void LoadWallpapers()
    {
        _loadingWallpapers = true;
        try
        {
            _wallpapers.Clear();
            foreach (var f in WallpaperService.Files(_config.WallpaperFolder, _config.WallpaperKind))
                _wallpapers.Add(new WallpaperChoice(System.IO.Path.GetFileName(f), f));
            SelectCurrentWallpaper();
        }
        finally { _loadingWallpapers = false; }
    }

    private void SelectCurrentWallpaper()
    {
        var antes = _loadingWallpapers;
        _loadingWallpapers = true;
        try
        {
            WallpaperList.SelectedItem = _wallpapers.FirstOrDefault(w =>
                string.Equals(w.Path, _config.WallpaperCurrent, StringComparison.OrdinalIgnoreCase));
        }
        finally { _loadingWallpapers = antes; }
    }

    private void OnWallpaperPicked(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loadingWallpapers || WallpaperList.SelectedItem is not WallpaperChoice escolhido) return;
        _config.WallpaperCurrent = escolhido.Path;
    }

    private void OnWallpaperNext(object sender, RoutedEventArgs e) => WallpaperService.Running?.Advance();

    private void OnWallpaperBrowse(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Pasta dos papéis de parede" };
        try { if (System.IO.Directory.Exists(_config.WallpaperFolder)) dlg.InitialDirectory = _config.WallpaperFolder; }
        catch { /* caminho torto */ }

        if (dlg.ShowDialog(this) != true) return;
        _config.WallpaperFolder = dlg.FolderName;
        _config.Save();
    }

    private void OnWallpaperStatus() =>
        Dispatcher.BeginInvoke(() => WallpaperStatus.Text = WallpaperService.Status);

    private void LoadPanelOrder()
    {
        var nomes = PanelWindow.PanelItems.ToDictionary(i => i.Key, i => i.Name);
        _panelOrderShown = PanelOrderShown();

        var linhas = new List<PanelOrderRow>();
        var posicao = 0;
        foreach (var k in CurrentPanelOrder())
        {
            if (!PanelWindow.IsTurnedOn(k, _config)) continue;

            // a divisória recomeça a contagem: a posição é dentro do canto
            posicao = k == PanelWindow.SideDivider ? 0 : posicao + 1;
            linhas.Add(new PanelOrderRow(posicao, k, nomes.TryGetValue(k, out var n) ? n : k,
                                         _config.PanelIslandBreaks.Contains(k, StringComparer.OrdinalIgnoreCase),
                                         k == PanelWindow.SideDivider || _onBar(k)));
        }

        PanelOrderList.ItemsSource = linhas;
    }

    /// <summary>Uma conta do Claude Code na lista de escolha do cartão de cota.</summary>
    private sealed class AiAccountRow
    {
        public required string Id { get; init; }
        public required string Titulo { get; init; }
        public required string Detalhe { get; init; }
        public bool Marcada { get; set; }

        /// <summary>É a conta padrão, a do número da barra?</summary>
        public bool Padrao { get; init; }

        // estrela cheia e estrela vazada da Segoe
        public string PadraoGlifo => Padrao ? "" : "";
        public string PadraoDica => Padrao
            ? "É a conta padrão — clique para a barra voltar a olhar todas"
            : "Tornar esta a conta padrão: o número da barra passa a ser só dela";
    }

    /// <summary>
    /// Lista as contas do Claude Code encontradas, com o que está marcado hoje.
    ///
    /// **Com uma conta só o cartão inteiro some.** Não há escolha a fazer, e um cartão com um
    /// único interruptor que não muda nada só atrapalha quem está procurando outra coisa. Ele
    /// volta sozinho no dia em que uma segunda conta existir.
    ///
    /// Lista vazia na configuração quer dizer **todas**, então todas nascem marcadas: é o que
    /// a pessoa vê no cartão, e a tela tem de dizer a verdade sobre isso.
    /// </summary>
    private void LoadAiAccounts()
    {
        var contas = AiUsageService.Profiles();
        if (contas.Count < 2) return;

        var escolhidas = _config.AiUsageAccounts;

        AiAccountsCard.Visibility = Visibility.Visible;
        AiAccountList.ItemsSource = contas.Select(c => new AiAccountRow
        {
            Id = c.Id,
            Titulo = c.Titulo,

            // a pasta vai junto porque é o que separa as contas de verdade — dois logins
            // podem ter o mesmo nome, e a pasta é o que a configuração guarda
            Detalhe = string.IsNullOrWhiteSpace(c.Email) ? c.Id : $"{c.Email}  ·  {c.Id}",
            Marcada = escolhidas.Count == 0 || escolhidas.Contains(c.Id, StringComparer.OrdinalIgnoreCase),
            Padrao = c.Id.Equals(_config.AiUsageDefault, StringComparison.OrdinalIgnoreCase)
        }).ToList();
    }

    /// <summary>
    /// A estrela de uma conta: torna-a a padrão, ou desfaz a escolha se ela já era.
    ///
    /// A conta escolhida passa a estar marcada para o cartão também, se não estava — uma
    /// padrão que o cartão não mostra não teria número para dar à barra. E a lista é remontada
    /// inteira: as linhas não avisam mudança, e são duas ou três.
    /// </summary>
    private void OnAiAccountDefault(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string id) return;

        var era = id.Equals(_config.AiUsageDefault, StringComparison.OrdinalIgnoreCase);
        _config.AiUsageDefault = era ? string.Empty : id;

        var escolhidas = _config.AiUsageAccounts;
        if (!era && escolhidas.Count > 0 && !escolhidas.Contains(id, StringComparer.OrdinalIgnoreCase))
        {
            escolhidas.Add(id);
            _config.NotifyAiUsageAccountsChanged();
        }

        _config.Save();
        LoadAiAccounts();
    }

    /// <summary>
    /// Marcar ou desmarcar uma conta.
    ///
    /// Grava **todas as marcadas**, e não a que mudou: a configuração é a lista inteira. E
    /// quando todas estão marcadas, grava a lista vazia — que é como se diz "todas", e é o
    /// que faz uma conta nova aparecer no cartão sozinha em vez de nascer de fora.
    /// </summary>
    private void OnAiAccountToggled(object sender, RoutedEventArgs e)
    {
        if (AiAccountList.ItemsSource is not IEnumerable<AiAccountRow> linhas) return;

        var todas = linhas.ToList();
        var marcadas = todas.Where(l => l.Marcada).Select(l => l.Id).ToList();

        _config.AiUsageAccounts = marcadas.Count == todas.Count ? new List<string>() : marcadas;
        _config.NotifyAiUsageAccountsChanged();
    }

    private void OnPanelItemUp(object sender, RoutedEventArgs e) => MovePanelItem(sender, -1);
    private void OnPanelItemDown(object sender, RoutedEventArgs e) => MovePanelItem(sender, +1);

    /// <summary>
    /// Passa o item para o outro lado do vizinho e grava a lista inteira.
    ///
    /// <para><b>O vizinho é o primeiro que a barra mostra</b>, e os que não aparecem agora ficam
    /// para trás (veja <see cref="PanelWindow.IsOnBar"/>). Trocar com um item invisível era
    /// uma seta que gravava e não mudava nada na barra — e foi o que fez a ordem parecer
    /// quebrada quando o teclado chegou: ele nasceu colado no relógio, que estava no centro.
    /// Contam também a divisória (passar por ela é mudar de canto) e, em ilhas, o item
    /// escondido que abre uma ilha, porque passar por ele é mudar de ilha.</para>
    ///
    /// <para>O item é tirado e posto do outro lado do vizinho, e não trocado com ele: assim
    /// quem foi pulado fica onde estava em relação a todos os outros.</para>
    ///
    /// Grava tudo, e não só a diferença, porque a lista guardada passa a ser a ordem completa
    /// — inclusive dos itens que ainda estavam implícitos. Sem isso, mover um item deixaria
    /// os outros à mercê da ordem do XAML e o resultado mudaria a cada versão.
    /// </summary>
    private void MovePanelItem(object sender, int passo)
    {
        if ((sender as FrameworkElement)?.Tag is not string key) return;

        var ordem = CurrentPanelOrder();
        var de = ordem.FindIndex(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (de < 0) return;

        bool Vizinho(string k) =>
            k == PanelWindow.SideDivider || _onBar(k) ||
            (_config.PanelIslands && _config.PanelIslandBreaks.Contains(k, StringComparer.OrdinalIgnoreCase));

        var para = de + passo;
        while (para >= 0 && para < ordem.Count && !Vizinho(ordem[para])) para += passo;

        // só invisíveis até a ponta: não há para onde ir que a barra mostre
        if (para < 0 || para >= ordem.Count) return;

        // para a direita, tirar o item puxa o vizinho uma casa para trás, e o mesmo índice
        // cai logo depois dele
        var item = ordem[de];
        ordem.RemoveAt(de);
        ordem.Insert(para, item);

        _config.PanelOrder = ordem;
        _config.Save();
        _config.NotifyPanelOrderChanged();

        LoadPanelOrder();
    }

    private void OnResetPanelOrder(object sender, RoutedEventArgs e)
    {
        _config.PanelOrder = new List<string>();
        _config.Save();
        _config.NotifyPanelOrderChanged();

        LoadPanelOrder();
    }

    // ── programas na barra de mídia ──────────────────────────

    /// <summary>
    /// Uma linha da lista: um programa de mídia e se ele pode ocupar a barra.
    ///
    /// Marcar grava na hora e a barra reavalia qual sessão seguir — sem botão de confirmar,
    /// como o resto do painel.
    /// </summary>
    private sealed class MediaAppRow(DockConfig config, string appId)
    {
        public string AppId { get; } = appId;
        public string Name { get; } = AppCatalog.FriendlyName(appId);

        /// <summary>O ícone da dock para o programa — o do perfil, no Chrome; o id só serve para achá-lo.</summary>
        public System.Windows.Media.Imaging.BitmapSource? Icon { get; } = AppCatalog.Icon(appId);

        /// <summary>Sem ícone (programa Win32 que se anuncia só pelo executável), uma nota no lugar.</summary>
        public string Glyph => Icon is null ? "\uE8D6" : string.Empty;

        public bool Allowed
        {
            get => config.MediaApps.Contains(AppId, StringComparer.OrdinalIgnoreCase);
            set
            {
                config.MediaApps.RemoveAll(a => a.Equals(AppId, StringComparison.OrdinalIgnoreCase));
                if (value) config.MediaApps.Add(AppId);

                config.Save();
                config.NotifyMediaAppsChanged();
            }
        }
    }

    /// <summary>
    /// Monta a lista com os programas de mídia vistos nesta sessão, mais os que já estavam
    /// marcados — senão um programa fechado sumiria da lista sem jeito de desmarcá-lo.
    ///
    /// Perfil do Chrome só entra se for um dos da pessoa: o apagado sai, e o que ninguém ajeitou
    /// (sem conta e com o "Seu Chrome" do próprio Chrome) também — a lista mostrava três Chromes
    /// para quem tem dois perfis. Marcado, fica, pelo mesmo motivo de cima.
    /// </summary>
    private void LoadMediaApps()
    {
        var apps = MediaService.KnownApps
            .Where(a => !ChromeProfiles.IsProfileAumid(a) || ChromeProfiles.ByAumid(a) is { Personalized: true })
            .Concat(_config.MediaApps)
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(AppCatalog.FriendlyName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        MediaAppsList.ItemsSource = apps.Select(a => new MediaAppRow(_config, a)).ToList();
        MediaAppsEmpty.Visibility = apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── apelidos dos ícones sem nome ─────────────────────────

    /// <summary>
    /// Uma linha da lista "Ícones sem nome": o desenho, os candidatos e o apelido.
    ///
    /// O apelido é gravado a cada tecla — não há botão de confirmar, e a barra reflete a
    /// mudança na leitura seguinte. Guardar por assinatura do desenho é o que permite
    /// reconhecer o mesmo ícone depois; veja <see cref="DockConfig.TrayNames"/>.
    /// </summary>
    private sealed class TrayNameRow(DockConfig config, TrayIcon icon, string suggestion)
        : System.ComponentModel.INotifyPropertyChanged
    {
        public string Signature { get; } = icon.Signature;
        public System.Windows.Media.Imaging.BitmapSource? Image { get; } = icon.Image;
        public string Suggestion { get; } = suggestion;

        private string _alias = config.TrayNames.TryGetValue(icon.Signature, out var a) ? a : string.Empty;
        public string Alias
        {
            get => _alias;
            set
            {
                if (_alias == value) return;
                _alias = value;

                if (string.IsNullOrWhiteSpace(value)) config.TrayNames.Remove(Signature);
                else config.TrayNames[Signature] = value.Trim();

                config.Save();
                PropertyChanged?.Invoke(this, new(nameof(Alias)));
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// Monta a lista de ícones que precisam de apelido: os que a automação não nomeou, mais
    /// os que já foram batizados (senão não haveria como reeditar o texto).
    ///
    /// Usa a bandeja em cache, e não uma leitura nova: ler de verdade levanta meio shell e
    /// passa de meio segundo. Se a bandeja ainda não foi lida nesta sessão, o cartão
    /// simplesmente não aparece.
    /// </summary>
    private void LoadTrayNames()
    {
        var icons = TrayService.Cached
            .Where(i => !string.IsNullOrEmpty(i.Signature))
            .Where(i => i.Name.StartsWith("Ícone da bandeja") || _config.TrayNames.ContainsKey(i.Signature))
            .ToList();

        if (icons.Count == 0) return;

        var suggestion = Candidates(TrayService.Cached);
        TrayNamesList.ItemsSource = icons.Select(i => new TrayNameRow(_config, i, suggestion)).ToList();
        TrayNamesCard.Visibility = Visibility.Visible;
    }

    // ── apelidos dos aparelhos bluetooth ─────────────────────

    /// <summary>
    /// Uma linha da lista "Nomes dos aparelhos Bluetooth": o nome do Windows e o apelido.
    ///
    /// O mesmo molde do <see cref="TrayNameRow"/>: gravado a cada tecla, sem botão de confirmar, e
    /// apagar o texto volta ao nome do Windows. A barra mostra o apelido na leitura seguinte — o
    /// cartão ao abrir, a dica em até cinco segundos. Veja <see cref="DockConfig.BluetoothNames"/>.
    /// </summary>
    private sealed class BluetoothNameRow(DockConfig config, string name)
        : System.ComponentModel.INotifyPropertyChanged
    {
        /// <summary>O nome do Windows, que é a chave.</summary>
        public string Name { get; } = name;

        private string _alias = config.BluetoothNames.TryGetValue(name, out var a) ? a : string.Empty;
        public string Alias
        {
            get => _alias;
            set
            {
                if (_alias == value) return;
                _alias = value;

                if (string.IsNullOrWhiteSpace(value)) config.BluetoothNames.Remove(Name);
                else config.BluetoothNames[Name] = value.Trim();

                config.Save();
                PropertyChanged?.Invoke(this, new(nameof(Alias)));
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// Monta a lista dos aparelhos que podem ganhar apelido: todos os pareados, inclusive os
    /// escondidos do cartão — a dica da barra ainda os cita. Um nome só uma vez: dois aparelhos com o
    /// mesmo nome no Windows dividem a chave, e duas linhas iguais brigariam pelo mesmo apelido.
    ///
    /// A leitura é a mesma do cartão da barra (a lista de dispositivos, uns 3 ms), e funciona com o
    /// rádio desligado. Sem nenhum aparelho pareado, o cartão não aparece.
    /// </summary>
    private void LoadBluetoothNames()
    {
        var nomes = BluetoothService.Devices()
            .Select(d => d.Name)
            .Distinct()
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        BluetoothNamesList.ItemsSource = nomes.Select(n => new BluetoothNameRow(_config, n)).ToList();
        BluetoothNamesCard.Visibility = nomes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Um palpite de quem pode ser o ícone anônimo: programas rodando agora que têm registro
    /// de ícone de bandeja e cujo nome não aparece na lista já lida.
    ///
    /// Não identifica sozinho — testado, sobram uns três candidatos —, mas encurta muito a
    /// escolha: em vez de adivinhar, a pessoa reconhece o nome do próprio programa. O
    /// processo do botão não serve para isso: todos os ícones do painel pertencem ao
    /// explorer, medido.
    /// </summary>
    private static string Candidates(IReadOnlyList<TrayIcon> icons)
    {
        try
        {
            var vivos = System.Diagnostics.Process.GetProcesses()
                .Select(p => { try { return p.MainModule?.FileName; } catch { return null; } })
                .Where(f => !string.IsNullOrEmpty(f))
                .Select(f => System.IO.Path.GetFileName(f)!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            using var key = Microsoft.Win32.Registry.CurrentUser
                .OpenSubKey(@"Control Panel\NotifyIconSettings");
            if (key is null) return string.Empty;

            var nomes = icons.Select(i => i.Name).ToList();
            var achados = new List<string>();

            foreach (var sub in key.GetSubKeyNames())
            {
                using var item = key.OpenSubKey(sub);
                if (item?.GetValue("ExecutablePath") is not string path) continue;

                var exe = System.IO.Path.GetFileName(path);
                if (!vivos.Contains(exe) || achados.Contains(exe, StringComparer.OrdinalIgnoreCase)) continue;

                // já identificado na lista pela dica de mouse: não é candidato
                var dica = item.GetValue("InitialTooltip") as string;
                if (!string.IsNullOrWhiteSpace(dica) &&
                    nomes.Any(n => n.Contains(dica!, StringComparison.OrdinalIgnoreCase) ||
                                   dica!.Contains(n, StringComparison.OrdinalIgnoreCase))) continue;

                achados.Add(exe);
            }

            return achados.Count == 0 ? string.Empty : "talvez: " + string.Join(", ", achados);
        }
        catch { return string.Empty; }
    }

    /// <summary>A pasta do backup, ou Documentos enquanto nenhuma foi escolhida.</summary>
    private string BackupFolder()
    {
        var pasta = Environment.ExpandEnvironmentVariables(_config.BackupFolder.Trim().Trim('"'));
        return pasta.Length > 0
            ? pasta
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    private void ShowBackupStatus(string texto)
    {
        BackupStatus.Text = texto;
        BackupStatus.Visibility = Visibility.Visible;
    }

    private void OnBackupBrowse(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Pasta do backup" };
        try { if (System.IO.Directory.Exists(BackupFolder())) dlg.InitialDirectory = BackupFolder(); }
        catch { /* caminho torto */ }

        if (dlg.ShowDialog(this) != true) return;
        _config.BackupFolder = dlg.FolderName;
        _config.Save();
    }

    /// <summary>
    /// Pergunta ao GitHub agora, sem esperar a consulta do dia. A resposta vale como a consulta
    /// diária — fica gravada e recomeça a contagem —, e o presente da barra aparece já.
    /// </summary>
    private async void OnSelfUpdateCheck(object sender, RoutedEventArgs e)
    {
        SelfUpdateCheck.IsEnabled = false;
        SelfUpdateStatus.Text = "Consultando o GitHub…";
        SelfUpdateStatus.Visibility = Visibility.Visible;
        try
        {
            var release = await SelfUpdateService.LatestAsync();
            if (release is null)
            {
                SelfUpdateStatus.Text = "O GitHub não respondeu; tente de novo em alguns minutos.";
                return;
            }

            _config.SelfUpdateCheckedAt = DateTime.UtcNow;
            _config.SelfUpdateTag = release.Tag;
            _config.Save();
            SelfUpdateService.Publish(release);

            var atual = SelfUpdateService.CurrentVersion;
            SelfUpdateStatus.Text = !SelfUpdateService.IsNewer(atual, release.Tag)
                ? $"Você está em dia: {atual} é a mais nova."
                : _config.PanelSelfUpdate
                    ? $"A {release.Tag} está disponível (você está na {atual}). Clique no presente da barra para atualizar."
                    : $"A {release.Tag} está disponível (você está na {atual}). Ligue o aviso acima para o presente aparecer na barra.";
        }
        finally { SelfUpdateCheck.IsEnabled = true; }
    }

    private void OnBackupNow(object sender, RoutedEventArgs e)
    {
        try
        {
            var arquivo = _config.BackupTo(BackupFolder());
            Log.Write($"backup da config em {arquivo}");
            ShowBackupStatus("Backup gravado em " + arquivo);
        }
        catch (Exception ex)
        {
            Log.Write("o backup da config falhou", ex);
            ShowBackupStatus("Não deu para gravar o backup: " + ex.Message);
        }
    }

    /// <summary>
    /// Escolhe um backup, põe no lugar e reabre a dock — a config é lida só na abertura. A atual não
    /// se perde: vira o config.json.bak.
    /// </summary>
    private void OnBackupRestore(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Restaurar a configuração de um backup",
            Filter = "Configuração do WinDock (*.json)|*.json|Todos os arquivos|*.*",
        };
        try { if (System.IO.Directory.Exists(BackupFolder())) dlg.InitialDirectory = BackupFolder(); }
        catch { /* caminho torto */ }

        if (dlg.ShowDialog(this) != true) return;

        var exe = Environment.ProcessPath;
        try
        {
            if (string.IsNullOrEmpty(exe)) throw new InvalidOperationException("não achei o executável da dock para reabrir");
            DockConfig.RestoreFrom(dlg.FileName);
        }
        catch (Exception ex)
        {
            Log.Write("a restauração da config falhou", ex);
            ShowBackupStatus("Não deu para restaurar: " + ex.Message);
            return;
        }

        // o mesmo caminho da atualização: a nova espera esta sair antes de pegar a vez
        SelfUpdateService.Relaunch(exe);
        Close();
        Application.Current.MainWindow?.Close();
    }

    private void OnReset(object sender, RoutedEventArgs e) => _config.ResetAppearance();

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        // o evento é estático: sem soltar, cada painel fechado continuaria preso a ele
        HotkeyCatalog.StatesChanged -= OnHotkeyStatesChanged;
        WallpaperService.StatusChanged -= OnWallpaperStatus;
        _config.PropertyChanged -= OnConfigChanged;   // a config vive mais que esta janela
        _config.Save();
        base.OnClosed(e);
    }
}

/// <summary>
/// Uma linha da lista de papéis de parede. Classe, e não record: a acessibilidade do WPF casa a
/// linha nova com a velha de mesmo valor quando a lista se refaz, e as repetidas somem do alcance
/// da automação (o mesmo tropeço do <c>PanelOrderRow</c>, 23/10/2026).
/// </summary>
public sealed class WallpaperChoice
{
    public WallpaperChoice(string name, string path) { Name = name; Path = path; }
    public string Name { get; }
    public string Path { get; }

    /// <summary>O nome que o leitor de tela (e a automação) dá à linha; sem isto era "WinDock.WallpaperChoice".</summary>
    public override string ToString() => Name;
}
