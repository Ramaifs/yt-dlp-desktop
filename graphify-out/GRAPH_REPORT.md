# Graph Report - yt-dlp-gui  (2026-12-03)

## Corpus Check
- 44 files · ~85,533 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 4 file(s) not represented in the graph (top: (none) 2, .nsi 1, .ico 1)

## Summary
- 455 nodes · 902 edges · 32 communities (27 shown, 5 thin omitted)
- Extraction: 96% EXTRACTED · 4% INFERRED · 0% AMBIGUOUS · INFERRED: 33 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Community Hubs (Navigation)
- MainWindow.cs
- MainWindow
- DownloadJob
- PlaylistWindow
- FormatChoice
- bundle.py
- ResourceDictionary
- DownloadJob
- YtDlpDesktop.csproj
- Conversion
- GLOSSARY.md
- README.md
- Publish-GitHub.ps1
- yt-dlp Desktop 1.4.1
- 0001-wpf-portable.md
- Settings
- List
- v1.3.1.md
- HelpPage
- CancellationToken
- yt-dlp Desktop 1.5.0
- Приёмка версии 1.2.0
- ACCEPTANCE.md
- yt-dlp Desktop 1.5.0
- RELEASE_TEMPLATE.md
- yt-dlp Desktop 1.4.0
- Cookies: выбор профиля и экспорт файла
- Музыкальные сервисы
- yt-dlp Desktop
- Помощь в приложении

## God Nodes (most connected - your core abstractions)
1. `MainWindow` - 92 edges
2. `DownloadJob` - 26 edges
3. `Settings` - 20 edges
4. `YtDlpDesktop` - 19 edges
5. `ResourceDictionary` - 18 edges
6. `Program` - 18 edges
7. `PlaylistWindow` - 18 edges
8. `FormatChoice` - 15 edges
9. `HelpPage` - 12 edges
10. `yt-dlp Desktop 1.5.0` - 10 edges

## Surprising Connections (you probably didn't know these)
- `MainWindow` --calls--> `PlaylistWindow`  [INFERRED]
  src/MainWindow.cs → src/PlaylistWindow.cs
- `MainWindow` --references--> `HelpPage`  [EXTRACTED]
  src/MainWindow.cs → src/HelpPage.cs
- `App` --inherits--> `Application`  [EXTRACTED]
  src/App.xaml.cs → src/App.xaml
- `main()` --calls--> `component()`  [EXTRACTED]
  compilators/check_installer.py → compilators/build_installer.py

## Import Cycles
- None detected.

## Communities (32 total, 5 thin omitted)

### Community 0 - "MainWindow.cs"
Cohesion: 0.08
Nodes (5): YtDlpDesktop, Application, App, CookieInstructions, CookieSource

### Community 1 - "MainWindow"
Cohesion: 0.07
Nodes (5): MainWindow, OutputExtension, previewBusy, SelectedPreset, Program

### Community 2 - "DownloadJob"
Cohesion: 0.10
Nodes (8): BrowserProfile, CookieLease, Arguments, Cookies, Diagnostics, ProcessResult, Runner, SiteNetwork

### Community 3 - "PlaylistWindow"
Cohesion: 0.13
Nodes (3): CommandLine, PlaylistWindow, ThemePalette

### Community 4 - "FormatChoice"
Cohesion: 0.11
Nodes (10): FormatChoice, Approximate, AudioCodec, Extension, Fps, Height, SizeBytes, Summary (+2 more)

### Community 5 - "bundle.py"
Cohesion: 0.21
Nodes (7): component(), main(), nsis_path(), digest(), fetch(), main(), main()

### Community 6 - "ResourceDictionary"
Cohesion: 0.09
Nodes (26): ActualWidth, BorderBrush, IsDropDownOpen, IsExpanded, Arrow, Decrease, Details, Hint (+18 more)

### Community 7 - "DownloadJob"
Cohesion: 0.07
Nodes (24): DownloadJob, AllowTikTokIpv4Retry, Arguments, Cancellation, Conversion, Cookies, EmbedCover, Executable (+16 more)

### Community 8 - "YtDlpDesktop.csproj"
Cohesion: 0.33
Nodes (4): net10.0-windows, Microsoft.NET.Sdk, net10.0-windows, Microsoft.NET.Sdk

### Community 9 - "Conversion"
Cohesion: 0.31
Nodes (3): Conversion, Required, EncoderChoice

### Community 11 - "README.md"
Cohesion: 0.31
Nodes (3): Third-party notices, TikTok, Проверка 3 декабря 2026 года

### Community 12 - "Publish-GitHub.ps1"
Cohesion: 0.53
Nodes (3): Get-RemoteRelease(), Invoke-Gh(), Publish-PreparedRelease()

### Community 13 - "yt-dlp Desktop 1.4.1"
Cohesion: 0.33
Nodes (5): yt-dlp Desktop 1.4.1, **ДОБАВЛЕНО:**, **ИЗМЕНЕНО:**, **ИСПРАВЛЕНО:**, **УДАЛЕНО:**

### Community 16 - "Settings"
Cohesion: 0.12
Nodes (14): SavedCommand, Settings, AdvancedSettings, AudioDirectory, AudioPath, Commands, FilePath, FollowSystemTheme (+6 more)

### Community 17 - "List"
Cohesion: 0.20
Nodes (9): DownloadMode, AudioOnly, Combined, Separate, VideoOnly, MediaCommand, MediaOptions, PresetChoice (+1 more)

### Community 18 - "v1.3.1.md"
Cohesion: 0.40
Nodes (4): **ДОБАВЛЕНО:**, **ИЗМЕНЕНО:**, **ИСПРАВЛЕНО:**, **УДАЛЕНО:**

### Community 19 - "HelpPage"
Cohesion: 0.23
Nodes (6): HelpArticle, HelpContent, HelpGroup, HelpReference, HelpPage, CurrentArticleId

### Community 21 - "yt-dlp Desktop 1.5.0"
Cohesion: 0.20
Nodes (10): Cookies, TikTok, yt-dlp Desktop 1.5.0, Загрузка, Команды и оформление, Папки, Результаты и журнал, Сборка (+2 more)

### Community 22 - "Приёмка версии 1.2.0"
Cohesion: 0.29
Nodes (7): Версия 1.3.0, Версия 1.3.1, Выполнено, Интерфейс и EXE-установщик, Оставшаяся приёмка, Приёмка версии 1.2.0, Проверки изменений 1.2.0

### Community 23 - "ACCEPTANCE.md"
Cohesion: 0.33
Nodes (4): Проверка версии 1.4.0, Проверка версии 1.4.1, Проверка версии 1.5.0, Архив устаревших материалов

### Community 25 - "yt-dlp Desktop 1.5.0"
Cohesion: 0.33
Nodes (5): yt-dlp Desktop 1.5.0, **ДОБАВЛЕНО:**, **ИЗМЕНЕНО:**, **ИСПРАВЛЕНО:**, **УДАЛЕНО:**

### Community 26 - "RELEASE_TEMPLATE.md"
Cohesion: 0.40
Nodes (4): **ДОБАВЛЕНО:**, **ИЗМЕНЕНО:**, **ИСПРАВЛЕНО:**, **УДАЛЕНО:**

### Community 27 - "yt-dlp Desktop 1.4.0"
Cohesion: 0.33
Nodes (5): yt-dlp Desktop 1.4.0, ДОБАВЛЕНО, ИЗМЕНЕНО, ИСПРАВЛЕНО, УДАЛЕНО

### Community 28 - "Cookies: выбор профиля и экспорт файла"
Cohesion: 0.50
Nodes (4): Cookies: выбор профиля и экспорт файла, Особенности YouTube, Способ 1: профиль браузера, Способ 2: файл cookies.txt нужного сайта

### Community 29 - "Музыкальные сервисы"
Cohesion: 0.50
Nodes (4): Spotify, YouTube Music, Музыкальные сервисы, Яндекс Музыка

### Community 30 - "yt-dlp Desktop"
Cohesion: 0.50
Nodes (4): yt-dlp Desktop, Публикация исходников и релиза владельцем, Скачать, Чем отличается yt-dlp Desktop

### Community 31 - "Помощь в приложении"
Cohesion: 0.67
Nodes (3): Spotify, Архитектура, Помощь в приложении

## Knowledge Gaps
- **62 isolated node(s):** `CurrentArticleId`, `previewBusy`, `SelectedPreset`, `OutputExtension`, `ScrollViewer` (+57 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 170 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **5 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `MainWindow` connect `MainWindow` to `MainWindow.cs`, `DownloadJob`, `PlaylistWindow`, `FormatChoice`, `DownloadJob`, `Conversion`, `Settings`, `List`, `HelpPage`, `CancellationToken`?**
  _High betweenness centrality (0.246) - this node is a cross-community bridge._
- **Are the 9 inferred relationships involving `MainWindow` (e.g. with `App.OnStartup()` and `DownloadQueue.Cancel()`) actually correct?**
  _`MainWindow` has 9 INFERRED edges - model-reasoned connections that need verification._
- **What connects `CurrentArticleId`, `previewBusy`, `SelectedPreset` to the rest of the system?**
  _62 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `MainWindow.cs` be split into smaller, more focused modules?**
  _Cohesion score 0.07729468599033816 - nodes in this community are weakly interconnected._
- **Why does `ResourceDictionary` connect `ResourceDictionary` to `PlaylistWindow`?**
  _High betweenness centrality (0.081) - this node is a cross-community bridge._
- **Should `MainWindow` be split into smaller, more focused modules?**
  _Cohesion score 0.07122736418511066 - nodes in this community are weakly interconnected._
- **Why does `YtDlpDesktop` connect `MainWindow.cs` to `Conversion`, `DownloadJob`, `HelpPage`, `List`?**
  _High betweenness centrality (0.068) - this node is a cross-community bridge._