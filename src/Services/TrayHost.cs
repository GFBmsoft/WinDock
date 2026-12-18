using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using static WinDock.Interop.Native;

namespace WinDock.Services;

/// <summary>
/// Recebe os ícones da bandeja direto dos programas, no mesmo lugar em que o Windows os recebe.
///
/// <para><b>Como funciona.</b> O <c>Shell_NotifyIcon</c> de cada programa procura a janela de
/// classe <c>Shell_TrayWnd</c> e manda o ícone num <c>WM_COPYDATA</c>. Aqui existe uma janela dessa
/// classe, nunca visível, acima da do Windows: ela anota o ícone (desenho, dica e o endereço em que
/// o programa quer ouvir os cliques) e repassa a mensagem, inteira, ao explorer. O clique vira uma
/// mensagem ao programa, sem abrir o painel de ícones ocultos: 10 a 25 ms, sem tirar o foco de
/// ninguém, e o menu do botão direito nasce onde a pessoa clicou. É a técnica do ManagedShell
/// (RetroBar); o <see cref="TrayService"/>, pelo painel do Windows, fica de reserva.</para>
///
/// <para><b>Por que o repasse é sagrado.</b> Com esta janela de pé, todo ícone e toda AppBar do
/// sistema passam por ela. Por isso a thread é só dela, o explorer tem prazo para responder, e quem
/// procura a barra do Windows na dock usa o <c>Taskbar()</c>, que pula esta. Se a dock morrer, a
/// janela some com ela e os programas voltam a achar a do Windows, que tem todos os ícones.</para>
/// </summary>
internal static class TrayHost
{
    private const string TrayClass = "Shell_TrayWnd";

    /// <summary>De quanto em quanto tempo se confere se a janela ainda é a primeira da classe.</summary>
    private const uint KeepEvery = 200;

    /// <summary>Quanto o explorer tem para responder a um repasse: quem espera é o programa dono.</summary>
    private const uint ForwardWait = 3000;

    /// <summary>Quanto se espera o programa reagir a um clique antes de concluir que não vai.</summary>
    private static readonly TimeSpan Reaction = TimeSpan.FromMilliseconds(600);

    private sealed class Entry
    {
        public nint Window;
        public uint Id, Pid, Message, Version;
        public Guid Guid;
        public string Tip = string.Empty, Program = string.Empty;
        public BitmapSource? Image;
        public bool Hidden;
    }

    private static readonly object Gate = new();
    private static readonly List<Entry> Icons = new();   // na ordem em que chegaram

    // num campo: a classe de janela guarda só o ponteiro, e o GC levaria o delegate
    private static readonly WndProcDelegate Proc = WndProc;

    private static Thread? _thread;
    private static uint _threadId;
    private static nint _window;

    public static void Start()
    {
        if (_thread is not null) return;

        _thread = new Thread(Run) { IsBackground = true, Name = "WinDock ícones" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public static void Stop()
    {
        if (_thread is null) return;

        // insiste: a thread que ainda está nascendo não tem fila, e o primeiro pedido se perderia
        for (var i = 0; i < 20; i++)
        {
            PostThreadMessage(Volatile.Read(ref _threadId), WM_QUIT, 0, 0);
            if (_thread.Join(50)) break;
        }
        _thread = null;
        lock (Gate) Icons.Clear();
    }

    private static void Run()
    {
        Volatile.Write(ref _threadId, GetCurrentThreadId());

        var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpszClassName = TrayClass, lpfnWndProc = Proc };
        RegisterClassEx(ref wc);   // na segunda vez a classe já existe, com este mesmo Proc

        var timer = SetTimer(0, 0, KeepEvery, 0);
        Keep();

        while (GetMessage(out var msg, 0, 0, 0) > 0)
        {
            if (msg.message == WM_TIMER && msg.hwnd == 0) Keep();
            else DispatchMessage(ref msg);
        }

        KillTimer(0, timer);
        Leave();
    }

    private static void Enter()
    {
        _window = CreateWindowEx((uint)(WS_EX_TOPMOST | WS_EX_TOOLWINDOW), TrayClass, "", WS_POPUP, 0, 0, 0, 0, 0, 0, 0, 0);
        if (_window == 0) return;   // a volta seguinte do relógio tenta de novo

        // A dock roda como administrador e os programas não: sem a licença o Windows descarta a
        // mensagem deles no caminho, e o ícone não chega nem aqui nem no explorer.
        // atalho: só esta é liberada; evoluir quando um script comum que manda WM_COMMAND à barra
        // do Windows (o WinMinimizeAll do AutoHotkey) fizer falta
        ChangeWindowMessageFilterEx(_window, WM_COPYDATA, MSGFLT_ALLOW, 0);
        Log.Trace("bandeja: recebendo os ícones direto dos programas");
    }

    private static void Leave()
    {
        if (_window != 0) DestroyWindow(_window);
        _window = 0;
    }

    /// <summary>
    /// Mantém a janela na frente da do Windows e parecida com ela: quem procura a barra para saber
    /// onde ela está lê o lugar certo, e o <c>ITaskbarList</c> dos programas (progresso e avisos no
    /// botão da barra) acha a lista de botões, que o Windows deixa numa propriedade da janela.
    ///
    /// Sem explorer (ele caiu, ou o logon ainda não chegou nele) a janela sai de cena: o novo sobe
    /// sem uma barra alheia no lugar da dele, e só depois ela volta.
    /// </summary>
    private static void Keep()
    {
        var real = Taskbar();
        if (real == 0) { Leave(); return; }

        var entrou = _window == 0;
        if (entrou) Enter();
        if (_window == 0) return;

        if (FindWindow(TrayClass, null) != _window)
            SetWindowPos(_window, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

        if (GetWindowRect(real, out var dela) && GetWindowRect(_window, out var minha) && !dela.Equals(minha))
            SetWindowPos(_window, 0, dela.Left, dela.Top, dela.Width, dela.Height, SWP_NOZORDER | SWP_NOACTIVATE);

        var botoes = GetProp(real, TaskbandProp);
        if (botoes != GetProp(_window, TaskbandProp)) SetProp(_window, TaskbandProp, botoes);

        if (entrou) AskIconsAgain();
    }

    /// <summary>
    /// Pede aos programas abertos que registrem o ícone de novo: é o aviso que o explorer manda
    /// quando renasce. Janela por janela, e não em broadcast, para pular as nossas (a dock pediria
    /// as faixas outra vez) e as do explorer.
    /// </summary>
    private static void AskIconsAgain()
    {
        var aviso = RegisterWindowMessage("TaskbarCreated");
        GetWindowThreadProcessId(Taskbar(), out var explorer);

        EnumWindows((janela, _) =>
        {
            GetWindowThreadProcessId(janela, out var pid);
            if (pid != (uint)Environment.ProcessId && pid != explorer) SendNotifyMessage(janela, aviso, 0, 0);
            return true;
        }, 0);
    }

    private static nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case WM_COPYDATA:
                var resposta = Forward(msg, wParam, lParam, out var respondeu);
                var novo = false;
                try { novo = Receive(lParam, aceito: resposta != 0); }
                catch (Exception ex) { Log.Write("bandeja: um ícone não pôde ser lido; o Windows já o recebeu", ex); }

                // O explorer recusa o ícone que ele já tem, e é o que acontece com todo mundo depois
                // do AskIconsAgain. O programa não pode ouvir esse "não": o componente de bandeja do
                // Delphi (TRzTrayIcon, o do Master) se desliga com ele e para de atualizar o ícone.
                return novo && respondeu ? 1 : resposta;

            // nunca aparece: um programa que mostre "a barra do Windows" mostraria uma faixa vazia
            case WM_WINDOWPOSCHANGING:
                Marshal.WriteInt32(lParam, WindowPosFlags, Marshal.ReadInt32(lParam, WindowPosFlags) & ~SWP_SHOWWINDOW);
                return 0;

            // O que os programas mandam de propósito à barra do Windows. De 0xC000 em diante são as
            // mensagens registradas, que vão a todas as janelas: o explorer já recebe a dele.
            case WM_CLOSE or WM_COMMAND or WM_SYSCOMMAND or WM_HOTKEY or (>= WM_USER and < 0xC000):
                return Forward(msg, wParam, lParam, out _);
        }

        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private static nint Forward(uint msg, nint wParam, nint lParam, out bool respondeu)
    {
        respondeu = false;
        var real = Taskbar();
        if (real == 0) return 0;   // sem explorer: o programa tenta de novo, como sempre fez

        if (!InSendMessage()) { PostMessage(real, msg, wParam, lParam); return 0; }

        // O bloco de memória de quem pergunta como AppBar vai como veio, sem ser aberto aqui: um bloco
        // forjado derruba quem o abre. Por isso a dock manda as dela direto (Native.AppBarMessage).
        // atalho: AppBar de outro programa de administrador fica sem resposta; evoluir quando um fizer falta
        respondeu = SendMessageTimeout(real, msg, wParam, lParam, SMTO_ABORTIFHUNG, ForwardWait, out var resposta) != 0;
        return respondeu ? (nint)resposta : 0;
    }

    /// <summary>Anota o que a mensagem diz de um ícone.</summary>
    /// <param name="aceito">O explorer disse sim. Vale para a mudança num ícone que não passou por
    /// aqui (o programa não ouviu o <see cref="AskIconsAgain"/>): se o Windows o tem, aprende-se agora.</param>
    /// <returns>Verdadeiro quando o programa está registrando um ícone.</returns>
    private static bool Receive(nint lParam, bool aceito)
    {
        var copia = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);

        // 1 é ícone; 0 (AppBar) e 3 (onde está o ícone) são assunto só do explorer. O tamanho é
        // conferido porque a mensagem pode vir de qualquer programa.
        if (copia.dwData != 1 || copia.cbData < NotifyDataOffset + Marshal.SizeOf<NOTIFYICONDATA32>()) return false;

        var acao = (uint)Marshal.ReadInt32(copia.lpData, sizeof(int));
        var dados = Marshal.PtrToStructure<NOTIFYICONDATA32>(copia.lpData + NotifyDataOffset);
        var guid = (dados.uFlags & NIF_GUID) != 0 ? dados.guidItem : Guid.Empty;

        lock (Gate)
        {
            var icone = Icons.Find(i => guid != Guid.Empty ? i.Guid == guid
                                                           : i.Window == (nint)dados.hWnd && i.Id == dados.uID);
            switch (acao)
            {
                case NIM_DELETE:
                    if (icone is not null) Icons.Remove(icone);
                    return false;

                case NIM_SETVERSION:
                    if (icone is not null) icone.Version = dados.uVersion;
                    return false;

                case NIM_ADD:
                case NIM_MODIFY when icone is null && aceito && (dados.uFlags & NIF_MESSAGE) != 0:
                    if (icone is null) Icons.Add(icone = new Entry { Guid = guid });
                    icone.Window = (nint)dados.hWnd;   // o mesmo GUID volta em outra janela quando o programa reabre
                    icone.Id = dados.uID;
                    GetWindowThreadProcessId(icone.Window, out icone.Pid);
                    icone.Program = ProgramOf(icone.Pid);
                    Log.Trace($"bandeja: ícone de '{icone.Program}' recebido (mensagem 0x{dados.uCallbackMessage:X})");
                    break;

                case NIM_MODIFY when icone is not null: break;
                default: return false;
            }

            if ((dados.uFlags & NIF_MESSAGE) != 0) icone.Message = dados.uCallbackMessage;
            if ((dados.uFlags & NIF_TIP) != 0) icone.Tip = TrayIcon.CleanName(dados.szTip);
            if ((dados.uFlags & NIF_STATE) != 0 && (dados.dwStateMask & NIS_HIDDEN) != 0)
                icone.Hidden = (dados.dwState & NIS_HIDDEN) != 0;
            // copiado já: o programa pode destruir o desenho assim que esta chamada voltar
            if ((dados.uFlags & NIF_ICON) != 0) icone.Image = ImageOf((nint)dados.hIcon);
        }

        return acao == NIM_ADD;
    }

    private static string ProgramOf(uint pid)
    {
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch { return string.Empty; }
    }

    private static BitmapSource? ImageOf(nint hIcon)
    {
        if (hIcon == 0) return null;
        try
        {
            var imagem = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            imagem.Freeze();
            return imagem;
        }
        catch (Exception ex) { Log.Trace($"bandeja: desenho ilegível — {ex.Message}"); return null; }
    }

    /// <summary>
    /// Os ícones de agora, sem custo. Programa que morreu sem tirar o ícone sai aqui. Os do explorer
    /// ficam de fora: rede, volume e remoção de dispositivo já são itens da barra.
    /// </summary>
    public static IReadOnlyList<TrayIcon> Read()
    {
        lock (Gate)
        {
            Icons.RemoveAll(i => { GetWindowThreadProcessId(i.Window, out var pid); return pid == 0 || pid != i.Pid; });

            return Icons
                .Where(i => !i.Hidden && !i.Program.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                .Select((i, n) => new TrayIcon(n, i.Tip.Length > 0 ? i.Tip : i.Program, i.Image)
                {
                    Owner = new TrayOwner(i.Window, i.Id, i.Message, i.Version)
                })
                .ToList();
        }
    }

    // ── acionar ─────────────────────────────────────────────

    /// <summary>
    /// O clique esquerdo. Há programa que só abre no duplo clique (é o padrão do TRzTrayIcon do
    /// Delphi), e o cartão já se fechou no primeiro: se ele não reagiu e está livre, o segundo
    /// clique é completado aqui.
    /// </summary>
    public static void LeftClick(TrayOwner dono, POINT onde)
    {
        if (Reacts(dono, onde, WM_LBUTTONDOWN, WM_LBUTTONUP, NIN_SELECT)) return;

        // ocupado é quem ainda está tratando o primeiro clique: um segundo desfaria o que ele abriu
        if (SendMessageTimeout(dono.Window, WM_NULL, 0, 0, SMTO_ABORTIFHUNG, 100, out _) == 0) return;
        Send(dono, onde, WM_LBUTTONDBLCLK, WM_LBUTTONUP);
    }

    /// <summary>O clique direito.</summary>
    /// <returns>Falso quando o programa não abriu menu nenhum.</returns>
    public static bool RightClick(TrayOwner dono, POINT onde) =>
        Reacts(dono, onde, WM_RBUTTONDOWN, WM_RBUTTONUP, WM_CONTEXTMENU);

    /// <summary>
    /// Manda o gesto e espera o programa fazer alguma coisa: abrir ou fechar uma janela (o menu é
    /// uma), ou vir para a frente.
    /// </summary>
    private static bool Reacts(TrayOwner dono, POINT onde, uint apertar, uint soltar, uint aviso)
    {
        GetWindowThreadProcessId(dono.Window, out var pid);
        var antes = VisibleWindowsOf(pid);
        var naFrente = InFront(pid);

        // da versão 3 em diante o Windows manda também o aviso pronto, e há quem só ouça ele
        if (!(dono.Version >= 3 ? Send(dono, onde, apertar, soltar, aviso) : Send(dono, onde, apertar, soltar))) return false;

        var relogio = Stopwatch.StartNew();
        while (relogio.Elapsed < Reaction)
        {
            Thread.Sleep(15);
            if (InFront(pid) != naFrente || !VisibleWindowsOf(pid).SetEquals(antes)) return true;
        }
        return false;
    }

    private static bool Send(TrayOwner dono, POINT onde, params uint[] eventos)
    {
        // A mensagem é escolhida pelo programa, e a dock a manda como administrador. Abaixo de
        // WM_USER ela seria um comando do Windows (fechar, por exemplo) numa janela à escolha dele.
        if (dono.Message < WM_USER || !IsWindow(dono.Window))
        {
            Log.Write($"bandeja: clique não enviado (janela {dono.Window:X}, mensagem 0x{dono.Message:X})");
            return false;
        }

        // quem recebeu o clique foi a dock: é ela que passa ao programa o direito de vir para a frente
        GetWindowThreadProcessId(dono.Window, out var pid);
        AllowSetForegroundWindow((int)pid);

        foreach (var evento in eventos)
        {
            var (w, l) = dono.Version >= 4
                ? (Pack(onde.X, onde.Y), Pack((int)evento, (int)dono.Id))
                : ((nint)dono.Id, (nint)evento);
            if (!PostMessage(dono.Window, dono.Message, w, l)) return false;
        }
        return true;
    }

    private static nint Pack(int baixo, int alto) => (nint)(uint)((baixo & 0xFFFF) | (alto << 16));

    private static bool InFront(uint pid)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var frente);
        return frente == pid;
    }

    private static HashSet<nint> VisibleWindowsOf(uint pid)
    {
        var achadas = new HashSet<nint>();
        EnumWindows((janela, _) =>
        {
            GetWindowThreadProcessId(janela, out var dono);
            if (dono == pid && IsWindowVisible(janela)) achadas.Add(janela);
            return true;
        }, 0);
        return achadas;
    }

    // ── o que só esta janela usa ─────────────────────────────

    private const string TaskbandProp = "TaskbandHWND";
    private const int NotifyDataOffset = 8;    // uma assinatura e a ação, antes dos dados do ícone
    private const int WindowPosFlags = 32;     // onde ficam as flags no WINDOWPOS de 64 bits

    private const uint WM_NULL = 0x0000, WM_QUIT = 0x0012, WM_WINDOWPOSCHANGING = 0x0046, WM_COPYDATA = 0x004A,
                       WM_CONTEXTMENU = 0x007B, WM_COMMAND = 0x0111, WM_SYSCOMMAND = 0x0112, WM_TIMER = 0x0113,
                       WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203,
                       WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205,
                       WM_USER = 0x0400, NIN_SELECT = WM_USER;

    private const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    private const uint NIF_MESSAGE = 0x01, NIF_ICON = 0x02, NIF_TIP = 0x04, NIF_STATE = 0x08, NIF_GUID = 0x20;
    private const uint NIS_HIDDEN = 1;
    private const int SWP_SHOWWINDOW = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public nint dwData; public int cbData; public nint lpData; }

    /// <summary>O <c>NOTIFYICONDATA</c> como ele viaja: identificadores de 32 bits, seja o programa de 32 ou de 64.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA32
    {
        public int cbSize;
        public uint hWnd, uID, uFlags, uCallbackMessage, hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public uint hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public nint hwnd; public uint message; public nint wParam, lParam; public uint time; public int ptX, ptY; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint GetProp(nint hWnd, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(nint hWnd, string name, nint data);
    [DllImport("user32.dll")] private static extern bool InSendMessage();
    [DllImport("user32.dll")] private static extern bool SendNotifyMessage(nint hWnd, uint msg, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, nint hWnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern nint DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern nint SetTimer(nint hWnd, nint id, uint elapse, nint callback);
    [DllImport("user32.dll")] private static extern bool KillTimer(nint hWnd, nint id);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint msg, nint wParam, nint lParam);
}
