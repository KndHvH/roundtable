# Mesa: design

Status: aprovado em 18/12/2026. Maquete: `docs/mockups/mesa.html`.

## Por quê
Separar jogo, conversa, mídia e microfone, com volume e efeitos em cada um, sem que um fone Bluetooth derrube o som do Windows. Uso pessoal, em um PC com Windows 11.

O Windows registrou pelo menos 6 travadas do motor de áudio entre 11 e 18/12/2026. A causa não está provada.

## Objetivos
- Canais Jogo, Conversa e Mídia, mais um geral: volume, mudo, medidor, EQ e presets.
- Balanço entre Jogo e Conversa.
- Escolher o canal de cada programa dentro do app, e ele lembrar.
- Sobreviver ao fone cair e voltar, sem ação do usuário.
- Microfone: redução de ruído por IA, gate, compressor, EQ e teste de gravação.
- Ser leve (metas abaixo).

## Fora do escopo agora
- Clipes: ver a seção Clipes.
- Driver próprio.
- Microfone tratado dentro do Discord: exige um microfone virtual.

## Seria um fracasso se
- Travasse o áudio do Windows.
- Deixasse programas mudos depois de fechar ou falhar.
- Tocasse som dobrado.
- Pesasse como o que substitui.

## Identidade
Nome, layout, cores, ícones, textos e presets próprios. Uma mesa redonda com o usuário no centro: cada canal é uma peça, e quanto mais perto, mais alto. Feltro cor de vinho, peças laranja (Jogo), azul-gelo (Conversa), amarela (Mídia) e rosa (Microfone). Letra Bahnschrift, com Segoe UI de reserva. Nenhum recurso visual, preset ou código de terceiros comerciais.

## Abordagens
1. **Captura por programa, sem driver (escolhida).** Os programas vão para uma saída muda; o Mesa captura cada um, processa e toca no fone. Grátis e sem driver. Custo: atraso extra, e é preciso uma segunda saída ativa.
2. **Cabo virtual (VB-CABLE).** Resolve também o microfone no Discord. Custo: driver de terceiros, e os pacotes extras podem ser pagos. Recusada pelo usuário. Adotada em 2026-12-19, instalada junto com o app, porque muita gente tem uma saída de som só.
3. **Só volume por programa.** O mais simples e sem atraso, mas sem EQ nem efeitos.

## Filtro de ruído
DeepFilterNet3 (MIT ou Apache-2.0), compilado da fonte, em `third_party/deepfilternet`. Disponível em cada canal, com força ajustável. Medido: 9% de um núcleo por filtro e 30 ms de atraso, mais 10 ms do Mesa. Conversa usa um filtro em mono; Jogo e Mídia usam dois, para manter o estéreo. Deixa só vozes.

## Como funciona
- **Motor** (processo sem janela, na bandeja): captura, efeitos, mistura, saída, roteamento e restauração.
- **Janela** (WPF, processo separado): fala com o motor por named pipe. Fechar a janela libera a memória dela e o som continua.
- **Vigia** (processo separado): se o motor sumir, restaura rotas e mudo na hora. Depois reinicia o motor se ele morrer. Após 3 falhas em 1 minuto, devolve as rotas e para.
- Linguagem: C#/.NET 10.

### Mesa em três áreas
Jogo, Conversa e Mídia. O microfone é só um botão de mudo no topo. A bola de cada área é o volume. Cada programa aberto é um ícone: arrastar para outra área muda o canal, e "Fora da mesa" deixa como o Windows quer. No centro, Geral controla o volume do próprio aparelho.

### Saídas
Trocar para a saída usada como passagem (o monitor) toca os programas direto nela, com volume e mudo apenas. Cada saída lembra os volumes dos canais; os mudos valem para todas.

As saídas têm ordem de prioridade. Se a atual cair, o som vai para a próxima; quando uma mais importante volta e fica estável por uns 3 segundos, o som volta para ela. Uma troca manual vale até algo conectar ou desconectar. O Mesa pode abrir com o Windows, sem janela, para o usuário atual.

### Atalhos globais
Uma tecla por canal: Jogo = Ctrl, Conversa = Shift, Mídia = Alt, Microfone = Ctrl + Shift. Geral não tem atalho: é o volume do Windows, já controlado pelo teclado. Três comandos para todos: F6 mudo, F7 abaixa, F8 aumenta. Tudo editável. Canais podem dividir a mesma tecla e mudam juntos; dois comandos não podem, então trocam de lugar. Alt + seta para a direita troca a saída. Microfone vale no Windows inteiro.

Cada atalho mostra um aviso curto que não tira o foco do jogo. Se outra aplicação já usa a tecla, o Mesa avisa e sugere outra.

### Automático
- Escolher o fone estéreo e a saída muda sem perguntar.
- Sugerir o canal de cada programa (jogo, chamada, navegador ou player) e aprender quando o usuário muda.
- Medir o ruído do ambiente para ajustar a redução.
- Sem segunda saída ativa: modo simples, só volume e mudo, explicado na janela.
- Nenhum nome de dispositivo, programa ou usuário fixo no código.

### Regras
- Nunca abrir a saída Hands-Free do fone.
- Salvar a rota e o mudo anteriores em disco **antes** de mudá-los; restaurar ao desligar, fechar ou iniciar depois de uma falha.
- Enquanto um programa ainda toca direto no fone, não tocar a cópia dele.
- Se a saída muda sumir, parar e restaurar.
- Se o fone cair: esperar e reconectar, ou usar a saída reserva, se escolhida.
- Guardar em cache os nomes dos dispositivos: ler custa ~150 ms de CPU.

## O que o protótipo mostrou
| Item | Resultado |
|---|---|
| Captura com a saída no mudo | funciona, mesmo nível |
| Atraso do programa até a captura | ~65 ms, sem contar a saída |
| Volume, mudo e restauração | funcionam com sinal de teste |
| Programa já tocando ao ligar ou desligar | pode precisar ser reaberto ou recarregado |
| Mesa fechado sem limpeza | deixou programas presos na saída muda; corrigido com o vigia, testado com encerramento forçado |
| Reconexão do Bluetooth | funcionou uma vez no uso real (caiu 19:37, voltou 20:18) |
| Jogo e atraso percebido | **não comprovado** |

## Metas de peso
| Situação | CPU (de um núcleo) | Memória |
|---|---|---|
| Na bandeja, 3 canais com EQ | até 3% | 60 MB |
| Janela aberta | até 6% | 150 MB |

Protótipo ligado e com janela: 3,8% e 167 MB.

## Ordem de construção
1. Motor com 3 canais, vigia, restauração e reconexão.
2. Janela da mesa, bandeja, escolha de canal e automático.
3. Atalhos globais, aviso na tela e troca de saída.
4. EQ, presets e balanço.
5. Microfone: redução de ruído, gate, compressor e teste.
6. Clipes.

## Testes
- Automáticos: efeitos, mistura, estado salvo e restauração após morte do processo.
- No PC: sinal inaudível pelo caminho completo, e medição de CPU e memória.
- Com o usuário: queda do fone, jogo e chamada no Discord.

## A cargo de quem constrói
Formato dos presets e detalhes do protocolo entre janela e motor.

## Clipes
- Com um jogo na área Jogo, ou sempre, se escolhido em Settings, o ffmpeg grava a tela dele (sem jogo, a principal) a 60 fps e 20 Mbps pelo codificador da placa de vídeo, em pedaços de 2 s reusados em círculo. Nada fica na memória; cerca de 1,2 GB em disco.
- Jogo, Conversa e Mídia vão para arquivos circulares, antes de volume e efeitos. O microfone padrão vai para um quarto, menos se for Bluetooth, porque abri-lo derruba a qualidade do fone.
- Vídeo e som usam o mesmo relógio. Alt + S toca um aviso na hora, espera mais 15 segundos e junta tudo com o tempo anterior escolhido em Settings (15 s a 5 min), sem recodificar o vídeo, em Vídeos\Mesa, com quatro trilhas.
- Tela Clipes: lista, player, corte, mudo por canal e exportação em original (sem recodificar), 10, 50 ou 100 MB (x264 em duas passadas, refeito com menos se passar do limite).
- Fechar o Mesa no meio termina o clipe com o que já há. O gravador morre junto com o motor e recomeça se cair. Placas AMD e o codificador do Windows estão previstos, mas não foram testados.
