# TANK-G Manager

🌐 [English](README.md) · **Português**

Aplicativo para Windows que junta uma **biblioteca de músicas locais** com **automação MIDI** para a pedaleira **Valeton TANK-G**: enquanto a música toca, o app troca os presets da pedaleira sozinho, no momento certo.

---

## 📸 Capturas de tela

**Biblioteca com álbuns, linha do tempo e player**
![Tela principal com álbuns, linha do tempo de presets e player](docs/screenshots/1.png)

**Tema claro:** Escuro, Claro ou Seguir o Windows, em ⚙ Configurações
![Tela principal no tema claro](docs/screenshots/1-light.png)

**Linha do tempo:** cada marcador troca o preset da TANK-G no momento exato da música
![Editor de linha do tempo com marcadores de preset sobre a forma de onda](docs/screenshots/2.png)

**Setlist com ordem personalizada:** arraste as músicas para reordenar
![Setlist sendo reordenada por arrastar](docs/screenshots/3.png)

**Configurações em seções:** cor de destaque, tema e idioma; áudio, contagem e BPM
<img src="docs/screenshots/4.png" alt="Configurações, seção Aparência com roda de cores, tema e idioma" width="420">

**Vários mapas de presets:** por exemplo "Base" e "Solo" na mesma música, pelo menu **Mapas ▾**
![Linha do tempo com o menu Mapas aberto: novo, duplicar, renomear, criar mapa da backing, excluir](docs/screenshots/5.png)

**Backing track com alinhamento automático:** o offset é encontrado sozinho, com a confiança e o Desfazer
![Faixa Backing depois do alinhamento automático, mostrando o offset aplicado e a confiança](docs/screenshots/6.png)

**Mapa da backing:** um mapa que segue o tempo da própria backing (selo "tempo da backing", mapa marcado com "· BT")
![Linha do tempo editando um mapa da backing sobre a forma de onda da backing](docs/screenshots/7.png)

**Afinação por música:** escolha a categoria e a afinação, ou digite uma personalizada
<img src="docs/screenshots/8.png" alt="Janela de afinação com a categoria 6 cordas drop aberta" width="420">

**Afinação, backing e BPM na lista de músicas**
![Setlist mostrando os selos BT e de afinação e o BPM ao lado de cada música](docs/screenshots/9.png)

**BPM e contagem:** digite o andamento ou detecte pelo áudio; um compasso de cliques pode tocar antes da música
<img src="docs/screenshots/10.png" alt="Janela de BPM com Detectar, ½, ×2 e a opção de contagem da música" width="420">

---

## 📥 Instalação (usuário final)

1. Baixe o arquivo `TANK-G-Manager-v1.0.4-win-x64.zip` na página de [Releases](../../releases) e extraia.
2. Dê dois cliques em `setup.exe` e clique em **Avançar**.
3. Na última tela, deixe marcados (ou desmarque) **Executar TANK-G Manager** e **Criar um ícone na área de trabalho** e clique em **Concluir**.

> Não é preciso instalar o .NET nem ser administrador: o instalador já vem com tudo.
> Para atualizar, rode o setup da versão nova: biblioteca, setlists e presets são mantidos. Para desinstalar, use **Adicionar ou remover programas** do Windows.
> O Windows SmartScreen pode avisar "aplicativo não reconhecido" porque o app não tem assinatura digital. Nesse caso, clique em **Mais informações → Executar assim mesmo**.

**Requisitos:** Windows 10 ou 11 (64 bits). Uma TANK-G (ou outra interface MIDI) ligada via USB é opcional, porque o player funciona sem ela.

---

## 📖 Guia de uso

### 1. Importar músicas
- Clique em **+ Importar Músicas** e selecione uma ou **várias** músicas de uma vez. Para marcar várias, segure Ctrl ou Shift.
- Formatos aceitos: MP3, FLAC e WAV.
- Os arquivos **não são copiados**. O app só guarda o caminho deles.
- No fim, um resumo mostra quantas músicas entraram, quais já existiam e quais deram erro.

### 2. Navegar pela biblioteca
- Use a barra lateral para ver **Todas as músicas**, **Álbuns** (com capa) e **Artistas**.
- Na grade de álbuns, o slider **Zoom** no cabeçalho muda o tamanho das capas: para a esquerda, cabem mais álbuns na tela; para a direita, capas maiores (100% é o tamanho padrão). A escolha fica salva.
- Use o botão ▶ da linha (ou o botão direito → Tocar) para tocar.

### 3. Setlists
- Crie uma setlist na barra lateral e adicione músicas a ela pelo **menu do botão direito → Adicionar à Setlist**.
- Para mudar a ordem, **arraste as músicas** dentro da setlist. Uma linha colorida mostra onde a música vai cair. Perto da borda de cima ou de baixo, a lista rola sozinha.
- **Clique com o botão direito numa setlist** para renomear, excluir ou escolher se as músicas com backing track começam na **backing** ou na **música original**.

### 4. Player
- Use os controles de anterior, play/pause, parar e próxima. A barra de progresso aceita clique e arraste.
- O **volume** é logarítmico, com um ajuste fino natural, e é lembrado entre sessões.
- Abaixo do artista aparece a saída de áudio em uso, por exemplo "Bit-perfect · 44,1 kHz · 16 bits".
- **Atalhos de teclado** (como no Spotify; não valem enquanto você digita numa caixa de texto):
  - **Espaço**: tocar / pausar
  - **Ctrl + ↑ / Ctrl + ↓**: aumentar / diminuir o volume (de 5 em 5%)
  - **Ctrl + → / Ctrl + ←**: próxima música / música anterior (dentro da timeline, as setas continuam fazendo o ajuste fino do marcador selecionado)
  - As **teclas de mídia** do teclado (Play/Pause, Próxima, Anterior) também funcionam com a janela do app em foco.

### 5. MIDI e a TANK-G
- Ao abrir, o app **conecta sozinho** à última interface usada, ou a uma cujo nome contenha "TANK"/"Valeton".
- O painel MIDI permite trocar de dispositivo e testar o envio de presets (Program Change).

### 6. Sincronizar presets com a música
- **Linha do tempo:** clique na forma de onda para adicionar um **marcador** com o preset que deve entrar naquele momento, como o solo ou o refrão. Arraste os marcadores ou use os botões de ajuste fino para acertar o tempo.
- **Marcar (M):** com a música tocando, clique nesse botão para marcar o momento atual e escolher o preset na hora.
- **Preset 0ms:** define o preset do início da música. Ele é obrigatório para o modo Automático.
- **Modos de sincronização:**
  - **Automático:** envia os presets para a pedaleira durante a música, inclusive quando você pula para outro trecho.
  - **Ensaio:** mostra os marcadores, mas não envia nada para a pedaleira.
  - **Desativado:** só toca a música.

**Vários mapas de presets por música.** Uma música pode ter mais de uma linha do tempo de presets, por exemplo "Base" e "Solo". No cabeçalho da timeline, escolha o mapa em **Mapa:**; é ele que vai para a pedaleira, e a escolha fica salva na música. O botão **Mapas ▾** cria, duplica, renomeia ou exclui mapas. **Duplicar** é o caminho rápido para criar o "Solo" a partir da "Base": todos os presets são copiados e você só muda os trechos diferentes.

**Opcional: um mapa por setlist.** A maioria das pessoas não precisa disso. Se quiser, clique com o botão direito na setlist → **Mapa de presets...** e escolha um nome de mapa (ex.: "Base"). Tocando essa setlist, as músicas que têm um mapa com esse nome usam esse mapa; as outras usam o mapa escolhido nelas. Escolha "O mapa escolhido em cada música" para desligar.

**Mapa da backing (quando a backing se desalinha).** Algumas backings ficam alinhadas no começo e desalinhadas no fim (outro andamento, trecho cortado ou repetido), e um offset único não resolve. Na timeline, **Mapas ▾ → Criar mapa da backing a partir deste...** copia o mapa em uso para o tempo da própria backing, já deslocado pelo offset atual; depois é só corrigir os pontos que saíram do lugar. Ao editar esse mapa, a timeline mostra a forma de onda e o tempo da backing (selo "tempo da backing"). Cada posição da chave **Original | Backing** do player guarda o seu mapa: com a chave em Backing toca o mapa da backing (ele aparece com "· BT"); em Original ele fica escondido e tocam os mapas normais.

### 7. Backing tracks (tocar sem a guitarra)
- Vincule uma versão da música **sem guitarra** (por exemplo, baixada do YouTube) pelo **botão direito → Backing track...**. Formatos aceitos: MP3, M4A, WAV e FLAC. Arquivos WEBM/OPUS precisam ser convertidos para MP3 antes.
- Músicas com backing mostram o selo **BT**. No player, a chave **Original | Backing** troca o áudio na hora, e a escolha fica salva naquela música.
- Os presets e a linha do tempo continuam seguindo o **tempo da música original**, então os marcadores que você já fez continuam valendo.
- **Sincronizar:** se a backing começa em outro momento, use a faixa **Backing** na linha do tempo: botões ±10 ms / ±100 ms / ±1 s, **Ouvir as duas** para conferir de ouvido e o **volume** da backing (até 150%, para backings mais baixas que a original). Tudo fica salvo por música.
- **Alinhar automaticamente:** na mesma faixa **Backing**, o botão compara a original com a backing (bateria e baixo, que existem nas duas) e acerta o offset sozinho, mostrando a **confiança**. Com confiança baixa ele só sugere o valor e pergunta antes de aplicar; **Desfazer** volta ao offset anterior. Se o offset muda ao longo da música, ele avisa e sugere o **mapa da backing** (seção 6).
- **Quando nada alinha a música inteira:** muitas backings baixadas da internet têm pequenas variações de andamento em relação à original (foram regravadas, editadas ou convertidas). Nesse caso, alinhar em um ponto desalinha em outro, e nenhum offset resolve. Isso vem do **arquivo**, não do ajuste.
- **Recomendação: gere a backing a partir da sua música original.** Ferramentas gratuitas de separação de faixas tiram a guitarra do próprio arquivo original, e o resultado fica alinhado com a original do começo ao fim (offset 0). Por exemplo, o [Ultimate Vocal Remover](https://github.com/Anjok07/ultimatevocalremovergui) (programa com janela) ou o [Demucs](https://github.com/adefossez/demucs) (linha de comando), usando um modelo que separa a guitarra, como o **htdemucs_6s**. Junte as faixas que sobraram (bateria, baixo, voz, outros) ou use a opção "sem guitarra" da ferramenta, salve em WAV, FLAC ou MP3 e vincule como backing. A separação não é perfeita: pode sobrar um pouco da guitarra.
- **Qual começa tocando:** vale primeiro a sua escolha na música, depois a da setlist (botão direito na setlist) e, por fim, **Configurações → Áudio**.
- Com backing, a saída fica "Mixado" (não bit-perfect), porque os dois arquivos são misturados. Remover o vínculo nunca apaga o arquivo. Se você mover o arquivo, use **Backing track... → Relocalizar**: a sincronização é mantida.

### 8. Afinação da guitarra
- Botão direito na música → **Afinação...**: escolha a categoria (6 cordas padrão, 6 cordas drop até Drop G, abertas/alternativas, 7 cordas) e a afinação, ou use **Personalizada** e digite qualquer nome. **Sem afinação** limpa.
- Para o álbum inteiro, clique com o botão direito no álbum (ou use **Afinação do álbum** na página dele). Se as músicas tiverem afinações diferentes, o álbum mostra **Variável**.
- A afinação aparece ao lado do título da música e no player. Use o **filtro de afinação** no topo da biblioteca para ver só as músicas de uma afinação.

**BPM e contagem antes do play**
- Botão direito na música → **BPM...**: digite o andamento ou clique em **Detectar** para o app analisar o áudio e sugerir o valor. Se sair pela metade ou em dobro (comum em músicas muito rápidas ou lentas), corrija com **½** ou **×2**. **Limpar** deixa a música sem BPM.
- Com BPM definido, o app pode tocar **um compasso de cliques** (4 tempos, o primeiro mais agudo) antes da música começar: dá tempo de pegar a palheta e entrar no tempo. Durante os cliques a música e os presets MIDI ficam parados; tudo começa junto no último clique.
- Ligue e desligue rápido pelo interruptor **Clique** no player, ou em **Configurações → Contagem e BPM**, onde você escolhe quando contar: ao dar play do início, quando a próxima música da setlist/fila começa sozinha e ao retomar uma pausa. No diálogo **BPM...** cada música pode **Seguir as Configurações**, **Sempre contar** ou **Nunca contar**.
- O BPM aparece ao lado da duração, na lista e no player (dá para esconder nas Configurações).

### 9. Configurações (⚙)
- As opções ficam em seções: **Aparência**, **Áudio**, **Contagem e BPM** e **Sobre**.
- **Cor de destaque:** escolha a cor na roda de cores. A pré-visualização é imediata e você confirma em Salvar.
- **Tema:** Escuro, Claro ou Seguir o Windows (usa o modo dos aplicativos do Windows e troca junto com ele). A pré-visualização é imediata e você confirma em Salvar.
- **Idioma:** português, inglês, espanhol, francês ou alemão. O padrão, "Automático", segue o idioma do Windows (ou inglês, se o Windows estiver em outro idioma). A troca vale na hora, sem reiniciar.
- **Bit-perfect (modo exclusivo):** envia o áudio à placa sem mixagem nem reamostragem, como o WASAPI Exclusive do foobar2000. Outros programas ficam sem som enquanto o app toca. Se a placa não aceitar o formato, o app volta sozinho ao modo compartilhado.

### 10. Remover ou relocalizar músicas
- Use o botão **✕** da linha, ou o botão direito → **Remover**, para tirar a música da biblioteca. O arquivo no disco **não é apagado**.
- Se você mover um arquivo de lugar, a música aparece como offline. Use **Relocalizar** para apontar o novo caminho, sem perder os mapeamentos.

### 11. Onde ficam meus dados
- Biblioteca, setlists, mapeamentos e configurações ficam em `%LocalAppData%\TANKGManager`.
- Para levar tudo para outro PC, copie essa pasta.

---

## 🛠 Desenvolvimento

**Pré-requisitos:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

| Projeto | Conteúdo |
|---|---|
| `TANKGManager.App` | Interface WPF |
| `TANKGManager.Core` | Modelos, ViewModels e regras de negócio |
| `TANKGManager.Infrastructure` | SQLite, áudio (NAudio), MIDI, metadados (TagLib) |
| `TANKGManager.Tests` | Testes automatizados (xUnit + Moq) |

```powershell
dotnet build
dotnet test
dotnet run --project TANKGManager.App
```

- `Instalar TANK-G.cmd` instala no próprio PC, em `%LocalAppData%\Programs`, e cria atalhos.
- `Gerar-Release.ps1` gera o instalador (`installer\TANK-G-Manager.iss`, precisa do [Inno Setup](https://jrsoftware.org/isdl.php) 6 ou 7) e o coloca como `setup.exe` dentro do `.zip` em `release\`, para anexar ao GitHub Release.

Mais detalhes de arquitetura em [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md).

---

## Créditos

- Ícones dos controles de mídia: [Vecteezy.com](https://www.vecteezy.com) (licença gratuita com atribuição).
- Bibliotecas: [NAudio](https://github.com/naudio/NAudio), [TagLib#](https://github.com/mono/taglib-sharp), [Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/).
