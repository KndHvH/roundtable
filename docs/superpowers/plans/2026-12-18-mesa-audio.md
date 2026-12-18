# Mesa: áudio, janela e atalhos. Plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Um mixer que separa Jogo, Conversa e Mídia, sobrevive ao Bluetooth e sempre devolve o som ao normal.

**Architecture:** `Mesa.Core` tem a lógica pura e testável. `Mesa.Engine` é um processo sem janela (áudio, rotas, atalhos, bandeja) e também roda como vigia. `Mesa.App` é a janela WPF, ligada por named pipe.

**Tech Stack:** C#/.NET 10, WPF, NAudio.Wasapi 2.2.1, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-18-mesa-design.md`. Microfone e clips terão planos próprios.

## Global Constraints
- Áudio interno: 48000 Hz, float, estéreo.
- Nunca abrir saída cujo nome contenha "Hands-Free".
- Salvar rota e mudo em disco antes de mudá-los.
- Nenhum nome de dispositivo ou usuário fixo no código.
- Bandeja: até 3% de um núcleo e 60 MB. Janela aberta: até 6% e 150 MB.
- Textos em português do Brasil. Identidade visual da maquete.

## Review Focus
- Arquivo de estado corrompido: iniciar com padrões e guardar a cópia ruim (Tarefa 1).
- Programa fechado na hora de restaurar: manter pendente e restaurar quando reaparecer (Tarefa 1).
- Só uma saída ativa: modo simples, sem mutar nada (Tarefa 1).
- Fone cai durante a restauração: terminar a restauração (Tarefa 3).
- Atalho já usado por outro programa: avisar, sem falhar (Tarefa 5).

### Task 1: Decisões e estado
**Files:** Create `Mesa.slnx`, `src/Mesa.Core/{DevicePicker,AppClassifier,MesaState,StateStore}.cs`, `tests/Mesa.Tests/{DevicePickerTests,AppClassifierTests,StateStoreTests}.cs`

**Produces:**
- `record OutputDevice(string Id, string Name)`
- `record OutputPlan(OutputDevice? Headphones, OutputDevice? Sink, bool Simple)`
- `DevicePicker.Pick(IReadOnlyList<OutputDevice> active, string? defaultId, string? preferredId) : OutputPlan`
- `enum ChannelId { Game, Chat, Media }`; `AppClassifier.Suggest(string process, string? path) : ChannelId?`
- `MesaState { Dictionary<string,string[]> PreviousRoutes; string? SinkId; bool SinkWasMuted; Dictionary<string,ChannelId?> Choices; bool NeedsRestore }`
- `StateStore(string path)`: `MesaState Load()`, `void Save(MesaState)` (arquivo temporário e troca)

- [ ] Testes: prefere o escolhido, depois o padrão; ignora Hands-Free; a saída muda nunca é o fone nem o padrão; uma só saída dá `Simple = true`.
- [ ] Testes: `Discord` dá Chat; `firefox` e `Spotify` dão Media; caminho com `\steamapps\common\` dá Game; desconhecido dá `null`.
- [ ] Testes: salvar e ler é idêntico; JSON inválido vira estado vazio e gera `.bad`; rota de programa ausente continua pendente.
- [ ] Ver falhar, implementar, `dotnet test` passa, commit.

### Task 2: Som
**Files:** Create `src/Mesa.Core/Audio/{RingBuffer,ParametricEq,ChannelStrip,Mixer}.cs`, `tests/Mesa.Tests/AudioTests.cs`

**Produces:**
- `RingBuffer.Write(ReadOnlySpan<float>)`, `AddTo(Span<float>) : int`, `Clear()`; pré-carga de 30 ms, teto de 120 ms
- `ParametricEq.SetGains(ReadOnlySpan<float> db)`: 5 faixas (80, 250, 1000, 3500, 10000 Hz), de -12 a +12 dB
- `ChannelStrip { float Volume; bool Muted; float Level; ParametricEq Eq }`
- `Mixer.Read(Span<float>)`, `Master`, `MasterMuted`, `AddSource(ChannelId) : MixerSource`, `MixerSource.Live`

- [ ] Testes: volume 0,5 dá ganho 0,25; mudo chega a zero sem degrau maior que 0,01 por amostra; EQ neutro não altera o sinal; +12 dB em 1 kHz mede 12 ± 0,5 dB; fonte com `Live = false` não soa; saída nunca passa de 1; atraso nunca passa de 120 ms.
- [ ] Ver falhar, implementar, passar, commit.

### Task 3: Motor e vigia
**Files:** Create `src/Mesa.Engine/{Program,ProcessLoopback,AppRouter,ProcessInfo,AudioSystem,OutputPlayer,MixerEngine,Guard}.cs`, `tests/Mesa.Tests/RestoreTests.cs`

**Consumes:** Tarefas 1 e 2. Partir do comportamento provado no protótipo.
**Produces:** `IAudioSystem` (dispositivos, sessões, rotas, mudo), `MixerEngine(IAudioSystem, StateStore)` com `Start()`, `Stop()`, `Snapshot`; argumentos `--guard <pid>` e `--restore`.

- [ ] Testes com `IAudioSystem` falso: o estado é salvo antes da primeira mudança; falha no meio do início restaura tudo; a saída muda some e o motor para; o fone cai durante a restauração e ela termina; programa que toca direto fica com `Live = false`.
- [ ] Ver falhar, implementar, passar.
- [ ] No PC, com sinal inaudível: encerrar o motor à força e ver rotas e mudo restaurados em até 3 s. Commit.

### Task 4: Janela da mesa e bandeja
**Files:** Create `src/Mesa.Core/Ipc/Messages.cs`, `src/Mesa.Engine/{PipeServer,Tray}.cs`, `src/Mesa.App/{App,MainWindow,TableView,ChannelPanel,EngineClient}.*`

**Produces:** pipe `mesa-<SID>`, uma linha JSON por mensagem; `Command(string Name, ChannelId? Channel, float? Value, string? Text)`; `Snapshot` até 15 vezes por segundo, só com janela conectada.

- [ ] Teste: distância e volume convertem nos dois sentidos, de 0 a 100, sem erro maior que 1.
- [ ] Construir conforme a maquete, com teclado e foco visível. Comparar por imagem.
- [ ] Fechar a janela mantém o som; "Sair" na bandeja restaura tudo. Commit.

### Task 5: Atalhos, aviso e troca de saída
**Files:** Create `src/Mesa.Core/Hotkeys.cs`, `src/Mesa.Engine/{HotkeyListener,MicrophoneMute}.cs`, `src/Mesa.App/OsdWindow.*`, `tests/Mesa.Tests/HotkeyTests.cs`

**Produces:** `Hotkeys.Default`, com a tabela da spec; `RegisterHotKey`, sem gancho de teclado.

- [ ] Testes: cada tecla da tabela gera a ação certa; duplicada é recusada; tecla ocupada vira aviso.
- [ ] Troca de saída não interrompe as capturas. O aviso não tira o foco. Commit.

### Task 6: EQ, presets, balanço e peso
**Files:** Create `src/Mesa.Core/Presets.cs`, `src/Mesa.App/EqView.*`, `tests/Mesa.Tests/PresetTests.cs`

- [ ] Presets da maquete: Neutro, Passos, Voz clara, Graves cheios, Madrugada. Balanço no centro não altera nada; em um extremo, zera o outro canal.
- [ ] Medir 60 s com 3 canais, na bandeja e com janela, e comparar com as metas. Commit.
