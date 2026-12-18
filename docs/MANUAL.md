# WinDock — instalar, usar e remover

Guia prático. Para o funcionamento por dentro (por que a dock não rouba foco, como a barra do
Windows é escondida, como a busca acha os apps), veja o [README](../README.md).

## Requisitos

| | |
|---|---|
| Sistema | Windows 10 versão **2004** (build 19041) ou mais novo — inclui todo o Windows 11 |
| Para **rodar** | [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) |
| Para **compilar** | .NET 8 SDK (já traz o runtime) |

O piso de versão do Windows subiu de "10 ou 11" para o build 19041 quando o projeto passou a
usar duas APIs WinRT: **ligar e desligar o bluetooth** (`Windows.Devices.Radios`) e os
**controles de mídia** (`Windows.Media.Control`). Não há API clássica equivalente para nenhuma
das duas. O alvo de compilação virou `net8.0-windows10.0.19041.0`, e é ele que define o piso:

```powershell
dotnet msbuild -getProperty:SupportedOSPlatformVersion   # 10.0.19041.0
```

> **Em Windows mais antigo.** As APIs em si existem desde antes (rádios desde o 10 original,
> mídia desde a versão 1803), então dá para baixar o piso acrescentando
> `<SupportedOSPlatformVersion>10.0.17763.0</SupportedOSPlatformVersion>` ao `WinDock.csproj` e
> recompilar. Isso **não foi testado** — se você tiver uma máquina assim, é o primeiro lugar a
> mexer.

Para saber o que existe na máquina:

```powershell
dotnet --list-runtimes
[System.Environment]::OSVersion.Version    # o Build precisa ser >= 19041
```

Se aparecer uma linha `Microsoft.WindowsDesktop.App 8.x`, o runtime está pronto. Não existindo,
ou você instala o runtime, ou gera um executável que não depende de nada (veja
[Sem instalar o .NET](#sem-instalar-o-net)).

## Instalar

### Baixar pronto

Cada versão sai pronta na página **Releases** do repositório, gerada pelo GitHub Actions a partir
da tag (`1.0.0.7`, por exemplo). São dois arquivos:

| arquivo | quando usar |
|---|---|
| `WinDock-<versão>.exe` | ~25 MB; precisa do .NET 8 Desktop Runtime instalado |
| `WinDock-<versão>-standalone.exe` | ~180 MB; roda em máquina sem .NET nenhum |

O executável não é assinado, então na primeira vez o Windows mostra o aviso do SmartScreen
(**Mais informações > Executar assim mesmo**). Baixado, siga do
[passo 2](#2-escolher-onde-ele-vai-morar) em diante.

### 1. Gerar o executável

Para compilar em vez de baixar:

```powershell
cd D:\Projetos\WinDock
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

Sai um `dist\WinDock.exe` de ~25 MB, arquivo único, sem instalador e sem DLL solta ao lado. Quase
todo esse peso é a projeção das APIs WinRT (`Microsoft.Windows.SDK.NET.dll`, 23,7 MB), que o alvo
`10.0.19041.0` traz junto para os controles de mídia e o bluetooth — o código da dock em si não passa
de meio mega.

### 2. Escolher onde ele vai morar

O executável roda de qualquer pasta, mas **não o deixe em `dist`**: a próxima publicação
sobrescreve o arquivo, e a opção "Iniciar com o Windows" guarda o caminho onde ele estava.

```powershell
$destino = "$env:LOCALAPPDATA\Programs\WinDock"
New-Item -ItemType Directory -Force $destino | Out-Null
Copy-Item dist\WinDock.exe $destino -Force
& "$destino\WinDock.exe"
```

### 3. Ligar o início automático

Com a dock na tela: botão direito em qualquer ícone > **Configurações...** > **Iniciar com o
Windows**. Isso cria a tarefa agendada `WinDock`, com gatilho ao fazer logon.

> Se você mover o arquivo depois, desmarque e marque de novo — a tarefa guarda o caminho antigo.

A tarefa é usada no lugar da chave `Run` porque o Windows atrasa de propósito tudo que sobe pela
chave: os aplicativos de inicialização entram numa fila e o primeiro deles só arranca uns dez
segundos depois da área de trabalho aparecer. A tarefa não passa por essa fila. Quem já tinha o
início automático ligado pela chave é migrado sozinho, na primeira vez que abrir esta versão.
Se a política da máquina não deixar criar tarefas, a chave `Run` volta a ser usada.

### Sem instalar o .NET

Trocando um parâmetro, o executável passa a carregar o runtime dentro dele:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist-standalone
```

Fica com ~180 MB em vez de ~25 MB, e roda em máquina sem .NET nenhum. O
`IncludeNativeLibrariesForSelfExtract` não é enfeite: sem ele saem, ao lado do executável, cinco DLLs
nativas do WPF (`D3DCompiler_47_cor3.dll`, `wpfgfx_cor3.dll` e companhia), e o "arquivo único" deixa
de ser verdade.

## Rodar

```powershell
WinDock.exe              # a dock
WinDock.exe --settings   # a dock, já abrindo o painel de configurações
```

Só existe **uma dock por vez**. Abrir o `WinDock.exe` de novo com ela já rodando não cria uma
segunda: a nova sai na hora e a que está aberta mostra o painel de configurações.

A dock pede **permissão de administrador** ao abrir (o aviso do UAC). É o que deixa o mosaico e o
contorno funcionarem também sobre programas abertos como administrador: sem ela, o Windows não
deixa um programa comum mexer na janela de um elevado. O custo é não dar para arrastar arquivos do
Explorer para cima da dock. No início automático o aviso não aparece — a tarefa agendada já sobe
com os privilégios mais altos.

### A dock

![A dock](img/dock.png)

| ação | como |
|---|---|
| Ativar / minimizar um app | clique no ícone |
| Alternar entre janelas do mesmo app | clique de novo |
| Ver as janelas de um app | pare o mouse no ícone (a partir de duas janelas) |
| Ir para uma janela específica | clique na miniatura dela |
| Fechar uma janela sem abri-la | passe o mouse na miniatura e clique no **✕**, ao lado do título em cima da miniatura (o painel fica aberto para fechar as outras) |
| Menu (nova janela, abrir local do arquivo, finalizar tarefa, fechar, fixar ou desafixar, renomear) | botão direito no ícone — o **Fechar** fica na ponta do cursor, como na barra do Windows 11, e o **Sair do WinDock** na ponta oposta |
| Abrir a pasta do programa, com ele selecionado | botão direito > **Abrir local do arquivo** (apagado para apps da Store, cuja pasta o Windows fecha por permissão) |
| Fixar um atalho específico (`.lnk`) | botão direito > **Adicionar atalho...** |
| Dar outro nome a um fixado | botão direito > **Renomear...** — abre **Configurações > Dock > Nome de cada fixado** com o campo dele pronto para digitar |
| Reordenar | arraste um ícone sobre o outro |
| Abrir o 1º, 2º... ícone pelo teclado | `Alt+1` a `Alt+9` (desligável em **Configurações > Abrir pela posição com Alt+número**) |
| Configurações | botão direito > **Configurações...** |
| Achar uma opção | as Configurações têm cinco páginas na coluna da esquerda: **Dock**, **Barra superior** (altura, cor, relógio, ilhas, ordem dos itens), **Itens da barra** (bandeja, música, ferramentas, CPU, atualizações, cota), **Mosaico** e **Geral** (barra do Windows, busca, iniciar com o Windows, log) |
| Sair | botão direito > **Sair do WinDock** |
| Escolher a cor da dock, do indicador, da barra, do contorno das ilhas ou da borda do mosaico | **Configurações** > clique na amostra ao lado do campo — abre a paleta; o campo continua aceitando hex |

Cada janela aberta de um app ganha uma **bolinha** embaixo do ícone: apagada enquanto o app está
só aberto, acesa quando ele está na frente. Os ícones são igualados no tamanho — a folga
transparente que cada programa desenha em volta do próprio ícone é recortada, para nenhum parecer
menor que o vizinho. Programa que não traz ícone no executável — o Fotos, ou as Opções da Internet,
que o Windows abre dentro do `rundll32` — aparece com o desenho do app (o do pacote da Store, ou o
da própria janela), e não com o genérico.

**Ícones desenhados** (**Configurações > Dock**, abaixo de **Tamanho do ícone**) troca o ícone dos
fixados que a dock conhece por um desenho colorido, no estilo de GRepos, GTest e GTerm: o Explorador
vira a pasta amarela, o Terminal o prompt verde, as Configurações a engrenagem. Os logos (Chrome, VS
Code, Discord, Spotify, Obsidian) vêm de uma Nerd Font instalada no Windows, como a CaskaydiaCove;
sem ela, esses ficam com o ícone do programa. Com o mouse em cima, o realce do botão vira a moldura
escura dos ícones desses programas. Os dois perfis do Chrome têm o mesmo logo e se distinguem pela
inicial do perfil, no canto. App que a dock não conhece fica com o ícone dele — e os da família
(GRepos, GTerm, GTest, GConv, GSQL e os outros G*), que já são desenhados assim, ficam com o ícone
deles sem o quadrado escuro em volta, como os desenhados, e com a moldura aparecendo só com o mouse
em cima. Um site instalado como app pelo Chrome, quando o site não tem ícone próprio, ganha do Chrome
a inicial num quadrado cinza; com os desenhados ligados, o quadrado fica preto e a inicial continua.

Logo abaixo, **Desenho de cada fixado** lista os fixados com o desenho de cada um: o botão abre o
desenho e a cor, como nas ferramentas da barra, e **Automático** volta ao da dock. Um fixado que
está com o ícone do programa também pode ganhar um desenho ali.

**Nome de cada fixado** (também em **Configurações > Dock**) dá a um fixado o nome que você quiser,
o que aparece na dica do ícone e na busca. Serve para o fixado que ficou com um nome que ninguém
reconhece, como a Loja aparecendo como "ApplicationFrameHost". Grava a cada tecla; apagar o nome
volta ao que a dock achou sozinha. Com o app aberto numa janela só, a dica continua mostrando o
título da janela, como antes.

![O menu de um ícone](img/menu-dock.png)

**Sempre saia pelo menu.** Ao sair, a dock devolve a faixa de tela que reservou e traz de volta
a barra do Windows, se você a tinha escondido. Matar o processo à força pula essa parte — veja
[Se algo ficou fora do lugar](#se-algo-ficou-fora-do-lugar).

### A barra de cima

![A barra de cima](img/barra.png)

Da esquerda para a direita: o que está tocando, os controles de faixa, bateria, wi-fi,
bluetooth, volume, a seta da bandeja, notificações e energia — mais o **brilho**, quando o
monitor aceita ser controlado (veja [Brilho](#brilho)), a **cota de IA**, se você ligar
(veja [Cota de IA](#cota-de-ia)), o **pen-drive**, enquanto houver um espetado
(veja [Remover dispositivo externo](#remover-dispositivo-externo)), e as **atualizações**, enquanto
houver alguma esperando (veja [Atualizações esperando](#atualizações-esperando)) — mais o
**CPU e memória**, se você ligar (veja [CPU, memória e rede](#cpu-memória-e-rede)), o **teclado**
em uso, quando há mais de um (veja [Teclado](#teclado)) — e a **chave de
boca** das ferramentas (veja [Ferramentas](#ferramentas)).
Se preferir a barra mais curta, **Configurações > Ícones compactos** diminui os ícones para o tamanho
dos de CPU e memória e os junta, com metade do espaço entre eles — e a data e a hora passam para
o tamanho dos números de CPU e memória, em seminegrito. Os cartões do calendário, das ferramentas,
do volume, do wi-fi e do bluetooth encolhem junto, a 90%.
**A ordem é sua** — veja
[Ordem dos itens](#ordem-dos-itens-da-barra).

**Cartões compactos.** Os de volume, wi-fi, bluetooth e bateria abrem só com o essencial — o
volume e a saída em uso; a rede de agora; os aparelhos conectados; a carga. A **seta no rodapé**
abre o resto (o mixer e as saídas; as redes ao alcance; os pareados; o plano e a semana da
bateria), como no cartão da cota, e cada cartão lembra como você o deixou. No rodapé fica também o
atalho para a página do Windows daquele assunto.

| ação | como |
|---|---|
| Calendário do mês | clique na data |
| Hora com segundos e data por extenso | clique no horário |
| Ver, anotar e mover as tarefas de um dia | clique no dia dentro do calendário |
| Ver os ícones da bandeja | a seta `⌄` |
| Abrir um programa da bandeja | clique no ícone dele |
| Menu de um programa da bandeja (Sair, etc.) | botão direito no ícone dele; se ele não tem menu, a dock oferece Abrir e Finalizar tarefa |
| Ajustar o volume sem abrir nada | role a roda do mouse sobre o alto-falante |
| Volume de um programa só | clique no alto-falante > a seta do rodapé > seção **Aplicativos** |
| Ligar ou desligar o wi-fi, ver a rede e o sinal | clique nas ondas do wi-fi (veja [Wi-Fi](#wi-fi)) |
| Dar a um aparelho bluetooth um nome que só a dock mostra | clique no bluetooth > o lápis na linha do aparelho (veja [Bluetooth](#bluetooth)) |
| Pausar, avançar, voltar a faixa | os botões ao lado do nome da música |
| Ver a faixa inteira, com capa | clique no nome da música |
| Ver as notificações (WhatsApp Web, Discord, Outlook…) | clique no sino, rosa com o número quando há alguma (veja [Notificações](#notificações)) |
| Ir ao app ou à aba que mandou a notificação | clique na notificação, dentro do cartão do sino |
| Trocar o ícone das notificações do WhatsApp, do Gmail… | **Configurações > Itens da barra > Notificações** |
| Escolher quais apps entram no sino e ganham o balão | a mesma página, colunas **no sino** e **balão** |
| Ver o plano de energia e a semana da bateria | clique na pilha > a seta do rodapé |
| Desligar, reiniciar, hibernar, bloquear, sair | o botão de energia |
| Brilho do monitor | clique no ícone de brilho, ou role a roda do mouse sobre ele |
| Trocar de teclado (US ↔ BR) | clique na sigla do teclado (veja [Teclado](#teclado)) |
| Abrir a limpeza de disco, o gerenciador de dispositivos e outros comandos seus | a chave de boca (veja [Ferramentas](#ferramentas)) |
| Ver o último minuto de processador, memória, placa de vídeo e rede | clique no CPU (veja [CPU, memória e rede](#cpu-memória-e-rede)) |
| Quanto da cota do Claude já foi usada | clique no robô (veja [Cota de IA](#cota-de-ia)) |
| Perguntar a cota de novo, agora | o `↻` no rodapé do cartão de cota |
| Ver o que há para atualizar | clique na seta com o número (veja [Atualizações esperando](#atualizações-esperando)) |
| Atualizar o próprio WinDock | clique no presente azul, quando ele aparecer (veja [Atualizar](#atualizar)) |
| Corrigir o texto de uma tarefa | clique no texto dela, dentro do calendário |
| Marcar a hora de uma tarefa | o `🕘` no balão dela, ou digite `14:30 dentista` na nova tarefa |
| Ser avisado quando a hora chegar | o `🔔` no balão da tarefa |
| Abrir um pen-drive ou HD externo | clique no pen-drive > **Abrir** |
| Remover um pen-drive ou HD externo | clique no pen-drive > **Remover** (veja [Remover dispositivo externo](#remover-dispositivo-externo)) |
| Trocar de mês no calendário | as setas do cabeçalho, ou a roda do mouse sobre o mês |
| Fechar o cartão aberto | `Esc`, ou clique fora dele |

#### Calendário

![O calendário](img/card-calendario.png)
![As tarefas do dia escolhido](img/card-tarefas.png)

Clique na data, na barra de cima, e o mês aparece; clique num dia e as tarefas dele aparecem
embaixo, no próprio cartão. Dentro dele:

- **Feriados nacionais em vermelho**, com o nome na dica de mouse. São calculados, não uma lista
  fixa: os móveis (Carnaval, Sexta-feira Santa, Corpus Christi) saem da data da Páscoa, então
  qualquer ano que você folhear vem certo, sem internet e sem atualizar nada todo ano. A
  quarta-feira de cinzas fica de fora de propósito — é dia útil.
- **Anotações em azul**, com um pontinho embaixo do número — que fica **verde** quando tudo do dia
  já está marcado como feito. **Clique num dia** e as tarefas dele aparecem embaixo do mês, no
  próprio cartão, com um anel em volta do dia; clicar de novo no mesmo dia recolhe a lista. Cada
  tarefa fica num **balão**, com a bolinha que marca como concluído (o texto fica riscado), a hora
  e o sino à esquerda, e as ações à direita. O campo **Nova tarefa** acrescenta com `Enter` ou com
  o `+`.
- **Clique no texto de uma tarefa para corrigi-lo.** Ele vira campo, já selecionado; `Enter` grava,
  `Esc` desiste, e clicar em outro lugar também grava. A hora, o aviso e o "feito" ficam como
  estavam — corrigir uma palavra não refaz o compromisso. Apagar o texto todo e dar `Enter` remove
  a tarefa.
- **O texto comprido é cortado com reticências**, numa linha só, e a **dica de mouse** mostra o
  resto — só quando há resto. É o que impede uma tarefa longa de empurrar o resto da lista para
  fora do cartão. Na dica do dia (o mouse parado sobre o número, sem abrir nada) cada tarefa também
  sai encurtada, cortando na última palavra inteira que cabe: a dica não quebra linha, e sem isso
  uma tarefa comprida esticava o balão pela tela até o Windows cortar o fim dela sem aviso nenhum.
- **Hora e aviso**: o `🕘` marca a hora da tarefa (`14:30`, `14h` ou só `14`; **Tirar** devolve a
  tarefa ao dia inteiro), e o `🔔` liga o aviso. Digitar a hora na frente do texto no campo de nova
  tarefa também funciona: **`14:30 dentista`** cria a tarefa das 14:30. As tarefas do dia aparecem
  em ordem de hora, e as sem hora vão para o fim.
- **O aviso é um balão embaixo da data**, no mesmo lugar em que o cartão do calendário abre, com
  **Adiar 10 min** e **Feito**. Ele segue a opção de relógio centralizado: com ela ligada nasce no
  meio da barra, com ela desligada, no canto direito. Ele sai uma vez
  por tarefa, e sai mesmo atrasado: quem ligou a máquina às 9h20 é avisado do que era das 9h — mas
  só dentro do próprio dia. A tarefa sem hora avisa a partir da meia-noite. O balão nasce sem tirar
  o foco de quem está trabalhando, e a dock não precisa da barra de cima ligada para avisar.
- **O teclado só vai para o cartão quando você clica num campo.** A barra de cima normalmente não
  recebe teclado — é o que a deixa ser clicada sem tirar o foco do programa em que você está. Ao
  clicar no campo ela pega o teclado, e ao fechar o cartão devolve o foco ao programa de antes.
- **Tarefas concluídas se apagam sozinhas** depois de **2 dias**, contando de quando foram marcadas
  como feitas (desmarcar zera a contagem). O prazo — ou **Nunca** — fica em
  **Configurações > Apagar tarefas concluídas**. A limpeza acontece ao abrir o calendário, então nada
  some com a lista aberta na sua frente.
- **Marcar, remover e mover gravam na hora.** Uma tarefa nova só é gravada com `Enter` ou com o
  `+`: fechar o cartão (`Esc` ou clique fora) com algo escrito no campo **descarta** o texto.
- **Mover uma tarefa**: o `→` abre um campo já preenchido com o dia seguinte, e `Enter` (ou
  **Mover**) leva a tarefa; **Cancelar** desiste. Dia e mês bastam (`15/09`); sem o ano vale o do
  dia aberto, e uma data que cairia muito para trás (digitar `05/01` com um dia de dezembro aberto)
  é entendida como o ano que vem.

![O balão do lembrete](img/lembrete.png)

As anotações ficam em `CalendarNotes`, no `config.json`.

Feriados estaduais e municipais não entram: não há regra nacional para eles. Anote-os como
anotação comum, que o dia fica marcado do mesmo jeito.

#### Música

![O card da música](img/card-midia.png)

Aparece **só quando há algo tocando** e some sozinho quando para. Funciona com qualquer programa
que publique mídia no Windows — Spotify, navegador, VLC —, sem configurar nada. Clicando no nome
abre o card com a capa, o álbum e a linha do tempo, que **aceita clique para pular** na faixa.

Se você quiser a barra só para um programa (o Spotify, por exemplo, sem que um vídeo no
navegador tome o lugar dele), marque-o em **Configurações > Programas na barra de mídia**. Sem
nenhum marcado, vale para todos.

Nome comprido demais para o espaço da barra **passa rolando**, em vez de terminar em
reticências: ele fica parado o tempo de ser lido, anda até o fim, espera e volta. Rola só o que
não cabe, e **só enquanto está tocando** — em pausa, para. Para não ter o movimento, desligue
**Configurações > Rolar o nome da faixa**.

Pelo teclado, de qualquer programa: `Alt+Shift+←` volta a faixa, `Alt+Shift+→` passa e
`Alt+Shift+↑` pausa ou retoma. Os atalhos seguem o mesmo filtro de programas, trocam-se em
**Configurações > Mosaico > Atalhos** (linha **Música**) e só existem com a barra superior ligada.

#### Volume

![O card de volume](img/card-volume.png)

A barra muda de cor conforme o nível: verde abaixo de 30%, amarelo até 70%, vermelho acima —
e cinza quando está mudo. Compacto, o cartão mostra o volume e a saída em uso; a seta do rodapé
abre o mixer — cada programa com som ganha o próprio controle, e um programa aparece uma vez só,
mesmo abrindo vários fluxos de áudio (o Discord abre dois) — e todas as saídas, para trocar.

#### Wi-Fi

As ondas na barra seguem o sinal, como na barra do Windows, e ficam apagadas com o wi-fi
desligado. O clique abre o cartão: o interruptor que liga e desliga o rádio e a rede de agora,
com o sinal e se há internet. A seta do rodapé procura as **redes ao alcance**; uma rede salva ou
aberta conecta com um clique, e a que pede senha nova vai para o painel do Windows, que pergunta.
O **Painel do Windows**, no rodapé, é o de antes deste cartão.

Para listar as redes, o Windows exige a **localização**: desde o 24H2, saber quais redes estão
por perto é tratado como saber onde a máquina está, e sem a permissão nem o `netsh` lista. Com a
localização desligada, o cartão diz isso e leva direto à página dela (**Permitir que apps da área
de trabalho acessem sua localização**). A rede de agora, o sinal e o interruptor funcionam sem
ela.

#### Bateria

O clique na pilha (só em notebook) abre a bateria, compacta: a carga de agora numa barra (verde,
âmbar abaixo de 40%, vermelha abaixo de 20%) e se está na tomada ou quanto ainda dura. A seta do
rodapé abre o resto:

- o **plano de energia**: os planos da máquina (Equilibrado, Alto desempenho...), o ativo em azul;
  o clique troca o plano na hora, como nas Opções de Energia do Windows;
- **os últimos 7 dias num quadriculado**, como o das contribuições do GitHub — uma linha por dia
  (hoje embaixo), uma casa por hora. **Verde** é hora na tomada, **âmbar** é hora que passou pela
  bateria, e o tom fica mais forte quanto mais carga havia; a casa vazia é hora com a máquina
  desligada ou dormindo. A dica do mouse diz o dia, a hora e a carga;
- a **saúde** da bateria (a capacidade cheia de hoje sobre a de fábrica) e quanto ela dura cheia.

O histórico é o mesmo que o Windows usa no gráfico dele (`powercfg /batteryreport`), e começa
antes da dock: a semana inteira aparece já no primeiro clique. Ele só é lido com o cartão
detalhado — custa meio segundo, e o compacto não o mostra.

#### Ferramentas

A **chave de boca** abre a sua lista de comandos — os que você usa para mexer no Windows. Um
clique no nome roda o comando e fecha o cartão. Vem com quatro exemplos: **Limpeza de disco**
(`cleanmgr.exe`), **Opções da Internet** (`control.exe inetcpl.cpl`), **Gerenciador de
dispositivos** (`devmgmt.msc`) e **Área de trabalho remota** (`mstsc.exe`).

A lista é montada em **Configurações > Ferramentas** (ou pelo lápis do próprio cartão): um nome e
o comando, escrito como no Executar (`Win+R`) — `mstsc /v:servidor`, `services.msc`,
`control.exe sysdm.cpl`. O **…** procura o programa no disco, sem digitar o caminho. Um comando que
não vai abrir avisa ali mesmo, em laranja — o arquivo que não existe, com os `.exe` que há na pasta.
Se ainda assim um comando falhar, o cartão fica aberto e diz o motivo.

Cada linha tem um desenho colorido, escolhido pelo que o comando abre (vassoura, globo,
dispositivos, acesso remoto, serviços, registro...). O quadradinho à esquerda da linha abre o
seletor: oito cores e quarenta desenhos; **Automático** devolve a escolha à dock.
A seta sobe o comando na lista, o **✕** tira, e **Repor os exemplos**
traz os quatro de volta. A mesma opção desliga o botão.

Os comandos saem com a mesma permissão da dock, que roda como administrador: o gerenciador de
dispositivos e a limpeza de disco abrem sem pedir o UAC de novo.

**Script em segundo plano.** Um comando que é script (`.ps1`, `.bat`, `.cmd`) ganha a opção
**Em segundo plano** logo abaixo da linha. Ligada, o script roda sem janela (o `.ps1` pelo pwsh) e o
andamento aparece no próprio cartão: o cartão fica aberto, a chave de boca fica **verde-água**
enquanto ela roda e fica **âmbar** quando o script espera uma resposta. Com o cartão fechado, um balão
embaixo do sino avisa da pergunta e do fim, e o clique nele reabre o cartão. **Ver saída** mostra
tudo o que o script escreveu, sem as cores do terminal; **Cancelar** para o script onde ele estiver,
como o `Ctrl+C`. Quando o script termina bem, ou é cancelado, o resultado sai do cartão e o cartão
se fecha: a chave de boca volta a abrir só a lista. Com erro, mesmo cancelado, o resultado fica à
vista até você fechar o cartão uma vez (ou até o **✕**). Uma ferramenta em segundo plano por vez.

O script que só escreve texto mostra a última linha e, no fim, se deu certo pelo código de saída. Se
ele terminou bem mas escreveu na saída de erro, o cartão fica com "**veja a saída**" ao lado da hora.
O script que quer o resumo em seções escreve linhas `##windock` seguidas de um JSON de uma linha:

| Linha | O que aparece |
|---|---|
| `{"t":"secao","titulo":"Repositório"}` | uma seção nova |
| `{"t":"resumo","texto":"2 Commits Novos","estado":"ok"}` | a frase da seção, sempre à vista |
| `{"t":"linha","texto":"Financ\\Financ.exe","info":"Encerrado","estado":"ok"}` | um detalhe, atrás da seta da seção |
| `{"t":"progresso","texto":"Comparando","atual":200,"total":3400}` | a barra da seção |
| `{"t":"pergunta","texto":"Copiar para o teste","resposta":"wq"}` | um botão; o clique manda a resposta para o script, como se digitada |

O estado é `ok` (✓ verde), `erro` (✗ vermelho, e o detalhe abre sozinho), `aviso` (! âmbar) ou
`nota` (cinza). A saída precisa estar em UTF-8. O `git_update.ps1` do `grun` fala assim com
`-Dock`: o comando da ferramenta é `D:\Sistemas\Bmsoft_Teste\git_update.ps1 -Dock`, e os dois `wq`
viram os botões **Copiar para o Bmsoft_Teste** e **Abrir o master.exe**.

#### CPU, memória e rede

![O cartão de sistema](img/card-sistema.png)

**Desligado de fábrica**, em **Configurações > CPU e memória**: é um item que fica aceso o dia
inteiro mexendo, e a barra já carrega bastante coisa — quem o quer, pede.

Na barra ficam só dois números, apertados: o **processador** e a **memória**, em porcentagem,
com o desenho de um chip e de um pente de memória no lugar das palavras. O chip é **laranja** e o pente
é **lilás**, as mesmas cores dos gráficos do cartão. A **rede** é medida
junto, mas não ocupa lugar na barra: ela aparece na dica do mouse e no cartão.

O clique abre o cartão com o **último minuto** de cada medida em gráfico — processador, memória,
**placa de vídeo** (em verde-água), o que está **entrando** e o que está **saindo**. A placa de
vídeo é contada como no Gerenciador de Tarefas: o motor mais ocupado (3D, vídeo, cópia), e não a
média deles — um vídeo tocando aparece. Ela entra no cartão um segundo depois de a dock abrir, que
é o que o Windows leva para abrir o contador dela. A rede soma todas as conexões de pé (cabo e
wi-fi ligados ao mesmo tempo contam juntos) e deixa de fora o tráfego que não sai da máquina.
Processador e memória têm escala fixa de 0 a 100%; a da rede acompanha o maior valor do próprio
minuto, porque não existe teto conhecido para ela.

As medidas custam duas chamadas ao kernel por segundo, e não contadores de performance do
Windows: ligar o item não pesa na máquina que ele mede.

#### Bandeja

![O cartão da bandeja](img/card-bandeja.png)

Com a barra do Windows escondida, é aqui que o antivírus e os programas que só vivem na bandeja
continuam alcançáveis. **Some sozinho depois de três segundos** parado, e a contagem reinicia
enquanto o mouse estiver dentro.

A dock recebe os ícones direto dos programas, junto com o Windows: um clique abre (inclusive os
programas que na barra do Windows pedem dois), e o botão direito abre o menu do programa onde você
clicou. Programa sem menu na bandeja, como o Master, recebe um da dock: **Abrir** e **Finalizar
tarefa**, que pergunta antes e encerra só ele, e não os programas que ele abriu. Os ícones do próprio
Windows (rede, volume, remover hardware) não entram no cartão: eles já têm item na barra.

Se algum ícone faltar ou não responder, desligue **Falar direto com os programas da bandeja**, em
Configurações › Itens da barra. A dock volta a ler o painel de ícones ocultos do Windows: é mais
lento, e a janela em que você está perde o foco por um instante a cada clique. Nesse modo, programa
que não informa o próprio nome aparece como "Ícone da bandeja 5", e **Configurações > Ícones sem
nome** deixa você dar um apelido.

#### Notificações

O sino mostra quantas notificações estão na Central do Windows, e fica **rosa** enquanto houver
alguma. O clique abre o cartão com elas, da mais nova para a mais velha: o app, a hora, o título
e o começo do texto (o resto aparece na dica do mouse). O `✕` dispensa uma e **Limpar** tira
todas — das duas formas elas saem também da Central do Windows. O `↗` no topo abre a Central de
verdade, para quando você quiser os botões da própria notificação (responder, marcar como lida).

Vale para **qualquer app que avise pela Central**: os sites no Chrome e no Edge (WhatsApp Web,
Gmail), o Discord, o Teams, o Outlook. Para um app aparecer, ele precisa estar ligado em
**Configurações > Sistema > Notificações** — com as notificações desligadas ali, o Windows nem
chega a criar a notificação, e o sino fica vazio. Para nada pular na tela, ligue o **Não
incomodar** na mesma página (ou desmarque as faixas na página de cada app): as notificações
continuam indo para a Central, e o sino continua contando. No WhatsApp Web, o site também precisa
de permissão no navegador e a aba precisa estar aberta.

Uma notificação nova aparece no sino em até 5 segundos.

**De onde veio.** O Chrome e o Edge entregam a notificação de qualquer site no nome deles; o cartão
mostra o **site** no lugar — "WhatsApp", "Gmail", ou o endereço, para um site que a dock não
conhece —, e não "Google Chrome".

**O clique leva a quem mandou.** Do navegador, a dock traz para a frente a janela cujo título tem o
nome do site (o WhatsApp Web, a aba do Gmail) e, sem ela, abre o endereço; de um app, a janela
dele, ou o app de novo. Uma notificação do próprio Windows abre o app com o nome dela (a da
Segurança do Windows abre a Segurança do Windows); sem app nenhum, como a do Windows Update, o
clique abre a Central do Windows e a notificação fica lá. Nos outros casos ela sai da Central,
como no clique do Windows. A conversa certa
não abre: isso o Windows só deixa para quem a mandou. E uma aba que não está na frente da janela
dela não tem como ser achada pelo título — aí o endereço abre numa aba nova.

**Balão ao chegar.** Uma notificação nova aparece por alguns segundos num balão embaixo do sino,
com o desenho da origem, quem mandou e o texto. O clique leva ao app ou à aba, como no cartão; o
`✕` só fecha; com o mouse em cima ele espera. Vêm no máximo três empilhados, e com o cartão do sino
aberto não há balão. Em **Configurações > Itens da barra > Notificações > Balão ao chegar** ficam o
liga/desliga, os **segundos na tela** e **Mostrar o texto da mensagem** — desmarcado, o balão diz
só de onde veio, para quando outra pessoa pode estar vendo a tela.

**Desligar a faixa do Windows.** Para o aviso não aparecer duas vezes, a dock desliga, app por app,
a faixa que o próprio Windows mostra no canto da tela — o mesmo que **Mostrar faixas de
notificação** em Configurações do Windows > Sistema > Notificações. A notificação continua na
Central e no sino. A dock passa em todos os apps que o Windows já conhece ao abrir e em cada app
novo que manda notificação; a primeira notificação de um app que nunca apareceu ainda sai com
faixa. Fica ligado de fábrica, logo abaixo do balão; desligando, voltam só as faixas que a dock
desligou (as que você desligou no Windows ficam como estão). Sem acesso à Central a dock não
desliga nada, porque aí a faixa seria o único aviso.

**Origens.** Na mesma página, cada app ou site que já mandou notificação tem uma linha, como nas
ferramentas:

- o **desenho**, no quadradinho — o mesmo seletor das ferramentas, com os de conversa, telefone e
  e-mail no fim. WhatsApp (verde) e Gmail (vermelho) já vêm com o deles; **Automático** devolve a
  escolha à dock, que para um site que ela não conhece usa o ícone do app;
- **no sino** — desmarcado, a origem sai do número e do cartão; a notificação continua na Central
  do Windows, que é dela, e o **Limpar** não a toca;
- **balão** — se ela ganha o balão breve;
- o `✕` tira a linha (ela volta na próxima notificação dessa origem).

Toda origem nova entra na lista sozinha na primeira notificação.

#### Bluetooth

![O card de bluetooth](img/card-bluetooth.png)

O interruptor no cabeçalho liga e desliga o rádio. Compacto, o cartão mostra só os aparelhos
**conectados agora**; a seta do rodapé abre todos os pareados. Cada aparelho mostra a **bateria**,
quando ele informa (em geral os Bluetooth LE), e "conectado" em verde quando está em uso de
verdade — não apenas pareado. O `✕` que aparece ao passar o mouse esconde o aparelho da lista sem
despareá-lo no Windows.

**Renomear um aparelho.** O lápis ao lado do `✕` dá ao aparelho um apelido que só a dock mostra
— "Attack Shark X11" no lugar de "X11mouse2". Ele abre **Configurações > Itens da barra > Nomes
dos aparelhos Bluetooth** com o campo daquele aparelho pronto para digitar; a mesma lista tem
todos os pareados, inclusive os escondidos. O apelido é gravado a cada tecla, sem botão de
confirmar, e aparece no cartão na próxima vez que ele abrir e na dica do ícone da barra em até
cinco segundos. Apagar o texto volta ao nome do Windows, que continua aparecendo na dica do
apelido. O Windows fica com o nome dele: renomear lá exige administrador, e o aparelho pode
regravar o nome ao reconectar. Esconder e renomear usam a mesma chave, o nome do Windows, então
um aparelho renomeado e escondido volta com o apelido.

#### Brilho

Aparece só em monitor que aceita controle por **DDC/CI** — em geral os externos; o painel de
notebook costuma não aceitar, e ali o item some sozinho. O ajuste vai direto para o monitor, como
os botões físicos dele. Para não ter o item nem onde ele funciona, desligue
**Configurações > Indicador de brilho**.

#### Teclado

O desenho de teclado com a sigla do que está valendo na janela em que você digita — **US**, **BR** —,
no lugar do indicador da barra do Windows. A sigla é do país do teclado, e não do idioma: o
"Estados Unidos (internacional)" posto no português aparece como US. Passe o mouse para ver o nome
inteiro e para qual o clique vai trocar. O clique passa para o próximo teclado da lista de
**Configurações do Windows > Hora e idioma > Idioma e região**, na mesma ordem do `Win+Espaço`.
Com um teclado só, o item não aparece; para não tê-lo nem com dois, desligue **Configurações >
Itens da barra > Teclado**.

#### Remover dispositivo externo

Um ícone de pen-drive aparece na barra assim que você espeta um pen-drive, cartão de memória ou
HD externo — e some sozinho quando o último sai. **Só existe enquanto houver o que remover**: não
é um botão que passa o dia parado dizendo "nenhum dispositivo".

Clique nele e o cartão lista o que está conectado, um por linha: o nome do aparelho, as letras que
ele montou e o tamanho. Cada linha tem duas ações:

- **Abrir** — a pasta do aparelho no Explorer, e o cartão se fecha. Um aparelho com duas
  partições abre as duas janelas: são os dois volumes dele.
- **Remover** — o Windows é avisado de que aquele aparelho vai sair.

Um aparelho por linha, e não uma letra por linha: um HD externo particionado em duas aparece uma
vez só, com "E:, F:" ao lado. Quem sai da máquina é o aparelho inteiro.

**Quando dá certo**, a linha some e o cartão diz que você já pode desconectar. **Quando não dá**,
ele diz o motivo — em geral porque algum programa ainda está com um arquivo aberto ali, e o
Windows costuma dizer qual. Feche o programa e clique de novo. A dock **não força** a remoção: é
exatamente a mesma via do "Remover hardware com segurança" da bandeja do Windows, e um pedido
recusado é o aviso de que ainda há coisa por gravar.

Para não ter o botão nem quando há dispositivo, desligue **Configurações > Remover dispositivo
externo**.

#### Cota de IA

![O cartão da cota](img/card-cota.png)

Quanto da sua cota do Claude já foi usada — a janela de **5 horas**, a de **7 dias** e as que
houver por modelo —, cada uma com o quanto falta para zerar. É o mesmo número que o `/usage` do
Claude Code mostra.

**O robô na barra traz a porcentagem ao lado**, no jeito do processador e da memória, e **muda de
cor** conforme o medidor mais cheio de todas as contas — o número é esse mesmo medidor, para número
e cor nunca discordarem: **verde até
70%**, **amarelo de 70% a 95%** e **vermelho a partir de 95%** — as mesmas faixas das barras do
cartão. Vale o mais cheio, e
não a janela de 5 horas que a dica do mouse mostra — qualquer uma que estoure interrompe o
trabalho do mesmo jeito. Sem leitura nenhuma ele fica branco: "não sei" não é motivo para
alarme nem para o verde de "está tranquilo", e o cartão, a um clique, diz o que houve.

No topo de cada bloco fica **de quem é essa cota**: o nome, a conta, a organização e o papel nela
quando houver, e o plano na cápsula à direita ("Max 5x"). Tudo isso sai do `.claude.json`, o
arquivo onde o Claude Code guarda quem está logado — o plano inclusive: o que a credencial
guarda é o do dia do login, e continua dizendo "Pro" depois de você mudar para o Max.

**Mais de uma conta.** O Claude Code usa uma conta por vez, mas a variável `CLAUDE_CONFIG_DIR`
permite apontá-lo para outra pasta — é assim que se mantém a conta pessoal e a da empresa lado a
lado, cada uma com o seu login. O WinDock acha todas sozinho: toda pasta `%USERPROFILE%\.claude*`
com uma credencial dentro é uma conta, mais a que a variável apontar. O cartão mostra uma embaixo
da outra, separadas por uma linha.

Havendo mais de uma, aparece em **Configurações > Contas no cartão de cota** uma lista para
escolher quais acompanhar. Sem nenhuma marcada, o cartão mostra todas — inclusive as que
passarem a existir depois. Com uma conta só, esse cartão de configuração nem aparece: não há o
que escolher.

**A conta padrão.** Na mesma lista, a **estrela** de cada conta a torna a padrão: o número e a
cor do robô na barra passam a ser **só dela**, e ela vem primeiro no cartão, com a estrela ao
lado do plano. Clicar de novo na estrela cheia desfaz a escolha, e aí a barra volta a mostrar o
medidor mais cheio de todas as contas. Se a conta padrão estiver sem leitura (sessão expirada,
rede fora), o robô fica branco — ele não empresta o número da outra.

**Quando o número é lido.** Ao abrir o cartão, e de dez em dez minutos enquanto a dock roda —
cada volta é uma ida à rede, uma por conta. Se o **ctop** ou o **GTerm** leram a cota há menos de
dois minutos, a dock usa o número deles em vez de perguntar de novo; e de minuto em minuto ela
olha se algum dos dois leu algo novo, sem ir à rede. Com o GTerm aberto, então, o robô acompanha o
cartão de consumo dele. O **`↻` do rodapé pergunta de novo, na hora**: é
para quando você acabou de usar o Claude Code e quer ver o número novo sem esperar. Enquanto a
resposta não chega, o rodapé diz "consultando…" e o botão fica desabilitado; a hora da última
leitura fica ali ao lado.

**Compacto ou detalhado.** A seta no rodapé do cartão alterna entre os dois, e o que você
escolher fica. O compacto — que é como ele começa — põe cada janela de cota numa linha só, com a
barra entre o nome e a porcentagem; some a linha da conta e o "zera em". Com duas contas, ele tem
pouco mais da metade da altura do detalhado.

Vem desligado, em **Configurações > Cota de IA**, e mesmo ligado só aparece se você usa o Claude
Code nesta máquina: o cartão se autentica com a credencial que ele guarda em
`%USERPROFILE%\.claude\.credentials.json`, e sem ela não haveria o que mostrar. O número é
buscado de dez em dez minutos e toda vez que você abre o cartão.

Três coisas que vale saber:

- **A dock nunca escreve nessa pasta.** A credencial vence de tempos em tempos e renová-la
  significaria gravar por cima do arquivo do Claude Code — duas coisas escrevendo no mesmo lugar é
  como se perde o login. O login dura cerca de oito horas, então costuma vencer de madrugada. Sem
  leitura nenhuma, o cartão diz **"Sessão expirada"**; com uma leitura anterior, mostra os números
  dela com o aviso em âmbar ("sem atualizar desde ontem às 16:34 · sessão expirada"), e a janela
  que zerou nesse meio-tempo aparece com 0% e "zerou às…". Assim que você usa o Claude Code, ele
  renova o login sozinho, e a dock lê de novo no minuto seguinte.
- **Seu token não vai para o log**, nem inteiro nem em pedaço.
- **A fonte não é uma API pública.** É o mesmo endereço que o Claude Code usa, e ele pode mudar
  sem aviso. Se mudar, o cartão passa a dizer que não conseguiu ler — nada mais na dock depende
  disso.
- **A cota é consultada no máximo de dois em dois minutos por conta.** Abrir o cartão dez vezes
  seguidas não faz dez consultas: ele mostra o que já tem. Se mesmo assim a API pedir uma pausa
  (o `429`), a dock espera o tempo que ela pedir — ou cinco minutos — e, enquanto isso, **continua
  mostrando os últimos números**, com um aviso em âmbar dizendo de quando eles são.
- **A vez de perguntar é dividida com o ctop e o GTerm.** Os três perguntam ao mesmo lugar, com o
  mesmo login, e a API corta quem pergunta demais. Por isso todos usam o mesmo arquivo,
  `%LOCALAPPDATA%\claude-stats\limits-cache.json` (as outras contas ganham um ao lado, com o nome
  da pasta): ali fica a última leitura, de quem quer que a tenha feito, e a pausa que a API pediu
  vale para os três. O arquivo só tem os números; o login fica onde o Claude Code o guardou.

#### Atualizações esperando

![O cartão das atualizações](img/card-atualizacoes.png)

Uma seta à esquerda do velocímetro da cota: **azul, com o número, quando há o que atualizar**;
**cinza quando está tudo em dia**. Apagada ela ainda responde a uma pergunta — a de que a dock está
conferindo —, que é o que se perde quando o ícone simplesmente não existe.

O cartão junta duas fontes:

- **Windows Update** — as atualizações que o Windows tem para esta máquina, com o título de cada
  uma, como ele mesmo as escreve. O botão abre a página dele, que é onde elas se instalam. **É a
  busca de verdade**, a mesma que a tela de configurações faz — leva uns doze segundos, em segundo
  plano, e por isso o número bate com o que você vê lá.
- **winget** — os programas com versão nova, um por linha, com a versão de agora e a que vem. Só
  aparece se o winget existir na máquina.

**O pacote que nunca atualiza.** Há programa que o winget oferece e que nenhuma atualização
resolve: o Discord é o caso desta máquina — ele se atualiza sozinho, por fora, e o número que fica
registrado não é o que o winget espera. A oferta volta todo dia, e um ícone que acende sempre
deixa de avisar. Duas coisas tratam isso:

- o **✕** que aparece ao passar o mouse na linha **para de avisar sobre aquele pacote** — ele sai
  da conta do ícone e passa a figurar no rodapé, em "*1 pacote silenciado — voltar a avisar*", que
  é o desfazer, no mesmo lugar. O silêncio é do pacote, e não da versão: senão o barulho voltaria a
  cada número novo, que é justamente o que se está calando;
- o botão **Atualizar** ao lado da versão aparece nos pacotes que o winget lista numa segunda
  tabela, sob "*exigem uma segmentação explícita para atualização*" — esses o **Atualizar tudo**
  não toca, e por isso ganham comando próprio. Quando só restam desses, o **Atualizar tudo** some:
  ele não teria o que fazer.

**Atualizar não abre janela.** **Atualizar tudo pelo winget** — e o **Atualizar** de cada linha —
roda o winget em segundo plano, sem terminal: o rodapé do cartão passa a dizer "*atualizando…*",
os botões ficam desabilitados enquanto isso, o ícone da barra troca a seta pelas duas setas em
círculo (assim dá para ver o andamento com o cartão fechado), e **quando termina o que foi
atualizado sai da conta na hora**, com a conferência confirmando logo atrás. Era esse o motivo da mudança: com o terminal, a dock não tinha como saber
que a atualização acabou, e sobrava para você clicar em "Conferir agora" para limpar o ícone.

Se alguma coisa falhar, a frase do winget aparece no cartão, em âmbar, com **Tentar num terminal**
ao lado — é a saída para o instalador teimoso, que insiste em abrir o assistente dele ou em
perguntar algo. A dock continua sem instalar nada por conta própria: ela só faz o que um clique
seu mandou fazer.

A conferência é feita **de três em três horas** quando está tudo em dia, e **de vinte em vinte
minutos enquanto há algo esperando** — porque esse é o estado que muda pelas suas mãos, e logo
depois. Clicar em **Abrir**, no Windows Update, agenda duas reconferências, dois e dez minutos
depois. E **toda instalação que o Windows Update termina** — pedida por você ou não, como as
definições do Defender que se instalam sozinhas — dispara uma conferência cinco segundos depois:
a dock ouve o aviso de "instalação concluída" que o próprio Windows escreve no log do Sistema, e o
ícone não fica mais mostrando um número que já passou até a volta seguinte do relógio.

A hora da última fica no rodapé do cartão. Abrir o cartão não refaz a consulta — ela mudaria de
tamanho debaixo do mouse. Quando quiser a resposta na hora, **Conferir agora** refaz as duas
perguntas com o cartão aberto, mostrando "conferindo…" enquanto isso, e pergunta também ao GitHub
pela [versão nova do WinDock](#atualizar): o cartão mostra "WinDock 1.0.0.N disponível" com o
**Atualizar** ao lado (o mesmo do presente da barra) ou diz que a dock já está na mais nova. Ele responde **em duas
etapas**: em uns três segundos vem o que o agente do Windows já sabe — que é a resposta certa logo
depois de você instalar algo, e o que faz o ícone apagar rápido —, e a busca completa chega atrás,
corrigindo se houver novidade.

Um ícone apagado com atualização existindo lá fora quer dizer que a conferência é de até três horas
atrás; o rodapé diz de quando ela é, e **Conferir agora** resolve. E quando alguma das duas
perguntas **falha** — o agente do Windows desligado por política, por exemplo —, o cartão diz isso
em âmbar, em vez de dizer que não há nada: são coisas diferentes.

Vem ligado, em **Configurações > Atualizações esperando**. Desligado, o ícone some da barra.

#### Energia

![O menu de energia](img/card-energia.png)

Sua foto e o nome da conta no topo, com há quanto tempo a máquina está ligada. Embaixo, as ações
numa lista, cada uma com o desenho na cor dela: primeiro as que mexem só na sua sessão (bloquear,
encerrar sessão), e depois de uma linha as que mexem na máquina inteira — o **Desligar**,
vermelho como o botão na barra, por último, longe de onde o cursor chega primeiro. A bateria e o
plano de energia ficam no [cartão da bateria](#bateria).

### Buscar aplicativos (`Alt+Espaço`)

![A busca](img/busca.png)

Digite parte do nome; `↑` `↓` andam na lista e `Enter` abre. `Esc` fecha.

Ela acha, nesta ordem de preferência, o que está **na dock**, os **aplicativos** instalados (os
mesmos do menu iniciar, só os que são programa — o link para o site, o manual em texto e a ajuda
que alguns instaladores põem lá ficam de fora), os seus **Locais** da barra, as pastas do Windows — **Lixeira**, **Este
Computador**, **Rede**, Documentos, Downloads — e os itens do **Painel de Controle** (Gerenciador
de Dispositivos, Opções de Energia, Programas e Recursos, Mouse…). A linha diz de onde veio:
"Aplicativo", "Local" ou "Painel de Controle". O nome do executável também vale: `cmd` acha o
Prompt de Comando e `regedit` o Editor do Registro, com o arquivo escrito ao lado. O nome idêntico
ao digitado vem na frente de um que só começa igual.

Aberta pela lupa da barra, a busca é **compacta**: mais estreita, com uma linha só por resultado —
o nome à esquerda e de onde veio à direita.

Para **executar um comando, caminho ou endereço**, use o prefixo `run`:

```
run notepad              run - notepad          run -notepad
run https://exemplo.com  run \\servidor\pasta
```

O traço é opcional e maiúsculas não importam. Buscar por `runtime` ou `rundll32` continua
achando os aplicativos: o prefixo só vale com um espaço ou traço depois dele.

Quantos resultados a lista mostra fica em **Configurações > Resultados na busca** (de 3 a 20).

### Mosaico de janelas

Organiza as janelas lado a lado, sem sobreposição, e mantém o arranjo conforme você abre e fecha
programas. Liga em **Configurações > Mosaico**.

Os atalhos abaixo são os **padrões**. Todos podem ser trocados ou desligados em
**Configurações > Mosaico > Atalhos**, escolhendo entre combinações que não brigam com as do
Windows. Cada linha mostra se o atalho está ativo ou se outro programa já tomou aquela
combinação. Escolher a combinação de outra ação troca as duas de lugar.

![O card de atalhos](img/config-atalhos.png)

| padrão | o que faz |
|---|---|
| `Ctrl+Alt+setas` | move o foco para a janela vizinha, inclusive no outro monitor |
| `Ctrl+Shift+setas` | troca a janela de lugar com a vizinha |
| `Ctrl+Alt+Shift+setas` | redimensiona a janela (a vizinha cede o espaço) |
| `Alt+C` | tira a janela do mosaico, centralizada (flutuando fora do lugar, recentraliza; já centralizada, volta pro mosaico) |
| `Alt+Shift+C` | devolve ao mosaico, de uma vez, todas as janelas que abriram flutuando |
| `Alt+Z` | minimiza a janela em foco |
| `Alt+W` | fecha a janela em foco |
| `Ctrl+Alt+C` | esquece o tamanho flutuante guardado do programa em foco |
| `Alt+T` | prende a janela em foco acima das outras (de novo, solta) |
| `Alt+Shift+← → ↑` | música: anterior, próxima, tocar ou pausar (vale com o mosaico desligado; precisa da barra superior) |
| `Ctrl+Alt+S` | abre as Configurações; já abertas, traz para a frente (vale com o mosaico desligado) |

Arrastar a divisória entre duas janelas também redimensiona. Uma janela minimizada **guarda o
lugar dela** e volta para a mesma posição ao ser restaurada.

Uma janela solta (flutuante, fora do mosaico, ou uma caixa de tamanho fixo) **largada em cima da
dock** — ou embaixo da barra superior — volta sozinha para a área livre ao soltar o mouse, com o
mesmo tamanho. Maximizada e tela cheia ficam como estão, e pelas laterais nada muda.

Cada programa tem **o seu tamanho de janela flutuante**: redimensione uma janela em modo
flutuante e é assim que as próximas desse programa vão nascer, sempre centralizadas no monitor
em que estiverem. Na primeira vez, sem tamanho guardado, a janela ocupa 60% da tela. O tamanho
fica em **Configurações > Tamanho das janelas flutuantes**, onde dá para esquecer um app ou todos,
e no `FloatingSizes` do `config.json`, com o nome do executável (ou o AppUserModelID, que é
o que separa um perfil do Chrome do outro); apagar uma linha de lá devolve o app aos 60%. Uma
janela maximizada não conta como escolha de tamanho.

### Abrir flutuando

Ligando **Configurações > Mosaico > Abrir flutuando**, toda janela nova nasce fora do grid —
centralizada, no tamanho guardado daquele programa (ou 60% da tela, na primeira vez). O mosaico
deixa de ser o destino automático e passa a ser um gesto seu: `Alt+C` põe a janela em foco no
grid, e `Alt+Shift+C` põe todas as que abriram flutuando de uma vez.

As janelas que você mandou flutuar à mão ficam onde estão — o `Alt+Shift+C` não desfaz escolha
sua. E as que já estavam abertas quando a dock subiu continuam no mosaico: a opção só vale do
momento em que a janela aparece.

Programas que não devem entrar no mosaico vão em **Configurações > Mosaico > Exceções**.
Aceita três formas:

- `Master.exe` — o nome do executável;
- `Microsoft.WindowsCalculator_8wekyb3d8bbwe!App` — o AppUserModelID, para apps como a Calculadora
  e as Configurações, cuja janela pertence ao `ApplicationFrameHost.exe` e não ao próprio app;
- `classe:OperationStatusWindow` — a classe da janela, quando só **uma** janela do programa
  incomoda — excluir o executável inteiro levaria junto todas as outras janelas dele. (A caixa
  "0% concluído" do Explorer, o caso clássico, já fica de fora sozinha e aparece centralizada.)
  Para descobrir a classe, ligue **Registrar cada passo no log** (veja abaixo) e procure as linhas
  `Refresh: ... [Classe] fora do mosaico`.

### Registrar cada passo no log

O log em `%APPDATA%\WinDock\windock.log` guarda o que deu errado. Ligando **Registrar cada passo no
log**, ele passa a guardar também o que deu certo — cada janela que entra e sai do mosaico e por
quê, cada leitura da bandeja, cada atalho registrado ao subir. É o que responde "por que essa
janela não entrou no mosaico" sem adivinhação.

Fica desligado, e não por causa do espaço em disco: cada passo é uma escrita, e com o disco ocupado
— descompactando um arquivo grande, por exemplo — é a dock que espera na fila do disco. Ligue
enquanto investiga alguma coisa e desligue depois. Vale na hora, sem reiniciar a dock.

O arquivo enche rápido com isso ligado: aos 256 KB ele vira `windock.1.log` e um novo começa, então
a volta anterior fica guardada. Se a dock não chegar a abrir — e aí não há painel onde clicar —, um
arquivo vazio chamado `rastrear` nessa mesma pasta liga o rastro já no arranque seguinte.

### Ordem dos itens da barra

**Configurações > Ordem dos itens da barra** lista os itens dos dois cantos com setas para
mover. A barra muda na hora. A música entra como **dois itens separados** (a informação e os
controles), então dá para afastá-los ou juntá-los.

Só entram na lista os itens **ligados** em **Itens da barra**: o brilho desligado não aparece, e
o relógio no centro também não, porque ele não ocupa lugar nos cantos. Um item desligado guarda o
lugar dele e volta ali quando é religado. O que está ligado mas sem nada para mostrar agora (a
música parada, nenhum pen-drive) aparece **apagado**, e cada toque numa seta passa direto por ele:
o item vai até o próximo vizinho que está de fato na barra, e a barra sempre muda.

### Barra em ilhas

**Configurações > Barra em ilhas** tira a faixa de fundo e deixa pílulas: o relógio numa, os ícones
do canto direito em outra, com a área de trabalho aparecendo entre elas. Para dividir os ícones em
mais ilhas, marque **nova ilha** no item que deve abrir a ilha seguinte, na lista de
[ordem](#ordem-dos-itens-da-barra) — a ilha vai dele até o próximo marcado. Uma ilha cujos itens
estão todos escondidos (a música parada, nenhum pen-drive) some junto. A altura reservada no topo
da tela continua a mesma: janelas maximizadas não sobem para o vão entre as ilhas.

Com as ilhas ligadas aparece **Margens das ilhas**, como as margens da pílula da dock: a folga de
cima e de baixo (zero em cima encosta as ilhas no topo da tela), a distância das bordas da tela até
as ilhas das pontas e o vão **entre ilhas**. As pontas continuam redondas em qualquer altura.

**Contorno das ilhas** põe uma borda em volta de cada ilha, com **Cor do contorno** (em hex ou pela
paleta) e **Espessura do contorno** (1 a 3 pixels). Com a opacidade da barra em zero a ilha não
aparece, só os ícones, e o contorno é o que mostra o formato dela. Ele é desenhado por dentro da
ilha, por isso a espessura para em 3: mais grosso, cortaria os ícones.

### Papel de parede

**Configurações › Papel de parede** deixa a dock cuidar do papel de parede a partir de uma pasta
(desde a 1.0.0.80). Ligue **Papel de parede pela dock** e escolha a **Pasta**: entram só os
arquivos da própria pasta, sem as subpastas.

- **Animados** (`.mp4`, `.m4v`, `.mov`, `.wmv`, `.webm` e `.gif`) tocam atrás dos ícones da área de
  trabalho, sem som e em laço, em todos os monitores, cada um cortado para encher a tela. O `.webm`
  depende da extensão de VP9 da Microsoft Store.
- **Estáticos** (`.jpg`, `.png`, `.bmp`) viram o papel de parede do próprio Windows, como se
  escolhidos nas Configurações dele, e continuam lá com a dock fechada.

**Dar vida às imagens paradas** (desde a 1.0.0.82) põe movimento numa imagem parada sem tirar a
nitidez dela. A imagem continua sendo o papel de parede do próprio Windows, e a dock põe por cima,
numa camada transparente, só o movimento: as **velas tremulam** com um brilho quente, uma
**neblina** passa devagar pelo céu e pela paisagem ao fundo, e **brasas** sobem das velas enquanto
**grãos de poeira** flutuam pela cena, tudo a 12 quadros por segundo, o ritmo da pixel art. Não há
nada a marcar: as velas e o céu são achados nos próprios pixels da imagem, então vale para qualquer
imagem da pasta. Foi afinado nas cenas isométricas em pixel art sobre fundo preto (a Capela, os
Quartos Góticos); numa foto comum quase nada passa nos filtros, e o efeito fica discreto ou some.

Com a dock fechada, na tela de bloqueio ou se algo der errado, aparece a mesma imagem, só que
parada. Os efeitos **pausam** junto com os animados (sessão bloqueada, bateria) e **por monitor**:
só anima o monitor em que a área de trabalho aparece. Os efeitos se apoiam no ajuste do papel de
parede do Windows (Preencher, Ajustar, Ampliar ou Centralizar); em Lado a lado e Estender a dock
não sabe onde cada vela foi parar, avisa embaixo da lista e deixa a imagem parada. Se o papel de
parede for trocado pelas Configurações do Windows, os efeitos se apagam no segundo seguinte.

**Personagens que se mexem.** Um personagem não é achado sozinho (o manto vermelho do Penitente e
o tapete vermelho embaixo dele são a mesma cor para a análise), então ele é traçado à mão, num
arquivo por imagem em `%APPDATA%\WinDock\papel-com-vida\<nome da imagem>.json`, com uma ou mais
partes, cada uma com o contorno em pixels da imagem (`Outline`) e um tipo de movimento:

- `"Motion": "Breath"` (o padrão) — respiração: o tronco assenta até `Amount` pixels e volta,
  devagar nas pontas, numa volta de `Seconds`; o peito encolhe na faixa `Ramp` de baixo, acima do
  que fica parado (o cinto). `Blade` (do punho à ponta) faz um brilho correr a lâmina de tempos em
  tempos.
- `"Motion": "Idle"` — o idle do Penitente no jogo: o tronco sobe `Amount` pixels de uma vez, fica
  em cima quase metade da volta e desce (1,2 s).
- `"Motion": "Cloth"` — pano ao vento: uma onda que desce pelo pano, presa em cima, `Amount`
  pixels na ponta solta: `"Free": "left"` ou `"right"` para um pano preso de um lado (a capa), e
  `"both"` para o que pende de um varão (as bandeiras). Com `"Anchor": "bottom"` o preso é
  embaixo: é como o corpo de um personagem balança de leve, parado na cintura.

Preso embaixo, o balanço vira uma inclinação suave (o corpo, um caule, um rabo), e não uma onda
que dobraria o meio para um lado e a ponta para o outro.

No mesmo arquivo, `"Lights": false`, `"Fog": false` e `"Particles": false` desligam o que a
análise acha sozinha (o brilho das velas, a neblina, as brasas e a poeira) para as imagens em que
ela erra — num quarto moderno em voxel, o "céu" era o tapete azul e a "vela", uma flor amarela.

Já vêm traçadas: a **Capela** e o **Santuário** (o Penitente balançando preso no cinto, a capa
vermelha à esquerda da perna e as quatro bandeiras), o **Quarto do Penitente** (o Penitente, os
dois estandartes com franja e o pano ao lado do quadro) e o **Room** (o rabo do gato e as duas
plantas do vaso, sem os efeitos automáticos). O pedaço é recortado da imagem com a mesma
ampliação do Windows, e os quadros mudam de pixel inteiro em pixel inteiro, sem borrar.

Em **Usar**, escolha só os animados, só os estáticos ou os dois. A lista **Papel de parede** mostra
o que está na tela, e escolher outro troca na hora; **Próximo** passa para o seguinte. **Trocar
sozinho** faz a rotação pela pasta a cada 5 minutos até 1 dia, em ordem alfabética ou, com **Ordem
aleatória**, sorteando (nunca repete o atual).

O animado **pausa sozinho** quando ninguém o vê: com as janelas cobrindo a área de trabalho de
todos os monitores, com a sessão bloqueada e, com **Pausar na bateria** ligado (o padrão), com o
notebook fora da tomada. Fica parado no quadro em que estava e volta a tocar em até um segundo
depois que a área de trabalho aparece (Win+D, uma janela minimizada). As frestas do mosaico entre
as janelas não contam: só um pedaço que dê para olhar faz o vídeo tocar.

**O GIF vira vídeo na primeira vez** que é usado, o que leva alguns segundos (cerca de 11 s num GIF
de 2560×1080 com 24 quadros; a linha "Preparando…" aparece embaixo da lista). O vídeo fica guardado
em `%LOCALAPPDATA%\WinDock\papel-animado` e serve das próximas vezes; trocar o GIF gera outro, e o
que ninguém usa há 60 dias é apagado. Tocar o vídeo gasta muito menos que tocar o GIF quadro a
quadro.

**Quanto custa.** Um vídeo de 1080p tocando ocupa, na Radeon integrada da máquina em que a dock é
feita, perto de um terço da parte 3D da placa e 6% de um núcleo de CPU, e a dock passa a usar
uns 160 MB a mais de memória. Pausado, não gasta placa nem CPU. Um GIF convertido, de 10 quadros por
segundo, gasta bem menos que um vídeo de 30. A imagem com vida é bem mais leve: na mesma máquina,
com os dois monitores animando, uns 3 pontos a mais da parte 3D da placa, 2 de CPU no gerenciador
de janelas do Windows e uns 60 MB na dock; com o Penitente e as quatro bandeiras da Capela, mais
uns 40 MB (os quadros de cada parte que se mexe ficam guardados).

Fechar a dock ou desligar a opção tira o animado e deixa à mostra o papel de parede do Windows.
O papel animado precisa do Windows 11 24H2 ou mais novo, em que os ícones da área de trabalho
ficam dentro da janela `Progman`; num Windows mais antigo a linha embaixo da lista avisa que ele
não funciona ali, e os estáticos funcionam normalmente.

## Atualizar

**Pela própria dock.** Quando sai uma versão nova nas **Releases**, aparece um **presente azul**
à esquerda da seta das atualizações (ele não existe enquanto a dock está em dia). O clique
pergunta, baixa a versão nova no mesmo sabor da que está rodando (com ou sem o .NET embutido),
troca o executável **no mesmo lugar** e reabre a dock — a tarefa de logon continua valendo. O
executável antigo fica ao lado como `WinDock.exe.old` e é apagado na abertura seguinte; se a troca
falhar no meio, ele volta para o lugar.

O GitHub é consultado **uma vez por dia** (a API sem login tem cota por hora). Para perguntar na
hora, use **Verificar agora** em **Configurações > Notas da versão**, ao lado da versão em uso, ou
o **Conferir agora** do cartão de atualizações. O presente desliga em
**Configurações > Avisar nova versão do WinDock**. A troca só acontece num executável de arquivo
único e numa pasta onde a dock possa gravar; fora disso, o clique abre a página da Release.

O build local também sabe a versão: o `dotnet publish` carimba a tag mais recente do repositório
(`1.0.0.32`, ou `1.0.0.32-dev.3` com commits depois dela), pela mesma regra do GitHub. É isso que
faz o presente aparecer na dock de `dist` quando sai uma tag mais nova que a dela.

**À mão:**

1. Saia pela dock (botão direito > **Sair do WinDock**) — com o app rodando, o arquivo fica
   travado e a publicação falha com `MSB3021`;
2. baixe a versão nova nas **Releases**, ou rode o `dotnet publish ...` de novo (o comando da
   instalação);
3. copie o executável novo por cima do que está em uso;
4. abra outra vez.

Suas preferências e os apps fixados ficam em `%APPDATA%\WinDock\config.json` e sobrevivem à
troca do executável.

## Remover

```powershell
# 1. feche a dock pelo menu (botão direito num ícone > Sair do WinDock)

# 2. tire do início automático (a tarefa, e a chave Run se ela tiver sido usada)
schtasks /delete /tn WinDock /f 2>$null
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" `
                    -Name WinDock -ErrorAction SilentlyContinue

# 3. apague o executável
Remove-Item "$env:LOCALAPPDATA\Programs\WinDock" -Recurse -Force -ErrorAction SilentlyContinue

# 4. apague as preferências (opcional: aqui estão os apps fixados)
Remove-Item "$env:APPDATA\WinDock" -Recurse -Force -ErrorAction SilentlyContinue
```

Não há nada além disso: sem serviço, sem entrada em "Aplicativos instalados", sem arquivo em
`Program Files`.

## Onde ficam os arquivos

| o quê | onde |
|---|---|
| Executável | onde você copiou (sugestão: `%LOCALAPPDATA%\Programs\WinDock`) |
| Preferências e apps fixados | `%APPDATA%\WinDock\config.json` |
| GIFs do papel de parede já convertidos em vídeo | `%LOCALAPPDATA%\WinDock\papel-animado` (pode apagar: são refeitos quando preciso) |
| Personagens que respiram, traçados por imagem | `%APPDATA%\WinDock\papel-com-vida\<nome da imagem>.json` |
| Início automático | tarefa agendada `WinDock` (plano B: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, valor `WinDock`) |

O `config.json` pode ser editado à mão com a dock fechada; ela grava o arquivo ao sair, então
uma edição feita com o app aberto seria sobrescrita.

## Se algo ficou fora do lugar

### A área de trabalho ficou encolhida, ou a barra do Windows sumiu

Acontece se o processo for morto à força (Gerenciador de Tarefas, `Stop-Process -Force`,
queda de energia) enquanto a barra estava escondida: a dock não chega a desfazer o que fez.
Abrir e sair pelo menu resolve. Para consertar sem abrir a dock:

```powershell
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Fix {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cb; public RECT mon; public RECT work; public uint f; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string n);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
  [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
  [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, ref RECT r, uint c);
  public static void Run() {
    ShowWindow(FindWindow("Shell_TrayWnd", null), 5);          // barra de volta
    var p = new POINT();
    var mi = new MONITORINFO(); mi.cb = Marshal.SizeOf(typeof(MONITORINFO));
    GetMonitorInfo(MonitorFromPoint(p, 1), ref mi);
    var work = mi.work;
    SystemParametersInfo(0x002F, 0, ref work, 0x0002);         // shell recalcula a área útil
  }
}
'@
[Fix]::Run()
```

Reiniciar o Explorer (`Stop-Process -Name explorer -Force`) também resolve, ao custo de fechar
as janelas do Explorer abertas.

### Uma janela ficou por baixo da dock

A dock fica sempre por cima, e com **Reservar a faixa** ligado o Windows encolhe a área útil:
janela maximizada para acima dela. Uma janela solta, não — o Windows a deixa no tamanho em que
estava, e apps como o Discord e o WhatsApp instalado pelo navegador reabrem com o tamanho que
gravaram. Nos apps de conversa a parte de baixo é a caixa de mensagem.

Desde a 1.0.0.72 a dock sobe sozinha a janela solta que abre, volta ao primeiro plano, é restaurada
ou é largada invadindo a faixa dela (ou a da barra de cima), e anota no log `windock.log`, em
`%APPDATA%\WinDock`. Procure as linhas que começam com `faixa reservada:`:

| a linha diz | o que é |
|---|---|
| `… movida para y …` | a janela estava por baixo e subiu |
| `… "Reservar a faixa" está desligado` | a opção está desligada em **Configurações > Dock**: ligue |
| `… a área útil não desconta a faixa da dock` | o Windows esqueceu a reserva (o Explorer reiniciou); sair e abrir a dock resolve |
| `… maximizada além da área útil` | o próprio app calculou o tamanho maximizado sem descontar a dock; restaurar e maximizar de novo costuma resolver |

**Com a barra do Windows embaixo**, na mesma borda da dock (o padrão do Windows): em **Barra do
Windows > Esconder** a dock fica encostada na borda da tela; em **Recolher na borda** ela fica logo
acima da faixa em que a barra do Windows reaparece com o mouse. Até a 1.0.0.74, nos dois casos a
dock boiava acima de uma faixa vazia e as janelas maximizadas passavam por baixo dela.

Com a barra do Windows escondida, a dock só ignora **ela**: a barra de cima e a barra de qualquer
outro programa continuam valendo. Dock no topo fica logo abaixo da barra de cima; na lateral,
começa onde a barra de cima termina (desde a 1.0.0.76; na 1.0.0.75 as duas se sobrepunham).

### A dock parava enquanto um programa abria

Até a 1.0.0.75, com o **mosaico** ligado, a dock e a barra de cima ficavam sem responder — sem
realce no ícone, sem clique, relógio parado — enquanto um programa recém-aberto carregava: para
colocar a janela nova no lugar, a dock esperava o programa atender, e um programa que ainda está
abrindo não atende. Voltava sozinha quando ele terminava. Desde a 1.0.0.76 o pedido fica na fila
da janela e a dock não espera; a janela vai para o lugar (o centro, com **abrir flutuando**, ou o
bloco dela no grid) quando o programa termina de abrir. Clicar no ícone de um programa travado
também não prende mais a dock.

Havia uma segunda causa, corrigida na 1.0.0.78: o próprio clique que abre o programa. Antes de
deixar abrir um executável que nunca viu — grande e sem assinatura, recém-instalado ou
recém-publicado —, o Windows confere o arquivo, e isso passa de dez segundos; a dock esperava
junto. Agora a abertura corre em segundo plano. A espera do Windows continua existindo, e nela o
ícone **pulsa** para mostrar que o clique pegou; clicar de novo não abre outra cópia. No
`windock.log` fica uma linha por abertura demorada:

```
abrir 'GTerm' levou 12,8 s até o processo nascer: o Windows conferindo o arquivo (…)
```

Se a linha aparece toda vez para o mesmo programa, é ele que está sendo conferido a cada
publicação; assinar o executável é o que tira essa espera.

### `Alt+Espaço` não abre a busca

Outro programa já registrou o atalho — o **PowerToys Run** usa o mesmo por padrão. A dock avisa
na abertura quando não consegue registrar. Saídas: desligar o atalho no outro programa, ou usar
o menu de contexto da dock > **Buscar aplicativos**.

### A busca demora na primeira vez

Nos primeiros segundos depois do logon a dock ainda está montando a lista de aplicativos em
segundo plano. Passado isso, cada busca leva menos de 2 ms.

### Um ícone não abre nada ao ser clicado

A dock registra o que falhou em `%APPDATA%\WinDock\windock.log`:

```powershell
Get-Content "$env:APPDATA\WinDock\windock.log" -Tail 20
```

**"falha ao abrir"** é alvo que mudou de lugar. App que se atualiza trocando a pasta da versão —
os da Microsoft Store (o Spotify) e os instalados pelo Squirrel (o Discord, o Postman) — é
consertado sozinho: em até meio minuto a dock acha a pasta nova e registra
`fixado '...': o app mudou de versão`. Para um programa reinstalado em outro lugar, apague o botão
e fixe de novo.

**"a janela não veio para a frente"** é o Windows recusando a troca de foco para aquela janela. A
própria linha ainda sugere "app rodando como administrador", mas essa deixou de ser a causa desde
que a dock passou a rodar elevada — o identificador e o título da janela que vêm junto são o ponto
de partida para investigar.

Num ícone da **bandeja**, com a opção de falar direto com os programas desligada, **"a bandeja mudou desde a última leitura"** quer dizer que um ícone
apareceu ou sumiu depois de a lista ter sido lida — a dock prefere não acionar nada a acionar o
ícone errado. Clique na seta duas vezes para reler e tente de novo.

Arquivo vazio ou inexistente significa que nada falhou — se ainda assim o clique não faz o que
você espera, é comportamento e não erro (por exemplo: clicar no app que já está em foco minimiza).

### A publicação falha com `MSB3021` / arquivo em uso

A dock está rodando e segurando o `.exe`. Saia por **Sair do WinDock** e publique de novo.

### A dock não aparece

Confira se o processo subiu:

```powershell
Get-Process WinDock -ErrorAction SilentlyContinue | Select-Object Id, Path
```

Se estiver rodando e mesmo assim invisível, provavelmente ela está numa borda diferente da que
você espera (ou fora da tela, depois de trocar de monitor). Apague o `config.json` e abra de
novo para voltar aos padrões — os apps fixados se perdem, o resto volta ao normal:

```powershell
Remove-Item "$env:APPDATA\WinDock\config.json"
```
