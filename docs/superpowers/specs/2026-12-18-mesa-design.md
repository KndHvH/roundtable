# Mesa: design

Status: aguardando aprovação.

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
- Clips: fase 2, com design próprio.
- Driver próprio.
- Microfone tratado dentro do Discord: exige um microfone virtual.

## Seria um fracasso se
- Travasse o áudio do Windows.
- Deixasse programas mudos depois de fechar ou falhar.
- Tocasse som dobrado.
- Pesasse como o que substitui.

## Identidade
Nome, layout, cores, ícones, textos e presets próprios. Base: fundo creme, tinta azul-escura, terracota, oliva e ocre, com controles horizontais. Nenhum recurso visual, preset ou código de terceiros comerciais.

## Abordagens
1. **Captura por programa, sem driver (escolhida).** Os programas vão para uma saída muda; o Mesa captura cada um, processa e toca no fone. Grátis e sem driver. Custo: atraso extra, e é preciso uma segunda saída ativa.
2. **Cabo virtual (VB-CABLE).** Resolve também o microfone no Discord. Custo: driver de terceiros, e os pacotes extras podem ser pagos. Recusada pelo usuário.
3. **Só volume por programa.** O mais simples e sem atraso, mas sem EQ nem efeitos.

## Como funciona
- **Motor** (processo sem janela, na bandeja): captura, efeitos, mistura, saída, roteamento e restauração.
- **Janela** (WPF, processo separado): fala com o motor por named pipe. Fechar a janela libera a memória dela e o som continua.
- **Vigia**: reinicia o motor se ele morrer. Após 3 falhas em 1 minuto, devolve as rotas e para.
- Linguagem: C#/.NET 10.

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
| Programa já tocando ao ligar | precisa ser reaberto ou recarregado |
| Reconexão do Bluetooth | **não comprovada** |
| Jogo e atraso percebido | **não comprovado** |

## Metas de peso
| Situação | CPU (de um núcleo) | Memória |
|---|---|---|
| Na bandeja, 3 canais com EQ | até 3% | 60 MB |
| Janela aberta | até 6% | 150 MB |

Protótipo ligado e com janela: 3,8% e 167 MB.

## Ordem de construção
1. Motor com 3 canais, restauração e reconexão.
2. Janela, bandeja e escolha de canal.
3. EQ, presets e balanço.
4. Microfone: redução de ruído, gate, compressor e teste.
5. Fase 2: clips.

## Testes
- Automáticos: efeitos, mistura, estado salvo e restauração após morte do processo.
- No PC: sinal inaudível pelo caminho completo, e medição de CPU e memória.
- Com o usuário: queda do fone, jogo e chamada no Discord.

## A cargo de quem constrói
Biblioteca de redução de ruído (licença livre), formato dos presets e detalhes do protocolo entre janela e motor.
