# PROJECT_CONTEXT.md — TANK-G Manager

> **Status do Projeto:** Versão 1.0.3 preparada (etapas 7A–7E e 8A, ver seções 12 e 13; notas em `docs/release-notes/v1.0.3.md`). Sessão de 2026-12-09: 8D (zoom dos álbuns), 8E (janela e barras no tema), 8F (tema claro) e 8B (BPM e contagem) concluídas; player centralizado e instalador simples; **versão 1.0.4 preparada** (ver 13.11). A 8C (troca Original ↔ Backing) foi tentada e **adiada** (fica no escopo para o futuro). Ver seção 13.  
> **Plataforma Alvo:** Windows (Desktop)  
> **Última Atualização:** 2026-12-08

---

## 1. Visão Geral e Objetivo

O **TANK-G Manager** (nome provisório) é um aplicativo desktop para Windows que combina um reprodutor de músicas locais com automação MIDI voltada para a pedaleira **TANK-G**.

O objetivo principal é permitir que o guitarrista reproduza músicas (estudo, ensaio ou referência) enquanto o aplicativo envia automaticamente comandos **MIDI Program Change (PC)** para trocar os presets da pedaleira nos momentos exatos definidos pelo usuário.

> **Importante:** O áudio da guitarra **não** passa pelo aplicativo; ele continua sendo processado e reproduzido diretamente pela TANK-G. O aplicativo é responsável apenas pelo áudio da música de referência e pelo envio dos comandos MIDI.

---

## 2. Escopo e Requisitos Funcionais

### 2.1 Biblioteca Musical
- **Importação individual:** Adicionar músicas uma a uma por meio de botão dedicado.
- **Leitura de metadados:** Extrair automaticamente título, artista, álbum e número da faixa dos arquivos de áudio.
- **Organização automática:** Agrupar e exibir músicas por **Artista** e **Álbum**.
- **Setlists:** Permitir criar playlists internas (*Setlists*) e adicionar músicas manualmente a elas.
- **Prevenção de duplicatas:** Identificar e impedir a importação de arquivos duplicados.
- **Resiliência de arquivos (Mídia Offline):**
  - Detectar quando um arquivo foi movido ou excluído do disco e sinalizar a faixa como *offline*.
  - Permitir **localizar novamente** o arquivo (relink, preservando mapeamentos e setlists) ou **removê-lo** da biblioteca.
  - **Regra crítica:** Remover uma música da biblioteca **nunca** deve excluir o arquivo original do sistema de arquivos.

### 2.2 Reprodutor de Música
- **Formatos suportados na v1:** MP3, WAV e FLAC.
- Reprodução de arquivos de áudio locais.
- Controles essenciais: Play, Pause, Avançar, Retroceder, Seek (barra de progresso) e exibição de tempo atual / duração total.
- Controle de volume.
- Interface inspirada na praticidade e clareza do Spotify (sem replicar recursos desnecessários).
- **Saída de áudio:** Utilizar o modo compartilhado do Windows (**WASAPI Shared Mode**), permitindo ouvir outros aplicativos simultaneamente.
- Seleção do dispositivo de saída de áudio pelo usuário.

### 2.3 Integração MIDI
- **Versão inicial (v1):** Exclusivamente mensagens **Program Change (PC)**.
- **Mapeamento da TANK-G:**
  - 9 bancos × 4 presets por banco = **36 presets no total**.
  - Comandos Program Change correspondentes: **0 a 35**.
  - Seleção na interface por **Banco (1–9)** e **Posição (1–4 ou A–D)**, sem nomes personalizados.
  - Conversão automática da seleção para o valor PC correspondente: `PC = (banco - 1) * 4 + (posicao - 1)`.
  - **Canal MIDI:** Configurável de **1 a 16**, utilizando o **Canal 1** como padrão.
- **Extensibilidade:** A arquitetura deve prever a adição futura de **Control Change (CC)** sem necessidade de reescrita estrutural.

### 2.4 Mapeamento de Músicas
Dois métodos de edição operando sobre o **mesmo modelo de dados**:
1. **Quick Mapping:** Durante a reprodução, o usuário pressiona um botão para registrar primeiro o timestamp atual, podendo escolher o preset correspondente posteriormente.
2. **Timeline Editor:** Linha do tempo visual que permite adicionar, editar, mover (arrastar) e remover eventos de troca de preset.

### 2.5 Sincronização MIDI
O motor de sincronização acompanha continuamente a posição da reprodução:
- **Preset inicial obrigatório em `00:00`:** Para ativar o modo **Automático**, a música deve possuir um preset inicial definido em `00:00`.
- **Músicas sem mapeamento:** Não enviam comandos MIDI.
- **Ao iniciar reprodução:** Identificar e enviar o preset correspondente à posição atual.
- **Ao pausar:** Manter o preset atual na pedaleira (não enviar comando).
- **Ao retomar do mesmo ponto:** Não reenviar o mesmo comando já ativo.
- **Ao avançar / retroceder / fazer seek:** Enviar apenas o preset correspondente à posição final confirmada.
- **Ao reiniciar a música:** Aplicar o preset inicial.
- **Ao trocar de música:** Carregar o mapeamento correspondente à nova faixa.
- **Regra de Seek:** Nunca disparar eventos intermediários durante um salto/seek.
- **Deduplicação:** Nunca enviar comandos MIDI repetidos desnecessariamente.

**Modos de Operação:**
1. **Automático:** Acompanha a música e envia os comandos MIDI.
2. **Ensaio:** Acompanha os eventos visualmente na interface, mas **não** envia comandos MIDI. Ao mudar de **Ensaio** para **Automático**, sincroniza imediatamente o preset da posição atual.
3. **Desativado:** Reproduz a música sem sincronização MIDI. Ao mudar para **Desativado**, interrompe os envios MIDI.

### 2.6 Funcionalidades Futuras (Fora do Escopo Atual, Considerar na Arquitetura)
- Suporte a mensagens **Control Change (CC)** (ex.: ligar/desligar efeitos individuais ou pedal de expressão).
- **Backing tracks** associados a músicas existentes (múltiplas faixas sincronizadas) e **remoção da guitarra** da música original. Ver a seção 10.
- **Outras pedaleiras** além da TANK-G (perfis de dispositivo MIDI). Ver a seção 10.4.
- Reprodução **bit-perfect** (WASAPI Exclusive Mode / ASIO).
- Recursos avançados de gerenciamento de presets.

---

## 3. Diretrizes de Desenvolvimento

- Plataforma alvo exclusiva: **Windows**.
- Interface moderna, intuitiva e organizada, evitando complexidade desnecessária.
- Prioridade máxima para **confiabilidade na reprodução de áudio e sincronização MIDI**.
- Separação clara de responsabilidades entre módulos: **Áudio**, **MIDI**, **Biblioteca**, **Sincronização** e **Interface**.
- Evitar adição de bibliotecas sem necessidade justificada.
- Código organizado, modular, documentado e com **testes automatizados desde o início**.
- Controle de versão com **Git**.

---

## 4. Análise Técnica e Arquitetura Proposta

### 4.1 Dificuldades Técnicas e Riscos Identificados

| Risco / Dificuldade | Impacto | Mitigação Recomendada |
|---|---|---|
| **Deriva de relógio (Clock Drift) entre Áudio e Sync** | Alto — trocas de preset fora do tempo | O `AudioEngine` deve ser a única fonte da verdade (*Master Clock*). O `SyncEngine` consulta a posição real do buffer/decoder de áudio em vez de usar timers independentes na UI. |
| **Comportamento durante Seek / Scrubbing** | Alto — spam de MIDI na pedaleira | Ao arrastar a barra de progresso, enviar o comando MIDI apenas ao soltar o cursor (*seek commit*), ou aplicar debounce curto, sempre calculando apenas o último evento válido (`timestamp <= pos`). |
| **Precisão de Seek e Duração em MP3 VBR** | Médio — timestamps deslocados | Utilizar decodificador que suporte seek preciso por tabela de frames/samples (ou construir índice ao carregar), evitando estimativas imprecisas por bitrate médio. |
| **Bloqueio exclusivo de porta MIDI no Windows** | Médio — falha ao conectar se outro app usar a porta | Tratar erros de abertura de porta com mensagens claras ao usuário (ex.: se o editor oficial estiver aberto) e implementar detecção/reconexão de dispositivos USB. |
| **Detecção de duplicatas e arquivos movidos** | Médio — perda de mapeamentos | Calcular hash parcial/completo do arquivo na importação; ao relocar um arquivo offline, atualizar apenas o caminho no banco preservando ID, setlists e eventos. |
| **Mudança de dispositivo de áudio ou desconexão** | Médio — travamento do player | Tratar eventos de remoção de dispositivo de saída no Windows graciosamente (pausar e notificar o usuário). |

---

### 4.2 Stack Tecnológica Definida

- **Linguagem:** C#
- **Plataforma:** Windows
- **Framework:** .NET 10 LTS
- **Interface:** WPF
- **Áudio:** NAudio (utilizando **WASAPI Shared Mode**)
- **Banco de Dados:** SQLite (`Microsoft.Data.Sqlite` com migrações via `PRAGMA user_version`)
- **Testes:** xUnit
- **Controle de Versão:** Git

*(Alternativas como Tauri, Electron, React e Avalonia foram descartadas para esta versão.)*

#### Estrutura da Solução
- `TANKGManager.App`: Aplicação WPF e interface do usuário.
- `TANKGManager.Core`: Modelos de domínio e regras de negócio.
- `TANKGManager.Infrastructure`: Persistência (SQLite), leitura de metadados e serviços externos (áudio/MIDI).
- `TANKGManager.Tests`: Testes automatizados (xUnit).

---

### 4.3 Arquitetura Modular Proposta

```text
+-------------------------------------------------------------------+
|                         UI / Presentation                         |
|  (Library View | Setlists | Player Bar | Quick Map | Timeline)    |
+---------------------------------+---------------------------------+
                                  | Commands / State Subscriptions
+---------------------------------v---------------------------------+
|                            SyncEngine                             |
|  - Modos: Automático / Ensaio / Desativado                        |
|  - State Machine (Play, Pause, Resume, Seek, Restart, SongChange) |
|  - Deduplicação de comandos & resolução de preset por timestamp   |
+----------------+---------------------------------+----------------+
                 | Master Clock (Posição ms)       | Envia Evento
+----------------v----------------+ +--------------v----------------+
|           AudioModule           | |          MidiModule           |
|  - Decoder + WASAPI Shared      | |  - Descoberta / Conexão USB   |
|  - Seleção de dispositivo       | |  - Conversor Banco/Pos -> PC  |
|  - Play/Pause/Seek/Volume       | |  - Abstração MidiCommand (PC, |
|  - (Futuro: WASAPI Exclusive)   | |    futuro CC)                 |
+---------------------------------+ +-------------------------------+
                 ^
+----------------+--------------------------------------------------+
|                          LibraryModule                            |
|  - SQLite (Músicas, Metadados, Setlists, Mapeamentos)             |
|  - Leitor de Tags (Título, Artista, Álbum, Faixa)                 |
|  - Hash para duplicatas & verificação/relink de mídia offline     |
+-------------------------------------------------------------------+
```

#### Modelos de Dados Principais (Conceitual)
- **Track:** `id`, `filePath`, `fileHash`, `title`, `artist`, `album`, `trackNumber`, `durationMs`, `isOffline`, `addedAt`.
- **Setlist:** `id`, `name`, `createdAt` + relação ordenada `SetlistTrack(setlistId, trackId, order)`.
- **PresetTarget:** `{ bank: 1..9, position: 1..4 }` (futuramente extensível para `MidiAction = ProgramChange | ControlChange`).
- **MappingEvent:** `id`, `trackId`, `timestampMs`, `actionType` (`"PC"` | futuro `"CC"`), `bank`, `position`, `programNumber` (0–35).

---

## 5. Dependências de Testes com a TANK-G Física

As seguintes validações só podem ser confirmadas com o hardware real conectado ao Windows:
1. **Reconhecimento USB-MIDI no Windows:** Nome exato da porta MIDI exposta, necessidade ou não de driver proprietário e comportamento ao conectar/desconectar com o app aberto.
2. **Canal MIDI:** Confirmar em qual canal MIDI a TANK-G escuta (Canal 1 padrão, Omni, ou configurável) e se há variação entre versões de firmware.
3. **Indexação do Program Change (0–35 vs 1–36):** Confirmar na prática se `PC 0` ativa exatamente o **Banco 1 / Preset 1 (A)** e `PC 35` ativa o **Banco 9 / Preset 4 (D)**.
4. **Latência e estabilidade de troca:** Medir o tempo de resposta da pedaleira ao receber um `PC` e verificar se envios rápidos consecutivos são processados sem perda ou engasgo.
5. **Concorrência de porta MIDI:** Testar o comportamento caso o software oficial da pedaleira esteja aberto simultaneamente no Windows.

---

## 6. Pontos em Aberto

- *Exportação / Importação:* Definido que exportação e importação de Setlists e mapeamentos ficarão fora da primeira versão (v1). O armazenamento inicial será exclusivamente local, utilizando SQLite.

---

## 7. Correções de Bugs Críticos (2026-12-06)

### 7.1 Quick Mapping — Seleção de Banco/Posição
**Problema:** `SyncMappingViewModel.CaptureQuickTimestampAsync()` hardcodava `bank=1, position=1` sem permitir escolha do usuário.

**Correção:**
- Adicionado `PromptForBankAndPosition()` em `IUserInteractionService` e implementado em `WpfUserInteractionService` com diálogo dark-theme compatível com a UI.
- `SyncMappingViewModel` agora injeta `IUserInteractionService` e abre o diálogo ao capturar timestamp.
- O diálogo mostra cálculo em tempo real do Program Change (0-35) baseado no Banco (1-9) e Posição (1-4/A-D).

### 7.2 Scrub/Seek — Pausa de Áudio Durante Arrasto
**Problema:** Durante arrasto da barra de progresso, o áudio continuava tocando → `SyncEngine` processava eventos MIDI da posição real de playback em vez de respeitar a regra *Seek Commit*.

**Correção em `PlayerViewModel`:**
- `BeginSeek()`: Pausa o áudio se estava tocando e marca `_wasPlayingBeforeSeek = true`.
- `Scrub(positionMs)`: Atualiza apenas a posição exibida (UI), sem chamar `_audioEngine.Seek()`.
- `CommitSeek(positionMs)`: Faz o seek real no engine, restaura reprodução se `_wasPlayingBeforeSeek`.
- `UpdateProgress()`: Não sobrescreve `CurrentPositionMs` durante `_isSeeking`.

**Garantia:** Nenhum comando MIDI intermediário é disparado durante o arrasto; apenas o preset da posição final é enviado ao soltar o cursor.

### 7.3 MIDI — Notificação de Mudança de Estado de Conexão
**Problema:** `MidiViewModel` não reagia a mudanças de conexão no `NAudioMidiService` (conexão/desconexão/falha), deixando botões e `CanExecute` dessincronizados.

**Correção:**
- Adicionado `event EventHandler? ConnectionStateChanged` em `IMidiService` e implementado em `NAudioMidiService` (disparado em `Connect`, `Disconnect` e erro).
- `MidiViewModel` assina o evento e chama `RaiseCanExecuteChanged()` nos comandos `Connect`, `Disconnect`, `SendTestPreset`.
- `Connect()`/`Disconnect()` agora atualizam `StatusMessage` e `IsConnected` corretamente.

### 7.4 Quick Mapping — Preset Não Persistia Após Seleção
**Problema:** Ao adicionar evento via Quick Mapping (`Marcar (M)`), o preset era enviado momentaneamente mas voltava ao anterior, pois o `SyncEngine` recarregava mapeamentos sem avaliar a posição atual.

**Correção em `SyncMappingViewModel.LoadTrackMappingsAsync`:**
- Após recarregar mapeamentos do banco, chama `_syncEngine.UpdatePosition(_audioEngine.CurrentPositionMs)`.
- Isso força reavaliação do `ActiveEvent` na posição atual e envio do MIDI correspondente (respeitando deduplicação via `LastSentProgramNumber = null` resetado no `LoadTrackMappingsAsync`).
- Aplicado também em `AddInitialPresetAsync` (botão `Preset 0ms`).

---

## 8. Subetapa 5A — Timeline Editor Visual (2026-12-06)

Opera sobre o **mesmo** modelo (`MappingEvent`), repositório (`IMappingRepository`) e motor (`ISyncEngine`) do Quick Mapping. Nenhum pacote NuGet novo.

### 8.1 Core
- **`Utils/TimelineMath`** (estático, sem WPF): `PixelsToMs` / `MsToPixels` com *clamping* `[0, TotalDurationMs]` e proteção para largura/duração `<= 0` ou `NaN`; `ClampTimestamp`; `GetTickIntervalMs` (densidade da régua); `FormatTimestamp` (`mm:ss.fff`); `TryParseTimestamp` (aceita `mm:ss`, `mm:ss.f[ff]` ou ms inteiros); `FormatPresetCode` (`1A`…`9D`); `FormatRulerLabel`.
- **`ViewModels/TimelineEditorViewModel`** (exposto como `SyncMappingViewModel.Timeline`):
  - `SelectEvent`, `AddEventAtTimestampAsync`, `MoveEventTimestampAsync`, `UpdateEventPresetAsync`, `ApplySelectedEditsAsync`, `DeleteSelectedEventAsync`; arrasto com `PreviewMove` / `CancelPreview` / `CommitMoveAsync` (persiste só ao soltar).
  - Toda alteração: grava no repositório → `SyncMappingViewModel.ReloadMappingsAsync()` → `ISyncEngine.LoadTrackMappingsAsync` (reordenado) → reavaliação da posição atual.
  - Regras: espaçamento mínimo de 50 ms entre eventos (mesmo critério do Quick Mapping); novo marcador herda o preset do evento anterior (fallback `1A`); **proteção do preset de 00:00** — mover/excluir o único evento em 00:00 com modo `Automatic` ativo pede confirmação; confirmado, o motor rebaixa para `Rehearsal` e a UI acompanha.
  - Erros de persistência são capturados e exibidos em `StatusMessage`.
- **`ViewModels/TimelineMarkerViewModel`**: wrapper visual (`DisplayTimestampMs`, `IsSelected`, `IsActive`, `PresetCode`).
- **`SyncMappingViewModel`**: `ReloadMappingsAsync()`, evento `MappingsReloaded` e sincronização de `CurrentMode` quando o motor rebaixa o modo.
- **`SyncEngine.LoadTrackMappingsAsync`**: ordena por `TimestampMs` e, ao recarregar a **mesma** faixa, preserva `LastSentProgramNumber` (editar um marcador durante a reprodução não reenvia o preset que a TANK-G já está usando). Trocar de faixa continua reiniciando a deduplicação.

### 8.2 App
- **`Controls/TimelineEditorControl`**: régua de tempo, trilha com marcadores (`1A`, `4B`…; verde = evento ativo, contorno branco = selecionado), playhead acompanhando `CurrentPositionMs`, painel de edição (Banco, Posição A–D, tempo exato, Aplicar/Excluir). Mouse: clique em área vazia adiciona; clique em marcador seleciona; arrasto (limiar de 3 px) move com pré-visualização e salva ao soltar; `Delete` exclui; `Esc` cancela arrasto/limpa seleção.
- **`TimelineXConverter`** (MultiBinding → `TimelineMath.MsToPixels`).
- **`MainWindow`**: nova linha entre biblioteca e player; placeholders vazios duplicados removidos.

### 8.3 Limpeza de avisos pré-existentes
- `NAudioMidiService` marcado `[SupportedOSPlatform("windows")]` (CA1416).
- `MidiMessage` (obsoleto, CS0618) substituído por `MidiMessageBuilder.ProgramChange` (`PatchChangeEvent`), com teste garantindo bytes idênticos aos validados no hardware.
- Testes de `PlayerViewModel` convertidos para `async` (xUnit1031).

### 8.4 Testes
- `TimelineMathTests`, `TimelineEditorViewModelTests` (SyncEngine real + repositório em memória), novos casos em `SyncEngineTests` e `MidiMessageBuilderTests`. Total: 155 testes aprovados; build completo com 0 avisos / 0 erros.

### 8.5 Correções após a primeira validação prática
- **Preset de 00:00 não era enviado ao tocar do início.** Causa: `SyncEngine.UpdatePosition` só enviava MIDI quando o *evento ativo mudava*. Se o modo Automático fosse ligado com a música parada em 0 ms, `SetMode` já marcava o evento de 00:00 como ativo sem enviar; ao dar Play, o evento "não mudava" e nada saía. Correção: em Automático, `UpdatePosition` envia sempre que o preset devido difere de `LastSentProgramNumber` (a deduplicação continua por número de PC), e `SetMode(Automatic)` envia imediatamente o preset da posição atual mesmo parado (a pedaleira já fica pronta antes da primeira nota). Testes: `InitialPreset_IsSent_WhenAutomaticEnabledBeforePressingPlay` e `InitialPreset_IsSent_AfterStopAndPlayFromStart`.
- **Campos de entrada no tema escuro:** estilos globais em `App.xaml` com templates próprios para `ComboBox`, `ComboBoxItem` e `TextBox` (fundo preto, texto branco, borda verde no foco), válidos para o estado fechado, a lista aberta e o estado desabilitado.
- **Recolher/expandir a timeline:** `TimelineEditorViewModel.IsExpanded` + `ToggleExpandedCommand`; cabeçalho sempre visível com o botão "▾/▸ Linha do tempo" e um resumo da quantidade de marcadores. Recolher é apenas visual (não afeta eventos nem a sincronização). O estado não é lembrado entre execuções (fica para a subetapa de persistência de configurações).

### 8.6 Segunda rodada de ajustes (waveform, ajuste fino e layout)
- **Sliders não enchiam até o fim** (progresso e volume): no template `SpotifySliderStyle` a bolinha (`Thumb`) oculta continuava ocupando 12 px de layout, e o `Track` reservava esse espaço. Correção: `Thumb` com `Margin="-6,0"` (largura de layout zero), desenhado centrado na ponta do preenchimento.
- **Barra de sincronização** saiu da coluna estreita da lateral (que quebrava em duas linhas) e passou a dividir a faixa inferior com o painel MIDI, com rótulo, alturas e espaçamentos iguais.
- **Painel de edição da timeline** ampliado (360 px; campo de tempo com 92 px) e janela padrão aumentada para 1300×880.
- **Ajuste fino:** `TimelineEditorViewModel.NudgeSelectedEventAsync(deltaMs)` + `NudgeCommand` (botões −1s/−100/−10/+10/+100/+1s, em ms). Reaproveita `MoveEventTimestampAsync`, então respeita limites, colisão (50 ms) e a proteção do preset de 00:00, e persiste a cada clique. Teclado: ←/→ = 10 ms, Shift = 100 ms, Ctrl = 1 s.
- **Waveform:**
  - Core: `IWaveformService`, `WaveformData`, `WaveformMath` (`Normalize`, `ResampleToColumns`).
  - Infrastructure: `NAudioWaveformService` (mesmo `AudioFileReader` do player → duração idêntica ao Master Clock; decodificação em segundo plano; 4000 picos; cache em memória por `FileHash`; arquivo offline/corrompido → sem waveform, timeline continua funcional) e `WaveformPeakCalculator` (pico por balde, canais combinados).
  - ViewModel: `WaveformPeaks` / `IsWaveformLoading`, carregados ao trocar de faixa; carga anterior cancelada para não exibir o waveform de outra música.
  - App: `WaveformView` (desenho espelhado via `StreamGeometry`).
- **Marcador em 00:00 cortado:** a área útil da timeline ganhou margem interna de 15 px (`TimelineArea`), mantendo régua, waveform, marcadores, playhead e mouse no mesmo referencial.
- Total: 185 testes aprovados; build completo com 0 avisos / 0 erros.

### 8.7 Terceira rodada: capas, Álbuns e cor de destaque
- **Diálogo "Escolher Preset" cortado:** os diálogos de `WpfUserInteractionService` usam `SizeToContent.WidthAndHeight`. Banco e Posição viraram ComboBoxes (1–9 / A–D); antes, digitar letras na posição era ignorado. O resumo "Preset 1A · Program Change 0" é exibido na cor de destaque.
- **Capas de álbum** (sempre quadradas, **sem cantos arredondados**):
  - Core: `IAlbumArtService`.
  - Infrastructure: `TagLibAlbumArtService` extrai a imagem embutida nos metadados (FrontCover; senão, a primeira imagem) para um cache em disco `%LocalAppData%\TANKGManager\covers`, com chave pelo `FileHash`. A gravação é atômica, há um cache em memória e uma extração por arquivo de cada vez. Arquivo offline, corrompido ou sem capa → sem capa.
  - App: controle `AlbumCoverView`, com espaço reservado "♪" e imagem decodificada no tamanho exibido.
  - Exibida na lista de faixas, na visão Artistas e no player (`PlayerViewModel.CurrentAlbumArtPath`). A `LibraryViewModel` carrega as capas em segundo plano, uma vez por faixa.
- **Artistas e Álbuns separados:** `LibraryNavigationMode.Albums` e `LibraryOrganizer.GroupByAlbum`.
  - Álbuns: grade de capas grandes com título e artista. O clique abre a página do álbum (capa 200 px, título, artista · nº de músicas · duração, "▶ Tocar álbum" e faixas), com "← Álbuns" para voltar.
  - `GetPlaybackContext` monta a fila coerente com a tela: o álbum aberto, o álbum da faixa (Artistas) ou a lista exibida.
- **Cor de destaque configurável** (botão "⚙ Configurações" na lateral):
  - Core:
    - `ColorMath`: HSV↔RGB, hex, contraste WCAG para o texto, ponto↔matiz/saturação da roda, `Mix`/`Muted`.
    - `SettingsViewModel`: pré-visualização ao vivo; Salvar grava; Cancelar ou o "X" voltam à cor salva.
    - `AppSettings`, `IAppSettingsRepository`, `IThemeService`.
  - Infrastructure: `JsonAppSettingsRepository`, que grava `%LocalAppData%\TANKGManager\settings.json` de forma atômica; um arquivo inválido volta ao padrão.
  - App:
    - `ColorWheel`: roda desenhada pixel a pixel, em que o ângulo é a matiz e a distância do centro é a saturação.
    - `SettingsWindow`: brilho, código hex, sugestões e pré-visualização.
    - `WpfThemeService`: troca `AccentBrush`, `AccentHoverBrush`, `AccentForegroundBrush` (preto ou branco, o de maior contraste), `AccentMutedBrush` (waveform) e `InputFocusBorderBrush`.
    - Todo verde fixo virou `{DynamicResource ...}`.
  - Escopo deliberadamente mínimo de "persistência de configurações": apenas a cor de destaque.
- **Barra de progresso sem música** (Maximum = 0) aparecia cheia, efeito colateral do ajuste 8.6. Agora o preenchimento fica oculto nesse caso.

### 8.8 Quarta rodada: importação múltipla e volume logarítmico
- **Importar várias músicas de uma vez:**
  - `IUserInteractionService.PickAudioFilesToImport()`, com `OpenFileDialog.Multiselect`.
  - Uma música mantém o fluxo e os avisos de antes.
  - Várias passam por `LibraryViewModel.ImportTracksFromPathsAsync`:
    - Cada arquivo é independente, então um erro não interrompe o lote.
    - O progresso aparece na barra de status ("Importando 3 de 10…").
    - A biblioteca é recarregada uma única vez no final.
    - Um único resumo (`ImportBatchResult`) lista as duplicadas e os erros, e só aparece se houve problema.
- **Volume logarítmico** (`Core/Utils/VolumeMath`):
  - A posição da barra vira decibéis de forma linear, de −50 dB a 0 dB, e depois ganho = 10^(dB/20). Cada 20% da barra equivale a 10 dB, cerca de "metade/dobro" do volume percebido.
  - Abaixo de 5% há uma rampa linear até o mudo.
  - `PlayerViewModel.Volume` passou a representar a posição perceptual da barra. O motor recebe o ganho convertido (`PositionToGain`), e a posição inicial vem de `GainToPosition(engine.Volume)`.
- Total: 275 testes aprovados; build completo com 0 avisos / 0 erros.

### 8.9 Quinta rodada: ordem personalizada da Setlist por arrastar e soltar
- Dentro de uma Setlist, as faixas podem ser arrastadas para a nova posição; uma linha na cor de destaque mostra onde a música será solta. Os botões ↑/↓ continuam funcionando.
- Core: `ListReorderMath` (`GetInsertionIndex` pelo meio de cada linha; `InsertionToTargetIndex` compensa a remoção da posição antiga) e `LibraryViewModel.MoveTrackInSetlistToIndexAsync` (usado também por ↑/↓), que grava a ordem via `ISetlistRepository.ReorderTracksAsync`. Só atua na visão Setlist.
- App: o code-behind da `MainWindow` apenas lê o mouse (`DoDragDrop`, `DragOver`, `Drop`). Cliques em botões da linha não iniciam arrasto.
- Correção encontrada pelos testes: ao criar uma Setlist, ela ficava destacada na lateral, mas a tela não mudava, e clicar nela não fazia nada. Agora a Setlist nova abre imediatamente.
- Total: 288 testes aprovados; build completo com 0 avisos / 0 erros.

### 8.10 Ajustes finais da 1.0: MIDI automático, volume lembrado e bit-perfect
- **USB-MIDI conectada ao abrir:** `MidiViewModel.AutoConnect` + regra `ChooseAutoConnectDevice`. A ordem de escolha é: (1) a última interface usada, pelo nome salvo; (2) uma com "TANK" ou "Valeton" no nome; (3) a primeira interface real. O sintetizador "Microsoft GS Wavetable Synth" nunca é escolhido. Toda conexão bem-sucedida (`DeviceConnected`) grava o nome. Sem interface, o status orienta a conectar e clicar em ↻.
- **Volume entre sessões:** a posição da barra (escala perceptual) é salva ao fechar o app (`OnExit`, via `Task.Run` para não travar a UI) e restaurada ao abrir. Se o app for encerrado à força, mantém o último valor salvo.
- **`settings.json` ampliado:** `AppSettings(AccentColorHex, Volume, MidiDeviceName, ExclusiveMode)`.
  - `IAppSettingsRepository.UpdateAsync` lê, altera e grava sob um semáforo. Cada parte do app muda só o seu campo, sem apagar os outros.
  - Arquivos antigos (só com a cor) continuam válidos. Cada campo é validado separadamente.
- **Reprodução bit-perfect (WASAPI exclusivo, método do foobar2000):**
  - Opção em ⚙ Configurações (aplicada ao Salvar) e indicador no player ("Bit-perfect · 44,1 kHz · 16 bits" ou "Compartilhado …").
  - `NAudioEngine.ExclusiveMode` recria a saída mantendo a posição. O Master Clock continua sendo o `AudioFileReader`.
  - `ExclusiveFormatPlanner` usa a mesma taxa e os mesmos canais do arquivo e uma profundidade ≥ à original (lida pelo TagLib, em `AudioFormatProbe`).
    - Testa os formatos PCM simples, depois `WAVE_FORMAT_EXTENSIBLE` e, por último, float de 32 bits.
    - Só usa um formato que o dispositivo confirme aceitar exatamente; assim, nunca há reamostrador escondido.
    - Se nenhum formato servir, ou se a placa estiver ocupada, toca no modo compartilhado e avisa.
  - `ExactPcmProvider` converte float → inteiro multiplicando por 2^(bits−1) e arredondando, o inverso exato do decodificador. Os conversores prontos do NAudio usam 32767 e truncam, o que alteraria os bits; um teste detectou isso.
  - É bit-perfect com o volume em 100%. Abaixo disso, o ganho digital altera as amostras, como no foobar2000.
  - Verificado no hardware do usuário: arquivo de 44,1 kHz / 16 bits tocando em modo exclusivo.
- Total: 308 testes aprovados; build completo com 0 avisos / 0 erros.

### 8.11 Preparação da versão 1.0 (validado pelo usuário)
- **Remover música:** botão ✕ em cada linha e menu de contexto (Tocar / Adicionar à Setlist / Relocalizar / Remover). "Relocalizar" só aparece com a faixa offline. As colunas do `TrackRowTemplate` foram corrigidas (32, 36, 2*, 1.3*, 65, Auto) para os botões não serem cortados, e as listas não têm mais rolagem horizontal.
- **Instalador local:** `Instalar TANK-G.cmd` / `Instalar-TANKG.ps1` publicam em Release em `%LocalAppData%\Programs\TANK-G Manager` e criam atalhos na Área de Trabalho e no Menu Iniciar. Os dados do usuário continuam em `%LocalAppData%\TANKGManager`.
- **Identidade visual:** `Resources/logo.png` e `app.ico`, usados no ícone do executável, da janela e no cabeçalho da barra lateral. Os ícones de mídia ficam em `Resources/MediaIcons.xaml` (geometrias com recorte via `CombinedGeometry Exclude`), com os estilos `MediaIconButtonStyle` e `PrimaryMediaIconButtonStyle`. A atribuição exigida pela licença gratuita da Vecteezy aparece em Configurações e no README.
- **Release:** versão `1.0.0` no csproj, exibida em Configurações. `Gerar-Release.ps1` gera `release/TANK-G-Manager-v1.0.0-win-x64.zip`, um pacote self-contained de arquivo único. A pasta `release/` fica no `.gitignore`. O guia de uso do usuário final está no README.

### 8.12 Versão 1.0.1: interface em vários idiomas (validado pelo usuário)
- **Idiomas:** português (original), inglês, espanhol, francês e alemão. O padrão segue o idioma do Windows; se não for suportado, inglês. A escolha fica em ⚙ Configurações → Idioma e é salva em `settings.json` (`Language`; nulo = sistema).
- **Core/Localization:** `Loc` (idioma atual, `T(chave, args)`, `ResolveLanguage`, evento `LanguageChanged`, indexador observável `Loc.Strings`) e `Translations.{Pt,En,Es,Fr,De}.cs`. Sem `SetLanguage`, vale o português, o que mantém os testes independentes da máquina.
- **App:** a extensão `{l:Tr Chave}` liga o XAML ao indexador, e os textos mudam na hora. Os textos montados nos ViewModels são relidos pelo `App` ao trocar o idioma (`RefreshAllBindings`/`RefreshLocalizedText`). Os modos de sincronização usam `SyncModeNameConverter` (MultiBinding).
- **Mensagens:** status, diálogos, erros da Infrastructure e a descrição da saída de áudio também são traduzidos. O prefixo "Bit-perfect" é igual em todas as línguas, porque o player o usa para detectar o modo.
- **Testes:** completude das chaves e dos parâmetros `{n}` em todos os idiomas, resolução do idioma, troca ao vivo e persistência. Os testes que trocam o idioma rodam na coleção `Localization`, sem paralelismo.
- **README:** principal em inglês (`README.md`), português em `README.pt-BR.md`.
- **Versão:** `<Version>1.0.1</Version>` no csproj do App. Antes não estava definida, e o 1.0.0 vinha do padrão.

### 8.13 Fora do escopo (próximas subetapas)
Persistência do dispositivo de áudio e da timeline recolhida, `MediaFoundationReader`, logging/hot-plug USB e empacotamento (`dotnet publish`).

---

## 9. Sequência de Desenvolvimento por Etapas

1. **Etapa 0 — Alinhamento e Setup:**
   - Decidir a stack tecnológica e responder às questões em aberto.
   - Inicializar repositório Git, estrutura modular do projeto e framework de testes automatizados.
2. **Etapa 1 — Biblioteca Musical e Persistência:**
   - Banco de dados local, importação individual, extração de metadados, prevenção de duplicatas, detecção/relink de mídia offline, agrupamento Artista/Álbum e Setlists (com testes unitários).
3. **Etapa 2 — Reprodutor de Áudio (Core):**
   - Motor de áudio em WASAPI Shared, seleção de dispositivo de saída, controles de play/pause/seek/volume e exposição confiável do relógio mestre.
4. **Etapa 3 — Módulo MIDI e Validação em Hardware:**
   - Listagem/conexão de portas MIDI, conversão Banco/Posição → PC (0–35) e testes de campo com a TANK-G física.
5. **Etapa 4 — SyncEngine e Quick Mapping:**
   - Implementação da máquina de estados de sincronização (modos Automático/Ensaio/Desativado, regras de seek/pause/resume) com cobertura rigorosa de testes unitários + fluxo de Quick Mapping na UI.
6. **Etapa 5 — Timeline Editor e Polimento da Interface:**
   - Construção da linha do tempo visual (adicionar, editar, mover, excluir eventos), refinamento da UI estilo Spotify, tratamento de desconexão USB/áudio e empacotamento para Windows.

---

## 10. Roadmap pós-1.0: backing tracks, remoção da guitarra e outras pedaleiras (planejamento; a opção A está na seção 11)

> **Foco atual:** controlar a **TANK-G** e tocar as músicas **sem a guitarra**, para o usuário tocar por cima.
> Separar os outros instrumentos (bateria, baixo, voz) e separar **guitarra solo de guitarra base** são **diferenciais, não regras**. Se exigirem recursos demais (processamento, tamanho do app, dependências), ficam de fora.

### 10.1 Situação de uso real
- Hoje o usuário baixa do YouTube versões "sem guitarra" (*backing tracks*).
- **Problemas dessas versões:** nem sempre existem para a música desejada, a qualidade varia, e quase sempre **tiram as duas guitarras**, a solo (lead) e a base (rhythm). O ideal seria tirar só a parte que o usuário vai tocar.

### 10.2 Caminhos para tocar "sem guitarra" (do mais simples ao mais complexo)

**A. Backing track vinculada (custo baixo; primeira entrega)**
- A música da biblioteca ganha uma ou mais faixas vinculadas, como o arquivo baixado do YouTube.
- Um **mixer** toca tudo junto, num único motor de áudio. Cada canal tem volume, mute, solo e um **offset em ms** para alinhar arquivos que começam em tempos diferentes.
- O canal da música original pode ser silenciado. Assim a **linha do tempo e os presets MIDI continuam funcionando**, porque são guiados pela música original.
- **Técnica:** um `MixingSampleProvider` do NAudio, que já é dependência do projeto. Cada canal passa por reamostragem para uma taxa comum, volume e deslocamento. Um único relógio mantém tudo alinhado, e o seek move todos os canais juntos. O `SyncEngine` não muda.
- **Dados:** tabela `backing_tracks` (música, arquivo, nome, volume, mute/solo, offset, ordem) com exclusão em cascata. Os arquivos no disco nunca são apagados. A verificação de integridade cobre esses arquivos também.
- **Bit-perfect:** a mistura recalcula o áudio, então música com backing ativo toca no modo "Mixado". Sem backing, o bit-perfect continua como hoje.
- **Alinhamento automático (opcional):** estimar o offset entre o original e a backing track por correlação cruzada do áudio. É matemática pura, sem bibliotecas novas.

**B. Remover a guitarra da música original com separação por IA (diferencial)**
- Modelos de *source separation* dividem a música em faixas ("stems"). Tocando todas menos a guitarra, temos uma backing track **gerada a partir do próprio arquivo**: sempre alinhada e com a mesma qualidade.
- **Modelos e ferramentas disponíveis:**
  - **Demucs** (Meta, licença MIT). A variante de 6 stems (`htdemucs_6s`) separa **guitarra** e piano, além de voz, bateria, baixo e "outros". É a opção aberta mais direta para isolar a guitarra; a qualidade da guitarra é razoável, mas inferior à da voz.
  - **Modelos RoFormer (BS-RoFormer / Mel-Band RoFormer) e MDX-Net** do ecossistema da comunidade (Ultimate Vocal Remover, Music-Source-Separation-Training). Têm a melhor qualidade em voz, e existem modelos comunitários específicos para guitarra. É preciso checar a licença de cada modelo antes de distribuir.
  - **Spleeter** (Deezer): **não serve**, porque não tem stem de guitarra (a guitarra fica em "outros").
  - **Serviços comerciais** (ex.: LALAL.AI, Moises/Music.AI) oferecem stem de guitarra com boa qualidade. Porém exigem internet, conta ou chave de API, têm custo por uso e enviam o áudio do usuário a terceiros.
- **Formas de integrar ao app:**
  1. **Ferramenta externa:** chamar o Demucs pela linha de comando, se estiver instalado. Não muda o app, mas o usuário precisa instalar Python e PyTorch, o que não é viável para o usuário final.
  2. **Modelo embutido via ONNX Runtime:** o modelo convertido para ONNX roda dentro do app em C#. Dá a melhor experiência, mas **exige um pacote NuGet novo** (`Microsoft.ML.OnnxRuntime`, que precisa de aprovação pela regra do projeto). O modelo, de dezenas a centenas de MB, seria baixado só na primeira vez que o recurso for usado.
  3. **API em nuvem:** a mais simples de implementar e a de melhor qualidade, mas com custo, dependência de internet e questões de privacidade.
- **Custo de processamento:** a separação é pesada. Em CPU leva de alguns segundos a alguns minutos por música, dependendo do modelo e do PC; com placa de vídeo é bem mais rápido. Por isso:
  - processar **uma vez por música**, em segundo plano, com barra de progresso e opção de cancelar;
  - guardar o resultado em cache (`%LocalAppData%\TANKGManager\stems\<hash da música>`), reaproveitando o hash SHA-256 que já calculamos;
  - o stem gerado entra no mixer da opção A como um canal comum.
- **Recomendação:** começar pela opção A. Depois avaliar a opção B com o Demucs 6 stems via ONNX, como recurso opcional ("Remover guitarra"), desde que o NuGet seja aprovado e o tempo de processamento seja aceitável no PC do usuário.

### 10.3 Separar guitarra solo (lead) de guitarra base (rhythm)
- **Estado da arte:** não existe modelo aberto e maduro que separe lead de rhythm de forma confiável. Os modelos entregam "a guitarra" inteira, e separar duas guitarras do mesmo timbre ainda é um problema de pesquisa. Alguns serviços comerciais anunciam separações mais finas; é preciso verificar a disponibilidade e a qualidade na época da implementação.
- **Alternativas de baixo custo que aproveitam o que o app já tem:**
  1. **Estéreo (mid/side):** em muitas gravações de rock, as guitarras base ficam abertas à esquerda e à direita e o solo fica no centro. Aplicando mid/side **sobre o stem de guitarra**, dá para atenuar o centro (o solo) e manter as laterais (a base). É só cálculo de áudio, sem IA; funciona bem quando a mixagem segue esse padrão e mal quando não segue.
  2. **Regiões de solo na linha do tempo:** o usuário marca na timeline os trechos de solo, do mesmo jeito que marca presets. Nesses trechos o app tira a guitarra (ou aplica o mid/side); fora deles mantém a base. Reaproveita o editor de timeline que já existe e é previsível.
  3. A combinação das duas: mid/side aplicado só dentro das regiões de solo.
- **Decisão:** é um diferencial **opcional e experimental**. Só entra depois das opções 10.2-A e 10.2-B, e só se as alternativas de baixo custo derem resultado aceitável na prática.

### 10.4 Expansão para outras pedaleiras (futuro; não é o foco agora)
- **Hoje:** o mapeamento Banco 1–9 × Posição A–D → Program Change 0–35 é específico da TANK-G (`MidiMessageBuilder`, `TimelineMath.FormatPresetCode`).
- **Para suportar outros aparelhos:** extrair um **perfil de dispositivo**, por exemplo `IPedalProfile`, que define:
  - quantos bancos e posições o aparelho tem e como se chamam;
  - como converter banco/posição em mensagens MIDI (Program Change, Bank Select via CC 0/32, canal);
  - nomes reconhecidos para a conexão automática.
- O banco de dados continuaria guardando banco e posição, mais o perfil usado.
- Mensagens **Control Change** (liga/desliga de efeitos, pedal de expressão), já previstas em 2.6, entrariam como novos tipos de evento na timeline.
- **Decisão:** manter o código atual preparado para isso (sem regras da TANK-G espalhadas pela interface), mas **só implementar quando houver demanda**. O foco continua sendo a TANK-G.

### 10.5 Etapas propostas
1. **6A:** modelo `BackingTrack`, tabela, repositório e testes.
2. **6B:** mixer no motor de áudio (alinhamento, offset, seek, volume ao vivo), modo "Mixado" e testes de cálculo.
3. **6C:** interface do mixer, vínculo de arquivos pelo menu da música, indicador visual, traduções nos 5 idiomas e documentação. *(6A–6C concluídas na versão 1.0.2; ver seção 11.)*
4. **7A–7E (sessão de 2026-12-08):** correções e recursos da seção 12. A antiga 6D (alinhamento automático) virou a 7E.
5. **8 (opcional):** "Remover guitarra" com separação local (Demucs via ONNX), cache de stems e processamento em segundo plano. Depende da aprovação do NuGet.
6. **9 (experimental):** lead × rhythm com mid/side e regiões de solo na timeline.
7. **Futuro:** perfis de outras pedaleiras e mensagens CC.

---

## 11. Backing tracks (opção 10.2-A) — implementação

### 11.1 Decisões de produto (aprovadas pelo usuário)
- Uma backing track por música por enquanto; o banco já aceita várias.
- Fluxo: clique direito na música → "Backing track..." (vincular / trocar / remover); selo "BT" na linha da música; chave "Original | Backing" no player, ao lado do volume, só em músicas com backing.
- **Com que fonte a música começa** (revisado após a validação da 6C), em ordem de prioridade: (1) a escolha feita no player para aquela música, que fica salva nela; (2) a escolha da setlist que está tocando (botão direito na setlist); (3) a opção geral em Configurações → Áudio, que vale para a biblioteca e para setlists sem escolha própria. Padrão: Backing.
- **Tempo:** a interface, o MIDI e a timeline enxergam SEMPRE o tempo da música original. A backing toca em (tempo original + offset), então os presets marcados no original continuam valendo.
- Offset ajustável por música (±10 ms, ±100 ms, ±1 s) numa faixa "Backing" na timeline, com opção de ouvir as duas juntas para conferir o alinhamento. Na mesma faixa fica o volume da backing (0–150%, salvo por música).
- Formatos da backing: .mp3, .m4a, .wav, .flac. Para .webm/.opus, o app avisa e sugere converter para MP3.
- Remover a música ou o vínculo nunca apaga arquivos do disco. A verificação de integridade cobre a backing (offline / relocalizar).

### 11.2 Etapa 6A — dados (validada pelo usuário)
- **Core:** `BackingTrack` (música, arquivo, `OffsetMs` em ±10 min, `Volume` 0–1, `PreferredMode` = `AudioSourceMode.Original|Backing`, `IsOffline`, `AddedAt`), imutável com métodos `With...`; `IBackingTrackRepository`; `SupportedAudioFormats.BackingExtensions` / `IsSupportedForBacking` / `RequiresConversion`.
- **Banco:** migração 2 do `DatabaseInitializer` cria só a tabela `BackingTracks` (`UNIQUE(TrackId, FilePath)` sem distinguir maiúsculas, `ON DELETE CASCADE` para `Tracks`). Bancos da versão 1 são atualizados sem perda; a versão 1.0.1 do app continua abrindo o banco novo. `MigrateToAsync(versão)` e `LatestSchemaVersion` permitem testar a atualização.
- **Infrastructure:** `SqliteBackingTrackRepository` (música inexistente → `EntityNotFoundException`; arquivo repetido → `DuplicateEntityException`). `LibraryIntegrityService` recebe o repositório (opcional), marca backings offline/online no relatório (`Backing*Count`) e tem `RelinkBackingTrackAsync`, que preserva offset, volume e modo.

### 11.3 Etapa 6B — mixagem no motor de áudio (validada pelo usuário: não regressão)
- **Core:** `BackingMath` (matemática pura): `BackingTimeMs`, `MsToFrames`/`FramesToMs`, `BackingStartFrame`, `PlanRead` (silêncio inicial + leitura, nunca passa do fim da original) e `ChannelGains` (chave Original/Backing e "ouvir as duas").
- **`AlignedBackingProvider`:** canal da backing já no formato da original (mono↔estéreo e reamostragem com `WdlResamplingSampleProvider`), contando a posição em quadros da linha do tempo. Offset positivo pula o começo da backing; negativo gera silêncio inicial; backing mais curta termina em silêncio; mais longa é cortada no fim da original. Seek e offset mudam ao vivo, com a cadeia do reamostrador recriada.
- **`NAudioEngine`:** `MixingSampleProvider(original, backing)` num único relógio, a original. A leitura do mixer e o seek usam o mesmo lock (`_mixLock`) para não desalinhar. A chave Original/Backing só muda os ganhos (troca instantânea). Com backing, a saída é sempre compartilhada e a descrição é "Mixado · N kHz (original + backing)"; sem backing, bit-perfect como antes. Arquivos com mais de 2 canais diferentes não são mixados (mensagem traduzida).
- **`IAudioEngine`:** `HasBacking`, `ActiveSource`, `ListenToBoth`, `BackingOffsetMs`, `BackingVolume`, `AttachBackingAsync` (mesma música carregada; mantém posição e play) e `DetachBacking`. Carregar outra música remove a backing.
- **Testes:** arquivos com sinal "marcado" (cada amostra guarda o número do próprio quadro) conferem o alinhamento exato com offset ±, seek, reamostragem e mono/estéreo; mixagem com ganhos; e um `.m4a` real gerado pelo codificador AAC do Windows.

### 11.4 Etapa 6C — interface (validada pelo usuário)
- **Serviço:** `IBackingTrackService` / `BackingTrackService` (Infrastructure). `GetForTrackAsync` confere no disco, na hora, se o arquivo existe e corrige a marca offline no banco; assim o menu oferece "Relocalizar" sem depender da verificação de integridade. `LinkAsync` decide entre **relocalizar** (o arquivo antigo não existe mais: mantém offset, volume e modo) e **trocar** (outro arquivo que existe: zera o offset). `SaveAsync` grava só os ajustes do usuário (offset, volume, modo) sobre o registro atual; nunca regrava caminho nem estado offline, para uma cópia antiga em memória não desfazer uma relocalização. `UnlinkAsync` só apaga o vínculo.
- **Biblioteca:** clique direito → "Backing track..." em Todas as músicas, Álbuns, Setlists e Artistas (`ManageBackingTrackCommand`). Diálogo próprio (Trocar/Relocalizar, Remover, Cancelar). Selo "BT" nas linhas (cinza com tooltip quando o arquivo está offline). `.webm/.opus` geram erro com sugestão de converter para MP3.
- **Player:** chave Original | Backing ao lado do volume (só com backing). A backing é ligada entre `LoadAsync` e `Play`; se falhar, toca a original com aviso. Os ajustes são salvos em segundo plano, com fila que junta gravações seguidas.
- **Timeline:** faixa "Backing" (só com backing): offset exibido em segundos, botões ±10 ms/±100 ms/±1 s e Zerar, volume 0–150% com botão "100%", "Ouvir as duas" e nome do arquivo.
- **Volume acima de 100%:** de 0 a 100% a barra usa a curva perceptual do volume geral; de 100% a 150% o ganho sobe de forma linear até 1,5× (≈ +3,5 dB), para backings gravadas mais baixas que a mix original. Picos muito altos podem saturar.
- **Início Original/Backing:** `BackingTrack.IsModeChosenByUser` diferencia "o usuário escolheu nesta música" de "segue o padrão". `EffectiveMode(padrão)` e `ForPlayback(padrão)` resolvem o modo; `WithPreferredMode` marca como escolhido. `PlayerViewModel.DefaultBackingMode` (Configurações, via `SettingsViewModel.SettingsApplied`) e `QueueBackingStartMode` (setlist que está tocando; mantido em Próxima/Anterior, apagado ao tocar outra fila). `Setlist.BackingStartMode` (nulo = segue as Configurações), com menu de botão direito na setlist: Backing / Original (marca a opção que vale), Renomear e Excluir (agem na setlist clicada; os botões da barra lateral continuam).
- **Banco:** migração 3 adiciona `BackingTracks.ModeChosenByUser` (vínculos já salvos em Original ficam marcados como escolhidos). Migração 4 recria `BackingTracks` com `Volume` até 1,5 (o SQLite não altera um `CHECK`; os dados são copiados) e adiciona `Setlists.BackingStartMode`.
- **Correções da validação:** menu de botão direito na aba Artistas; offset perdido ao relocalizar (a decisão usava a marca offline gravada, que só muda na verificação de integridade); a fila do player não é mais recriada a partir dela mesma em Próxima/Anterior.
- **Testes:** 433 (serviço, migrações 2→3→4, modelo, player com motor simulado, menu da setlist, reforço de volume no canal de áudio).

### 11.5 Versão 1.0.2
- `<Version>1.0.2</Version>` no csproj; `Gerar-Release.ps1` gera `release/TANK-G-Manager-v1.0.2-win-x64.zip`. O banco é atualizado sozinho ao abrir (versão 4 do esquema), sem perder dados.
- README (inglês e português) com a seção "Backing tracks" no guia de uso.

---

## 12. Escopo da sessão de 2026-12-08 (7A a 7E concluídas; próximas adições na seção 13)

### 12.0 Ordem das etapas e motivo
Do mais simples e independente para o que mexe na estrutura; cada etapa termina com build/testes limpos e teste prático do usuário.

| Etapa | O que | Por que nessa ordem |
|---|---|---|
| **7A** | Rolagem automática ao arrastar na setlist | Correção pequena e isolada; entrega rápida. |
| **7B** | Afinação por música, com filtro | Independente das outras; mexe só em `Tracks` e na biblioteca. |
| **7C** | Vários mapas de presets por música (ex.: "Base" e "Solo") | Muda a estrutura dos mapeamentos; a 7D é construída em cima dela. |
| **7D** | Mapa de presets próprio para a backing | É um mapa da 7C que segue o tempo da backing em vez do original. |
| **7E** | Alinhamento automático da backing (antiga 6D) | A mais arriscada tecnicamente. No fim, ela também mede se a backing "deriva" e pode sugerir o mapa da 7D. |

### 12.1 Etapa 7A — rolagem automática ao arrastar na setlist (concluída e validada)
- **Problema:** ao arrastar uma música na setlist para mudar a ordem, a lista não rola sozinha quando o destino está fora da tela.
- **Correção:** perto da borda de cima/baixo da lista, durante o arraste, o `ScrollViewer` rola sozinho (mais rápido quanto mais perto da borda); a linha que mostra o destino acompanha. Só a parte visual do arraste fica no code-behind (como hoje); a regra de reordenar continua no ViewModel.
- **Implementado:** `ListReorderMath.GetAutoScrollStep(posição, altura visível, faixa da borda, passo máximo)` no Core (faixa de 60 px limitada a 1/3 da lista; velocidade proporcional; além da borda = máxima; mínimo de 1 px). No `MainWindow.xaml.cs`, um `DispatcherTimer` de 30 ms (passo máximo 22 px ≈ 730 px/s) roda só durante o `DoDragDrop`; o `PreviewDragOver` da janela guarda a posição do mouse relativa ao `FlatTrackScroll`, então passar da borda continua rolando. A linha de destino é recalculada a cada passo (`UpdateDropIndicator`).

### 12.2 Etapa 7B — afinação por música (concluída e validada)
- Cada música pode ter uma afinação (E Standard, Eb Standard, D Standard, Drop D, Drop C#, Drop C, C Standard, Drop B, B Standard, Open G, DADGAD, personalizada com texto livre).
- Definida pelo botão direito na música; aparece como selo na linha da música e no player; filtro por afinação na biblioteca.
- **Álbum inteiro (decidido):** também dá para definir pelo álbum, aplicando a todas as músicas dele. Quando as músicas do álbum têm afinações diferentes, o álbum mostra **"Variável"**; o campo também pode ficar **em branco** (sem afinação definida). "Variável" é calculado a partir das músicas, não é gravado.
- Dados: coluna `Tuning` (texto, opcional) em `Tracks` (nova migração). Os nomes das afinações não são traduzidos; os rótulos passam pelo `Loc`.
- Extra a combinar: na setlist, avisar quando a próxima música muda de afinação.
- **Implementado:**
  - **Core:** `GuitarTuning` com categorias (`Groups`: 6 cordas padrão de E a G Standard; 6 cordas drop de Drop D a Drop G; abertas e alternativas; 7 cordas com sufixo "(7)"), `Normalize` (limpa espaços, vazio = null, nome padrão das prontas, máximo 40 caracteres), `Summarize` (uma só / "Variável" / nenhuma; músicas sem afinação não tornam o álbum variável), `SortForDisplay` e `FindGroup`. `Track.Tuning` + `WithTuning`.
  - **Banco:** migração 5 (`Tracks.Tuning` TEXT opcional + índice). `ITrackRepository.SetTuningAsync(ids, afinação)` grava várias músicas numa transação; `UpdateAsync` também grava a afinação. A verificação de integridade e o "Relocalizar" preservam a afinação.
  - **Biblioteca:** botão direito na música → "Afinação..."; álbum pelo botão direito no cartão (Álbuns) ou no cabeçalho (Artistas) e pelo botão "Afinação do álbum" na página do álbum. Selo cinza ao lado do título e no player (atualizado na hora com `PlayerViewModel.ApplyTrackUpdate`, sem recarregar o áudio). Álbum mostra a afinação, "Variável" ou nada, sempre calculado sobre todas as músicas dele.
  - **Filtro:** caixa no cabeçalho (Todas / Sem afinação / afinações usadas), válida em Todas as músicas, Álbuns e Artistas; escondida nas setlists, para não esconder músicas durante a reordenação.
  - **Diálogo:** Categoria → Afinação, ou "Personalizada" com campo de nome e lista das personalizadas já usadas. Usa só caixas de seleção comuns, porque a caixa editável não mostrava o texto no tema escuro. "Sem afinação" limpa.
  - **Testes:** 461 no total (normalização, categorias, resumo, migração 4→5, repositório, integridade e fluxo da biblioteca com filtro).

### 12.3 Etapa 7C — vários mapas de presets por música ("presets de presets") (concluída e validada)
- **Motivo:** guitarra base e solo trocam de preset em momentos diferentes. Cada música passa a ter um ou mais **mapas** (linhas do tempo de presets) com nome, por exemplo "Base" e "Solo".
- **Uso:** seletor de mapa no topo da timeline (criar, renomear, duplicar, excluir). O mapa escolhido é o que o `SyncEngine` envia para a pedaleira.
- **Qual mapa toca (decidido):** a escolha fica salva por música (como Original/Backing) e serve para a maioria dos usuários. A setlist pode, **opcionalmente**, escolher um mapa por nome (ex.: "Base"); músicas sem um mapa com esse nome usam a própria escolha. O guia de uso explica que essa opção existe para quem precisar.
- **Dados:** tabela nova `PresetMaps` (Id, TrackId, Nome, Ordem, ...) e `MappingEvents.MapId`. Na migração, os presets que já existem viram o mapa "Principal" de cada música, sem perder nada.
- **Duplicar** um mapa é o caminho rápido para criar o "Solo" a partir da "Base" e só mudar os trechos diferentes.
- **Implementado:**
  - **Core:** `PresetMap` (nome limpo, até 40 caracteres, comparação sem maiúsculas; `ChooseForPlayback`: nome pedido pela setlist → ativo da música → primeiro). `MappingEvent.MapId` (opcional; sem mapa, o repositório usa o ativo). `Setlist.PresetMapName` (opcional).
  - **Banco:** migração 6 — tabela `PresetMaps` (Id, TrackId, Name único por música sem maiúsculas, SortOrder, IsActive com índice único parcial: um ativo por música), `MappingEvents.MapId` (cascata) e `Setlists.PresetMapName`. Presets existentes viram o mapa padrão ativo de cada música; o nome padrão segue o idioma do app ("Principal"/"Main"...). Antes de abrir o app pela primeira vez na v6 foi guardada uma cópia `library.antes-v6.db`.
  - **Repositórios:** `IPresetMapRepository` (`EnsureMapsAsync`, `CreateAsync` vazio ou cópia com Ids novos, `RenameAsync`, `DeleteAsync` — não exclui o último; se era o ativo, o primeiro restante vira ativo —, `SetActiveAsync`, `GetAllNamesAsync`). `IMappingRepository.GetByTrackIdAsync` passa a devolver o mapa ativo; novo `GetByMapIdAsync`.
  - **Sincronização:** `ISyncEngine.LoadMapAsync(trackId, mapId)`; trocar de mapa na mesma música mantém o último PC enviado e, no Automático, envia na hora o preset do novo mapa. `SyncMappingViewModel` com `Maps`/`SelectedMap`, comandos Novo/Duplicar/Renomear/Excluir, cargas em fila (`SemaphoreSlim`) para a última pedida valer. Mapa novo vazio rebaixa Automático → Ensaio (regra existente).
  - **Setlist:** botão direito → "Mapa de presets..." (lista: "O mapa escolhido em cada música" + nomes da biblioteca). `PlayerViewModel.QueuePresetMapName` acompanha a fila da setlist e vale na hora se ela estiver tocando. Escolher outro mapa na timeline durante a setlist toca esse mapa e salva como escolha da música.
  - **UI:** seletor "Mapa:" e botão "Mapas ▾" no cabeçalho da timeline; diálogo de escolha genérico `PromptForChoice` (caixa de seleção comum). Textos nos 5 idiomas; README (en/pt) explica a opção da setlist.
  - **Testes:** 474 no total (modelo, repositório, migração 5→6, troca de mapa com MIDI, escolha da setlist, menu da timeline).

### 12.4 Etapa 7D — mapa de presets da backing (opção A, escolhida pelo usuário) (concluída e validada)
- **Motivo:** algumas backings ficam alinhadas no começo e desalinhadas no fim (outro andamento, trecho cortado ou repetido). Um offset único não resolve.
- **Proposta:** um mapa pode seguir o tempo **da backing** em vez do original. Ao editar esse mapa, a timeline mostra a forma de onda e o tempo da backing; ao tocar na fonte Backing, o MIDI usa esse mapa no tempo da backing.
- **Começo rápido:** criar o mapa da backing como cópia de um mapa do original, já deslocado pelo offset atual; o usuário só corrige os pontos que saíram do lugar.
- **Consequência:** com um mapa da backing, trocar Original ↔ Backing no meio da música pode cair em pontos diferentes da música, porque os dois arquivos não andam juntos.
- **Implementado:**
  - **Core:** `PresetMap.FollowsBacking` (tempos no arquivo da backing) e `IsActiveForBacking` (mapa escolhido para a chave em Backing; um mapa da backing nunca é o `IsActive`). `CandidatesFor(maps, chave)`: em Original só os normais; em Backing todos. `ChooseForPlayback(maps, nome da setlist, chave)`: nome (em Backing, mapa da backing com o nome primeiro) → escolha da chave → ativo → primeiro. `PresetMapMath.ShiftToBackingTime` (tempo da backing = original + offset; o preset de 00:00 fica em 00:00; o que cairia antes do começo vira um só preset em 00:00, o último deles) e `ToMapTime` (nunca antes de 00:00).
  - **Banco:** migração 7 — `PresetMaps.FollowsBacking`, `PresetMaps.IsActiveForBacking` + índice único parcial (um por música). Mapas existentes ficam normais. Cópia `library.antes-v7.db` guardada antes da primeira abertura.
  - **Repositório:** `CreateBackingCopyAsync(track, nome, mapa de origem, offset)` (copiar um mapa da backing não desloca de novo; vira o escolhido para Backing); `SetActiveAsync(mapa, chave)` (mapa da backing na chave Original é recusado); duplicar um mapa da backing continua na backing; excluir: o último mapa normal não sai, os da backing saem livremente.
  - **Sincronização:** `SyncMappingViewModel.CurrentSource` (chave do player), lista de mapas filtrada pela chave, recarga ao trocar a chave (não ao mexer só no volume), posição enviada ao `SyncEngine` no tempo do mapa (`MapPositionMs`), marcação rápida no tempo do mapa, comando "Criar mapa da backing a partir deste...". Com a chave em Original, criar o mapa da backing avisa onde ele aparece.
  - **Timeline:** `FollowsBacking`, playhead e duração no tempo da backing, forma de onda do arquivo da backing (`IWaveformService.GetFileWaveformAsync`); sem forma de onda, a duração é a da original + offset. Selo "tempo da backing" e "· BT" na lista de mapas.
  - **Limite que continua:** o relógio é a original; se a backing for mais longa, a reprodução para no fim da original.
  - **Testes:** 479 no total (deslocamento com offset positivo/negativo, escolha por chave, repositório, migração 6→7, ponta a ponta com player, MIDI e timeline).
- **Ideia guardada para o futuro (opção B, não implementar agora):** "pontos de encontro". O usuário marca alguns momentos iguais nas duas versões (ex.: começo de cada refrão) e o app corrige o alinhamento trecho a trecho, em vez de um offset único. Vantagens: todos os mapas (Base, Solo...) funcionariam na backing sem cópias, a troca Original ↔ Backing no meio da música cairia no lugar certo, e a 7E poderia sugerir os pontos sozinha. O usuário preferiu a opção A por resolver o problema direto, sem risco de criar outros.

### 12.5 Etapa 7E — alinhamento automático da backing (antiga 6D) (concluída e validada)
- Botão "Alinhar automaticamente" na faixa Backing da timeline. Os botões de ajuste manual continuam.
- **Técnica (sem NuGet novo):** os dois arquivos em mono numa taxa baixa, "envelope de ataques" de cada um (bateria e baixo, que existem nos dois), correlação cruzada via FFT do NAudio numa janela de busca (ex.: ±30 s) e refinamento perto do pico.
- **Deriva:** medir também em trechos do meio e do fim; se o offset muda ao longo da música, avisar e sugerir o mapa da backing (7D).
- Processamento em segundo plano com progresso e cancelar; mostra a confiança e não aplica sozinho se ela for baixa; desfazer volta ao offset anterior.
- Testes com sinais sintéticos de offset conhecido (positivo, negativo, taxas diferentes, deriva) e um par real para conferência manual.
- **Implementado:**
  - **Core:** `BackingAlignmentResult` (offset, confiança 0..1, trechos `AlignmentSegment`; `IsReliable` ≥ 0,5; `DriftMs` só entre trechos confiáveis; `HasDrift` > 40 ms) e `IBackingAlignmentService.AnalyzeAsync(original, backing, progresso, cancelamento)`.
  - **Infrastructure:** `BackingAlignmentService` — lê cada arquivo com `AudioFileReader` em mono e guarda a energia média por 1 ms (qualquer taxa de amostragem, sem reamostrar); envelope de ataques = subida do log da energia, normalizado; correlação cruzada com `NAudio.Dsp.FastFourierTransform` em quadros de 10 ms numa janela de ±30 s (a FFT direta do NAudio divide por n: o resultado é multiplicado por n); refinamento em 1 ms (±30 ms) com interpolação parabólica. Confiança = destaque do pico (z-score) combinado com a distância ao segundo maior pico. Músicas com 90 s ou mais: trechos de 30 s em 15%, 50% e 85% da música, cada um buscando ±10 s em volta do offset geral.
  - **ViewModel:** `BackingAlignmentViewModel` (em `TimelineEditorViewModel.Alignment`): análise em segundo plano com progresso e cancelar; confiança alta aplica direto; baixa pergunta antes; desfazer volta ao offset anterior (só na mesma música); deriva mostra o offset de cada trecho e sugere o mapa da backing; trocar de música cancela a análise.
  - **UI:** linha nova na faixa Backing (botão, barra de progresso, Cancelar, Desfazer, texto do resultado). Textos nos 5 idiomas.
  - **Testes:** 493 no total (sinais sintéticos com offset positivo, negativo e taxas diferentes; deriva por trecho repetido; músicas diferentes não são confiáveis; FFT conferida com a soma direta; leitura de WAV, progresso e cancelamento; fluxo do botão).
- **Resultado com arquivos reais (teste do usuário):** "The Little Things Give You Away" ficou perfeita. Em "Chelsea Smile", "Faint" e "Somewhere I Belong" nenhum offset alinha a música inteira, nem de ouvido: as backings baixadas têm pequenas variações de andamento (microvariações), que não aparecem como deriva nos três trechos medidos. É limite do arquivo, não do alinhamento. Por isso o app avisa (dica do botão, resultado, diálogos de confiança baixa e de deriva) que o problema pode ser o arquivo, e o README recomenda gerar a backing a partir da música original com uma ferramenta de separação de faixas (Ultimate Vocal Remover ou Demucs, modelo htdemucs_6s), que fica alinhada com offset 0.

## 13. Próximas adições (pedidas em 2026-12-08 e 2026-12-09; cada uma começa só com autorização do usuário)

### 13.1 Etapa 8A — controles de mídia pelo teclado (concluída e validada)
- Atalhos no estilo do Spotify, valendo na janela do app:
  - **Espaço:** tocar / pausar.
  - **Ctrl + ↑ / Ctrl + ↓:** aumentar / diminuir o volume.
  - **Ctrl + → / Ctrl + ←:** próxima música / música anterior.
  - As teclas de mídia do teclado (Play/Pause, Próxima, Anterior) também funcionam.
- Os atalhos **não** valem enquanto o foco estiver numa caixa de texto (busca, nomes, tempo na timeline), para não atrapalhar a digitação; a timeline mantém os atalhos que já tem.
- Os atalhos chamam os comandos que já existem no `PlayerViewModel` (sem regra nova no code-behind).
- O README (en/pt) ganha uma seção com a lista de atalhos.
- **Implementado:** enum `MediaShortcut` (Core) e `PlayerViewModel.ExecuteShortcut` (volume em passos de 5%, arredondado e limitado a 0–100%; tocar/pausar, próxima e anterior usam os comandos existentes). `MainWindow.Window_PreviewKeyDown` só traduz a tecla: ignora TextBox/ComboBox/PasswordBox; Espaço sem modificador sempre toca/pausa (mesmo com um botão em foco); Ctrl + ←/→ dentro da timeline fica com o ajuste fino dela. Sem textos novos de tela. README seção 4 (Player). Testes: 496 no total.

### 13.2 Etapa 8B — BPM da música e contagem de um compasso antes do play (escopo original; concluída, ver 13.10)
- **Detectar o BPM:** analisar a música e sugerir o BPM, aproveitando o processo do alinhamento automático (7E): o mesmo envelope de ataques serve para achar o período das batidas (autocorrelação). O usuário pode confirmar ou corrigir o valor (inclusive metade/dobro), e o BPM fica salvo na música.
- **Contagem antes de começar:** opção para que músicas com BPM definido, ao dar play, esperem **um compasso** antes de a música começar, com um **metrônomo** tocando nesse compasso (ex.: 4 cliques em 4/4). Serve para dar tempo de pegar a palheta e entrar no tempo.
- A definir na hora da etapa: onde ligar/desligar a opção (geral, por música e/ou por setlist), fórmula de compasso (padrão 4/4), volume do clique, e se a contagem vale também ao trocar de música na setlist e ao retomar de uma pausa.
- O MIDI/presets continuam no tempo da música: a contagem acontece antes do 00:00.

### 13.4 Etapa 8C — marcadores de troca Original ↔ Backing na timeline (ADIADA — talvez no futuro)
- **Situação (2026-12-09):** uma primeira versão foi feita e testada pelo usuário, mas deu problemas e foi desfeita. O código ficou guardado num `git stash` ("8C trocas Original-Backing (abandonada)") e o banco do usuário voltou para a versão 8 do esquema (não havia marcadores de troca salvos). Se a etapa voltar, o número de migração 9 está livre.
- **O que aquela versão fazia (decisões do usuário, úteis se a etapa voltar):** marcadores no mesmo lugar dos MIDI e por mapa; passagem suave (~40 ms); a escolha manual vale até o próximo marcador que a reverta; ao pular na barra vale o último marcador antes do ponto; antes do primeiro marcador vale a escolha de início; painel do editor com dois modos (MIDI | Troca) e botão "+ Troca aqui"; pin próprio na forma de onda; selo AUTO no player para ligar/desligar sem apagar os marcadores.
- **Motivo:** as ferramentas de separação de faixas costumam levar junto com a guitarra outros instrumentos parecidos (violinos, sintetizadores, teclados). Nos trechos em que esses instrumentos tocam sem a guitarra, a backing fica em silêncio ou vazia. Nesses momentos é melhor tocar a **original**, e voltar para a **backing** quando a guitarra entra.
- **Proposta:** um novo tipo de marcador na timeline, como os de preset MIDI, mas que troca a fonte de áudio: "Original" ou "Backing" a partir daquele ponto. Durante a reprodução, o player troca sozinho, na hora, como a chave **Original | Backing** já faz.
- **Ideias para decidir na hora da etapa:**
  - em que faixa os marcadores ficam (uma linha própria na timeline, para não misturar com os presets) e se ficam por música ou por mapa;
  - troca seca ou com um crossfade curto (ex.: 20–50 ms) para não dar clique;
  - o que acontece se o usuário mexer na chave Original | Backing durante a música (desliga os marcadores até a próxima música, ou só até o próximo marcador);
  - como isso convive com o mapa da backing (7D): os marcadores seguem o tempo da original, que é o relógio do player;
  - a marcação rápida (tecla, como o "Marcar (M)") para criar os pontos ouvindo a música.
- Só vale para músicas com backing vinculada; sem marcadores, tudo funciona como hoje.

### 13.5 Escopo da sessão de 2026-12-09 — visual (etapas 8D a 8F; cada uma começa só com autorização)
- **8D — densidade dos álbuns:** na página de álbuns, uma opção para mostrar mais álbuns no mesmo espaço (ex.: Confortável / Compacta / Muito compacta: capas menores e menos espaço entre os cartões). Fica salva nas configurações. Não muda o resto da biblioteca.
- **8E — janela e barras combinando com o tema:** barras de rolagem no estilo do app (finas, escuras, com a cor de destaque ao passar o mouse) em todas as listas; cabeçalho da janela (barra de título) e botões minimizar/maximizar/fechar no tema do app, inclusive nas janelas de diálogo e de configurações. A ver na hora: barra de título própria (`WindowChrome`, mantendo arrastar, duplo clique para maximizar, encaixe do Windows e redimensionar pelas bordas) ou só a barra do Windows em modo escuro (atributo do DWM), que é mais simples e mantém o comportamento nativo.
- **8F — tema claro:** opção Escuro / Claro (e talvez "Seguir o Windows") em Configurações, aplicada na hora e salva. **É a maior das três:** hoje há cerca de 150 cores fixas nos XAML (ex.: `#121212`, `#B3B3B3`); antes é preciso transformar essas cores em recursos de tema (`DynamicResource`), como já é feito com a cor de destaque, e então criar a paleta clara. Inclui barras de rolagem, timeline, forma de onda e diálogos. Por isso fica por último: a 8E já cria os estilos de janela e barras usando os recursos de tema.
- **Ordem sugerida:** 8D (pequena e isolada) → 8E → 8F. As etapas 8B (BPM) e 8C (troca Original ↔ Backing) continuam no escopo, para depois ou quando o usuário pedir.

### 13.7 Etapa 8D — zoom dos álbuns (concluída e validada)
- **Mudança de escopo pedida pelo usuário:** em vez de três densidades fixas, um **slider de zoom** (60% a 130%, passos de 5%; 100% = visual original) no cabeçalho da grade de álbuns, visível só na grade de capas. A aba Artistas não mudou (é uma lista, não usa a grade).
- **Implementado:** `AlbumGridLayout.ForZoom` (Core) calcula largura do cartão, margem interna, capa e espaçamento em pixels inteiros, limitando o zoom (`ClampZoom`). `LibraryViewModel.AlbumZoom` / `AlbumLayout` / `AlbumZoomDisplay`; `LoadAlbumZoom` aplica o valor salvo sem regravar. `AppSettings.AlbumZoom` no `settings.json`; o `App.xaml.cs` grava 0,4 s depois que o slider para (sem gravar a cada passo do arraste). XAML: conversor `SpacingToMargin`. Textos `Label_AlbumZoom` / `Tip_AlbumZoom` nos 5 idiomas.
- **Correção junto:** "Músicas com backing track começam em" (`AppSettings.BackingStartMode`) não era gravada no `settings.json` e voltava para Backing ao reabrir; agora é gravada e lida (ausente/inválida = Backing).
- Testes: 522 no total.

### 13.8 Etapa 8E — janela e barras no tema (concluída e validada)
- **Decisão do usuário:** barra de título própria (`WindowChrome`), opção (b).
- **Barras de rolagem:** estilo global de `ScrollBar` em `App.xaml` (10 px, sem setas, alça arredondada; clareia ao passar o mouse na barra e fica na cor de destaque sobre a alça ou ao arrastar). Vale para todas as listas, inclusive as das listas suspensas.
- **Janelas:** estilo `TankWindowStyle` (cabeçalho escuro com ícone, título — apagado quando a janela está inativa — e botões minimizar / maximizar-restaurar / fechar, fechar vermelho ao passar o mouse). Aplicado na janela principal, Configurações e todos os diálogos do `WpfUserInteractionService` (só o botão fechar onde a janela não muda de tamanho). Arrastar, duplo clique, encaixe e redimensionar continuam do Windows.
- `Controls/ThemedWindow.cs` (só código de janela): comandos dos botões, margem quando maximizada (`SystemParameters.WindowResizeBorderThickness`) e reajuste do `SizeToContent` após a primeira exibição — sem ele, as janelas ajustadas ao conteúdo ficavam com uma faixa preta à direita e embaixo (o WPF media contando a moldura removida).
- `Confirm` / `ShowInfo` / `ShowError` trocaram a MessageBox do Windows por diálogos no tema (Sim/Não ou OK; ⚠ nos avisos; Enter confirma, Esc cancela). O erro de inicialização do app continua na MessageBox nativa.
- Cores novas como recursos (`WindowBackgroundBrush`, `TitleBar*`, `Caption*`, `ScrollBarThumb*`), prontas para a 8F. Textos `Common_Yes/No/Ok` e `Window_Minimize/Maximize/Restore/Close` nos 5 idiomas. Testes: 522 no total.

### 13.9 Etapa 8F — tema claro (concluída e validada)
- **Parte 1 (cores por papel):** as ~160 cores fixas dos XAML viraram recursos de tema (`{DynamicResource ...}`) agrupados por papel em `Themes/Dark.xaml` (fundos, textos, bordas, campos, selos, slider, timeline, janela), sem mudar o visual escuro (validado tela a tela pelo usuário). Partes desenhadas em código também seguem o tema: régua da timeline, capa vazia (♪) e fundo/texto dos diálogos. Ficaram de fora a roda de cores e o ⚠ dos avisos.
- **Parte 2 (tema claro):** `Themes/Light.xaml` com as mesmas chaves; `AppTheme` (Escuro / Claro / Seguir o Windows) e `AppThemes.IsLight` no Core; `AppSettings.Theme` no `settings.json` (ausente/inválido = Escuro). `SettingsViewModel.Theme` com prévia ao vivo (Salvar grava, Cancelar/X volta), aplicado ao abrir o app antes da cor de destaque. `WpfThemeService.ApplyTheme` troca o dicionário de cores e recalcula os tons da cor de destaque (`ColorMath.Muted(accent, lightTheme)`, hover que escurece no claro); em "Seguir o Windows" lê `AppsUseLightTheme` no Registro e acompanha `SystemEvents.UserPreferenceChanged`.
- Testes protegem o tema: toda chave usada nas telas existe no tema, as telas não têm cores fixas, e Claro e Escuro têm exatamente as mesmas chaves. Textos `Settings_Theme*` nos 5 idiomas. Testes: 542 no total.
- Menus do botão direito e dicas continuam no visual padrão do Windows nos dois temas.

### 13.10 Etapa 8B — BPM e contagem antes do play (concluída e validada)
- **Decisões do usuário:** contagem **geral + por música**; vale em três momentos, cada um com sua opção (play do início, troca automática na setlist/fila, retomar pausa); **sempre 4/4**; detecção do BPM **só quando o usuário pedir**.
- **Modelo:** `Core/Models/CountIn.cs` — `CountInMode` (Seguir o geral / Sempre / Nunca, por música), `CountInTrigger` (Start / AutoAdvance / Resume), `CountInOptions` (chave geral + 3 momentos; padrão desligada) e `CountIn.ShouldCountIn` (precisa de BPM; Sempre/Nunca mandam sobre a chave geral; o momento precisa estar marcado). `NormalizeBpm`: 30–300, uma casa decimal.
- **Banco:** migração 8 — `Tracks.Bpm REAL NULL` e `Tracks.CountInMode INTEGER` (com CHECK). `ITrackRepository.SetBpmAsync`. `Track.WithBpm`; a afinação e a reimportação mantêm o BPM.
- **Configurações:** `AppSettings.CountIn` (4 campos no `settings.json`) e `AppSettings.ShowBpm` (padrão ligado). Opções liga/desliga com valor inválido no arquivo voltam ao padrão só naquele campo (`LenientBoolConverter`), sem descartar o arquivo.
- **Motor:** `CountInSampleProvider` fica entre a música e a saída nos três caminhos (mixado, exclusivo e compartilhado). Desarmado só repassa as amostras (bit-perfect mantido); armado gera os cliques em código (seno curto com decaimento, 1º tempo acentuado em 1600 Hz, demais em 1000 Hz, volume ligado ao do player) **sem ler a música**: a posição fica parada, então relógio e MIDI esperam, e a música entra emendada no último clique. `IAudioEngine.PlayWithCountIn(bpm, beats)` e `IsCountingIn`; pausar, pular, parar e carregar cancelam a contagem.
- **Player:** `PlayerViewModel.StartPlayback(track, trigger)`; play/escolha de música e botão Próxima = início, fim da música = troca automática, retomar com posição > 0 = retomar; pular na barra nunca conta. Interruptor **Clique** no player (`IsCountInEnabled`) grava na hora via `SettingsViewModel.SetCountInEnabledAsync`. `CurrentBpmDisplay` ao lado do tempo total.
- **Detector:** `BpmDetectionService` reaproveita `ReadEnergy`/`Onset` da 7E: autocorrelação (FFT) do envelope de ataques no trecho central (até 3 min), pente de 1 a 8 batidas com preferência suave perto de 120 BPM (40–240). Correção validada nas músicas do usuário: ritmos pontuados confundiam o pente com andamentos na razão 3:4 (From the Inside 95 → 126,7; Shadow of the Day 110 → 148); agora os parentes 3:4/4:3/2:3/3:2 do vencedor são comparados incluindo os contratempos. Valores a até 0,2 de um inteiro são arredondados (a medição sobrava ",1"). Metade/dobro continua com o usuário (½ / ×2), ex.: músicas de 200 BPM saem 100.
- **Telas:** botão direito na música → **BPM...** (`BpmEditorViewModel` + `IUserInteractionService.EditBpm`): campo, Detectar com progresso, ½, ×2, Limpar, duração do compasso e contagem da música. Configurações reorganizadas em **seções** (Aparência / Áudio / Contagem e BPM / Sobre; janela de tamanho fixo; "Restaurar padrão" foi para junto da cor). BPM ao lado da duração nas listas (larguras fixas, linhas alinhadas) e no player, opcional. Estilos novos `SettingsNavButtonStyle` e `SwitchToggleStyle`. Textos nos 5 idiomas.
- Testes: 591 no total.

### 13.6 Plano de execução das etapas 8B a 8F (ordem: 8D → 8E → 8F → 8B → 8C)
Cada etapa termina com build/testes limpos, relatório e teste do usuário; commit e documentação só depois.

**8D — densidade dos álbuns** (concluída como slider de zoom; ver 13.7)
1. `AppSettings.AlbumDensity` (Confortável / Compacta / Muito compacta), salva com as outras configurações.
2. ViewModel expõe o tamanho da capa e o espaçamento de cada densidade (regra fora do XAML).
3. Seletor na página de álbuns (e na aba Artistas, se usar a mesma grade); a grade usa os valores do ViewModel.
4. Textos nos 5 idiomas, testes da configuração e do cálculo, README.

**8E — janela e barras no tema** (concluída com barra de título própria; ver 13.8)
1. Estilo global de `ScrollBar` (fina, escura, destaque ao passar o mouse) em `App.xaml`, valendo para todas as listas.
2. Barra de título: (a) modo escuro do DWM em todas as janelas, ou (b) `WindowChrome` com cabeçalho e botões próprios, mantendo arrastar, duplo clique, encaixe e redimensionar.
3. Aplicar na janela principal, Configurações e diálogos do `WpfUserInteractionService`.
4. Cores do estilo já como recursos de tema (preparando a 8F); conferir em telas com escala 100%/150%.

**8F — tema claro** (concluída; ver 13.9)
1. Levantar as ~150 cores fixas dos XAML e agrupar em papéis (fundo, painel, borda, texto principal, texto secundário...).
2. Criar os recursos de tema (`DynamicResource`) e trocar as cores fixas por eles, sem mudar o visual escuro (verificação visual tela a tela).
3. Paleta clara + `AppSettings.Theme` (Escuro / Claro / Seguir o Windows) e troca na hora pelas Configurações.
4. Partes desenhadas em código (forma de onda, marcadores da timeline, barra de título da 8E) seguindo o tema.
5. Textos nos 5 idiomas, testes da configuração, README e novas capturas se necessário.

**8B — BPM e contagem antes do play** (concluída; ver 13.10)
1. Detector de BPM no Infrastructure reaproveitando o envelope de ataques da 7E (autocorrelação + escolha entre metade/dobro); testes com sinais sintéticos de BPM conhecido.
2. `Tracks.Bpm` (migração 8) e edição do valor (detectar / digitar / ½ / ×2) pelo botão direito na música.
3. Decidir com o usuário: onde ligar a contagem (geral / música / setlist), compasso, volume do clique, se vale na troca de música da setlist e ao retomar.
4. Motor de áudio: um compasso de cliques (gerados em código, sem arquivo) antes do 00:00; o MIDI/presets só começam no 00:00.
5. Textos nos 5 idiomas, testes, README.

**8C — marcadores de troca Original ↔ Backing**
1. Decidir com o usuário: linha própria na timeline, por música ou por mapa, troca seca ou crossfade curto, o que a chave manual faz durante a música.
2. Modelo e banco (migração) dos marcadores de fonte, no tempo da original.
3. Motor de áudio: troca de fonte no ponto exato (com crossfade, se escolhido), também ao pular na barra de progresso.
4. Timeline: linha de marcadores de fonte (criar, mover, excluir, marcação rápida por tecla).
5. Textos nos 5 idiomas, testes, README.

### 13.11 Player centralizado, instalador simples e versão 1.0.4 (concluídos e validados)
- **Player:** colunas laterais iguais (`*`, `2*` com MaxWidth 500, `*`) deixam botões e barra no centro; tempos com a mesma largura dos dois lados da barra; BPM foi para a linha do artista, ao lado da afinação. A saída de áudio saiu do player e foi para Configurações › Áudio (`SettingsViewModel.Player`, vale na hora, lista atualizada ao abrir as Configurações). Textos `Settings_OutputDevice*` nos 5 idiomas.
- **Seek por clique:** com `IsMoveToPointEnabled` o Slider marca o clique como tratado, e o `PreviewMouseDown`/`Up` comum não disparava (o seek não começava e a barra voltava). Os handlers são registrados em `MainWindow.xaml.cs` com `handledEventsToo`. O template `SpotifySliderStyle` ganhou fundo transparente para a área toda receber o clique.
- **Instalador:** `installer/TANK-G-Manager.iss` (Inno Setup 6/7, chamado pelo `Gerar-Release.ps1`). Bem-vindo → Avançar → Concluir; sem página de pasta, grupo, idioma ou "pronto"; `PrivilegesRequired=lowest`, instala em `%LocalAppData%\Programs\TANK-G Manager`; idioma do assistente pelo Windows (pt/en/es/fr/de). Na tela final, "Executar" e "Criar um ícone na área de trabalho" (caixa criada no `[Code]`; desmarcada numa atualização, remove o atalho antigo). `AppId` fixo — não mudar, é o que faz a versão nova atualizar a anterior. O zip da release contém só `setup.exe`.
- **Versão 1.0.4:** `<Version>1.0.4</Version>`; `release/TANK-G-Manager-v1.0.4-win-x64.zip`. Banco atualizado sozinho (esquema 7 → 8). Notas em `docs/release-notes/v1.0.4.md`. Conteúdo: 8D, 8E, 8F, 8B, player centralizado, seek por clique, instalador.

### 13.3 Versão 1.0.3
- `<Version>1.0.3</Version>` no csproj; `Gerar-Release.ps1` gera `release/TANK-G-Manager-v1.0.3-win-x64.zip`. O banco é atualizado sozinho ao abrir (da versão 4 para a 7 do esquema), sem perder dados: os presets existentes viram o mapa padrão de cada música.
- Notas da versão (en/pt) em `docs/release-notes/v1.0.3.md`, para colar no GitHub Releases.
- Conteúdo: 7A rolagem ao arrastar na setlist, 7B afinação por música, 7C vários mapas de presets, 7D mapa da backing, 7E alinhamento automático da backing, 8A atalhos de teclado.
