using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Threading;
using WinDock.Services;

namespace WinDock.Tests;

internal static class Program
{
    private static int _falhas;

    private static void Check(string nome, bool ok, string detalhe = "")
    {
        Console.WriteLine($"{(ok ? "ok  " : "FALHA")} {nome}{(ok || detalhe == "" ? "" : "  -> " + detalhe)}");
        if (!ok) _falhas++;
    }

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        var pasta = Path.Combine(Path.GetTempPath(), "windock-tooljob-" + Environment.ProcessId);
        Directory.CreateDirectory(pasta);
        try
        {
            Contrato(pasta);
            SemContrato(pasta);
            Concluido(pasta);
            Cancelar(pasta);
        }
        finally
        {
            try { Directory.Delete(pasta, recursive: true); } catch { /* pwsh ainda soltando o arquivo */ }
        }

        Console.WriteLine(_falhas == 0 ? "\ntudo certo" : $"\n{_falhas} falha(s)");
        return _falhas == 0 ? 0 : 1;
    }

    // ── o grun em miniatura: seções, detalhe, barra, pergunta e resposta ──

    private static void Contrato(string pasta)
    {
        var script = Escreve(pasta, "contrato.ps1", """
            [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
            function E($h) { Write-Host ('##windock ' + ($h | ConvertTo-Json -Compress)) }
            Write-Host "`e[38;2;100;200;100mcolorido`e[0m"
            E @{ t = 'secao'; titulo = 'Módulos' }
            E @{ t = 'linha'; texto = 'Financ\Financ.exe'; info = 'Encerrado'; estado = 'ok' }
            E @{ t = 'resumo'; texto = '1 Encerrado'; estado = 'ok' }
            Write-Host -NoNewline "    git pull…"
            E @{ t = 'secao'; titulo = 'Repositório' }
            E @{ t = 'progresso'; texto = 'Comparando'; atual = 200; total = 400 }
            E @{ t = 'pergunta'; texto = 'Copiar para o teste'; resposta = 'wq' }
            $r = [Console]::In.ReadLine()
            if ($r -ne 'wq') { Write-Host "resposta errada: [$r]"; exit 5 }
            E @{ t = 'linha'; texto = 'Não existe'; info = 'Arquivo em uso'; estado = 'erro' }
            E @{ t = 'resumo'; texto = '2 copiados · 1 erro'; estado = 'erro' }
            Write-Host '##windock {quebrado'
            exit 0
            """);

        var job = Novo();
        var perguntas = new List<string>();
        var barraNaPergunta = false;
        job.Asked += j =>
        {
            perguntas.Add(j.Question);
            barraNaPergunta = j.Sections.Count == 2 && j.Sections[1].HasProgress && Math.Abs(j.Sections[1].ProgressFraction - 0.5) < 0.001;
            j.Answer();
        };

        Check("liga o script", job.Start(Pwsh(script)) is null);
        Check("termina em até 20 s", Espera(() => !job.Running, 20_000));

        Check("uma pergunta, com o texto do botão", perguntas.SequenceEqual(["Copiar para o teste"]), string.Join("|", perguntas));
        Check("a barra estava na metade quando a pergunta chegou", barraNaPergunta);
        Check("a resposta chegou ao script (saiu com 0)", !job.Failed && job.Status.StartsWith("Concluído"), $"{job.Status} · {job.LastLine}");
        Check("pergunta fechada no fim", !job.HasQuestion);

        Check("duas seções, com o acento lido em UTF-8", job.Sections.Select(s => s.Title).SequenceEqual(["Módulos", "Repositório"]),
              string.Join("|", job.Sections.Select(s => s.Title)));

        var modulos = job.Sections[0];
        Check("resumo ok com a marca verde", modulos.Summary == "1 Encerrado" && modulos.Mark == "" && modulos.MarkFill == "#FF7FD18B");
        Check("detalhe ok fica fechado", modulos.Lines.Count == 1 && !modulos.Expanded && modulos.Lines[0].Info == "Encerrado");

        var repo = job.Sections[1];
        Check("detalhe de erro abre a seção", repo.Expanded && repo.Lines.Count == 1 && repo.Lines[0].Text == "Não existe");
        Check("resumo de erro em vermelho", repo.SummaryFill == "#FFFF6B6B" && repo.Summary == "2 copiados · 1 erro");
        Check("o resumo tira a barra", !repo.HasProgress);
        Check("a frase do balão é o último resumo", job.Headline == "2 copiados · 1 erro", job.Headline);
        Check("saiu com 0, mas com erro: o cartão não fecha", !job.Succeeded);

        var saida = job.Output;
        Check("a saída vem sem as cores do terminal", saida.Contains("colorido") && !saida.Contains('\u001b'));
        Check("o pedaço antes do prefixo fica na saída", saida.Contains("git pull…"));
        Check("JSON quebrado vira saída comum", saida.Contains("##windock {quebrado"));
        Check("linha do contrato não vai para a saída", !saida.Contains("\"t\":"));
    }

    // ── script que não conversa com a dock: só a última linha e o código ──

    private static void SemContrato(string pasta)
    {
        var script = Escreve(pasta, "sem-contrato.ps1", """
            [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
            Write-Host 'linha um'
            Write-Host 'última linha'
            exit 2
            """);

        var job = Novo();
        var fim = 0;
        job.Ended += _ => fim++;

        Check("sem contrato: liga", job.Start(Pwsh(script)) is null);
        Check("sem contrato: termina", Espera(() => !job.Running, 20_000));
        Check("sem contrato: falhou pelo código", job.Failed && job.Status == "Falhou · código 2", job.Status);
        Check("sem contrato: mostra a última linha", job.ShowLastLine && job.LastLine == "última linha", job.LastLine);
        Check("sem contrato: nenhuma seção", job.Sections.Count == 0);
        Check("sem contrato: o fim avisa uma vez", fim == 1, fim.ToString());
        Check("sem contrato: código 2 não fecha o cartão", !job.Succeeded);
    }

    // ── terminou bem: o cartão fecha sozinho, e aviso não segura ──

    private static void Concluido(string pasta)
    {
        var script = Escreve(pasta, "concluido.ps1", """
            Write-Host '##windock {"t":"secao","titulo":"Cópia"}'
            Write-Host '##windock {"t":"linha","texto":"Sem Excluir.txt","estado":"aviso"}'
            Write-Host '##windock {"t":"resumo","texto":"12 copiados","estado":"ok"}'
            Write-Host 'texto com a palavra erro fora do contrato'
            exit 0
            """);

        var job = Novo();
        var fechou = false;
        job.Ended += j => fechou = j.Succeeded;

        Check("concluído: liga", job.Start(Pwsh(script)) is null);
        Check("concluído: termina", Espera(() => !job.Running, 20_000));
        Check("concluído: o cartão fecha (aviso não segura)", fechou && job.Status.StartsWith("Concluído"), job.Status);
    }

    // ── o Ctrl+C do cartão: o script parado no meio, sem contar como falha ──

    private static void Cancelar(string pasta)
    {
        var script = Escreve(pasta, "demora.ps1", """
            Write-Host '##windock {"t":"secao","titulo":"Espera"}'
            Start-Sleep -Seconds 60
            """);

        var job = Novo();
        Check("cancelar: liga", job.Start(Pwsh(script)) is null);
        Check("cancelar: a seção chegou", Espera(() => job.Sections.Count == 1, 20_000));

        var relogio = Stopwatch.StartNew();
        job.Cancel();
        Check("cancelar: para em até 5 s", Espera(() => !job.Running, 5_000), $"{relogio.ElapsedMilliseconds} ms");
        Check("cancelar: não conta como falha", !job.Failed && job.Status == "Cancelado", job.Status);
        Check("cancelar: o cartão fica, com o Cancelado à vista", !job.Succeeded);
    }

    // ── utilidades ──

    private static ToolJob Novo() => new("teste", "", Brushes.White, Dispatcher.CurrentDispatcher);

    private static string Escreve(string pasta, string nome, string texto)
    {
        var caminho = Path.Combine(pasta, nome);
        File.WriteAllText(caminho, texto, new UTF8Encoding(false));
        return caminho;
    }

    /// <summary>As mesmas opções do <c>ToolsService.BackgroundStart</c> para um <c>.ps1</c>.</summary>
    private static ProcessStartInfo Pwsh(string script) => new()
    {
        FileName = "pwsh.exe",
        Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\"",
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardInputEncoding = new UTF8Encoding(false),
        StandardOutputEncoding = Encoding.UTF8,
        StandardErrorEncoding = Encoding.UTF8,
        WorkingDirectory = Path.GetDirectoryName(script)!
    };

    /// <summary>Roda o Dispatcher até a condição valer ou o prazo acabar — é nele que o ToolJob entrega as linhas.</summary>
    private static bool Espera(Func<bool> pronto, int ms)
    {
        var relogio = Stopwatch.StartNew();
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Background,
            (_, _) => { if (pronto() || relogio.ElapsedMilliseconds > ms) frame.Continue = false; },
            Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
        return pronto();
    }
}
