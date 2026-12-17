using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using WinDock.Services;
using static WinDock.Interop.Native;

namespace WinDock.Tests;

/// <summary>
/// Quatro papéis no mesmo exe: sem argumento, abre a área oculta e mostra o resultado; "teste" roda o
/// TrayHost e confere; "shell" faz o explorer; "app" faz os programas com ícone.
/// </summary>
internal static class Program
{
    private const string Desktop = "windock-traycheck";
    private static readonly string Saida = Path.Combine(AppContext.BaseDirectory, "resultado.txt");
    private static StreamWriter? _saida;
    private static int _falhas;

    private static void Check(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok  " : "FALHA")} {nome}{(ok || detalhe == "" ? "" : "  -> " + detalhe)}");
        if (!ok) _falhas++;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        switch (args.FirstOrDefault())
        {
            case "shell": new Shell().CreateHandle(new CreateParams { ClassName = null, Caption = "shell" }); Application.Run(); return 0;
            case "app": Application.Run(new App(args[1])); return 0;
            case "teste":
                _saida = new StreamWriter(Saida, false, new UTF8Encoding(false)) { AutoFlush = true };
                Console.SetOut(_saida);
                try { Teste(); }
                catch (Exception ex) { Check("o teste não estourou", false, ex.ToString()); }
                Console.WriteLine(_falhas == 0 ? "\ntudo certo" : $"\n{_falhas} falha(s)");
                return _falhas == 0 ? 0 : 1;
        }

        Console.OutputEncoding = Encoding.UTF8;

        // a área aceita o programa comum também: sem isto ele não abre janela numa área de administrador
        ConvertStringSecurityDescriptorToSecurityDescriptor("D:(A;;GA;;;WD)S:(ML;;NW;;;LW)", 1, out var sd, 0);
        var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(), lpSecurityDescriptor = sd };
        if (CreateDesktop(Desktop, 0, 0, 0, 0x10000000, ref sa) == 0) { Console.WriteLine("a área oculta não abriu"); return 1; }

        File.Delete(Saida);
        using var teste = Abre("teste");
        if (!teste.WaitForExit(120_000)) { teste.Kill(); Console.WriteLine("passou do prazo"); }
        var texto = File.ReadAllText(Saida);
        Console.WriteLine(texto);
        return texto.Contains("tudo certo") ? 0 : 1;
    }

    private static void Teste()
    {
        using var shell = Abre("shell");
        Check("o explorer de mentira subiu", Espera(() => FindWindow("Shell_TrayWnd", null) != 0, 10_000));
        var doShell = FindWindow("Shell_TrayWnd", null);

        using var app = Abre("app um");
        Check("o programa registrou os 5 ícones no shell", Espera(() => Pede(doShell, Shell.Contar) == 5, 15_000), $"{Pede(doShell, Shell.Contar)}");
        var ctl = FindWindow(null, "app um");

        // ── entrar no meio do dia: os ícones já existem ──
        TrayHost.Start();
        Check("a janela nova passa à frente", Espera(() => FindWindow("Shell_TrayWnd", null) != doShell, 5_000));
        Check("Taskbar() continua achando a do Windows", Taskbar() == doShell);
        Check("os programas registram de novo quando a dock abre", Espera(() => TrayHost.Read().Count == 5, 5_000), Nomes());
        Check("o programa ouve 'sim' mesmo o shell já tendo o ícone", Espera(() => Pede(ctl, App.Respostas) == 5, 2_000), $"{Pede(ctl, App.Respostas)}");
        Check("o shell não ficou com ícone repetido", Pede(doShell, Shell.Contar) == 5);

        var icones = TrayHost.Read();
        Check("sem dica, o nome é o do programa", icones[0].Label == "TrayCheck", icones[0].Label);
        Check("com dica, a dica em uma linha", icones[1].Label == "Duplo — segunda linha", icones[1].Label);
        Check("todos com desenho e endereço", icones.All(i => i.Image is not null && i.Owner is not null));

        // ── repasse ──
        Check("a resposta do shell volta a quem perguntou (AppBar)", Pede(ctl, App.AppBar) == 42);
        Check("mudar a dica", Pede(ctl, App.MudarDica) == 1 && TrayHost.Read()[0].Label == "dica nova", Nomes());
        Check("a mudança chegou ao shell", Pede(doShell, Shell.TamanhoDaDica) == "dica nova".Length);
        Check("esconder", Pede(ctl, App.Esconder) == 1 && TrayHost.Read().Count == 4, Nomes());
        Check("mostrar de novo", Pede(ctl, App.Mostrar) == 1 && TrayHost.Read().Count == 5, Nomes());

        // ── cliques ──
        var onde = new POINT { X = 60, Y = 40 };
        TrayOwner Dono(int n) => TrayHost.Read()[n].Owner!;
        bool Aberta(int n) => IsWindowVisible(FindWindow(null, "tela " + n));
        long Clique(int n) { var r = Stopwatch.StartNew(); TrayHost.LeftClick(Dono(n), onde); return r.ElapsedMilliseconds; }

        var ms = Clique(0);
        Check("clique abre o que abre no primeiro", Aberta(0) && ms < 300, $"{ms} ms");
        Thread.Sleep(500);   // os ícones são do mesmo processo: a tela anterior ainda abrindo contaria como reação
        ms = Clique(1);
        Check("clique abre o que só abre no duplo", Espera(() => Aberta(1), 500), $"{ms} ms");
        Check("protocolo novo: o aviso pronto e o lugar do clique", Clique(2) < 300 && Aberta(2) && Pede(ctl, App.Lugar) == (40 << 16 | 60));
        Check("direito sem menu: a dock fica sabendo", !TrayHost.RightClick(Dono(0), onde));
        Check("direito com menu", TrayHost.RightClick(Dono(2), onde));
        Pede(ctl, App.FecharMenu);

        Clique(3);
        Check("alterna: aberto por um clique fica aberto", Aberta(3));
        Clique(3);
        Thread.Sleep(300);
        Check("alterna: fechado por um clique fica fechado", !Aberta(3));

        Clique(4);
        Check("mensagem do Windows não é enviada (o programa segue de pé)", IsWindow(Dono(4).Window) && !app.HasExited);

        // ── não atrapalhar quem procura a barra ──
        var nossa = FindWindow("Shell_TrayWnd", null);
        ShowWindow(nossa, SW_SHOW);
        Check("mandada aparecer, não aparece", !IsWindowVisible(nossa));
        GetWindowRect(doShell, out var dela);
        GetWindowRect(nossa, out var minha);
        Check("está no lugar da do Windows", dela.Equals(minha) && dela.Width > 0, $"{minha.Left},{minha.Top} {minha.Width}x{minha.Height}");
        Check("tem a lista de botões dela", GetProp(nossa, "TaskbandHWND") == 777);
        Pede(doShell, Shell.Subir);
        Check("o shell passou à frente: volta em meio segundo", Espera(() => FindWindow("Shell_TrayWnd", null) == nossa, 500));

        // ── o shell travado não prende o programa ──
        PostMessage(doShell, Shell.Travar, 0, 0);
        Thread.Sleep(100);
        var relogio = Stopwatch.StartNew();
        Pede(ctl, App.MudarDica);
        Check("shell travado: o programa é solto no prazo", relogio.ElapsedMilliseconds < 4_200, $"{relogio.ElapsedMilliseconds} ms");
        Espera(() => Pede(doShell, Shell.Contar) == 5, 10_000);

        // ── programa comum, com a dock de administrador ──
        if (Environment.IsPrivilegedProcess)
        {
            using var comum = AbreComum("app comum");
            Check("programa comum: os ícones chegam", Espera(() => TrayHost.Read().Count == 10, 15_000), Nomes());
            Check("programa comum: chegam ao shell também", Pede(doShell, Shell.Contar) == 10);
            comum.Kill();
            comum.WaitForExit();
            Check("programa encerrado à força some da lista", Espera(() => TrayHost.Read().Count == 5, 2_000), Nomes());
        }
        else Console.WriteLine("--   programa comum: só num terminal de administrador");

        // ── o shell renasce, com a dock no meio ──
        shell.Kill();
        shell.WaitForExit();
        Check("sem shell, a janela da dock sai do lugar dele", Espera(() => FindWindow("Shell_TrayWnd", null) == 0, 1_000));
        Check("e o programa ouve 'não' e pode tentar de novo", Pede(ctl, App.MudarDica) == 0);
        using var outro = Abre("shell");
        Check("o shell novo é achado", Espera(() => Taskbar() != 0, 10_000));
        Check("a dock volta à frente dele", Espera(() => FindWindow("Shell_TrayWnd", null) != Taskbar(), 2_000));
        Check("e ele recebe os ícones", Espera(() => Pede(Taskbar(), Shell.Contar) == 5, 5_000), $"{Pede(Taskbar(), Shell.Contar)}");
        Check("sem repetir nenhum aqui", TrayHost.Read().Count == 5, Nomes());

        // ── sair ──
        TrayHost.Stop();
        Check("a dock saiu: todos acham a do Windows", FindWindow("Shell_TrayWnd", null) == Taskbar() && Pede(ctl, App.MudarDica) == 1);
        TrayHost.Start();
        Check("ligar de novo funciona", Espera(() => TrayHost.Read().Count == 5, 5_000), Nomes());
        Check("tirar o ícone", Pede(ctl, App.Tirar) == 1 && TrayHost.Read().Count == 4, Nomes());
        TrayHost.Stop();

        app.Kill();
        outro.Kill();
    }

    private static string Nomes() => string.Join(" | ", TrayHost.Read().Select(i => i.Label));

    private static nint Pede(nint janela, uint pedido) =>
        SendMessageTimeout(janela, pedido, 0, 0, 0, 8_000, out var r) != 0 ? r : -1;

    private static bool Espera(Func<bool> pronto, int ms)
    {
        var relogio = Stopwatch.StartNew();
        while (!pronto()) { if (relogio.ElapsedMilliseconds > ms) return false; Thread.Sleep(20); }
        return true;
    }

    // ── o explorer de mentira ──

    private sealed class Shell : NativeWindow
    {
        internal const uint Contar = 0x8001, TamanhoDaDica = 0x8002, Subir = 0x8003, Travar = 0x8004;
        private static readonly WndProcDelegate Proc = Barra;
        private static readonly HashSet<(uint, uint)> Icones = new();
        private static nint _dica;

        public override void CreateHandle(CreateParams cp)
        {
            var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpszClassName = "Shell_TrayWnd", lpfnWndProc = Proc };
            RegisterClassEx(ref wc);
            var barra = CreateWindowEx((uint)WS_EX_TOPMOST, "Shell_TrayWnd", "", WS_POPUP, 0, 0, 900, 32, 0, 0, 0, 0);
            SetProp(barra, "TaskbandHWND", 777);
            ChangeWindowMessageFilterEx(barra, 0x4A, MSGFLT_ALLOW, 0);
        }

        private static nint Barra(nint h, uint m, nint w, nint l)
        {
            switch (m)
            {
                case Contar: return Icones.Count;
                case TamanhoDaDica: return _dica;
                case Subir: SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); return 1;
                case Travar: Thread.Sleep(4_500); return 1;
                case 0x4A:
                    var tipo = Marshal.ReadIntPtr(l);
                    var dados = Marshal.ReadIntPtr(l, 16);
                    if (tipo == 0) return 42;
                    var chave = ((uint)Marshal.ReadInt32(dados, 12), (uint)Marshal.ReadInt32(dados, 16));
                    switch (Marshal.ReadInt32(dados, 4))
                    {
                        case 0: return Icones.Add(chave) ? 1 : 0;   // como o explorer: o repetido ouve "não"
                        case 1:
                            if ((Marshal.ReadInt32(dados, 20) & 4) != 0) _dica = Marshal.PtrToStringUni(dados + 32)!.Length;
                            return Icones.Contains(chave) ? 1 : 0;
                        case 2: return Icones.Remove(chave) ? 1 : 0;
                        default: return 1;
                    }
            }
            return DefWindowProc(h, m, w, l);
        }
    }

    // ── os programas de mentira ──

    private sealed class App : Form
    {
        internal const int Respostas = 0x8001, AppBar = 0x8002, MudarDica = 0x8003, Esconder = 0x8004, Mostrar = 0x8005,
                           Lugar = 0x8006, FecharMenu = 0x8007, Tirar = 0x8009;
        private const int Retorno = 0x2422;   // a do TRzTrayIcon
        private static readonly int TaskbarCreated = (int)RegisterWindowMessage("TaskbarCreated");

        private readonly Form[] _telas = Enumerable.Range(0, 5).Select(n => new Form { Text = "tela " + n, ShowInTaskbar = false }).ToArray();
        private int _respostas, _lugar;

        public App(string nome) { Text = "app " + nome; _ = Handle; Todos(); }

        protected override void SetVisibleCore(bool value) => base.SetVisibleCore(false);

        // 0: abre no primeiro clique, sem menu nem dica (o Master); 1: só no duplo (o Backup);
        // 2: protocolo 4, com menu; 3: alterna no soltar; 4: pede uma mensagem do Windows (WM_CLOSE)
        private bool Icone(uint acao, int n, uint flags, string dica = "", uint estado = 0)
        {
            var d = new NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = Handle, uID = (uint)(100 + n), uFlags = flags,
                uCallbackMessage = n == 4 ? 0x10 : (uint)(Retorno + n), hIcon = SystemIcons.Application.Handle,
                szTip = dica, szInfo = "", szInfoTitle = "", dwState = estado, dwStateMask = 1, uVersion = 4
            };
            return Shell_NotifyIcon(acao, ref d);
        }

        private void Todos()
        {
            string[] dicas = ["", "Duplo\nsegunda linha", "Novo", "Alterna", "Suspeito"];
            for (var n = 0; n < 5; n++)
            {
                if (Icone(0, n, n == 0 ? 3u : 7u, dicas[n])) _respostas++;
                if (n == 2) Icone(4, n, 0);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == TaskbarCreated) { _respostas = 0; Todos(); return; }

            var evento = (int)m.LParam & 0xFFFF;
            switch (m.Msg)
            {
                case Respostas: m.Result = _respostas; return;
                case AppBar: m.Result = Copia(); return;
                case MudarDica: m.Result = Icone(1, 0, 4, "dica nova") ? 1 : 0; return;
                case Esconder: m.Result = Icone(1, 3, 8, "", 1) ? 1 : 0; return;
                case Mostrar: m.Result = Icone(1, 3, 8) ? 1 : 0; return;
                case Lugar: m.Result = _lugar; return;
                case FecharMenu: EndMenu(); return;
                case Tirar: m.Result = Icone(2, 4, 0) ? 1 : 0; return;

                case Retorno when evento == 0x201: _telas[0].Show(); return;
                case Retorno + 1 when evento == 0x203: _telas[1].Show(); return;
                case Retorno + 2 when evento == 0x400: _lugar = (int)m.WParam; _telas[2].Show(); return;
                case Retorno + 2 when evento == 0x7B:
                    var menu = CreatePopupMenu();
                    AppendMenu(menu, 0, 1, "Sair");
                    BeginInvoke(() => TrackPopupMenu(menu, 0, 60, 40, 0, Handle, 0));
                    return;
                case Retorno + 3 when evento == 0x202: _telas[3].Visible = !_telas[3].Visible; return;
            }
            base.WndProc(ref m);
        }

        private nint Copia()
        {
            var c = new COPYDATASTRUCT { cbData = 8, lpData = Marshal.AllocHGlobal(8) };
            var p = Marshal.AllocHGlobal(Marshal.SizeOf(c));
            Marshal.StructureToPtr(c, p, false);
            return SendMessageTimeout(FindWindow("Shell_TrayWnd", null), 0x4A, Handle, p, 0, 5_000, out var r) != 0 ? r : -1;
        }
    }

    // ── abrir processos na área oculta ──

    private static STARTUPINFO NaOculta() => new() { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = "WinSta0\\" + Desktop };
    private static StringBuilder Linha(string papel) => new($"\"{Environment.ProcessPath}\" {papel}");

    private static Process Abre(string papel)
    {
        var si = NaOculta();
        if (!CreateProcess(null, Linha(papel), 0, 0, false, 0x08000000, 0, null, ref si, out var pi))
            throw new InvalidOperationException($"'{papel}' não abriu ({Marshal.GetLastWin32Error()})");
        return Process.GetProcessById(pi.dwProcessId);
    }

    /// <summary>Com a permissão do explorer, que é a de um programa comum.</summary>
    private static Process AbreComum(string papel)
    {
        var si = NaOculta();
        OpenProcessToken(Process.GetProcessesByName("explorer")[0].Handle, 0x2 | 0x8, out var token);
        DuplicateTokenEx(token, 0x2000000, 0, 2, 1, out var copia);
        if (!CreateProcessWithTokenW(copia, 0, null, Linha(papel), 0x08000000, 0, null, ref si, out var pi))
            throw new InvalidOperationException($"'{papel}' comum não abriu ({Marshal.GetLastWin32Error()})");
        return Process.GetProcessById(pi.dwProcessId);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES { public int nLength; public nint lpSecurityDescriptor; public int bInheritHandle; }

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public nint dwData; public int cbData; public nint lpData; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb; public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public nint lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public nint hProcess, hThread; public int dwProcessId, dwThreadId; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize; public nint hWnd; public uint uID, uFlags, uCallbackMessage; public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public nint hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint acao, ref NOTIFYICONDATA dados);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateDesktop(string nome, nint a, nint b, int flags, uint acesso, ref SECURITY_ATTRIBUTES sa);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint GetProp(nint h, string nome);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(nint h, string nome, nint valor);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(nint menu, uint flags, nint id, string texto);
    [DllImport("user32.dll")] private static extern bool TrackPopupMenu(nint menu, uint flags, int x, int y, int r, nint h, nint rc);
    [DllImport("user32.dll")] private static extern bool EndMenu();
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string texto, int rev, out nint sd, nint tam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CreateProcess(string? app, StringBuilder linha, nint pa, nint ta, bool herda, int flags, nint env, string? pasta, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CreateProcessWithTokenW(nint token, int logon, string? app, StringBuilder linha, int flags, nint env, string? pasta, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("advapi32.dll")] private static extern bool OpenProcessToken(nint processo, uint acesso, out nint token);
    [DllImport("advapi32.dll")] private static extern bool DuplicateTokenEx(nint token, uint acesso, nint sa, int nivel, int tipo, out nint copia);
}
