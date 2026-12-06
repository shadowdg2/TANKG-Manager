# PROJECT_CONTEXT.md — TANK-G Manager

> **Status do Projeto:** Etapa 4 concluída (4A e 4B - Persistência, SyncEngine e Quick Mapping UI).  
> **Plataforma Alvo:** Windows (Desktop)  
> **Última Atualização:** 2026-12-06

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
- **Backing tracks** associados a músicas existentes (múltiplas faixas sincronizadas).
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

## 8. Sequência de Desenvolvimento por Etapas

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
