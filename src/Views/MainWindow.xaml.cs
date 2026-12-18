using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinDock.Interop;
using WinDock.Models;
using WinDock.Services;
using static WinDock.Interop.Native;

namespace WinDock;

public partial class MainWindow : Window
{
    private readonly DockConfig _config = DockConfig.Load();
    private readonly TaskbarService _taskbar = new();
    private readonly FullScreenWatcher _fullScreen = new();

    /// <summary>Apaga os balões que o painel de ícones ocultos do Windows abre escondido — eles
    /// pousavam na barra de cima. Sem a barra do Windows na tela também: a leitura da bandeja
    /// acontece em qualquer modo.</summary>
    private readonly ShellPopupGuard _shellPopups = new();

    /// <summary>Traz a dock e a barra de volta quando o Win+D sobe a área de trabalho por cima
    /// delas.</summary>
    private DesktopRaiseGuard? _desktopRaise;
    private StripGuard? _strip;
    private WallpaperService? _wallpaper;

    private AppBar? _appBar;
    private DockModel? _model;
    private SettingsWindow? _settings;
    private LauncherWindow? _launcher;
    private PanelWindow? _panel;
    private TilingService? _tiling;
    private ReminderService? _reminders;

    /// <summary>Id do Alt+Espaco no RegisterHotKey; so precisa ser unico dentro da janela.</summary>
    private const int LauncherHotkeyId = 1;

    // ── ids dos atalhos do mosaico ───────────────────────────
    private const int TilingFocusLeftId = 2;
    private const int TilingFocusRightId = 3;
    private const int TilingFocusUpId = 4;
    private const int TilingFocusDownId = 5;
    private const int TilingFloatId = 6;
    private const int TilingHideId = 7;
    private const int TilingSwapLeftId = 8;
    private const int TilingSwapRightId = 9;
    private const int TilingSwapUpId = 10;
    private const int TilingSwapDownId = 11;
    private const int TilingCloseId = 12;
    private const int TilingResizeLeftId = 13;
    private const int TilingResizeRightId = 14;
    private const int TilingResizeUpId = 15;
    private const int TilingResizeDownId = 16;

    /// <summary>Ctrl+Alt+C: esquece o tamanho flutuante guardado do app em foco. Fica fora da
    /// faixa 17..25, que é dos Alt+número.</summary>
    private const int TilingForgetSizeId = 26;

    /// <summary>Alt+T: prende a janela em foco acima das outras.</summary>
    private const int TopmostId = 27;

    // ── ids dos atalhos de música (Alt+Shift+← → ↑) ─────────
    private const int MediaPreviousId = 28;
    private const int MediaNextId = 29;
    private const int MediaPlayId = 30;

    /// <summary>Ctrl+Alt+S: abre as configurações.</summary>
    private const int SettingsHotkeyId = 31;

    /// <summary>Alt+Shift+C: devolve ao mosaico todas as janelas que abriram flutuando.</summary>
    private const int TilingTileAllId = 32;

    /// <summary>
    /// Id do Alt+1; os outros oito vem somando (NumberHotkeyId + 1 e o Alt+2). Deixar por
    /// ultimo mantem a faixa 17..25 livre de choque com os ids fixos acima.
    /// </summary>
    private const int NumberHotkeyId = 17;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Closed += OnClosed;

        _previewDelay.Tick += (_, _) => ShowPreview();
        _previewClose.Tick += (_, _) => ClosePreview();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hWnd = new WindowInteropHelper(this).Handle;

        // fora do Alt+Tab: a dock nao e uma "janela de app".
        // NOACTIVATE e o que faz o clique num icone nao roubar o foco: sem ele a dock
        // passa a ser a janela em primeiro plano, o app clicado nunca "ja esta em foco"
        // e por isso o clique nunca chegava a minimizar.
        var ex = (long)GetWindowLongPtr(hWnd, GWL_EXSTYLE);
        SetWindowLongPtr(hWnd, GWL_EXSTYLE, (nint)(ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));

        Log.Trace("janela da dock criada; montando o modelo");

        // Cronômetro do arranque, etapa por etapa.
        //
        // Tudo daqui até o fim deste método acontece com a janela ainda fora da tela: a dock só
        // aparece quando a thread da interface se solta. Sem medir cada parte não há como saber
        // qual delas está segurando a barra — e "parece rápido aqui" não vale, porque no logon a
        // máquina está disputada. Medido em milissegundos porque é essa a ordem de grandeza que
        // a pessoa sente.
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        var marcos = new List<string>();
        void Marcar(string etapa) { marcos.Add($"{etapa} {relogio.ElapsedMilliseconds} ms"); relogio.Restart(); }

        _model = new DockModel(_config, Dispatcher);
        DataContext = _model;
        Marcar("modelo");

        // Onde a dock está é perguntado à AppBar na hora, por quem precisa: o vigia da barra do
        // Windows (para devolver o espaço dela só até a dock) e o de tela cheia. Uma cópia
        // entregue a cada um ficava velha quando o shell movia a dock sem ninguém mexer em opção
        _taskbar.Dock = () => _appBar is { } barra && _config.ReserveSpace ? (barra.Edge, barra.Bounds) : default;
        _fullScreen.DockBounds = () => _appBar?.Bounds ?? default;

        WhenShellIsUp(() =>
        {
            // Com a barra do Windows escondida por nós, a dock vai para a borda de verdade, como a
            // barra de cima: a barra nativa continua registrada e, na mesma borda (embaixo, o
            // padrão do Windows), empilharia a dock acima dela — a dock boiando sobre uma faixa
            // vazia de papel de parede (EV07, 06/11/2026). Só recolhida, não: a faixa é onde ela
            // reaparece com o mouse, e com a dock por cima dela passar o mouse na dock a chamaria.
            //
            // Só a barra do Windows é ignorada (12/11/2026): ignorando todas, a dock no topo ou na
            // lateral passava por cima da barra de cima do próprio WinDock, e a barra de outro
            // programa na mesma borda deixava de valer.
            _appBar = new AppBar(this)
            {
                IgnoreTaskbar = _config.Taskbar == TaskbarMode.Hidden,
                TopReserve = () => _taskbar.TopReserve
            };
            _appBar.Register(_config.Edge, _config.Size, _config.ReserveSpace);

            // De propósito, ninguém reaplica a área de trabalho no aviso de mudança do shell
            // (AppBar.PositionChanged): quem faz isso é o relógio do TaskbarService, em até um
            // segundo. A 1.0.0.76 reaplicava na hora, e a correção caía no meio da conversa do
            // shell com a barra de cima — ele avisa, ela pede a faixa de novo, ele recalcula e
            // desfaz o que acabamos de pôr, e avisa outra vez. Com a reserva ligada isso se
            // acertava em duas voltas; desligada pela tela de Configurações, não parava mais: a
            // área útil oscilava entre 24 e 32 no topo umas oito vezes por segundo (medido em
            // 12/11/2026, amostras de 50 ms e o rastro "área de trabalho reaplicada").

            _taskbar.Apply(_config.Taskbar);
        });
        Marcar("AppBar");

        // o Alt+Espaco chega como mensagem nesta janela, entao o hook fica aqui
        HwndSource.FromHwnd(hWnd)?.AddHook(OnWindowMessage);
        SetLauncherHotkey(_config.Launcher);
        SetNumberHotkeys(_config.NumberHotkeys);

        // adianta a lista de apps e os icones: a primeira busca ja acha tudo pronto
        if (_config.Launcher) AppCatalog.Warm();
        Marcar("lista de apps");

        // troca a chave Run pela tarefa de logon para quem ja tinha o arranque ligado;
        // fora da thread da interface, que aqui ainda esta montando a barra
        System.Threading.Tasks.Task.Run(StartupService.Migrate);

        // A barra de cima fica para depois de a dock aparecer.
        //
        // Ela é outra janela WPF, e montá-la e desenhá-la custa perto de meio segundo (medido:
        // 219 ms para construir, 220 para o primeiro desenho) — na mesma thread, portanto com a
        // dock ainda fora da tela. Era o maior pedaço do arranque, e o pior colocado: a pessoa
        // fica olhando a área de trabalho vazia enquanto o relógio se monta.
        //
        // Em prioridade de fundo, a dock pinta primeiro e a barra chega logo atrás. A ordem é
        // essa de propósito: a dock é o que a pessoa usa no primeiro segundo; o relógio, não.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => SetPanel(_config.Panel));
        Marcar("barra de cima (agendada)");

        _tiling = new TilingService(_config, Dispatcher);
        Marcar("mosaico");

        // os lembretes do calendário moram aqui, e não na barra de cima: quem desligou a barra
        // continua anotando tarefas, e continua querendo ser avisado delas
        _reminders = new ReminderService(_config);
        Marcar("lembretes");

        ApplyHotkeys();
        Marcar("atalhos");

        // app em tela cheia (uma sessao remota, por exemplo): a dock sai da frente e volta
        // sozinha quando a janela deixa de ocupar a tela inteira
        _fullScreen.Changed += OnFullScreenChanged;
        _fullScreen.Start();

        // Win+D: o Windows não minimiza a dock nem a barra, mas cobre com a área de trabalho
        // a que estiver abaixo da barra do Windows na pilha
        _desktopRaise = new DesktopRaiseGuard(() =>
            [hWnd, _panel is null ? 0 : new WindowInteropHelper(_panel).Handle]);

        // janela solta que abre ou é largada em cima da dock (ou embaixo da barra) volta para a
        // área útil, como o mosaico já faz — mas também com ele desligado
        _strip = new StripGuard(Dispatcher, _config, () => _appBar?.Bounds ?? default);

        // o papel de parede pela dock, quando ligado: depois de a dock aparecer, como a barra de
        // cima — sem explorer de pé ele espera sozinho a área de trabalho existir
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => _wallpaper = new WallpaperService(_config, Dispatcher));

        _config.PropertyChanged += OnConfigChanged;

        // "WinDock.exe --settings" ja abre o painel: serve para um atalho no menu iniciar
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase)))
        {
            Log.Trace("--settings na linha de comando: abrindo as configurações");

            // O InvokeAsync guarda a exceção do delegate na operação que devolve, em vez de mandá-la
            // para o DispatcherUnhandledException que o App registra. Sem observar a Task, uma
            // falha aqui não deixava rastro nenhum — nem janela, nem linha no log —, e foi assim
            // que o --settings passou a não abrir nada sem que houvesse como saber por quê.
            Dispatcher.InvokeAsync(OpenSettings).Task.ContinueWith(t =>
            {
                if (t.IsFaulted)
                    Log.Write("falha ao abrir as configurações pelo --settings", t.Exception!.GetBaseException());
                else
                    Log.Trace("--settings: OpenSettings terminou sem exceção");
            });
        }

        Marcar("resto");
        Log.Trace("arranque, com a janela ainda fora da tela: " + string.Join(" | ", marcos));
    }

    /// <summary>
    /// Faz o trabalho que depende do Explorer assim que ele estiver de pé — agora, se já
    /// estiver, ou na primeira conferência em que ele aparecer.
    ///
    /// Registrar a AppBar e esconder a barra do Windows são conversas **com o shell**: sem ele,
    /// a faixa não é reservada e a barra não se deixa esconder. A defesa até aqui era a tarefa de
    /// logon esperar quatro segundos antes de abrir a dock — e é isso que se vê no logon como "a
    /// barra do Windows aparece e só depois a dock". O tempo fixo erra dos dois lados: é demais
    /// quando a máquina está rápida, e pode ser de menos num logon frio, quando o Explorer
    /// demora mais que isso e a AppBar falha em silêncio.
    ///
    /// Perguntar pelo <c>Shell_TrayWnd</c> acerta nos dois casos: a dock pode subir junto com o
    /// logon e faz sua parte no instante em que há com quem falar.
    ///
    /// O teto de um minuto existe para não deixar uma conferência rodando para sempre numa
    /// máquina sem shell (uma sessão de serviço, um Explorer que morreu e não voltou): passado
    /// isso, tenta assim mesmo — pior que tentar e falhar é nunca tentar.
    /// </summary>
    private void WhenShellIsUp(Action work)
    {
        if (ShellIsUp()) { work(); return; }

        Log.Write("o Explorer ainda não está de pé; a dock espera para reservar a faixa");

        var espera = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(200) };
        var desistirEm = DateTime.UtcNow.AddMinutes(1);

        espera.Tick += (_, _) =>
        {
            if (!ShellIsUp() && DateTime.UtcNow < desistirEm) return;

            espera.Stop();
            Log.Write(ShellIsUp() ? "Explorer de pé: reservando a faixa" : "o Explorer não apareceu; tentando assim mesmo");
            work();
        };

        espera.Start();
    }

    /// <summary>A barra de tarefas do Windows existe — o sinal de que o shell terminou de subir.</summary>
    private static bool ShellIsUp() => Taskbar() != 0;

    /// <summary>
    /// O tema cuida sozinho do visual (bindings); aqui so o que mexe na faixa
    /// reservada precisa voltar ao shell.
    /// </summary>
    private void OnConfigChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DockConfig.Edge):
            case nameof(DockConfig.Size):
            case nameof(DockConfig.ReserveSpace):
                PlaceDock();
                _taskbar.Refresh();   // o shell recalculou a area de trabalho: reaplica
                break;
            case nameof(DockConfig.ShowRunning):
                _model?.Refresh();
                break;
            case nameof(DockConfig.DrawnIcons):
            case nameof(DockConfig.DrawnIconChoices):
                _model?.DressAll();
                break;
            case nameof(DockConfig.Pinned):
                _model?.ApplyNames();
                break;
            case nameof(DockConfig.Taskbar):
                PlaceDock();   // escondida ou não, a barra nativa muda onde a dock cabe
                _taskbar.Apply(_config.Taskbar);
                SetPanel(_config.Panel);   // "recolher" desliga a barra de cima
                _panel?.Resize();          // escondida, ela sobe para o topo de verdade
                break;
            case nameof(DockConfig.Launcher):
                SetLauncherHotkey(_config.Launcher);
                break;
            case nameof(DockConfig.NumberHotkeys):
                SetNumberHotkeys(_config.NumberHotkeys);
                break;
            case nameof(DockConfig.Panel):
                SetPanel(_config.Panel);
                break;
            case nameof(DockConfig.PanelSize):
                _panel?.Resize();
                _taskbar.TopReserve = _config.Panel ? _config.PanelSize : 0;
                PlaceDockBesidePanel();
                _taskbar.Refresh();
                break;
            case nameof(DockConfig.TilingEnabled):
            case nameof(DockConfig.Hotkeys):
                ApplyHotkeys();
                break;
        }
    }

    /// <summary>
    /// Reposiciona a dock. Quem precisa saber onde ela ficou — o vigia da barra do Windows, para o
    /// espaço devolvido da barra nativa parar na faixa da dock e não por cima dela — pergunta à
    /// AppBar na hora (<see cref="TaskbarService.Dock"/>).
    /// </summary>
    private void PlaceDock()
    {
        if (_appBar is null) return;

        _appBar.IgnoreTaskbar = _config.Taskbar == TaskbarMode.Hidden;
        _appBar.Resize(_config.Edge, _config.Size, _config.ReserveSpace);
    }

    /// <summary>
    /// A barra de cima apareceu, sumiu ou mudou de espessura: a dock que divide espaço com ela —
    /// no topo, logo abaixo; na lateral, começando onde ela termina — se reposiciona. Embaixo
    /// nada muda, e a dock nem é mexida.
    /// </summary>
    private void PlaceDockBesidePanel()
    {
        if (_config.Edge != DockEdge.Bottom) PlaceDock();
    }

    /// <summary>
    /// Some com a dock e a barra enquanto algo ocupa a tela inteira. Esconder a janela
    /// basta: a faixa continua reservada (a AppBar segue registrada), e quem esta em tela
    /// cheia ignora a area de trabalho de qualquer jeito.
    /// </summary>
    private void OnFullScreenChanged(bool fullScreen)
    {
        Dispatcher.Invoke(() =>
        {
            if (fullScreen)
            {
                Hide();
                _panel?.Hide();
                _launcher?.Hide();
            }
            else
            {
                Show();
                _panel?.Show();
            }
        });
    }

    /// <summary>
    /// A barra de cima e uma janela a parte, criada e destruida com a opcao: enquanto
    /// desligada ela nao existe, e nao fica uma AppBar registrada segurando pixels.
    /// </summary>
    private void SetPanel(bool on)
    {
        // com a barra do Windows so recolhida, ela reaparece por cima ao encostar o mouse
        // no topo — as duas brigariam pela mesma faixa, entao a nossa fica de fora
        on = on && _config.Taskbar != TaskbarMode.AutoHide;

        if (on == (_panel is not null)) return;

        if (!on)
        {
            _panel?.Close();
            _panel = null;
            _taskbar.TopReserve = 0;
            PlaceDockBesidePanel();
            _taskbar.Refresh();
            ApplyHotkeys();   // os de música dependem da barra: sem ela, soltam as teclas
            return;
        }

        var relogio = System.Diagnostics.Stopwatch.StartNew();

        _panel = new PanelWindow(_config);
        var montar = relogio.ElapsedMilliseconds; relogio.Restart();

        _panel.Show();
        var mostrar = relogio.ElapsedMilliseconds; relogio.Restart();

        _taskbar.TopReserve = _config.PanelSize;
        PlaceDockBesidePanel();
        _taskbar.Refresh();   // o shell recalculou a area de trabalho ao registrar a AppBar
        var faixa = relogio.ElapsedMilliseconds; relogio.Restart();

        ApplyHotkeys();

        Log.Trace($"barra de cima: montar {montar} ms | mostrar {mostrar} ms | " +
                  $"faixa {faixa} ms | atalhos {relogio.ElapsedMilliseconds} ms");
    }

    // ── launcher (Alt+Espaco) ───────────────────────────────

    private void SetLauncherHotkey(bool on)
    {
        var hWnd = new WindowInteropHelper(this).Handle;
        if (hWnd == 0) return;

        UnregisterHotKey(hWnd, LauncherHotkeyId);
        if (!on) return;

        // MOD_NOREPEAT: segurar as teclas abre uma vez, nao uma por repeticao do teclado
        if (!RegisterHotKey(hWnd, LauncherHotkeyId, MOD_ALT | MOD_NOREPEAT, VK_SPACE))
            ConfirmWindow.Tell(IsLoaded ? this : null,
                               "Alt+Espaço já está em uso",
                               "Outro programa registrou esse atalho antes, e o Windows só o entrega " +
                               "a um de cada vez. A busca continua disponível pelo menu de contexto " +
                               "da dock.");
    }

    // ── Alt+numero aciona o botao daquela posicao ────────────

    /// <summary>
    /// Liga ou desliga o Alt+1..Alt+9. Nove atalhos de uma vez, todos com o mesmo destino
    /// (<see cref="ActivateByPosition"/>), por isso ficam num laco em vez de uma linha cada.
    ///
    /// Sem aviso quando um deles falha: Alt+numero e atalho interno comum, e se outro
    /// programa global tiver pegado o Alt+4 (por exemplo), o certo e a dock so nao reagir
    /// aquele numero — nao encher a tela de caixas no logon.
    /// </summary>
    private void SetNumberHotkeys(bool on)
    {
        var hWnd = new WindowInteropHelper(this).Handle;
        if (hWnd == 0) return;

        for (var i = 0; i < 9; i++) UnregisterHotKey(hWnd, NumberHotkeyId + i);
        if (!on) return;

        for (var i = 0; i < 9; i++)
            if (!RegisterHotKey(hWnd, NumberHotkeyId + i, MOD_ALT | MOD_NOREPEAT, VK_1 + (uint)i))
                Log.Write($"Alt+{i + 1} já está registrado por outro programa: a dock não reage a ele");
    }

    /// <summary>
    /// Aciona o botao da posicao pedida (1 = o primeiro da dock), do mesmo jeito que um
    /// clique nele: abre se estiver fechado, alterna as janelas se ja estiver aberto.
    ///
    /// A conta e sobre <see cref="DockModel.Items"/>, que e a mesma lista que a barra
    /// desenha, na mesma ordem — fixados e depois abertos. Posicao sem botao nao faz nada.
    /// </summary>
    private void ActivateByPosition(int position)
    {
        var items = _model?.Items;
        if (items is null || position < 1 || position > items.Count)
        {
            Log.Trace($"Alt+{position}: a dock não tem botão nessa posição");
            return;
        }

        var item = items[position - 1];
        Log.Trace($"Alt+{position}: acionando '{item.Label}'");
        _model!.Activate(item);
    }

    private nint OnWindowMessage(nint hWnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        // o recado de uma segunda instância que foi aberta e já saiu (veja App.OnStartup)
        if (App.OpenSettingsMessage != 0 && msg == (int)App.OpenSettingsMessage)
        {
            Log.Trace("outra instância foi aberta: mostrando as configurações desta");
            OpenSettings();
            handled = true;
            return 0;
        }

        if (msg != (int)WM_HOTKEY) return 0;

        var id = (int)wParam;
        if (id >= NumberHotkeyId && id < NumberHotkeyId + 9)
        {
            ActivateByPosition(id - NumberHotkeyId + 1);
            handled = true;
            return 0;
        }

        switch (id)
        {
            case LauncherHotkeyId: OpenLauncher(); break;
            case TilingFocusLeftId:  _tiling?.MoveFocus(TilingDirection.Left); break;
            case TilingFocusRightId: _tiling?.MoveFocus(TilingDirection.Right); break;
            case TilingFocusUpId:    _tiling?.MoveFocus(TilingDirection.Up); break;
            case TilingFocusDownId:  _tiling?.MoveFocus(TilingDirection.Down); break;
            case TilingFloatId:      _tiling?.ToggleFloat(); break;
            case TilingForgetSizeId: _tiling?.ForgetFloatingSize(); break;
            case TilingTileAllId:    _tiling?.TileAllBornFloating(); break;
            case TopmostId:          WindowService.ToggleTopmost(GetForegroundWindow()); break;
            case TilingHideId:       _tiling?.HideFocused(); break;
            case TilingCloseId:      _tiling?.CloseFocused(); break;
            case TilingSwapLeftId:   _tiling?.SwapFocused(TilingDirection.Left); break;
            case TilingSwapRightId:  _tiling?.SwapFocused(TilingDirection.Right); break;
            case TilingSwapUpId:     _tiling?.SwapFocused(TilingDirection.Up); break;
            case TilingSwapDownId:   _tiling?.SwapFocused(TilingDirection.Down); break;
            case TilingResizeLeftId:  _tiling?.Resize(TilingDirection.Left); break;
            case TilingResizeRightId: _tiling?.Resize(TilingDirection.Right); break;
            case TilingResizeUpId:    _tiling?.Resize(TilingDirection.Up); break;
            case TilingResizeDownId:  _tiling?.Resize(TilingDirection.Down); break;
            case MediaPreviousId:     _ = _panel?.PreviousMedia(); break;
            case MediaNextId:         _ = _panel?.NextMedia(); break;
            case MediaPlayId:         _ = _panel?.ToggleMedia(); break;
            case SettingsHotkeyId:    OpenSettings(); break;
            default: return 0;
        }

        handled = true;
        return 0;
    }

    // ── atalhos configuráveis (mosaico e prender acima) ──────

    /// <summary>
    /// Os ids de cada ação no <c>RegisterHotKey</c>. As de setas ocupam quatro, na ordem de
    /// <see cref="ArrowKeys"/>. O <see cref="OnWindowMessage"/> continua decidindo pelo id, então
    /// trocar a tecla de uma ação não mexe em quem responde a ela.
    /// </summary>
    private static readonly Dictionary<HotkeyAction, int[]> HotkeyIds = new()
    {
        [HotkeyAction.Focus]      = [TilingFocusLeftId, TilingFocusRightId, TilingFocusUpId, TilingFocusDownId],
        [HotkeyAction.Swap]       = [TilingSwapLeftId, TilingSwapRightId, TilingSwapUpId, TilingSwapDownId],
        [HotkeyAction.Resize]     = [TilingResizeLeftId, TilingResizeRightId, TilingResizeUpId, TilingResizeDownId],
        [HotkeyAction.Float]      = [TilingFloatId],
        [HotkeyAction.ForgetSize] = [TilingForgetSizeId],
        [HotkeyAction.TileAll]    = [TilingTileAllId],
        [HotkeyAction.Hide]       = [TilingHideId],
        [HotkeyAction.Close]      = [TilingCloseId],
        [HotkeyAction.Topmost]    = [TopmostId],
        // três, não quatro: ←, → e ↑ na ordem de ArrowKeys; a ↓ fica para os programas
        [HotkeyAction.Media]      = [MediaPreviousId, MediaNextId, MediaPlayId],
        [HotkeyAction.Settings]   = [SettingsHotkeyId],
    };

    private static readonly uint[] ArrowKeys = [VK_LEFT, VK_RIGHT, VK_UP, VK_DOWN];

    /// <summary>
    /// Registra os atalhos do jeito que estão no config agora — na subida, ao ligar ou desligar o
    /// mosaico e a cada troca no painel.
    ///
    /// Um hotkey global captura a tecla para o sistema inteiro, e é por isso que a escolha é entre
    /// uma lista fechada (<see cref="HotkeyCatalog"/>): Shift+seta sozinho quebraria a seleção de
    /// texto em todo programa, e as combinações com Win são do Explorer — registrar falharia sem
    /// ninguém ver. Os do mosaico só existem enquanto <see cref="DockConfig.TilingEnabled"/> está
    /// ligado; o de prender acima vale sempre.
    ///
    /// Tudo é desregistrado antes de registrar de novo: trocar duas ações de combinação entre si
    /// esbarraria na própria dock ainda segurando a tecla da outra. Um grupo de setas que não
    /// consegue as quatro fica sem nenhuma — metade das direções respondendo parece defeito.
    ///
    /// Tecla tomada por outro programa não abre caixa na tela (no logon seria uma por tecla): fica
    /// no log e aparece na linha da ação, no painel.
    /// </summary>
    private void ApplyHotkeys()
    {
        var hWnd = new WindowInteropHelper(this).Handle;
        if (hWnd == 0) return;

        foreach (var id in HotkeyIds.Values.SelectMany(ids => ids)) UnregisterHotKey(hWnd, id);

        var repetidas = HotkeyCatalog.Duplicates(_config.Hotkeys);
        var estados = new Dictionary<HotkeyAction, HotkeyState>();

        foreach (var info in HotkeyCatalog.All)
        {
            var combo = HotkeyCatalog.Of(_config.Hotkeys, info.Action);
            var nome = HotkeyCatalog.Display(combo, info.Arrows);

            if (info.Tiling && !_config.TilingEnabled) { estados[info.Action] = HotkeyState.TilingOff; continue; }
            if (info.TopBar && _panel is null) { estados[info.Action] = HotkeyState.TopBarOff; continue; }
            if (!HotkeyCatalog.TryParse(combo, info.Arrows, out var mods, out var tecla)) { estados[info.Action] = HotkeyState.Off; continue; }

            if (repetidas.Contains(info.Action))
            {
                Log.Write($"'{info.Title}' repete {nome} de outra ação: ficou sem atalho");
                estados[info.Action] = HotkeyState.Duplicate;
                continue;
            }

            var ids = HotkeyIds[info.Action];
            var ok = true;
            for (var i = 0; i < ids.Length && ok; i++)
                ok = RegisterHotKey(hWnd, ids[i], mods | MOD_NOREPEAT, info.Arrows ? ArrowKeys[i] : tecla);

            if (!ok)
            {
                foreach (var id in ids) UnregisterHotKey(hWnd, id);
                Log.Write($"{nome} já está em uso por outro programa: '{info.Title}' ficou sem atalho");
            }

            estados[info.Action] = ok ? HotkeyState.Active : HotkeyState.InUse;
        }

        HotkeyCatalog.Publish(estados);
        Log.Trace("atalhos: " + string.Join(" | ", HotkeyCatalog.All.Select(i =>
            $"{i.Title} = {HotkeyCatalog.Display(HotkeyCatalog.Of(_config.Hotkeys, i.Action), i.Arrows)} ({estados[i.Action]})")));
    }

    /// <summary>
    /// O Alt+Espaço (e o "Buscar aplicativos" do menu): no canto da lupa, se é lá que a pessoa
    /// escolheu a busca; senão, no meio da tela.
    /// </summary>
    private void OpenLauncher() => OpenLauncher(_panel?.SearchAnchor());

    /// <summary>
    /// Abre a busca; a janela e criada uma vez e depois so escondida e mostrada.
    /// <paramref name="below"/>, em pixels da tela: o canto onde ela abre, compacta, em vez do
    /// meio da tela — veja <c>DockConfig.SearchStyle</c>.
    /// </summary>
    internal void OpenLauncher(Point? below)
    {
        if (_model is null) return;

        _launcher ??= new LauncherWindow(new Launcher(_model, _config), _config);

        // ja aberto: o mesmo atalho fecha, como o menu iniciar
        if (_launcher.IsVisible) { _launcher.Hide(); return; }

        _launcher.Open(below);
    }

    private static DockItem? ItemOf(object sender) => (sender as FrameworkElement)?.Tag as DockItem;

    // ── preview das janelas ─────────────────────────────────

    private ThumbnailWindow? _thumbnails;

    /// <summary>Botão sobre o qual o preview está (ou vai) aparecer.</summary>
    private FrameworkElement? _previewOf;

    /// <summary>
    /// Espera antes de o preview aparecer.
    ///
    /// Sem ela, atravessar a dock com o mouse abriria e fecharia um painel por ícone no
    /// caminho. É a mesma pausa que a barra de tarefas faz.
    /// </summary>
    private readonly DispatcherTimer _previewDelay = new()
    {
        Interval = TimeSpan.FromMilliseconds(400)
    };

    /// <summary>
    /// Espera antes de o preview sumir: o mouse precisa de tempo para sair do botão e
    /// chegar no painel, e no meio do caminho ele não está em nenhum dos dois.
    /// </summary>
    private readonly DispatcherTimer _previewClose = new()
    {
        Interval = TimeSpan.FromMilliseconds(300)
    };

    /// <summary>
    /// O preview só faz sentido com mais de uma janela.
    ///
    /// Com uma só, o clique já faz a coisa certa e o painel seria um passo a mais para o
    /// mesmo resultado. E os dois perfis do Chrome não caem aqui: eles são dois botões
    /// separados, de uma janela cada — o preview é para o botão que agrupa várias.
    /// </summary>
    private const int MinimumWindows = 2;

    private void OnItemMouseEnter(object sender, MouseEventArgs e)
    {
        _previewClose.Stop();

        var item = ItemOf(sender);
        if (item is null || item.WindowCount < MinimumWindows) { _previewDelay.Stop(); ClosePreview(); return; }

        // A dica de mouse é desligada já aqui, e não quando o preview aparece: as duas têm
        // mais ou menos o mesmo atraso, e desligar depois chegava tarde — a dica já estava
        // aberta e ficava por cima do painel, repetindo o que ele mostra.
        if (sender is FrameworkElement button) ToolTipService.SetIsEnabled(button, false);

        // já mostrando este mesmo botão: nada a fazer
        if (ReferenceEquals(_previewOf, sender) && _thumbnails is { IsVisible: true }) return;

        _previewOf = sender as FrameworkElement;
        _previewDelay.Stop();
        _previewDelay.Start();
    }

    private void OnItemMouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement button) ToolTipService.SetIsEnabled(button, true);

        _previewDelay.Stop();
        _previewClose.Stop();
        _previewClose.Start();
    }

    private void ShowPreview()
    {
        _previewDelay.Stop();

        if (_previewOf is null || ItemOf(_previewOf) is not { } item ||
            item.WindowCount < MinimumWindows) return;

        _thumbnails ??= new ThumbnailWindow();
        _thumbnails.ShowFor(item.Windows, ButtonBounds(_previewOf), above: _config.Edge == DockEdge.Bottom);
    }

    /// <summary>Faixa do botão na tela, em pixels físicos — é a âncora do preview.</summary>
    private RECT ButtonBounds(FrameworkElement button)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var origin = button.PointToScreen(new Point(0, 0));

        return new RECT
        {
            Left   = (int)Math.Round(origin.X),
            Top    = (int)Math.Round(origin.Y),
            Right  = (int)Math.Round(origin.X + button.ActualWidth * dpi.DpiScaleX),
            Bottom = (int)Math.Round(origin.Y + button.ActualHeight * dpi.DpiScaleY)
        };
    }

    /// <summary>
    /// Fecha o preview, a menos que o mouse esteja dentro dele — quem foi até lá está
    /// escolhendo uma janela, e o painel sumir debaixo do cursor seria o pior momento.
    /// </summary>
    private void ClosePreview()
    {
        _previewClose.Stop();

        // O `RefazendoAposFechar` é o caso em que o mouse não está em cima mas devia contar como
        // se estivesse: o painel acabou de encolher debaixo do cursor porque uma janela foi
        // fechada pelo X, e quem fez isso está fechando várias — não pedindo para sair.
        if (_thumbnails is { IsVisible: true } &&
            (_thumbnails.IsMouseOver || _thumbnails.RefazendoAposFechar))
        {
            _previewClose.Start();
            return;
        }

        _thumbnails?.HideThumbnails();

        if (_previewOf is not null) ToolTipService.SetIsEnabled(_previewOf, true);
        _previewOf = null;
    }

    private void OnItemClick(object sender, RoutedEventArgs e)
    {
        // um arrastar que termina em cima do proprio botao nao deve ativar o app
        if (_justDragged) { Log.Trace("clique na dock ignorado: veio no fim de um arrasto"); return; }

        var item = ItemOf(sender);
        if (item is null)
        {
            // o botao existe na tela mas nao tem mais item por tras: a lista foi refeita
            // entre o apertar e o soltar. Era comum quando a dock se atualizava dezenas de
            // vezes por segundo (veja o `DockModel.Concerns`); se voltar a aparecer, o
            // problema e esse, e nao o app de destino
            Log.Write("clique na dock caiu num botão sem item — a lista foi refeita no meio do clique");
            return;
        }

        Log.Trace($"clique na dock em '{item.Label}': {item.WindowCount} janela(s), alvo={item.LaunchPath}");
        _model?.Activate(item);
    }

    // ── arrastar para reordenar ─────────────────────────────
    private Point _dragOrigin;
    private DockItem? _dragCandidate;
    private bool _justDragged;

    private void OnItemMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragOrigin = e.GetPosition(this);
        _dragCandidate = ItemOf(sender);

        // zera aqui, e nao no clique: um arraste que termina fora da dock nao gera clique
        // nenhum, e a marca ficava para tras engolindo o proximo clique de verdade
        _justDragged = false;
    }

    private void OnItemMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate is null) return;

        // so vira arrasto depois do limiar do sistema; abaixo disso ainda e um clique
        var delta = _dragOrigin - e.GetPosition(this);
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var item = _dragCandidate;
        _dragCandidate = null;
        _justDragged = true;

        // o botao de origem fica apagado enquanto o gesto dura, para ficar claro qual
        // icone esta na mao
        item.IsDragging = true;
        try
        {
            DragDrop.DoDragDrop((DependencyObject)sender, item, DragDropEffects.Move);
        }
        finally
        {
            item.IsDragging = false;
            _model?.SaveOrder();   // a ordem mudou durante o arraste; grava uma vez so
        }
    }

    /// <summary>
    /// A troca acontece aqui, e nao ao soltar: os icones se afastam enquanto o cursor
    /// passa por eles, como na barra de tarefas. Sem isso o arraste parece travado — nada
    /// se mexia ate largar o botao.
    /// </summary>
    private void OnItemDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(DockItem)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;

        if (_model is null || e.Data.GetData(typeof(DockItem)) is not DockItem dragged) return;
        if (ItemOf(sender) is not { } target || ReferenceEquals(dragged, target)) return;
        if (sender is not FrameworkElement button) return;

        var from = _model.Items.IndexOf(dragged);
        var to = _model.Items.IndexOf(target);
        if (from < 0 || to < 0) return;

        // so troca depois que o cursor passa do meio do icone-alvo: parando bem na
        // divisa, os dois ficariam trocando de lugar sem parar
        var position = e.GetPosition(button);
        var vertical = _config.Edge is Interop.DockEdge.Left or Interop.DockEdge.Right;
        var pastMiddle = vertical
            ? position.Y > button.ActualHeight / 2
            : position.X > button.ActualWidth / 2;

        if (to > from != pastMiddle) return;

        Ui.Reorder.Animate(ItemsHost, () => _model.Move(dragged, target, save: false));
    }

    private void OnItemDrop(object sender, DragEventArgs e)
    {
        // a posicao ja foi ajustada no arraste; aqui so falta aceitar o gesto
        e.Handled = true;
    }

    private void OnItemRightClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemOf(sender) is not { } item || _model is null) return;

        // O menu vai em blocos, separados por linha: o que é do **WinDock** inteiro, o que mexe
        // na **dock** (fixar), as janelas do app e o que mexe no **app** (abrir, fechar, matar).
        // Misturados, "Desafixar da dock" ficava colado em "Fechar" — dois verbos parecidos
        // com consequências muito diferentes.
        //
        // **O bloco do app fica na ponta do cursor, com o Fechar por último**, como na barra do
        // Windows 11 ("Fechar janela" é a última linha dela). Com a dock embaixo o menu abre para
        // cima, e a última linha é a primeira que o cursor encontra — e era o "Sair do WinDock":
        // quem ia fechar um programa fechava a dock (pedido de 23/10/2026). Com a dock em cima
        // ou de lado o menu abre para baixo, e a ordem se inverte para o Fechar continuar junto
        // do cursor.
        var linhas = new List<Control>
        {
            Item("Buscar aplicativos", OpenLauncher, "Alt+Espaço"),
            Item("Adicionar atalho...", PinShortcut),
            Item("Configurações...", OpenSettings),
            Item("Sair do WinDock", Close),
            new Separator(),
            Item(item.IsPinned ? "Desafixar da dock" : "Fixar na dock", () => _model.TogglePin(item)),
        };

        // o nome é do fixado: o campo dele, nas Configurações, chega pronto para digitar
        if (item.IsPinned) linhas.Add(Item("Renomear...", () => OpenSettingsAt("fixados", item.Id)));
        linhas.Add(new Separator());

        if (item.Windows.Count > 1)
        {
            foreach (var w in item.Windows)
            {
                var handle = w.Handle;
                linhas.Add(Item(Trim(w.Title), () => WindowService.Activate(handle)));
            }
            linhas.Add(new Separator());
        }

        linhas.Add(Item("Nova janela", () => DockModel.Launch(item)));

        // Apagado, e não escondido, quando não há arquivo que mostrar (app da Store, alvo que sumiu):
        // pelo mesmo motivo do Fechar logo abaixo, o menu mantém o tamanho e a ordem de sempre
        var local = DockModel.FileLocationOf(item);
        linhas.Add(Item("Abrir local do arquivo", () => WindowService.ShowInFolder(local!), enabled: local is not null));

        // Fechar e forçar aparecem sempre, apagados quando o app não está aberto — como na
        // barra do Windows. Sumir com eles fazia o menu mudar de tamanho e de ordem conforme
        // o app estivesse ou não rodando, e o item que se procurava não estava onde a última
        // vez o deixou.
        // "Finalizar tarefa" é o nome que a própria barra do Windows usa para a mesma coisa
        // (matar o processo, sem pedir licença) — segue esse nome em vez de inventar um novo.
        linhas.Add(Item("Finalizar tarefa", () => ForceClose(item), enabled: item.HasWindows));
        linhas.Add(Item(item.Windows.Count > 1 ? "Fechar todas" : "Fechar",
                        () => _model.CloseAll(item), enabled: item.HasWindows));

        if (_config.Edge != Interop.DockEdge.Bottom) linhas.Reverse();

        var menu = new ContextMenu();
        foreach (var linha in linhas) menu.Items.Add(linha);

        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
        WatchMenu(menu);
        e.Handled = true;
    }

    /// <summary>
    /// Fecha o menu no Esc ou num clique fora dele.
    ///
    /// O WPF já faria as duas coisas sozinho — num programa comum. Aqui não faz: a dock é
    /// <c>WS_EX_NOACTIVATE</c> (é o que impede o clique num ícone de roubar o foco de quem
    /// está trabalhando), e um menu que nasce numa janela que não ativa nunca recebe o
    /// teclado. O Esc ia para o app que estava em primeiro plano, e o menu ficava aberto até
    /// alguém escolher alguma coisa.
    ///
    /// A saída é a mesma que o cartão da bandeja usa: um relógio curto lendo o estado do
    /// mouse e do teclado por fora. O bit 0x0001 do <c>GetAsyncKeyState</c> é o que importa —
    /// um clique dura menos que o intervalo e passaria despercebido entre duas leituras.
    /// </summary>
    internal static void WatchMenu(ContextMenu menu)
    {
        // zera o histórico das teclas: o próprio clique direito que abriu o menu ainda está
        // marcado como "apertado desde a última consulta" e fecharia o menu na hora
        GetAsyncKeyState(VK_LBUTTON);
        GetAsyncKeyState(VK_RBUTTON);
        GetAsyncKeyState(VK_ESCAPE);

        var watch = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(60)
        };

        watch.Tick += (_, _) =>
        {
            if (!menu.IsOpen) { watch.Stop(); return; }

            if ((GetAsyncKeyState(VK_ESCAPE) & 0x8001) != 0)
            {
                Log.Trace("Esc com o menu aberto: fechando");
                menu.IsOpen = false;
                watch.Stop();
                return;
            }

            var clicked = (GetAsyncKeyState(VK_LBUTTON) & 0x0001) != 0 ||
                          (GetAsyncKeyState(VK_RBUTTON) & 0x0001) != 0;
            if (!clicked || !GetCursorPos(out var cursor)) return;

            // dentro do próprio menu o clique é uma escolha, e quem cuida dele é o item
            if (menu.IsOpen && OverMenu(menu, new Point(cursor.X, cursor.Y))) return;

            Log.Trace($"clique fora do menu em ({cursor.X},{cursor.Y}): fechando");
            menu.IsOpen = false;
            watch.Stop();
        };

        menu.Closed += (_, _) => watch.Stop();
        watch.Start();
    }

    private static bool OverMenu(ContextMenu menu, Point screenPoint)
    {
        try
        {
            var origin = menu.PointToScreen(new Point(0, 0));
            return screenPoint.X >= origin.X && screenPoint.X <= origin.X + menu.ActualWidth &&
                   screenPoint.Y >= origin.Y && screenPoint.Y <= origin.Y + menu.ActualHeight;
        }
        catch { return false; }   // o menu já se foi entre a leitura e esta pergunta
    }

    /// <summary>
    /// Pergunta antes de matar o processo.
    ///
    /// "Fechar" pede licença ao app e ele pode salvar o que estiver aberto; isto aqui não —
    /// o trabalho não salvo se perde. Uma escolha dessas não pode acontecer por um clique
    /// que escorregou uma linha no menu, ainda mais estando colada no "Fechar".
    /// </summary>
    private void ForceClose(DockItem item)
    {
        if (_model is null) return;

        var many = item.Windows.Count > 1;
        // o dono é a dock, que é topmost: sem isso a pergunta pode nascer por baixo dela.
        // O título e o botão dizem só "Encerrar {app}" — sem "à força": é o mesmo texto que
        // o menu já usa ("Finalizar tarefa"), e repetir "à força" nos dois lugares (título e
        // botão) era barulho, não informação nova.
        var yes = ConfirmWindow.Ask(this,
            $"Encerrar {item.Name}?",
            (many ? $"São {item.Windows.Count} janelas abertas. " : string.Empty) +
            "O programa é encerrado na hora, sem chance de salvar: o que estiver aberto e não " +
            "tiver sido gravado se perde.",
            accept: "Encerrar");

        if (yes) _model.KillAll(item);
    }

    /// <param name="gesture">Atalho mostrado à direita do item, quando existe um.</param>
    /// <param name="enabled">Falso deixa o item à vista, mas apagado.</param>
    internal static MenuItem Item(string header, Action action, string gesture = "", bool enabled = true)
    {
        var mi = new MenuItem { Header = header, InputGestureText = gesture, IsEnabled = enabled };
        mi.Click += (_, _) => action();
        return mi;
    }

    /// <summary>
    /// Abre a pasta dos atalhos fixados na barra de tarefas — e la que estao os .lnk
    /// de cada perfil do Chrome, com o argumento e o icone certos.
    /// </summary>
    private void PinShortcut()
    {
        var taskbar = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Escolha o atalho ou o programa",
            Filter = "Atalhos e programas (*.lnk;*.exe)|*.lnk;*.exe|Todos os arquivos (*.*)|*.*",
            InitialDirectory = Directory.Exists(taskbar) ? taskbar : Environment.GetFolderPath(
                Environment.SpecialFolder.DesktopDirectory)
        };

        if (dlg.ShowDialog() == true) _model?.PinShortcut(dlg.FileName);
    }

    /// <summary>
    /// As Configurações abertas e roladas até uma seção — o lápis do cartão de ferramentas. Com
    /// <paramref name="item"/>, o campo daquele item já em foco (o lápis de um aparelho bluetooth,
    /// o Renomear de um fixado).
    /// </summary>
    internal void OpenSettingsAt(string section, string? item = null)
    {
        OpenSettings();
        _settings?.ShowSection(section, item);
    }

    private void OpenSettings()
    {
        if (_settings is { IsVisible: true })
        {
            // ja aberto: traz para frente de verdade. So o Activate nao basta — a dock nao
            // ativa nada (WS_EX_NOACTIVATE), entao o painel ficava piscando atras da janela
            // em que a pessoa estava
            if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
            _settings.Activate();
            WindowService.Focus(new WindowInteropHelper(_settings).Handle);
            return;
        }

        // pergunta à barra de agora, e não à de quando abriu: desligar e religar a barra troca a janela
        _settings = new SettingsWindow(_config, k => _panel?.IsOnBar(k) ?? true);
        _settings.Closed += (_, _) => _settings = null;
        _settings.Show();

        // a dock nao ativa nada (WS_EX_NOACTIVATE), entao o painel abriria atras da
        // janela em que a pessoa estava trabalhando
        _settings.Activate();
        WindowService.Focus(new WindowInteropHelper(_settings).Handle);
    }

    private static string Trim(string s) => s.Length <= 60 ? s : s[..57] + "...";

    private void OnClosed(object? sender, EventArgs e)
    {
        _config.PropertyChanged -= OnConfigChanged;
        _config.Save();

        var hWnd = new WindowInteropHelper(this).Handle;
        UnregisterHotKey(hWnd, LauncherHotkeyId);
        for (var i = 0; i < 9; i++) UnregisterHotKey(hWnd, NumberHotkeyId + i);
        foreach (var id in HotkeyIds.Values.SelectMany(ids => ids)) UnregisterHotKey(hWnd, id);

        // as miniaturas seguram registros no compositor: soltar antes de sair
        _previewDelay.Stop();
        _previewClose.Stop();
        _thumbnails?.Close();

        _launcher?.CloseForReal();
        _panel?.Close();      // devolve a faixa de cima antes de sair
        _tiling?.Dispose();
        _reminders?.Dispose();
        _model?.Dispose();
        _appBar?.Dispose();   // devolve a area de trabalho ao tamanho normal
        _taskbar.Dispose();   // e a barra do Windows ao estado em que estava
        _shellPopups.Dispose();
        _desktopRaise?.Dispose();
        _strip?.Dispose();
        _wallpaper?.Dispose();   // o animado sai da área de trabalho; o papel do Windows fica
        _fullScreen.Dispose();

        // o log fica com o arquivo aberto enquanto a dock vive; aqui ele solta o handle. Não há
        // nada pendente para salvar (cada linha vai ao disco na hora) — isto é só boa educação
        // com quem for ler o arquivo logo depois
        Log.Close();
    }
}
