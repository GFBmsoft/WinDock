using System.IO;
using System.Text;
using static WinDock.Interop.Native;

namespace WinDock.Services;

public sealed record TaskWindow(nint Handle, string Title, string ExePath, string Aumid, bool IsMinimized)
{
    /// <summary>
    /// Como as janelas sao agrupadas em botoes. O AppUserModelID vem primeiro porque e
    /// o que a barra de tarefas usa: dois perfis do Chrome rodam no mesmo processo e no
    /// mesmo .exe, e so o AUMID os separa.
    /// </summary>
    public string AppKey => string.IsNullOrEmpty(Aumid) ? ExePath.ToLowerInvariant() : Aumid;
}

/// <summary>
/// Descobre as janelas que valem um botao na dock e faz as acoes sobre elas.
/// O criterio e o mesmo do Alt+Tab: visivel, sem dono (ou pedindo botao mesmo com dono),
/// nao "tool window", nao cloaked.
/// </summary>
public static class WindowService
{
    public static List<TaskWindow> Enumerate()
    {
        var list = new List<TaskWindow>();
        var self = Environment.ProcessId;

        EnumWindows((hWnd, _) =>
        {
            if (!IsAltTabWindow(hWnd)) return true;

            GetWindowThreadProcessId(hWnd, out var pid);
            if (pid == self) return true;                     // a propria dock nao entra

            var exe = PathOf(hWnd, pid);
            if (string.IsNullOrEmpty(exe)) return true;

            list.Add(new TaskWindow(hWnd, TitleOf(hWnd), exe, AppUserModelId(hWnd), IsIconic(hWnd)));
            return true;
        }, 0);

        return list;
    }

    /// <summary>
    /// O executável de uma janela, guardado enquanto ela existir.
    ///
    /// A janela não troca de processo, e o processo não troca de executável — mas a pergunta era
    /// refeita para todas as janelas a cada varredura (de três em três segundos, e a cada janela
    /// que nasce ou muda de título), abrindo o processo de cada uma. Medido em 06/10/2026: era
    /// quase metade do <see cref="Enumerate"/>.
    ///
    /// A chave é o par janela + processo: um identificador de janela reaproveitado pelo Windows
    /// vem com outro processo, e não acha a resposta da janela que morreu.
    /// </summary>
    private static string PathOf(nint hWnd, uint pid)
    {
        lock (Paths)
        {
            if (Paths.TryGetValue((hWnd, pid), out var guardado)) return guardado;
        }

        var exe = ProcessPath(pid);
        if (exe.Length == 0) return exe;   // pode ser só o instante: o processo ainda subindo

        lock (Paths)
        {
            if (Paths.Count >= 512) Paths.Clear();   // janelas mortas se acumulam; recomeçar é barato
            Paths[(hWnd, pid)] = exe;
        }

        return exe;
    }

    private static readonly Dictionary<(nint, uint), string> Paths = new();

    /// <summary>O mesmo <see cref="TaskWindow"/> que o <see cref="Enumerate"/> montaria, mas de
    /// uma janela só. Serve a quem já tem o hwnd na mão (o mosaico, ao receber um evento) e só
    /// precisa saber de que app ela é — varrer a área de trabalho inteira pra achar uma janela
    /// que já se conhece é uma chamada ao Windows por janela aberta, dentro de coisas que
    /// acontecem a cada troca de foco. Devolve <c>null</c> quando o processo não se deixa
    /// consultar (elevado, ou já morrendo).</summary>
    public static TaskWindow? Describe(nint hWnd)
    {
        GetWindowThreadProcessId(hWnd, out var pid);
        var exe = ProcessPath(pid);
        if (string.IsNullOrEmpty(exe)) return null;

        return new TaskWindow(hWnd, TitleOf(hWnd), exe, AppUserModelId(hWnd), IsIconic(hWnd));
    }

    internal static bool IsAltTabWindow(nint hWnd)
    {
        if (!IsWindowVisible(hWnd)) return false;
        if (GetWindowTextLength(hWnd) == 0) return false;
        if (OwnedWithoutButton(hWnd)) return false;     // janelas-filhas/dialogos

        var ex = (long)GetWindowLongPtr(hWnd, GWL_EXSTYLE);
        if ((ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0) return false;

        // UWP mantem janelas "cloaked" vivas mas invisiveis: elas nao devem virar botao
        if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        if (IsGhost(hWnd)) return false;

        return true;
    }

    /// <summary>
    /// A janela "fantasma" que o Windows põe no lugar de uma janela que parou de atender — a do
    /// "(Não está respondendo)". É do sistema (processo <c>dwm</c>), nasce uns cinco segundos
    /// depois de o programa travar, com o mesmo título, e some quando ele volta.
    ///
    /// Não é janela de app nenhum, e a de verdade continua na lista enquanto a fantasma existe.
    /// Contada, ela virava uma janela <b>nova</b>: um bloco a mais no grid do mosaico, ao lado da
    /// original travada, ou uma janela centralizada com "abrir flutuando" ligado (rastro de
    /// 12/11/2026: <c>Refresh: entrando C0660 'WinDock teste vivo'</c> cinco segundos depois da
    /// janela de teste que não atendia). Antes disso não aparecia por um motivo ruim: a dock
    /// estava parada esperando a janela travada, e quando voltava a fantasma já tinha sumido.
    /// </summary>
    internal static bool IsGhost(nint hWnd) => ClassOf(hWnd) == "Ghost";

    /// <summary>
    /// A janela tem dono e não pede botão — um diálogo, um formulário secundário.
    ///
    /// É a regra da barra do Windows: janela com dono fica sem botão, a não ser que peça um com
    /// <see cref="WS_EX_APPWINDOW"/>. As Opções da Internet são o caso que faltava (26/10/2026):
    /// o <c>inetcpl.cpl</c> roda dentro do <c>rundll32</c>, que cria uma janela invisível e põe o
    /// diálogo como filho dela, com o pedido de botão. Recusando toda janela com dono, a dock
    /// simplesmente não mostrava esse diálogo aberto.
    /// </summary>
    internal static bool OwnedWithoutButton(nint hWnd) =>
        GetWindow(hWnd, GW_OWNER) != 0 &&
        ((long)GetWindowLongPtr(hWnd, GWL_EXSTYLE) & WS_EX_APPWINDOW) == 0;

    /// <summary>
    /// A classe da janela — o nome que o programa deu ao molde dela ao registrá-la no Windows.
    ///
    /// É o que separa janelas do mesmo executável: a caixa "0% concluído" do Explorer é
    /// <c>OperationStatusWindow</c>, enquanto uma pasta aberta é <c>CabinetWClass</c>. Sem isso,
    /// tirar a caixa de progresso do mosaico exigiria excluir o <c>explorer.exe</c> inteiro e
    /// levar junto todas as janelas de pasta.
    /// </summary>
    public static string ClassOf(nint hWnd)
    {
        var name = new StringBuilder(128);
        return GetClassName(hWnd, name, name.Capacity) > 0 ? name.ToString() : string.Empty;
    }

    private static string TitleOf(nint hWnd)
    {
        var len = GetWindowTextLength(hWnd);
        if (len == 0) return string.Empty;
        var sb = new StringBuilder(len + 1);
        GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string ProcessPath(uint pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == 0) return string.Empty;
        try
        {
            var size = 1024;
            var sb = new StringBuilder(size);
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : string.Empty;
        }
        finally { CloseHandle(h); }
    }

    /// <summary>
    /// Traz a janela para frente; se ja estiver em foco, minimiza (igual a barra do Windows).
    ///
    /// A pergunta "ela ja esta em foco?" é feita de **duas** fontes, e basta uma dizer que sim:
    /// o que o Windows responde agora e o que a dock guardou. Nenhuma das duas serve sozinha —
    /// e foi por confiar só na guardada que certos ícones fixados paravam de responder. O
    /// valor guardado congela sempre que uma janela nossa passa pelo primeiro plano (o menu, a
    /// busca, o painel: veja <c>DockModel.Foreground</c>), e com ele desatualizado o clique
    /// caía num vão sem saída: não era "em foco" o bastante para minimizar, e o
    /// <see cref="ForceForeground"/> desistia calado porque a janela já estava à frente. Duas
    /// vezes seguidas com o Windows Terminal, sem uma linha no log.
    /// </summary>
    /// <summary>
    /// <paramref name="window"/> é <paramref name="owner"/> ou pertence a ela pela cadeia de donos?
    ///
    /// É a pergunta que a barra do Windows faz para saber se o botão de um app está "em foco". O
    /// caso que a expôs foi um Delphi no estilo antigo (o PAFNFCe): o botão é da janela
    /// <c>TApplication</c> — visível, com título, altura zero e sem dono —, e quem fica em primeiro
    /// plano é o formulário, que tem essa <c>TApplication</c> como dona. Comparando só o
    /// identificador, as duas nunca batiam: o clique decidia sempre "trazer para frente" e nunca
    /// minimizava, e o ícone não acendia como ativo.
    ///
    /// A cadeia é seguida à mão, pelo <c>GW_OWNER</c>: o <c>GetAncestor(GA_ROOTOWNER)</c> devolveu
    /// o próprio formulário, medido nesse mesmo programa.
    /// </summary>
    public static bool BelongsTo(nint window, nint owner)
    {
        if (window == 0 || owner == 0) return false;

        // o limite só existe para uma cadeia circular, que o Windows não deveria deixar acontecer
        for (var (w, passos) = (window, 0); w != 0 && passos < 16; w = GetWindow(w, GW_OWNER), passos++)
            if (w == owner) return true;

        return false;
    }

    /// <summary>
    /// A thread dona da janela está atendendo mensagens agora?
    ///
    /// É a pergunta a fazer antes de qualquer chamada que <b>espera</b> a janela de outro
    /// programa: <c>SetWindowPos</c>, <c>ShowWindow</c>, <c>EndDeferWindowPos</c> e o
    /// <c>SetForegroundWindow</c> com o input anexado só voltam depois de a thread dela atender.
    /// Um programa que acabou de abrir e ainda está carregando não atende — e a dock, que tem uma
    /// thread só para a dock e a barra de cima, ficava parada junto com ele (12/11/2026: a pilha
    /// da dock presa no <c>SetWindowPos</c> do mosaico durante os 8 s de uma janela de teste que
    /// não atendia). Quem não responde recebe o pedido <b>na fila</b>
    /// (<c>SWP_ASYNCWINDOWPOS</c>, <c>ShowWindowAsync</c>) e o cumpre quando voltar.
    ///
    /// O prazo é curto de propósito: errar para "não atende" numa janela que só demorou um quadro
    /// custa nada — o pedido chega do mesmo jeito, pela fila. A janela que o Windows já marcou
    /// como travada nem é perguntada.
    /// </summary>
    public static bool Responds(nint hWnd, uint prazoMs = 30)
    {
        if (hWnd == 0 || !IsWindow(hWnd)) return false;

        // janela nossa: é esta mesma thread, e perguntar seria conversar sozinho
        GetWindowThreadProcessId(hWnd, out var pid);
        if (pid == (uint)Environment.ProcessId) return true;

        if (IsHungAppWindow(hWnd)) return false;
        return SendMessageTimeout(hWnd, WM_NULL, 0, 0, SMTO_ABORTIFHUNG, prazoMs, out _) != 0;
    }

    /// <summary>
    /// <c>ShowWindow</c> na janela de outro programa sem ficar preso a ele: esperando a resposta
    /// quando ela atende (como sempre foi), pela fila quando não. Devolve se esperou.
    /// </summary>
    public static bool Show(nint hWnd, int comando) => Show(hWnd, comando, Responds(hWnd));

    private static bool Show(nint hWnd, int comando, bool atende)
    {
        if (atende) ShowWindow(hWnd, comando);
        else ShowWindowAsync(hWnd, comando);
        return atende;
    }

    public static void ToggleActivate(nint hWnd, nint foreground)
    {
        if (!Alive(hWnd, "alternar")) return;

        var actual = GetForegroundWindow();
        var iconic = IsIconic(hWnd);
        var focused = !iconic && (BelongsTo(actual, hWnd) || BelongsTo(foreground, hWnd));
        var atende = Responds(hWnd);

        Log.Trace($"alternar janela {hWnd:X}: foco agora={actual:X}, guardado={foreground:X}, " +
                  $"minimizada={iconic}, atende={atende} → {(focused ? "minimizar" : "trazer para frente")}");

        if (focused) { Show(hWnd, SW_MINIMIZE, atende); return; }

        if (iconic) Show(hWnd, SW_RESTORE, atende);
        ForceForeground(hWnd, atende);
    }

    /// <summary>
    /// Abre o Explorer na pasta do arquivo, com ele selecionado — o "Abrir local do arquivo" do
    /// Windows.
    ///
    /// Primeiro pelo <c>SHOpenFolderAndSelectItems</c>, o mesmo caminho que o próprio Windows usa.
    /// Se ele recusar, vai pelo <c>explorer /select</c>. O HRESULT da recusa fica no log: sem ele,
    /// um clique que não abre nada seria indistinguível de um clique que não chegou.
    /// </summary>
    public static void ShowInFolder(string path)
    {
        var pidl = ILCreateFromPathW(path);
        if (pidl != 0)
        {
            try
            {
                var hr = SHOpenFolderAndSelectItems(pidl, 0, null, 0);
                if (hr >= 0) return;
                Log.Write($"SHOpenFolderAndSelectItems recusou '{path}' (0x{hr:X8}); tentando pelo explorer /select");
            }
            finally { ILFree(pidl); }
        }
        else
        {
            Log.Write($"ILCreateFromPathW não reconheceu '{path}'; tentando pelo explorer /select");
        }

        try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); }
        catch (Exception ex) { Log.Write($"não deu para abrir o local de '{path}'", ex); }
    }

    /// <summary>
    /// Abre uma pasta no Explorer — sem selecionar nada dentro dela, que é a diferença para o
    /// <see cref="ShowInFolder"/>.
    ///
    /// <c>UseShellExecute</c> ligado de propósito: a dock roda elevada, e sem isso a janela de
    /// pasta nasceria com o token dela — uma janela do Explorer como administrador, que arrasta
    /// junto todo arrastar-e-soltar dali. Pelo shell, quem abre é o <c>explorer.exe</c> que já
    /// está de pé na sessão da pessoa, com a integridade dele.
    /// </summary>
    public static void OpenFolder(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex) { Log.Write($"não deu para abrir '{path}'", ex); }
    }

    public static void Activate(nint hWnd)
    {
        if (!Alive(hWnd, "ativar")) return;

        var atende = Responds(hWnd);
        if (IsIconic(hWnd)) Show(hWnd, SW_RESTORE, atende);
        ForceForeground(hWnd, atende);
    }

    /// <summary>
    /// A janela ainda existe? Um botão pode estar segurando o identificador de uma janela
    /// fechada entre a última atualização e este clique; antes isso era um retorno mudo, e
    /// o clique sem efeito não deixava rastro nenhum para distinguir do bug de foco.
    /// </summary>
    private static bool Alive(nint hWnd, string acao)
    {
        if (IsWindow(hWnd)) return true;

        Log.Write($"não deu para {acao}: a janela {hWnd:X} já não existe — o app foi fechado " +
                  "entre a última leitura e o clique");
        return false;
    }

    /// <summary>
    /// Traz uma janela nossa para frente com o teclado junto. O Show() do WPF nao basta:
    /// a janela aparece (ela e topmost) mas o foco continua no app anterior, e o que a
    /// pessoa digita vai parar la.
    /// </summary>
    public static void Focus(nint hWnd)
    {
        var foreground = GetForegroundWindow();
        if (foreground == hWnd || hWnd == 0) return;

        // aqui o input e anexado a thread de QUEM esta em primeiro plano (nao a do alvo,
        // que somos nos): e dela que vem o direito de mudar o foco
        var owner = GetWindowThreadProcessId(foreground, out _);
        var current = GetCurrentThreadId();

        // Anexada a uma thread que não atende, a nossa para junto: tirar o foco dela é uma
        // mensagem que ela tem de responder. Quem está na frente ainda carregando (o app que a
        // pessoa acabou de abrir) fica de fora do truque — o pedido vai sem ele, e costuma bastar,
        // porque a busca e as configurações abrem por tecla ou clique, que dão à dock o direito
        // ao foco.
        var anexar = owner != current && Responds(foreground);
        if (!anexar && owner != current)
            Log.Trace($"foco para {hWnd:X}: quem está na frente ({foreground:X}) não atende; pedido sem anexar o input");

        if (anexar) AttachThreadInput(current, owner, true);
        SetForegroundWindow(hWnd);
        SetActiveWindow(hWnd);
        if (anexar) AttachThreadInput(current, owner, false);
    }

    /// <summary>
    /// O Windows so deixa o processo em primeiro plano trocar o foco. Anexar o input da
    /// nossa thread a da janela alvo contorna isso — e o truque que os launchers usam.
    ///
    /// <paramref name="atende"/> é o <see cref="Responds"/> da janela, perguntado por quem chama.
    /// Com o input anexado as duas threads passam a dividir uma fila só, e o
    /// <c>SetForegroundWindow</c> entrega a ativação <b>esperando</b> a janela: se ela não atende
    /// — o programa ainda carregando em que a pessoa clicou de novo —, a dock ficaria parada até
    /// ela voltar. Nesse caso o foco é pedido sem anexar: o Windows o põe na fila dela.
    /// </summary>
    private static void ForceForeground(nint hWnd, bool atende)
    {
        var fg = GetForegroundWindow();
        if (fg == hWnd) { Log.Trace($"janela {hWnd:X} já estava em primeiro plano"); return; }

        if (!atende)
        {
            Log.Trace($"janela {hWnd:X} não atende mensagens: foco pedido sem esperar por ela");
            SetForegroundWindow(hWnd);
            return;
        }

        var target = GetWindowThreadProcessId(hWnd, out _);
        var current = GetCurrentThreadId();

        if (target != current) AttachThreadInput(current, target, true);
        SetForegroundWindow(hWnd);
        if (target != current) AttachThreadInput(current, target, false);

        // O truque acima nao funciona contra uma janela de integridade mais alta: um app
        // aberto como administrador nao aceita nem o AttachThreadInput nem o foco vindo de
        // um processo comum, e o clique simplesmente nao fazia nada. O SwitchToThisWindow
        // ainda alcanca esses casos; quando nem ele resolve, fica o registro no log.
        if (GetForegroundWindow() == hWnd) return;

        SwitchToThisWindow(hWnd, true);

        if (GetForegroundWindow() != hWnd)
            Log.Write($"a janela nao veio para a frente (hwnd={hWnd:X}, '{TitleOf(hWnd)}'): " +
                      "costuma ser um app rodando como administrador");
    }

    public static void Close(nint hWnd) => PostMessage(hWnd, WM_CLOSE, 0, 0);

    /// <summary>
    /// Prende (ou solta) a janela acima das outras.
    ///
    /// É a mesma coisa que a barra e a dock fazem consigo próprias, aplicada a uma janela
    /// alheia: nada de estado guardado aqui, o Windows já sabe responder quem está preso pelo
    /// <see cref="WS_EX_TOPMOST"/>, e é essa leitura que decide entre prender e soltar. Guardar
    /// uma lista nossa daria a chance clássica de ela discordar da realidade — a pessoa fixa
    /// por outro programa, ou a janela morre, e o nosso registro fica mentindo.
    ///
    /// Devolve o estado em que a janela ficou.
    /// </summary>
    public static bool ToggleTopmost(nint hWnd)
    {
        if (!Alive(hWnd, "fixar acima")) return false;

        var preso = (GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) != 0;

        // sem mexer em posição, tamanho nem foco: fixar não é trazer para frente, é decidir
        // onde a janela mora na pilha — quem está digitando noutra continua digitando nela.
        // A que não atende recebe o pedido na fila: a dock não espera por ela
        SetWindowPos(hWnd, preso ? HWND_NOTOPMOST : HWND_TOPMOST, 0, 0, 0, 0,
                     SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | (Responds(hWnd) ? 0 : SWP_ASYNCWINDOWPOS));

        Log.Trace($"janela {hWnd:X}: {(preso ? "solta do topo" : "presa acima das outras")}");
        return !preso;
    }

    /// <summary>
    /// Mata o processo dono da janela — o que o <c>taskkill /f</c> faz.
    ///
    /// É o último recurso, para quando o app travou e não responde nem ao pedido educado de
    /// fechar. O trabalho não salvo se perde, e por isso quem chama tem de perguntar antes.
    ///
    /// Mata-se o processo, e não a janela: um app travado é justamente o que não processa
    /// mensagem nenhuma, então mandar <c>WM_CLOSE</c> de novo não adiantaria. Várias janelas
    /// do mesmo programa costumam ser um processo só — daí o <see cref="Kill"/> devolver
    /// o identificador de quem morreu, para quem chama não tentar matá-lo duas vezes.
    /// </summary>
    /// <param name="andChildren">Falso poupa os programas que ele abriu.</param>
    public static uint Kill(nint hWnd, bool andChildren = true)
    {
        GetWindowThreadProcessId(hWnd, out var pid);
        if (pid == 0 || pid == Environment.ProcessId) return 0;

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            var name = process.ProcessName;
            process.Kill(entireProcessTree: andChildren);
            Log.Write($"processo encerrado à força: {name} (pid {pid})");
            return pid;
        }
        catch (Exception ex)
        {
            // Acesso negado é o caso comum e não é defeito: um app rodando como
            // administrador não pode ser morto por um processo comum.
            Log.Write($"não foi possível encerrar o processo {pid} à força", ex);
            return 0;
        }
    }

    /// <summary>
    /// Abre o alvo. Se for um .lnk, deixa o shell executa-lo: assim os argumentos e o
    /// AppUserModelID do atalho sao aplicados, e a janela nova cai no botao certo.
    /// </summary>
    /// <summary>
    /// Abre um app pela pasta de aplicativos do shell. E o unico caminho para os apps da
    /// Store: quem resolve o AppUserModelID e o explorer, e o executavel deles nem sempre
    /// pode ser chamado direto.
    /// </summary>
    public static bool LaunchApp(string aumid)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $@"shell:AppsFolder\{aumid}",
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            // o explorer aceita qualquer coisa depois de shell:AppsFolder e nao reclama:
            // so cai aqui se nem ele subir. Um AUMID inexistente falha em silencio, e por
            // isso quem chama tem que ter certeza (IconService.ShellExists) antes.
            Log.Write($"falha ao abrir pelo AppsFolder: {aumid}", ex);
            return false;
        }
    }

    /// <summary>A partir de quanto tempo uma abertura vai para o log mesmo sem o rastro.</summary>
    private const int SlowLaunchMs = 2000;

    /// <summary>
    /// Roda a abertura de um programa fora da thread da interface.
    ///
    /// O <c>Process.Start</c> só volta quando o Windows termina de criar o processo, e para um
    /// executável que ele nunca viu — novo, ou republicado no mesmo caminho — sem assinatura,
    /// isso inclui a consulta de reputação do arquivo: medido em 12/11/2026, <b>11,6 a 12,0 s</b>
    /// para um exe de 154 MB, a cada publicação, com ou sem exclusão do Defender na pasta. Chamado
    /// na thread da interface, eram doze segundos de dock e barra de cima paradas a cada primeiro
    /// clique num programa recém-compilado. Um arquivo já visto leva 15 ms, e por isso passou
    /// despercebido: só trava quem publica programa grande o dia inteiro.
    ///
    /// A espera continua existindo — é do Windows —, mas quem espera é esta thread. STA, como a
    /// do <see cref="AppCatalog.Warm"/>: o caminho da abertura pergunta coisas ao shell, e é numa
    /// STA que o <c>ShellExecuteEx</c> roda direto, sem o .NET criar outra thread para ele.
    ///
    /// <paramref name="done"/> roda de volta na thread da interface quando a abertura termina,
    /// tenha dado certo ou não. A abertura demorada vai para o log com o tempo: é o que diz, na
    /// máquina de quem reclamar de "cliquei e demorou", que a demora foi do Windows e de quanto.
    /// </summary>
    public static void InBackground(string what, Action work, Action? done = null)
    {
        var thread = new Thread(() =>
        {
            var relogio = System.Diagnostics.Stopwatch.StartNew();
            try { work(); }
            catch (Exception ex) { Log.Write($"falha ao abrir '{what}'", ex); }
            finally
            {
                var ms = relogio.ElapsedMilliseconds;
                if (ms >= SlowLaunchMs)
                    Log.Write($"abrir '{what}' levou {ms / 1000.0:0.0} s até o processo nascer: o Windows conferindo o " +
                              "arquivo (costuma ser programa novo ou republicado, sem assinatura). A dock não ficou esperando");
                else
                    Log.Trace($"abrir '{what}': {ms} ms");

                if (done is not null) OnUi(done);
            }
        })
        {
            IsBackground = true,
            Name = "abrir"
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>De volta à thread da interface; sem aplicação (um teste que carrega a DLL), aqui mesmo.</summary>
    private static void OnUi(Action action)
    {
        var ui = System.Windows.Application.Current?.Dispatcher;
        if (ui is null || ui.HasShutdownStarted)
        {
            try { action(); } catch { /* a dock está fechando: não há mais a quem avisar */ }
            return;
        }

        ui.BeginInvoke(action);
    }

    public static bool Launch(string path, string arguments = "")
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            var info = new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(path) ?? string.Empty
            };
            if (!string.IsNullOrWhiteSpace(arguments)) info.Arguments = arguments;

            System.Diagnostics.Process.Start(info);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"falha ao abrir: {path} {arguments}".TrimEnd(), ex);
            return false;
        }
    }
}
