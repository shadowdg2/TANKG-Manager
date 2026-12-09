# TANK-G Manager

🌐 **English** · [Português](README.pt-BR.md)

A Windows app that combines a **local music library** with **MIDI automation** for the **Valeton TANK-G** guitar multi-effects pedal: while a song plays, the app switches the pedal's presets for you, at exactly the right moment.

The interface is available in **English, Portuguese, Spanish, French and German**.

---

## 📸 Screenshots

> The app is available in English, Portuguese, Spanish, French and German. Choose your language in ⚙ Settings.

**Library with albums, timeline and player**
![Main window with albums, preset timeline and player](docs/screenshots/1.png)

**Light theme:** Dark, Light or Follow Windows, in ⚙ Settings
![Main window in the light theme](docs/screenshots/1-light.png)

**Timeline:** each marker switches the TANK-G preset at an exact point of the song
![Timeline editor with preset markers over the waveform](docs/screenshots/2.png)

**Setlist with a custom order:** drag songs to reorder them
![Setlist being reordered by dragging](docs/screenshots/3.png)

**Settings in sections:** accent color, theme and language; audio, count-in and BPM
<img src="docs/screenshots/4.png" alt="Settings window, Appearance section with color wheel, theme and language" width="420">

**Multiple preset maps:** e.g. "Rhythm" and "Lead" for the same song, from the **Maps ▾** menu
![Timeline with the Maps menu open: new, duplicate, rename, create backing map, delete](docs/screenshots/5.png)

**Backing track with automatic alignment:** the offset is found for you, with a confidence score and Undo
![Backing strip after automatic alignment, showing the applied offset and confidence](docs/screenshots/6.png)

**Backing map:** a map that follows the backing's own time (badge "backing time", map marked "· BT")
![Timeline editing a backing map over the backing track's waveform](docs/screenshots/7.png)

**Guitar tuning per song:** pick a category and a tuning, or type a custom one
<img src="docs/screenshots/8.png" alt="Tuning dialog with the 6-string drop category open" width="420">

**Tuning, backing and BPM in the song list**
![Setlist showing BT and tuning badges and the BPM next to each song](docs/screenshots/9.png)

**BPM and count-in:** type the tempo or detect it from the audio; one bar of clicks can play before the song
<img src="docs/screenshots/10.png" alt="BPM dialog with Detect, half and double buttons and the song's count-in option" width="420">

---

## 📥 Installation

1. Download `TANK-G-Manager-v1.0.4-win-x64.zip` from the [Releases](../../releases) page and extract it.
2. Double-click `setup.exe` and click **Next**.
3. On the last screen, keep **Launch TANK-G Manager** and **Create a desktop shortcut** checked (or uncheck them) and click **Finish**.

> You don't need to install .NET or be an administrator: everything is included in the setup.
> To update, run the setup of the new version: your library, setlists and presets are kept. To uninstall, use Windows **Add or remove programs**.
> Windows SmartScreen may show an "unrecognized app" warning because the app is not digitally signed. If so, click **More info → Run anyway**.

**Requirements:** Windows 10 or 11 (64-bit). A TANK-G (or any other MIDI interface) connected over USB is optional: the player works without it.

---

## 📖 User guide

### 1. Import songs
- Click **+ Import Songs** and select one or **several** songs at once (hold Ctrl or Shift to select more than one).
- Supported formats: MP3, FLAC and WAV.
- Files are **not copied**. The app only stores where they are.
- At the end, a summary shows how many songs were imported, which ones were already in the library and which ones failed.

### 2. Browse the library
- Use the sidebar to see **All Songs**, **Albums** (with cover art) and **Artists**.
- On the album grid, the **Zoom** slider in the header changes the cover size: to the left, more albums fit on the screen; to the right, bigger covers (100% is the default size). The choice is saved.
- Click the ▶ button on a row (or right-click → Play) to play a song.

### 3. Setlists
- Create a setlist in the sidebar and add songs with **right-click → Add to Setlist**.
- To change the order, **drag the songs** inside the setlist. A colored line shows where the song will land. Near the top or bottom edge, the list scrolls by itself.
- **Right-click a setlist** to rename or delete it, or to choose whether its songs with a backing track start on the **backing track** or on the **original song**.

### 4. Player
- Use previous, play/pause, stop and next. You can click or drag the progress bar.
- **Volume** uses a logarithmic scale, so small adjustments feel natural, and it is remembered between sessions.
- Below the artist name you can see the current audio output, e.g. "Bit-perfect · 44.1 kHz · 16-bit".
- **Keyboard shortcuts** (like Spotify; they do not apply while typing in a text box):
  - **Space**: play / pause
  - **Ctrl + ↑ / Ctrl + ↓**: volume up / down (5% steps)
  - **Ctrl + → / Ctrl + ←**: next / previous song (inside the timeline, the arrows keep nudging the selected marker)
  - The keyboard's **media keys** (Play/Pause, Next, Previous) also work while the app window is focused.

### 5. MIDI and the TANK-G
- On startup the app **connects automatically** to the last interface you used, or to one whose name contains "TANK" or "Valeton".
- The MIDI bar lets you switch devices and test sending presets (Program Change).

### 6. Sync presets with the music
- **Timeline:** click the waveform to add a **marker** with the preset that should kick in at that moment (a solo, a chorus...). Drag markers or use the fine-tuning buttons to adjust their time.
- **Mark (M):** while a song is playing, click this button to mark the current moment and pick the preset right away.
- **Preset 0ms:** sets the preset for the beginning of the song. It is required for Automatic mode.
- **Sync modes:**
  - **Automatic:** sends the presets to the pedal while the song plays, even when you jump to another part.
  - **Rehearsal:** shows the markers but sends nothing to the pedal.
  - **Disabled:** just plays the music.

**Several preset maps per song.** A song can have more than one preset timeline, for example "Rhythm" and "Solo". On the timeline header, pick the map in **Map:**; that map is the one sent to the pedal, and the choice is saved with the song. The **Maps ▾** button creates, duplicates, renames or deletes maps. **Duplicate** is the quick way to make the "Solo" from the "Rhythm": all presets are copied and you only change the parts that differ.

**Optional: a preset map per setlist.** Most people never need this. If you want, right-click a setlist → **Preset map...** and pick a map name (e.g. "Rhythm"). While playing that setlist, songs that have a map with that name use it; the others use their own chosen map. Choose "The map chosen in each song" to turn it off.

**Backing map (when the backing drifts).** Some backings line up at the start but not at the end (different tempo, a cut or repeated part), so a single offset can't fix them. On the timeline, **Maps ▾ → Create backing map from this one...** copies the current map into the backing's own time, already shifted by the current offset; then just fix the points that moved. While you edit it, the timeline shows the backing's waveform and time (badge "backing time"). Each position of the player's **Original | Backing** switch remembers its own map: with the switch on Backing the backing map plays (it shows with "· BT"); on Original it is hidden and the normal maps play.

### 7. Backing tracks (play without the guitar)
- Link a version of the song **without guitar** (for example, one downloaded from YouTube) with **right-click → Backing track...**. Accepted formats: MP3, M4A, WAV and FLAC. WEBM/OPUS files must be converted to MP3 first.
- Songs with a backing track show a **BT** badge. In the player, the **Original | Backing** switch changes the audio instantly, and your choice is saved for that song.
- Presets and the timeline keep following the **original song's time**, so the markers you already made keep working.
- **Sync:** if the backing track starts at a different moment, use the **Backing** strip in the timeline: ±10 ms / ±100 ms / ±1 s buttons, **Hear both** to check by ear, and the backing **volume** (up to 150%, for backing tracks that are quieter than the original). Everything is saved per song.
- **Align automatically:** in the same **Backing** strip, this button compares the original with the backing (drums and bass, which exist in both) and sets the offset for you, showing the **confidence**. When confidence is low it only suggests the value and asks before applying; **Undo** goes back to the previous offset. If the offset changes during the song, it warns you and suggests the **backing map** (section 6).
- **When nothing lines up the whole song:** many backing tracks downloaded from the internet have small tempo variations compared to the original (they were re-recorded, edited or converted). Then lining up one part puts another out of sync, and no offset fixes it. This comes from the **file**, not the setting.
- **Recommendation: make the backing from your original song.** Free stem-separation tools remove the guitar from the original file itself, and the result stays in sync with the original from start to finish (offset 0). For example, [Ultimate Vocal Remover](https://github.com/Anjok07/ultimatevocalremovergui) (desktop app) or [Demucs](https://github.com/adefossez/demucs) (command line), with a model that separates guitar such as **htdemucs_6s**. Mix the remaining stems (drums, bass, vocals, other) or use the tool's "no guitar" option, save as WAV, FLAC or MP3 and link it as the backing. Separation is not perfect: a little guitar may remain.
- **Which one starts playing:** your choice for the song comes first, then the setlist's choice (right-click the setlist), then **Settings → Audio**.
- With a backing track the output is "Mixed" (not bit-perfect), because both files are mixed together. Removing the link never deletes the file. If you move the file, use **Backing track... → Relocate**: the sync is kept.

### 8. Guitar tuning
- Right-click a song → **Tuning...**: pick a category (6-string standard, 6-string drop down to Drop G, open/alternate, 7-string) and a tuning, or choose **Custom** and type any name. **No tuning** clears it.
- For a whole album, right-click the album (or use **Album tuning** on the album page). If its songs use different tunings, the album shows **Variable**.
- The tuning appears next to the song title and in the player. Use the **tuning filter** at the top of the library to show only the songs in one tuning.

**BPM and count-in before play**
- Right-click a song → **BPM...**: type the tempo or click **Detect** to let the app analyze the audio and suggest a value. If it comes out at half or double (common in very fast or slow songs), fix it with **½** or **×2**. **Clear** removes the song's BPM.
- With a BPM set, the app can play **one bar of clicks** (4 beats, the first one higher) before the song starts: time to grab the pick and lock into the tempo. During the clicks the song and the MIDI presets wait; everything starts together right after the last click.
- Turn it on and off quickly with the **Click** switch in the player, or in **Settings → Count-in and BPM**, where you choose when to count in: when playing from the start, when the next setlist/queue song starts on its own, and when resuming from pause. In the **BPM...** dialog each song can **Follow Settings**, **Always count in** or **Never count in**.
- The BPM is shown next to the duration, in the list and in the player (it can be hidden in Settings).

### 9. Settings (⚙)
- Options are grouped into sections: **Appearance**, **Audio**, **Count-in and BPM** and **About**.
- **Accent color:** pick a color on the color wheel. The preview is instant; confirm with Save.
- **Theme:** Dark, Light or Follow Windows (uses the Windows app mode and switches along with it). The preview is instant; confirm with Save.
- **Language:** English, Portuguese, Spanish, French or German. The default, "Automatic", follows your Windows language (or English if Windows uses another language). The change applies immediately, without restarting.
- **Bit-perfect (exclusive mode):** sends audio to the sound card without mixing or resampling, like foobar2000's WASAPI Exclusive output. Other programs are muted while the app plays. If the sound card doesn't accept the file's format, the app falls back to shared mode automatically.

### 10. Remove or locate songs
- Use the **✕** button on a row, or right-click → **Remove from library**, to remove a song. The file on disk is **not deleted**.
- If you move a file, the song shows up as offline. Use **Locate** to point to its new path without losing its mappings.

### 11. Where is my data?
- Library, setlists, mappings and settings are stored in `%LocalAppData%\TANKGManager`.
- To move everything to another PC, copy that folder.

---

## 🛠 Development

**Prerequisites:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

| Project | Contents |
|---|---|
| `TANKGManager.App` | WPF user interface |
| `TANKGManager.Core` | Models, ViewModels, business rules and translations |
| `TANKGManager.Infrastructure` | SQLite, audio (NAudio), MIDI, metadata (TagLib) |
| `TANKGManager.Tests` | Automated tests (xUnit + Moq) |

```powershell
dotnet build
dotnet test
dotnet run --project TANKGManager.App
```

- `Instalar TANK-G.cmd` installs the app on your own PC (in `%LocalAppData%\Programs`) and creates shortcuts.
- `Gerar-Release.ps1` builds the installer (`installer\TANK-G-Manager.iss`, needs [Inno Setup](https://jrsoftware.org/isdl.php) 6 or 7) and puts it as `setup.exe` inside the `.zip` in `release\`, to attach to a GitHub Release.

**Translations** live in `TANKGManager.Core/Localization/Translations.*.cs`, one file per language. To add a language, copy `Translations.En.cs`, translate the values and register it in `Loc.cs` (`SupportedLanguages` and `Tables`). A test checks that every language has all the keys and placeholders.

Architecture details (in Portuguese) are in [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md).

---

## Credits

- Media control icons: [Vecteezy.com](https://www.vecteezy.com) (free license with attribution).
- Libraries: [NAudio](https://github.com/naudio/NAudio), [TagLib#](https://github.com/mono/taglib-sharp), [Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/).
