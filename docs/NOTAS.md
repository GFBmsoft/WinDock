# Notas da versão

<!--
  O histórico que aparece em Configurações › Notas da versão. Este arquivo vai embutido no
  executável (veja o WinDock.csproj) e é lido pelo ReleaseNotes.cs, que só entende duas coisas:

    ## 1.0.0.44 — 06/10/2026     uma versão, com a data
    - texto                       uma mudança dela

  A mais nova em cima. Toda tag nova ganha a sua entrada aqui ANTES de ser criada — é o commit da
  tag que leva a nota junto. Escrito para quem usa a dock: o que mudou na tela, e não no código.
-->

## 1.0.0.96 — 18/12/2026
- A dock volta a ouvir o aviso do Windows de que as barras da tela mudaram: quando a barra de outro programa aparece ou sai na mesma borda, ela se ajeita na hora.

## 1.0.0.95 — 18/12/2026
- A faixa da dock não se perde mais quando o Windows demora a responder logo depois de ligar: a dock espera a resposta dele, como os outros programas fazem.

## 1.0.0.94 — 18/12/2026
- A busca acha o fixado renomeado também pelo nome de antes, e ele não aparece mais duas vezes (o da dock com o nome novo e o app instalado com o nome antigo).

## 1.0.0.93 — 18/12/2026
- As janelas não ficam mais por baixo da dock. Desde a 1.0.0.92 a faixa da dock podia não ser reservada: com a dock aberta antes do Windows terminar de subir, o pedido dela ia parar na própria bandeja e não chegava ao Windows. Agora vai direto.
- Dá para dar outro nome a um fixado: botão direito no ícone > Renomear..., ou Configurações › Dock › Nome de cada fixado. O nome aparece na dica e na busca; apagar volta ao automático. Era o caso da Loja, que aparecia como "ApplicationFrameHost".
- Com os ícones desenhados ligados, o site instalado como app pelo Chrome que ficou com a inicial num quadrado cinza passa a ter o quadrado preto, mais perto dos outros desenhos.

## 1.0.0.92 — 17/12/2026
- Clicar num ícone da bandeja abre o programa na hora. A dock passou a falar direto com os programas, sem abrir escondido o painel de ícones ocultos do Windows a cada clique: a janela em que você está não perde mais o foco, e o cartão abre com a lista já certa.
- O menu do botão direito abre onde você clicou. Programa que não tem menu na bandeja, como o Master, ganha um da dock, embaixo da seta da bandeja, com Abrir e Finalizar tarefa (que encerra só ele, e não o que ele abriu).
- O ponteiro do mouse não trava mais com o botão direito num ícone sem menu: a dock o segurava por um segundo e meio, esperando um menu que não vinha.
- Programa que só abria com duplo clique na bandeja abre com um clique no cartão.
- Ícone sem nome mostra o nome do programa no lugar de "Ícone da bandeja 2".
- Para voltar ao jeito antigo, desligue "Falar direto com os programas da bandeja" em Configurações › Itens da barra.

## 1.0.0.91 — 17/12/2026
- O erro de uma ferramenta em segundo plano não some mais do cartão da chave de boca antes de ser visto: ele fica quando você cancela depois do erro, quando a ferramenta falha com o cartão se fechando e quando um app em tela cheia esconde a barra.
- Cancelar uma ferramenta que já tinha falhado sozinha mostra "Falhou", e não mais "Cancelado".
- Script que só escreve texto e termina com mensagem de erro, mesmo dizendo que deu certo, fica no cartão com "Concluído · veja a saída".

## 1.0.0.90 — 09/12/2026
- O resultado de uma ferramenta em segundo plano não fica mais no cartão da chave de boca depois que ela termina bem ou é cancelada: o cartão fecha e, reaberto, mostra só a lista. Com erro, o resultado fica até o cartão ser fechado uma vez, para o motivo ser visto.

## 1.0.0.89 — 09/12/2026
- Ferramenta em segundo plano que termina bem fecha o cartão da chave de boca sozinha, sem ficar por cima do que ela abriu. Com erro, ou cancelada, o cartão fica aberto com o motivo à vista; o resultado continua lá até o ✕.

## 1.0.0.88 — 09/12/2026
- Ferramentas em segundo plano: um script da chave de boca (.ps1, .bat ou .cmd) pode rodar sem janela, com o andamento resumido no próprio cartão. Ligue "Em segundo plano" abaixo do comando, em Configurações › Itens da barra › Ferramentas.
- O script que escreve linhas ##windock ganha seções com resumo, detalhes, barra de progresso e botões no lugar das perguntas do terminal; o grun (git_update.ps1 -Dock) já fala assim, e os dois "wq" viraram "Copiar para o Bmsoft_Teste" e "Abrir o master.exe".
- Enquanto a ferramenta roda, a chave de boca fica verde-água, e âmbar quando ela espera você. Com o cartão fechado, um balão avisa da pergunta e do fim. "Ver saída" mostra o texto inteiro, e "Cancelar" para o script como o Ctrl+C.

## 1.0.0.87 — 02/12/2026
- A cota de IA não fica mais parada depois de adiantar a data do Windows e voltar. Uma espera marcada com a data adiantada fazia a dock esperar até a data falsa chegar, sem atualizar; o GTerm e o ctop, que dividem a leitura com ela, ficavam parados junto.
- Espera de mais de duas horas é ignorada, porque nenhuma espera pedida de verdade passa disso. A primeira leitura da dock depois que a data volta já solta o GTerm e o ctop também.

## 1.0.0.86 — 23/11/2026
- O clique numa notificação da Segurança do Windows abre a Segurança do Windows, e não mais uma janela do Explorer. Vale para as outras notificações do próprio Windows: a dock abre o app que tem o nome delas.
- Notificação do Windows sem app para abrir, como a do Windows Update, abre a Central de Notificações, com a notificação ainda lá para o clique de verdade.

## 1.0.0.85 — 23/11/2026
- Os aparelhos Bluetooth podem ganhar um apelido que só a dock mostra: "Attack Shark X11" no lugar de "X11mouse2". O lápis que aparece ao passar o mouse na linha do aparelho, no cartão do Bluetooth, abre as Configurações com o campo dele pronto para digitar; a lista inteira fica em Configurações › Itens da barra › Nomes dos aparelhos Bluetooth.
- O apelido aparece no cartão do Bluetooth e na dica do ícone da barra. O Windows continua com o nome dele, que aparece na dica do apelido, e apagar o apelido volta a ele.

## 1.0.0.84 — 18/11/2026
- A capa do álbum não falta mais na barra de cima. Quando o programa de música mandava a capa um instante depois do nome da faixa, a barra ficava sem ela, ou com a da faixa anterior, e só o cartão aberto mostrava a certa.
- Toda faixa nova é conferida de novo um segundo e meio depois, para pegar a capa que chega atrasada mesmo quando o programa não avisa.
- Com o cartão "Tocando agora" aberto, a capa deixou de ser redesenhada a cada segundo.

## 1.0.0.83 — 18/11/2026
- A cota de IA não abre mais de manhã com o número de ontem. O login do Claude Code vence de madrugada, e a dock que abria antes de você usar o Claude Code mostrava a última leitura da véspera como se fosse de agora, sem aviso nenhum, por até dez minutos.
- Uma janela de cota que já zerou aparece com 0% e "zerou às…", em vez do número de antes de zerar. A de 7 dias, que ainda vale, continua com o número dela.
- Quando os números não são de agora, o aviso em âmbar diz de quando são e por quê, com o dia se não for de hoje: "sem atualizar desde ontem às 16:34 · sessão expirada".
- Assim que o Claude Code renova o login, a dock lê a cota no minuto seguinte, sem esperar a próxima volta de dez minutos.

## 1.0.0.82 — 17/11/2026
- Papel de parede com vida, em Configurações › Papel de parede › Dar vida às imagens paradas: a imagem parada continua sendo o papel de parede do Windows, nítida como sempre, e a dock põe movimento por cima. As velas tremulam com um brilho quente, uma neblina passa devagar pelo céu e pela paisagem ao fundo, brasas sobem das velas e grãos de poeira flutuam pela cena.
- As velas e o céu são achados sozinhos nos pixels da imagem, então vale para qualquer imagem da pasta; foi feito para as cenas isométricas em pixel art (numa foto comum o efeito quase some).
- Personagens e panos também se mexem nas imagens que já vêm preparadas: na Capela e no Santuário o Penitente balança de leve, preso no cinto, com um brilho correndo a lâmina da espada, e a capa e as bandeiras ondulam ao vento; no Quarto do Penitente, ele e os estandartes; no Room, o rabo do gato e as plantas do vaso.
- O movimento anda a 12 quadros por segundo, o ritmo da pixel art, e só no monitor em que a área de trabalho aparece. Pausa junto com os animados (área coberta, sessão bloqueada, bateria). Com a dock fechada fica a imagem parada.

## 1.0.0.81 — 16/11/2026
- Com os ícones desenhados ligados, os programas da família (GRepos, GTerm, GTest, GConv, GSQL e os outros G*) perdem o quadrado escuro que tinham atrás e ficam como os desenhados: só o desenho, sem fundo, com a moldura aparecendo só com o mouse em cima. Antes eles eram os únicos da dock com fundo escuro.

## 1.0.0.80 — 16/11/2026
- Papel de parede pela dock, em Configurações › Papel de parede: escolha uma pasta e a dock cuida do resto. Vídeos (.mp4, .mov, .wmv, .webm) e GIFs tocam atrás dos ícones da área de trabalho, sem som e em todos os monitores; imagens paradas (.jpg, .png, .bmp) viram o papel de parede do próprio Windows.
- Dá para usar só os animados, só os estáticos ou os dois, escolher o papel de parede na lista, passar para o próximo e ligar a troca automática, de 5 minutos a 1 dia, em ordem ou sorteada.
- O animado pausa sozinho quando ninguém o vê: com as janelas cobrindo a área de trabalho, com a sessão bloqueada e, se você quiser, com o notebook fora da tomada. Volta a tocar quando a área de trabalho aparece.
- Um GIF vira vídeo na primeira vez que é usado (leva alguns segundos), e o vídeo fica guardado para as próximas: assim ele gasta bem menos que tocado quadro a quadro.

## 1.0.0.79 — 16/11/2026
- A cota de IA voltou a se atualizar com o GTerm aberto. A dock e o GTerm perguntavam a cota cada um por conta própria, com o mesmo login, e a conta passou a recusar as perguntas da dock: o cartão parava num número velho enquanto o GTerm seguia mostrando o atual.
- Agora a dock usa o número que o GTerm ou o ctop acabaram de ler, e olha de minuto em minuto se há um mais novo, sem perguntar nada à conta. Quando é ela quem lê, o número serve aos outros dois. E se a conta pedir uma pausa, a pausa vale para os três.

## 1.0.0.78 — 12/11/2026
- Abrir um programa pela dock não trava mais a dock. Antes de deixar abrir um programa que nunca viu — um executável grande e sem assinatura, recém-instalado ou recém-publicado —, o Windows leva mais de dez segundos conferindo o arquivo, e a dock e a barra de cima ficavam paradas esse tempo todo. Agora quem espera é só a abertura, em segundo plano: a dock continua respondendo.
- Enquanto a abertura demora, o ícone pulsa de leve para mostrar que o clique pegou, e outro clique no mesmo ícone não abre uma segunda cópia. Na abertura comum, que leva um instante, nada pisca.
- A busca (Alt+Espaço) abre os programas do mesmo jeito, sem prender a dock.
- A abertura que passa de dois segundos fica anotada no log, com o tempo que o Windows levou.

## 1.0.0.77 — 12/11/2026
- "Reservar a faixa" desligado vale na hora: a dock devolve a faixa ao Windows e as janelas maximizadas passam a ir até a borda da tela. Antes a área de trabalho continuava encolhida até a dock ser fechada e aberta de novo — a opção parecia não fazer nada.
- Barra do Windows escondida: no lado em que ela fica, a área das janelas maximizadas vai direto até a dock (ou a barra de cima), ou até a borda da tela. Antes a conta somava a altura da barra de segundo em segundo, e em alguns arranjos a área parava num lugar que não era nenhum dos dois.

## 1.0.0.76 — 12/11/2026
- A dock e a barra de cima não param mais enquanto um programa abre. Com o mosaico ligado, a dock esperava o programa recém-aberto responder para colocar a janela dele no lugar, e ficava travada — sem realce, sem clique, relógio parado — pelo tempo que ele levasse carregando; clicar em outro programa nesse meio-tempo era quando se notava. Agora o pedido fica na fila da janela, que vai para o lugar quando o programa termina de abrir, e a dock segue respondendo.
- O mesmo vale para o clique no ícone de um programa que não está respondendo (minimizar, trazer para a frente), para os atalhos do mosaico e para a busca aberta com um programa travado na frente: nenhum deles espera mais pelo programa.
- Mosaico: a janela "(Não está respondendo)" que o Windows põe no lugar de um programa travado não conta como janela nova — não ganha um bloco no grid nem é centralizada.
- Dock no topo ou na lateral, com a barra do Windows escondida: não passa mais por cima da barra de cima. No topo ela fica logo abaixo; na lateral, começa onde a barra de cima termina. A barra de outro programa na mesma borda da dock também volta a ser respeitada.
- Barra do Windows embaixo: depois de uma troca de resolução (tirar o notebook da base, sessão remota), as janelas maximizadas acompanham o lugar novo da dock. Antes o limite antigo ficava valendo até alguém mexer numa opção, e elas voltavam a passar por baixo da dock.

## 1.0.0.75 — 06/11/2026
- Dock com a barra do Windows embaixo (o padrão do Windows): com a barra escondida, a dock agora encosta na borda da tela, em vez de boiar acima de uma faixa vazia; com a barra só recolhida, ela fica logo acima da faixa em que a barra reaparece. Nos dois casos as janelas maximizadas param acima da dock — antes passavam por baixo dela.

## 1.0.0.74 — 06/11/2026
- Notificações: a dock desliga a faixa do próprio Windows (o balão no canto da tela), para o aviso não aparecer duas vezes — uma no balão da dock e outra no do Windows. Vale para todos os apps que já mandaram notificação e para cada app novo a partir da segunda notificação dele. A notificação continua na Central e no sino. A opção é "Desligar a faixa do Windows", em Configurações › Itens da barra › Notificações; desligando, voltam só as faixas que a dock desligou.

## 1.0.0.73 — 06/11/2026
- Dicas do mouse: texto comprido quebra a linha em vez de ser cortado no meio da palavra. Acontecia em todo lugar — nas Configurações ("Tirar da lista (volta se chegar outra notificação de"), no volume, no Conferir agora das atualizações e na dica de janelas com título longo na dock.
- Volume na barra: fica verde até 69%, amarelo de 70% a 90% e vermelho acima disso. Antes o amarelo já começava em 30% e o vermelho passando de 70%.

## 1.0.0.72 — 06/11/2026
- Dock: janela que abre, volta para a frente ou é largada por baixo da dock sobe sozinha para cima dela. Apps como o Discord e o WhatsApp instalado pelo navegador reabrem no tamanho que gravaram, e a caixa de mensagem ficava escondida atrás da dock. Antes só o mosaico fazia isso; agora vale com ele desligado também.
- Cada janela que fica por baixo da dock entra no log, com o motivo quando não dá para movê-la (por exemplo, "Reservar a faixa" desligado). Veja "Uma janela ficou por baixo da dock" no manual.

## 1.0.0.71 — 03/11/2026
- Barra em ilhas: opção de contorno em volta de cada ilha, com cor e espessura (1 a 3 pixels), em Configurações › Barra superior. Com a opacidade da barra em zero, é o contorno que mostra o formato das ilhas.
- Dock: opção de ícones desenhados para os fixados, no estilo de GRepos, GTest e GTerm, em Configurações › Dock. Os programas que a dock conhece trocam o ícone por um desenho colorido, e a moldura escura aparece com o mouse em cima. O desenho e a cor de cada fixado podem ser trocados ali mesmo, e o Automático volta ao da dock.

## 1.0.0.70 — 30/10/2026
- Cartão de atualizações: a lista do winget mostra só os programas. A frase de resumo do winget aparecia como uma linha a mais, com o texto picado ("1 atu… s disponí → veis."), e ainda contava como uma atualização a mais no ícone da barra.

## 1.0.0.69 — 30/10/2026
- Dock: programa fixado que foi republicado no mesmo caminho troca de ícone sozinho, em até 30 segundos, sem reiniciar a dock. A correção da 1.0.0.68 não chegava aos fixados. Vale também para o perfil do Chrome fixado quando a foto do perfil muda.
- Busca: programa republicado passa a aparecer com o ícone novo depois de abrir a busca, em vez de seguir com o antigo até reiniciar a dock.
- Atalhos com ícone próprio mostram esse ícone, como no Explorador de Arquivos. Antes, muitos apareciam com o ícone do programa que abrem.

## 1.0.0.68 — 29/10/2026
- Dock: programa republicado no mesmo caminho aparece com o ícone novo ao ser aberto de novo, sem reiniciar a dock. Os programas fixados só passaram a acompanhar na 1.0.0.69.

## 1.0.0.67 — 28/10/2026
- Dock: o ícone fica no centro do realce que aparece ao passar o mouse, com a mesma folga nos quatro lados. Antes ele ficava mais perto da borda de cima, e sobrava bem mais espaço embaixo, onde ficam as bolinhas das janelas abertas.

## 1.0.0.66 — 27/10/2026
- Cartão do bluetooth: fones de ouvido conectados mostram a bateria, como o Windows mostra. Antes só os aparelhos de baixa energia, como teclado e mouse, traziam a porcentagem; o fone aparecia sem número. A dica do ícone na barra também passa a trazer a bateria do fone.

## 1.0.0.65 — 27/10/2026
- Barra de cima: o clique pega na coluna inteira de cada ícone, da borda de cima da tela até o fim da barra. Antes havia uma faixa morta acima e abaixo do ícone, e com a barra transparente só o desenho dele respondia.
- Sem a mãozinha no cursor: a barra, os cartões, a dock e a prévia das janelas ficam na seta, como os ícones do Windows.

## 1.0.0.64 — 27/10/2026
- Dock transparente: o clique pega em qualquer ponto do botão. Com a opacidade em 0, só o desenho do ícone respondia; a borda do botão e a faixa da bolinha deixavam o clique passar para a área de trabalho.
- Quando o Windows reinicia o explorer, a dock e a barra de cima voltam a reservar a faixa delas. Antes, as janelas maximizadas passavam por baixo da dock até ela ser reaberta.

## 1.0.0.63 — 26/10/2026
- Win+D (Mostrar área de trabalho): a barra de cima e a dock continuam na tela. Antes, a área de trabalho do Windows subia por cima da barra de cima, que sumia até as janelas voltarem.

## 1.0.0.62 — 26/10/2026
- Teclado na barra: a sigla muda logo depois do clique. Antes ela podia ficar para trás da troca, e mais ainda logo depois de ligar a máquina, quando a dock está ocupada com tudo o que sobe junto.
- Dois cliques seguidos na sigla voltam ao teclado de partida. Antes, o segundo clique pedia de novo o mesmo teclado do primeiro.

## 1.0.0.61 — 26/10/2026
- Dock: o Fotos aberto aparece com o ícone dele, e não mais com o desenho genérico de aplicativo do Windows. O mesmo vale para outros apps da Store cujo programa não traz ícone próprio.
- Dock: as Opções da Internet ganham botão quando estão abertas, com o globo delas. Antes elas não apareciam na dock: o Windows as abre presas a uma janela invisível, e a dock deixava de fora toda janela presa a outra, mesmo a que pede botão na barra.

## 1.0.0.60 — 26/10/2026
- Busca: só aparecem programas. O que os instaladores põem no menu iniciar e não é programa — o "Website" do TortoiseSVN (um link), o manual e as novidades do WinRAR (arquivos de texto), a ajuda dele e a pasta "Samples" — saiu da lista, onde aparecia como "Aplicativo" sem ícone.

## 1.0.0.59 — 26/10/2026
- As dicas dos ícones da bandeja (a "Discord" que aparecia sozinha debaixo da barra de cima) não vazam mais: a dock apaga, no instante em que nasce, toda dica que o painel de ícones ocultos do Windows abre enquanto está escondido. Com o painel aberto de verdade (pelo Win+B), as dicas dele continuam aparecendo.

## 1.0.0.58 — 26/10/2026
- Busca (Alt+Espaço): passa a achar a Lixeira, o Este Computador, a Rede, as pastas do usuário (Documentos, Downloads…), os seus Locais da barra e os itens do Painel de Controle (Gerenciador de Dispositivos, Opções de Energia, Programas e Recursos, Mouse…), cada um com "Local" ou "Painel de Controle" ao lado.
- Busca: o nome do programa também vale — "cmd" acha o Prompt de Comando e "regedit" o Editor do Registro, com o arquivo escrito ao lado. E o nome idêntico ao digitado vem primeiro: "teclado" traz o Teclado antes do Teclado Virtual.
- Busca embaixo da lupa mais compacta: mais estreita, uma linha só por resultado (o nome à esquerda e de onde veio à direita) e o desenho dos cartões da barra.
- Cartão de atualizações: o Conferir agora pergunta também pelo WinDock, e o cartão mostra a versão nova com o Atualizar ao lado (o mesmo do presente) ou diz que a dock está na mais nova.
- O Verificar agora mudou para Configurações › Notas da versão, ao lado da versão em uso.

## 1.0.0.57 — 26/10/2026
- Bandeja no Windows em inglês (e em qualquer idioma): a dock passa a achar a seta "mostrar ícones ocultos" do Windows pelo desenho dela, e não pelo nome em português. Antes, num Windows em inglês, o cartão da bandeja ficava em "Lendo a bandeja…" e nenhum ícone aparecia.
- Quando não dá para ler a bandeja, o cartão diz isso, em vez de ficar em "Lendo a bandeja…" para sempre. E a tentativa que falha desiste em 2 segundos, e não mais em 17 (a primeira depois de ligar a dock ainda espera até 10, porque a barra do Windows pode estar subindo).

## 1.0.0.56 — 23/10/2026
- Ordem dos itens da barra: cada toque numa seta muda a barra. Antes, a seta podia trocar o item com um vizinho que não estava aparecendo (o relógio no centro, o brilho desligado, a música parada), e nada mudava na tela.
- A lista mostra só os itens ligados em Itens da barra; o relógio no centro também sai, porque não fica nos cantos. Um item desligado guarda o lugar e volta ali ao ser religado. O que está ligado mas sem nada para mostrar agora aparece apagado.

## 1.0.0.55 — 23/10/2026
- Teclado na barra: a sigla do teclado em uso (US, BR) ao lado de um desenho de teclado, e um clique troca para o próximo, como o Win+Espaço. Passando o mouse aparece o nome inteiro e para qual teclado o clique vai. Só aparece com dois teclados ou mais; desliga em Configurações › Itens da barra › Teclado.
- Menu do ícone da dock: o Fechar passou para a ponta do cursor, com o Finalizar tarefa logo ao lado, como na barra do Windows 11. O Sair do WinDock foi para a outra ponta, longe de um clique escorregado.

## 1.0.0.54 — 22/10/2026
- Programas na barra de mídia: só os seus perfis do Chrome aparecem; o perfil que ninguém ajeitou (sem conta e com o "Seu Chrome" de fábrica) e o perfil apagado saem da lista.
- Ordem dos itens da barra: o "Nova ilha" virou interruptor, numa coluna só ao lado das setas.
- Balão ao chegar: "Segundos na tela" e "Mostrar o texto da mensagem" em linhas próprias, com interruptor.
- Tamanho das janelas flutuantes: cada programa aparece pelo nome e com o ícone ("Chrome - GF", "Calculadora", "Conexão de Área de Trabalho Remota"), e não pelo código interno.
- A dock volta a ler os atalhos do Menu Iniciar, que no Windows em português ficavam de fora, e mostra o nome deles em português.

## 1.0.0.53 — 22/10/2026
- Configurações › Itens da barra › Origens: interruptores no lugar das caixas de marcar, com "No sino" e "Balão" num cabeçalho só; cada origem mostra o nome inteiro e o endereço embaixo, quando é site.
- Programas na barra de mídia: cada perfil do Chrome aparece pelo nome que você deu a ele ("Chrome - GF"), e não pelo código interno; cada programa tem o ícone dele e um interruptor.

## 1.0.0.52 — 21/10/2026
- Programas que rodam com outra extensão no lugar de .exe, como os instaladores (que rodam como .tmp), aparecem na dock com o próprio ícone, e não com uma folha em branco.
- Um programa fixado cujo arquivo foi apagado ou mudou de pasta aparece com o ícone genérico de aplicativo, em vez de deixar um espaço vazio na dock.

## 1.0.0.51 — 21/10/2026
- No preview das janelas, o título e o X de fechar ficam em cima da miniatura, como na barra de tarefas do Windows 11.

## 1.0.0.50 — 21/10/2026
- Cada perfil do Chrome aparece na dock com o próprio ícone, o do avatar do perfil.
- Um perfil do Chrome fixado continua abrindo mesmo depois que o Chrome apaga o atalho dele.

## 1.0.0.49 — 19/10/2026
- Disco no cartão de sistema: o tempo ativo do último minuto em gráfico, com a leitura e a gravação embaixo; a dica do item da barra também mostra o disco.
- A seta no rodapé do cartão de sistema mostra o espaço de cada unidade, com quanto está ocupado e quanto sobra. Vem recolhido.
- "Verificar agora" em Configurações › Itens da barra: consulta o GitHub na hora, sem esperar a consulta do dia, e o presente aparece já se houver versão nova.

## 1.0.0.48 — 19/10/2026
- A dica dos botões do Chrome mostra só o app e o perfil ("Chrome - GF"), e não mais o título comprido da aba aberta.

## 1.0.0.47 — 16/10/2026
- Backup das configurações, em Configurações › Geral: uma cópia com data e hora na pasta que você escolher, e um botão para restaurar a partir dela.
- A configuração não se perde mais quando o Windows cai no meio de uma gravação: a dock grava ao lado e só depois troca, e guarda a versão anterior. Se o arquivo vier estragado, ela abre com essa anterior em vez de voltar ao padrão.

## 1.0.0.46 — 14/10/2026
- A bandeja não para mais de atualizar quando o Windows refaz o botão de ícones ocultos — antes só voltava reiniciando a dock.

## 1.0.0.45 — 07/10/2026
- Cota de IA: o plano da conta padrão não aparece mais como "Pro" quando ela é Max.
- O robô de cada conta no cartão ganha a cor do uso dela — na conta padrão, a mesma cor da barra.

## 1.0.0.44 — 06/10/2026
- Notas da versão nas Configurações: o histórico do que mudou em cada versão.
- Clique do meio no alto-falante da barra liga e desliga o mudo, sem abrir o cartão; o mostrador e o cartão dizem "Mudo".
- Subir o volume devolve o som quando ele estava mudo.
- As dicas dos ícones da barra não aparecem mais por cima de um cartão aberto nem do mostrador de volume.
- A barra ficou mais leve: medir a rede, ler o volume e atualizar os ícones da dock custavam um engasgo por segundo.
- Ligar o mudo não segura mais a barra enquanto a placa de som responde.
- A primeira notificação do dia volta a ganhar balão; e o balão não nasce mais no meio da tela quando o sino não está na barra.

## 1.0.0.43 — 05/10/2026
- Mosaico: a janela nova vai direto para o lugar, sem esperar outro evento para se encaixar.
- O ícone da dock é relido quando o programa muda sem mudar de pasta.

## 1.0.0.42 — 05/10/2026
- Cota de IA: conta padrão (a estrela), que é a que a barra mostra e a primeira do cartão.
- O plano da conta é lido de onde ele se atualiza, e não fica mais com o nome antigo depois de uma troca.

## 1.0.0.41 — 02/10/2026
- Alt+Espaço abre a busca embaixo da lupa quando ela está no modo compacto.

## 1.0.0.40 — 02/10/2026
- Busca (a lupa) e Locais (as pastas mais usadas) no canto esquerdo da barra, e itens que podem mudar de canto.
- O nome da música rola inteiro, na barra e no cartão.
- Os controles de música encolhem junto com os ícones compactos.

## 1.0.0.39 — 02/10/2026
- Cartões compactos de volume, Wi-Fi, bluetooth e bateria, com uma seta para abrir o resto.
- Cartão de Wi-Fi próprio, com as redes ao alcance.
- Placa de vídeo no cartão de sistema, e a porcentagem da cota de IA ao lado do robô.
- Notificações separadas por site (WhatsApp, Gmail), com desenho por origem e balão breve.

## 1.0.0.38 — 01/10/2026
- O sino abre um cartão com as notificações da Central do Windows.

## 1.0.0.37 — 01/10/2026
- Cartão de energia com tempo ligado, bateria e plano de energia.
- A semana da bateria num quadriculado, hora por hora.

## 1.0.0.36 — 01/10/2026
- Configurações divididas em páginas, com navegação à esquerda.
- Barra em ilhas.
- As ferramentas avisam quando o comando não abre, em vez de fechar caladas.

## 1.0.0.35 — 01/10/2026
- Ferramentas na barra: os comandos que você mais usa, num cartão.
- Paleta de cores nas Configurações.
- O indicador de janela aberta na dock virou uma bolinha, e os ícones ficaram todos do mesmo tamanho.

## 1.0.0.34 — 01/10/2026
- Relógio no padrão compacto, cartão com a hora em segundos e calendário compacto.

## 1.0.0.33 — 01/10/2026
- Um presente na barra quando sai versão nova do WinDock; o clique atualiza.
- O robô da cota fica verde, amarelo ou vermelho pelas faixas de 70% e 95%.

## 1.0.0.32 — 01/10/2026
- Ícones compactos também diminuem o desenho, não só o espaço.

## 1.0.0.31 — 01/10/2026
- Ícones compactos: a barra com metade do espaço entre os ícones.
- A dock não fica mais presa quando o Explorer trava.
- O ícone de atualizações acompanha o que acabou de ser instalado.

## 1.0.0.30 — 29/09/2026
- O cartão de cota de IA ganhou um botão para perguntar de novo, na hora.

## 1.0.0.29 — 29/09/2026
- O robô da cota de IA muda de cor conforme o uso.

## 1.0.0.28 — 29/09/2026
- CPU e memória na barra, com a rede no cartão.
- O nome da faixa rola quando não cabe.

## 1.0.0.27 — 29/09/2026
- O pacote que nunca atualiza pode ser silenciado.
- Atualizar pelo winget não abre mais janela de terminal.

## 1.0.0.26 — 28/09/2026
- Depois de instalar, o ícone de atualizações apaga em segundos.

## 1.0.0.25 — 28/09/2026
- O cartão de atualizações passou a perguntar ao Windows Update de verdade — antes dizia "nada" com atualização esperando.
- O log ficou muito mais barato de escrever.

## 1.0.0.24 — 28/09/2026
- Lembretes com hora no calendário.
- O que há para atualizar (Windows Update e winget), na barra.

## 1.0.0.23 — 25/09/2026
- Remover pen-drive e HD externo com segurança, pela barra.

## 1.0.0.22 — 24/09/2026
- Cota de IA com várias contas e modo compacto; aguenta quando o serviço recusa a consulta.

## 1.0.0.21 — 24/09/2026
- Cota de IA na barra: quanto do Claude já foi usado, e de qual conta.
- A bandeja é lida logo depois do logon, e o clique num ícone sem nome voltou a funcionar.

## 1.0.0.20 — 23/09/2026
- Fechar uma janela pela miniatura, sem precisar abri-la.

## 1.0.0.19 — 23/09/2026
- Registrar cada passo no log virou opção nas Configurações, desligada por padrão.

## 1.0.0.18 — 23/09/2026
- A dock aparece no logon em cerca de 1,3 s, e não mais em 3 s.

## 1.0.0.17 — 22/09/2026
- Janelas novas podem nascer flutuando, e Alt+Shift+C devolve todas ao mosaico.

## 1.0.0.16 — 14/09/2026
- Tarefas concluídas do calendário se apagam sozinhas depois de um prazo (padrão: 2 dias).

## 1.0.0.15 — 14/09/2026
- A caixa de cópia do Explorer fica fora do mosaico, centralizada.
- Ctrl+Alt+S abre as Configurações.

## 1.0.0.14 — 14/09/2026
- Fechar o calendário descarta a tarefa digitada; só Enter ou o "+" gravam.

## 1.0.0.13 — 14/09/2026
- Tarefas do dia no próprio cartão do calendário: ver, anotar, mover, marcar como feita e remover.

## 1.0.0.12 — 14/09/2026
- O clique na dock minimiza também os programas Delphi no estilo antigo.

## 1.0.0.11 — 14/09/2026
- O WinDock abre uma vez só; abrir de novo mostra as Configurações da que já está rodando.

## 1.0.0.10 — 14/09/2026
- "Abrir local do arquivo" no menu do ícone da dock.

## 1.0.0.9 — 11/09/2026
- Janela solta largada em cima da dock volta para a área útil.

## 1.0.0.8 — 11/09/2026
- Atalhos de música (Alt+Shift+← → ↑) para voltar, passar e pausar a faixa.

## 1.0.0.7 — 11/09/2026
- Atalhos do mosaico configuráveis nas Configurações.

## 1.0.0.6 — 11/09/2026
- Ctrl+Alt+seta não passa mais pelas janelas minimizadas antes de chegar ao destino.

## 1.0.0.5 — 11/09/2026
- O botão de um app instalado pelo Squirrel (Discord) volta a achar a pasta depois que ele se atualiza.

## 1.0.0.4 — 10/09/2026
- Mover uma anotação do calendário para outro dia.
- Ler a bandeja não manda mais Esc para a janela em foco.
- Downloads pelas Releases do GitHub.

## 1.0.0.3 — 09/09/2026
- Alt+T prende a janela em foco acima das outras.
- Exceções do mosaico por tipo de janela.
- Botão de app da Store abre certo.
- A dock sobe com o Windows em 150 ms, e não mais em 4 s.

## 1.0.0.2 — 08/09/2026
- Calendário com feriados e anotações.
- Cartão do que está tocando também para vídeo e outros serviços de streaming.

## 1.0.0.1 — 05/09/2026
- Música na barra: controle das faixas e cartão com o que está tocando, com escolha dos programas.
- Ordem dos itens da barra à escolha.
- Brilho do monitor na barra, com opção para desligar.

## 1.0.0.0 — 04/09/2026
- Primeira versão: dock, barra superior, busca no Alt+Espaço e mosaico.
