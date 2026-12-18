using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows;
using System.Windows.Interop;
using static WinDock.Interop.Native;

namespace WinDock.Interop;

/// <summary>
/// Registra a janela como AppBar: o Windows encolhe a area de trabalho, entao nenhuma
/// janela maximizada fica por baixo da dock. Sem isso a dock so flutuaria por cima.
/// </summary>
public sealed class AppBar : IDisposable
{
    private readonly Window _window;
    private nint _hWnd;
    private uint _callbackMessage;
    private uint _taskbarCreated;
    private bool _registered;
    private bool _reserving = true;

    /// <summary>Se o shell guarda uma faixa nossa agora: pedida num <c>ABM_SETPOS</c> e ainda não
    /// devolvida. É o que diz ao <see cref="UpdatePosition"/> que há o que soltar quando a reserva
    /// é desligada.</summary>
    private bool _holding;

    /// <summary>Altura (ou largura) reservada, em pixels fisicos.</summary>
    public int Thickness { get; private set; } = 38;
    public DockEdge Edge { get; private set; } = DockEdge.Bottom;

    /// <summary>Faixa que a janela ocupa, em pixels fisicos.</summary>
    internal RECT Bounds { get; private set; }

    /// <summary>Disparado quando o shell muda o layout e a dock precisa se reposicionar.</summary>
    public event Action? PositionChanged;

    public AppBar(Window window) => _window = window;

    /// <summary>
    /// Ignora as outras AppBars ao se posicionar. A barra de tarefas do Windows continua
    /// registrada mesmo escondida por nos, e o shell empurraria esta barra para baixo dela
    /// — 32 pixels de terra de ninguem entre o topo da tela e a barra, que ainda por cima
    /// engoliriam os cliques.
    /// </summary>
    public bool IgnoreOtherBars { get; set; }

    /// <summary>
    /// Ignora <b>só</b> a barra de tarefas do Windows ao se posicionar — o da dock, com a barra
    /// nativa escondida. As outras barras continuam valendo: a de cima do próprio WinDock e a de
    /// qualquer outro programa. Veja <see cref="Services.BarGeometry.WithoutTaskbar"/>.
    /// </summary>
    public bool IgnoreTaskbar { get; set; }

    /// <summary>
    /// A espessura da barra de cima do WinDock agora, ou zero sem ela — o piso de quem usa o
    /// <see cref="IgnoreTaskbar"/>. Perguntada na hora de posicionar, e não guardada: a barra de
    /// cima é criada depois da dock e some com uma opção.
    /// </summary>
    public Func<int>? TopReserve { get; set; }

    /// <summary>O monitor em que uma faixa está, pelo centro dela.</summary>
    internal static nint MonitorOf(RECT faixa) => MonitorFromPoint(
        new POINT { X = faixa.Left + faixa.Width / 2, Y = faixa.Top + faixa.Height / 2 },
        MONITOR_DEFAULTTONEAREST);

    public void Register(DockEdge edge, int thickness, bool reserveSpace)
    {
        _hWnd = new WindowInteropHelper(_window).Handle;
        if (_hWnd == 0) throw new InvalidOperationException("a janela ainda nao tem handle");

        Edge = edge;
        Thickness = thickness;
        _reserving = reserveSpace;
        _callbackMessage = RegisterWindowMessage("WinDockAppBarMessage");

        // A dock roda como administrador e o explorer não: sem a licença, o aviso de que ele
        // renasceu é descartado no caminho e a faixa nunca volta a ser pedida. O mesmo com o aviso
        // de mudança nas barras (ABN_POSCHANGED): medido em 18/12/2026, não chegava nenhum.
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        ChangeWindowMessageFilterEx(_hWnd, _taskbarCreated, MSGFLT_ALLOW, 0);
        ChangeWindowMessageFilterEx(_hWnd, _callbackMessage, MSGFLT_ALLOW, 0);

        New();
        HwndSource.FromHwnd(_hWnd)?.AddHook(WndProc);
        UpdatePosition();
    }

    private void New()
    {
        var data = new APPBARDATA
        {
            cbSize = Marshal.SizeOf<APPBARDATA>(),
            hWnd = _hWnd,
            uCallbackMessage = _callbackMessage
        };
        AppBarMessage(ABM_NEW, ref data);
        _registered = true;
        _holding = false;   // registro novo: o shell ainda não tem faixa nenhuma nossa
    }

    /// <summary>
    /// Devolve ao shell a faixa que ele guardava para esta barra, e continua registrada.
    ///
    /// Desligar "Reservar a faixa" com a dock aberta só deixava de <b>pedir</b> a faixa: o shell
    /// ficava com a última que tinha recebido, e a área de trabalho seguia encolhida até a dock
    /// ser fechada — a opção não fazia nada na hora. Com a barra do Windows escondida na mesma
    /// borda era pior: o <c>TaskbarService</c> já não tinha o limite da dock, somava a altura da
    /// barra por cima da faixa presa, e a área útil terminava num lugar que não era nem a reserva
    /// nem a tela inteira (revisão de 12/11/2026).
    ///
    /// Sai e entra de novo, em vez de pedir uma faixa vazia: o estado que fica é exatamente o de
    /// quem abriu a dock com a reserva desligada — registrada, para continuar recebendo os avisos
    /// do shell (troca de resolução, explorer que renasce), e sem faixa.
    /// </summary>
    private void Release()
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = _hWnd };
        AppBarMessage(ABM_REMOVE, ref data);
        New();
    }

    public void Resize(DockEdge edge, int thickness, bool reserveSpace)
    {
        Edge = edge;
        Thickness = thickness;
        _reserving = reserveSpace;
        if (_registered) UpdatePosition();
    }

    /// <summary>
    /// Pergunta ao shell onde a barra cabe (ABM_QUERYPOS: outras AppBars ja registradas
    /// podem empurrar a nossa) e so entao fixa a posicao.
    /// </summary>
    public void UpdatePosition()
    {
        if (!_registered) return;

        var screen = ScreenBounds();
        var data = new APPBARDATA
        {
            cbSize = Marshal.SizeOf<APPBARDATA>(),
            hWnd = _hWnd,
            uEdge = (uint)Edge,
            rc = screen
        };

        Snap(ref data.rc);
        var desired = data.rc;   // onde queremos ficar, encostado na borda do monitor

        if (_reserving)
        {
            // ABM_QUERYPOS: as AppBars ja registradas podem empurrar a nossa. Quem ignora
            // (a barra de cima, quando a do Windows esta escondida) pula a pergunta.
            if (!IgnoreOtherBars) AppBarMessage(ABM_QUERYPOS, ref data);
            Snap(ref data.rc);

            // com a barra do Windows escondida, só o empurrão dela é desfeito: a pergunta acima
            // continua valendo para a barra de cima e para a barra de qualquer outro programa
            var semABarra = IgnoreTaskbar && !IgnoreOtherBars;
            if (semABarra)
                data.rc = Services.BarGeometry.WithoutTaskbar(data.rc, desired, screen, TaskbarOnMyMonitor(),
                                                              Edge, Thickness, TopReserve?.Invoke() ?? 0);
            var pedido = data.rc;

            AppBarMessage(ABM_SETPOS, ref data);
            _holding = true;
            Services.Log.Trace($"'{_window.Title}' pediu a faixa ({pedido.Left},{pedido.Top})-({pedido.Right},{pedido.Bottom}) ao shell");
            Snap(ref data.rc);   // o shell tambem mexe no retangulo aqui

            // o SETPOS avisa o shell da faixa que ocupamos, mas quem ignora as outras
            // barras fica onde pediu: senao a resposta do shell traria de volta o empurrao
            if (IgnoreOtherBars) data.rc = desired;
            else if (semABarra) data.rc = pedido;
        }
        else if (_holding)
        {
            // a reserva foi desligada com a faixa ainda no shell: ela é devolvida, uma vez
            Release();
        }

        // sem isto, um retangulo torto devolvido pelo shell viraria largura negativa e
        // derrubaria a janela na hora de aplicar
        if (data.rc.Width <= 0 || data.rc.Height <= 0) data.rc = screen;

        Bounds = data.rc;

        var dpi = VisualTreeHelper.GetDpi(_window);
        _window.Left   = data.rc.Left   / dpi.DpiScaleX;
        _window.Top    = data.rc.Top    / dpi.DpiScaleY;
        _window.Width  = data.rc.Width  / dpi.DpiScaleX;
        _window.Height = data.rc.Height / dpi.DpiScaleY;
    }

    /// <summary>
    /// A barra de tarefas do Windows que está no monitor desta barra — a principal ou a de uma
    /// tela secundária —, ou vazio se não houver. Só leitura de retângulo: não manda mensagem ao
    /// explorer, que pode estar travado.
    /// </summary>
    private RECT TaskbarOnMyMonitor()
    {
        var meu = MonitorFromWindow(_hWnd, MONITOR_DEFAULTTOPRIMARY);
        RECT achada = default;

        void Olhar(nint barra)
        {
            if (barra != 0 && MonitorFromWindow(barra, MONITOR_DEFAULTTONEAREST) == meu &&
                GetWindowRect(barra, out var r)) achada = r;
        }

        Olhar(Taskbar());

        nint outra = 0;
        while ((outra = FindWindowEx(0, outra, "Shell_SecondaryTrayWnd", null)) != 0) Olhar(outra);

        return achada;
    }

    /// <summary>Encosta o retangulo na borda escolhida, com a espessura pedida.</summary>
    private void Snap(ref RECT rc)
    {
        switch (Edge)
        {
            case DockEdge.Top:    rc.Bottom = rc.Top + Thickness; break;
            case DockEdge.Bottom: rc.Top = rc.Bottom - Thickness; break;
            case DockEdge.Left:   rc.Right = rc.Left + Thickness; break;
            case DockEdge.Right:  rc.Left = rc.Right - Thickness; break;
        }
    }

    /// <summary>Limites fisicos do monitor onde a dock esta (nao a area de trabalho).</summary>
    private RECT ScreenBounds()
    {
        var mon = MonitorFromWindow(_hWnd, MONITOR_DEFAULTTOPRIMARY);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (mon != 0 && GetMonitorInfo(mon, ref info)) return info.rcMonitor;
        return new RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        // O explorer caiu e voltou: o novo não sabe das AppBars do anterior, e a área de
        // trabalho volta a incluir a faixa da dock — as janelas maximizadas passavam por baixo
        // dela até a dock ser reaberta (27/10/2026, explorer reiniciado pelo Winlogon às 10:45).
        // A barra de cima escapava só porque o TaskbarService segura o topo por conta própria.
        if (msg == (int)_taskbarCreated && _registered)
        {
            Services.Log.Write($"o explorer reiniciou; a faixa de '{_window.Title}' ({Thickness} px) foi pedida de novo");
            New();
            UpdatePosition();
            PositionChanged?.Invoke();
            return 0;
        }

        if (msg == (int)_callbackMessage && (uint)wParam == ABN_POSCHANGED)
        {
            Services.Log.Trace($"o shell avisou '{_window.Title}' de mudança nas barras (ABN_POSCHANGED)");
            UpdatePosition();
            PositionChanged?.Invoke();
            handled = true;
        }
        return 0;
    }

    public void Dispose()
    {
        if (!_registered) return;
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = _hWnd };
        AppBarMessage(ABM_REMOVE, ref data);
        _registered = false;
    }
}
