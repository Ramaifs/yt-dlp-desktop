using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace YtDlpDesktop;

public sealed class MainWindow : Window
{
    private readonly TabItem helpTab = new() { Header = "Помощь" };
    private HelpPage helpPage = null!;
    private FrameworkElement? cookieSection;
    private readonly Settings settings;
    private readonly DownloadQueue queue;
    private readonly TextBox url = new();
    private readonly TextBox working = new();
    private readonly TextBox videoDirectory = new();
    private readonly TextBox audioDirectory = new();
    private readonly ComboBox downloadMode = new() { ItemsSource = new[] { "Видео со звуком", "Только видео без звука", "Только аудио", "Видео и аудио отдельно" }, SelectedIndex = 0 };
    private readonly ComboBox preset = new();
    private readonly ComboBox outputFormat = new() { ItemsSource = Conversion.VideoFormats, SelectedIndex = 0 };
    private readonly ComboBox separateAudioFormat = new() { ItemsSource = Conversion.AudioFormats, SelectedIndex = 0, Visibility = Visibility.Collapsed, ToolTip = "Формат отдельного аудиофайла" };
    private readonly ComboBox encoder = new() { ItemsSource = Conversion.EncoderChoices(""), SelectedIndex = 0 };
    private readonly CheckBox metadata = new() { Content = "Добавлять метаданные источника", IsChecked = true };
    private readonly CheckBox cover = new() { Content = "Добавлять обложку (MP3, M4A, FLAC)", IsChecked = false };
    private readonly ComboBox videoFormat = new() { MinWidth = 200 };
    private readonly ComboBox audioFormat = new() { MinWidth = 200 };
    private readonly TextBox section = new() { Text = "00:00:15-00:00:25" };
    private readonly TextBlock previewStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox title = new() { FontSize = 20, TextWrapping = TextWrapping.Wrap, IsReadOnly = true, BorderThickness = new Thickness(0) };
    private readonly TextBox description = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock sourceSize = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBlock outputSize = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) };
    private readonly CheckBox advanced = new() { Content = "Дополнительные настройки" };
    private readonly TextBox pageSize = new() { Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly List<UIElement> advancedControls = new();
    private readonly Button previousTrack = new() { Content = "Назад по плейлисту" };
    private readonly Button nextTrack = new() { Content = "Далее по плейлисту" };
    private readonly TextBlock currentTrack = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 400 };
    private readonly WrapPanel playlistNavigation = new();
    private readonly Image thumbnail = new() { Height = 150, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
    private Button choosePlaylist = null!;
    private readonly TextBlock playlistSummary = new() { Margin = new Thickness(0, 0, 0, 12) };
    private StackPanel previewDetails = null!;
    private readonly TextBlock fragmentLabel = new() { Text = "Границы фрагмента", Margin = new Thickness(0, 4, 0, 8) };
    private readonly TabControl tabs = new() { Tag = "Готово к загрузке" };
    private readonly ObservableCollection<PlaylistEntry> entries = new();
    private readonly TextBox editor = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBox commandName = new();
    private readonly ComboBox saved = new();
    private readonly ComboBox browser = new() { ItemsSource = new[] { "Без cookies", "firefox", "chrome", "edge", "brave", "chromium", "vivaldi", "opera", "safari", "whale" }, SelectedIndex = 0 };
    private readonly ComboBox profiles = new();
    private readonly TextBox profile = new();
    private readonly TextBlock cookieLabel = new();
    private readonly DataGrid jobs = new() { AutoGenerateColumns = false, CanUserAddRows = false, IsReadOnly = true, Height = 240 };
    private readonly TextBox log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 230 };
    private readonly TextBlock toolStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly List<Control> updateLocks = new();
    private CancellationTokenSource? previewCancellation;
    private readonly CancellationTokenSource lifetime = new();
    private string cookieFile = "";
    private bool playlistMode;
    private int nextPage = 1;
    private bool hasMorePlaylist;
    private bool updating;
    private int previewOperations;
    private bool previewBusy => previewOperations > 0;
    private bool closing;
    private bool changingFormats;
    private int SelectedPreset => (preset.SelectedItem as PresetChoice)?.Code ?? 0;
    private List<FormatChoice> availableFormats = new();
    private double? mediaDuration;
    private string playlistLink = "";
    private string playlistTitle = "";
    private int focusedIndex;
    private int playlistTotal;
    private readonly Dictionary<int, (string Video, string Audio, bool HasAudio)> trackFormats = new();

    public MainWindow()
    {
        Title = "yt-dlp Desktop 1.5.0";
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/yt-dlp-desktop;component/Theme.xaml", UriKind.Relative) });
        Width = 1120; Height = 860; MinWidth = 940; MinHeight = 650;
        FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
        Background = new SolidColorBrush(Color.FromRgb(246, 248, 247));
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/yt-dlp-desktop;component/Assets/App.ico"));
        try { settings = Settings.Load(); }
        catch (Exception error) { settings = new(); MessageBox.Show("Настройки не загружены. " + error.Message); }
        preset.ItemsSource = Presets.Choices(settings.AdvancedSettings).ToArray(); preset.SelectedIndex = 0;
        advanced.IsChecked = settings.AdvancedSettings;
        RefreshTheme();
        SetResourceReference(BackgroundProperty, "Canvas");
        SetResourceReference(ForegroundProperty, "Ink");
        queue = new(Dispatcher);
        ToolUpdater.Recover(Path.Combine(AppContext.BaseDirectory, "tools"));
        working.Text = settings.WorkingDirectory;
        videoDirectory.Text = settings.VideoPath; audioDirectory.Text = settings.AudioPath;
        Content = tabs;
        var download = Page(tabs, "Загрузка");
        var linkCard = Card(download, "Скачать видео или аудио");
        url.Tag = "Ссылка на видео или плейлист";
        url.FontSize = 16;
        linkCard.Children.Add(url);
        Label(linkCard, "YouTube, TikTok, YouTube Music и другие сайты, поддерживаемые yt-dlp.");
        var instructionLinks = Row(linkCard);
        HelpLink(instructionLinks, "Как скачивать", "download");
        HelpLink(instructionLinks, "TikTok", "tiktok");
        HelpLink(instructionLinks, "Запрашиваются cookies", "cookies");
        HelpLink(instructionLinks, "Spotify", "spotify");
        var actions = Row(linkCard);
        Primary(Button(actions, "Получить информацию", () => Preview(false)));
        Button(actions, "Вставить ссылку", () => { if (Clipboard.ContainsText()) url.Text = Clipboard.GetText().Trim(); return Task.CompletedTask; });
        Button(actions, "Открыть в браузере", () => { Open(ValidatedUrl()); return Task.CompletedTask; });
        previewStatus.Margin = new Thickness(0, 12, 0, 0);
        previewStatus.SetResourceReference(TextBlock.ForegroundProperty, "Muted"); linkCard.Children.Add(previewStatus);
        previewDetails = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0) };
        title.FontWeight = FontWeights.SemiBold; title.Margin = new Thickness(0, 0, 0, 12);
        previewDetails.Children.Add(title); previewDetails.Children.Add(thumbnail); previewDetails.Children.Add(sourceSize);
        previewDetails.Children.Add(new Expander { Header = "Описание видео — можно выделить и скопировать", Content = description, IsExpanded = true });
        linkCard.Children.Add(previewDetails);
        var options = Card(download, "Параметры загрузки");
        Label(options, "Формат"); options.Children.Add(preset);
        Help(options, "О форматах", "В разделе «Формат» выбираем исходное видео, аудио или фрагмент.\nКонтейнер задаём в разделе «Формат итогового файла».\nКачество источника выбираем в разделах «Видеопоток» и «Аудиопоток».\nДля просмотра ID и кодеков включаем «Дополнительные настройки».");
        options.Children.Add(advanced);
        Label(options, "Что сохранить"); options.Children.Add(downloadMode);
        Help(options, "Видео и аудио отдельно", "В разделе «Что сохранить» выбираем нужный режим.\nРежим «Только видео без звука» удаляет аудиодорожку.\nРежим «Видео и аудио отдельно» создаёт два задания.\nФормат отдельного аудио выбираем во втором списке под форматом видео.\nПапки назначаем в разделе «Папки загрузки».");
        var videoLabel = Label(options, "Видеопоток"); options.Children.Add(videoFormat);
        Help(options, "Как выбрать видеопоток", "Дожидаемся предпросмотра.\nВ разделе «Видеопоток» выбираем качество источника.\nДля автоматического выбора оставляем первый пункт.\nВ режиме «Только аудио» список видеопотоков зачёркнут и недоступен.");
        var audioLabel = Label(options, "Аудиопоток"); options.Children.Add(audioFormat);
        Help(options, "Как выбрать аудиопоток", "В разделе «Аудиопоток» выбираем исходную звуковую дорожку.\nДля автоматического выбора оставляем первый пункт.\nВ режиме «Только видео без звука» список аудиопотоков зачёркнут и недоступен.");
        HelpLink(options, "Подробнее о выборе исходных потоков", "streams");
        Label(options, "Формат итогового файла"); options.Children.Add(outputFormat);
        options.Children.Add(separateAudioFormat);
        Label(options, "Кодировщик видео"); options.Children.Add(encoder);
        options.Children.Add(metadata); options.Children.Add(cover);
        Help(options, "Преобразование и кодирование", "Выбираем контейнер в разделе «Формат итогового файла».\nДля видео выбираем кодировщик.\nH.264 подходит для совместимости.\nH.265 и AV1 позволяют уменьшить размер.\nVP9 доступен для WebM.\nNVENC использует NVIDIA, QSV использует Intel, AMF использует AMD.\nАппаратные варианты требуют совместимой видеокарты и драйвера.\nДля сохранения без преобразования выбираем «Исходный» и «Автоматически».\nВключаем «Добавлять метаданные источника» для переноса доступных названия, автора и описания.\nИсходное качество не повышается при преобразовании.");
        HelpLink(options, "Подробнее о форматах, кодировщиках и метаданных", "formats");
        outputFormat.SelectionChanged += (_, _) => { encoder.ItemsSource = Conversion.EncoderChoices(OutputExtension); encoder.SelectedIndex = 0; UpdateEstimate(); };
        encoder.SelectionChanged += (_, _) => UpdateEstimate();
        ResetFormats();
        options.Children.Add(outputSize);
        section.Tag = "00:00:15-00:00:25";
        options.Children.Add(fragmentLabel); options.Children.Add(section);
        void ShowFragment() { fragmentLabel.Visibility = section.Visibility = SelectedPreset is 5 or 8 ? Visibility.Visible : Visibility.Collapsed; }
        preset.SelectionChanged += (_, _) => {
            if (changingFormats) return;
            ShowFragment();
            downloadMode.SelectedIndex = SelectedPreset is 2 or 3 or 4 or 8 ? 2 : 0;
            outputFormat.IsEnabled = SelectedPreset != 8;
            if (SelectedPreset == 8) outputFormat.SelectedItem = "mp3";
            RefreshStreams();
        };
        videoFormat.SelectionChanged += (_, _) => { if (!changingFormats) UpdateEstimate(); };
        audioFormat.SelectionChanged += (_, _) => { if (!changingFormats) UpdateEstimate(); };
        section.TextChanged += (_, _) => UpdateEstimate();
        downloadMode.SelectionChanged += (_, _) => {
            var requested = downloadMode.SelectedIndex;
            if (requested == 3 && SelectedPreset == 8) { SelectPreset(1); downloadMode.SelectedIndex = requested; }
            if (requested is 0 or 1 && SelectedPreset is 2 or 3 or 4 or 8) { SelectPreset(1); downloadMode.SelectedIndex = requested; }
            videoFormat.IsEnabled = downloadMode.SelectedIndex != 2;
            audioFormat.IsEnabled = downloadMode.SelectedIndex != 1;
            SetStreamTemplate(videoFormat, !videoFormat.IsEnabled);
            SetStreamTemplate(audioFormat, !audioFormat.IsEnabled);
            var previous = OutputExtension;
            outputFormat.ItemsSource = downloadMode.SelectedIndex == 2 ? Conversion.AudioFormats : Conversion.VideoFormats;
            outputFormat.SelectedItem = ((string[])outputFormat.ItemsSource).Contains(previous) ? previous : "Исходный";
            if (SelectedPreset == 8) outputFormat.SelectedItem = "mp3";
            encoder.IsEnabled = downloadMode.SelectedIndex != 2;
            separateAudioFormat.Visibility = downloadMode.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
            UpdateEstimate();
        };
        ShowFragment();
        choosePlaylist = Button(download, "Выбрать с плейлиста", async () => {
            new PlaylistWindow(this, entries, hasMorePlaylist, LoadPlaylistPage, settings.PlaylistPageSize).ShowDialog();
            UpdatePlaylistSummary();
            if (entries.Any(item => item.Selected) && !entries.Any(item => item.Index == focusedIndex && item.Selected))
                await FocusTrack(entries.First(item => item.Selected));
        });
        choosePlaylist.Visibility = Visibility.Collapsed;
        playlistSummary.Visibility = Visibility.Collapsed; download.Children.Add(playlistSummary);
        var destination = Card(download, "Папки загрузки");
        Label(destination, "Сохранить видео в"); destination.Children.Add(videoDirectory);
        Button(destination, "Выбрать папку для видео", () => { ChooseFolder(videoDirectory); return Task.CompletedTask; });
        Label(destination, "Сохранить аудио в"); destination.Children.Add(audioDirectory);
        Button(destination, "Выбрать папку для аудио", () => { ChooseFolder(audioDirectory); return Task.CompletedTask; });
        var footer = new StackPanel(); download.Children.Add(footer);
        playlistNavigation.Children.Add(previousTrack); playlistNavigation.Children.Add(currentTrack); playlistNavigation.Children.Add(nextTrack);
        footer.Children.Add(playlistNavigation); playlistNavigation.Visibility = Visibility.Collapsed;
        previousTrack.Click += async (_, _) => await NavigateTrack(-1);
        nextTrack.Click += async (_, _) => await NavigateTrack(1);
        var start = Row(footer);
        var enqueue = Button(start, "Добавить в очередь", () => { Enqueue(false); tabs.SelectedIndex = 1; return Task.CompletedTask; }); Primary(enqueue); updateLocks.Add(enqueue);
        advancedControls.Add(Button(start, "Команда в редактор", () => { editor.Text = CommandLine.Display(FormArguments("URL")); tabs.SelectedIndex = 2; return Task.CompletedTask; }));
        advancedControls.Add(Button(start, "Копировать команду", () => { Clipboard.SetText(CommandLine.Display(FormArguments(ValidatedUrl()))); return Task.CompletedTask; }));
        PinActions(download, footer);
        advanced.Checked += (_, _) => ApplyAdvanced(); advanced.Unchecked += (_, _) => ApplyAdvanced();
        ApplyAdvanced(save: false);
        var commands = Card(Page(tabs, "Команды"), "Свои команды");
        HelpLink(commands, "Подробная инструкция по своим командам", "commands");
        Label(commands, "Рабочая папка команды"); commands.Children.Add(working);
        Button(commands, "Выбрать рабочую папку", () => { ChooseFolder(working); return Task.CompletedTask; });
        Label(commands, "Аргументы или полная команда yt-dlp. Маркер URL заменяется текущей ссылкой. Кавычки обрабатываются по правилам Windows.");
        commands.Children.Add(editor); Label(commands, "Имя сохранённой команды"); commands.Children.Add(commandName);
        var commandActions = Row(commands);
        Button(commandActions, "Сохранить под именем", () => {
            if (string.IsNullOrWhiteSpace(commandName.Text)) throw new ArgumentException("Укажите имя команды.");
            settings.Commands.RemoveAll(c => c.Name == commandName.Text);
            settings.Commands.Add(new(commandName.Text, editor.Text, DirectoryPath())); settings.Save(); RefreshCommands(); return Task.CompletedTask;
        });
        updateLocks.Add(Button(commandActions, "В очередь", () => { Enqueue(true); return Task.CompletedTask; }));
        commands.Children.Add(saved); RefreshCommands();
        saved.SelectionChanged += (_, _) => { if (saved.SelectedItem is SavedCommand command) { editor.Text = command.Command; commandName.Text = command.Name; working.Text = command.WorkingDirectory; } };
        var settingsPage = Page(tabs, "Настройки");
        var playlistSettings = Card(settingsPage, "Плейлист");
        Label(playlistSettings, "Количество треков для кнопки «Ещё n треков» (от 1 до 1000)");
        pageSize.Text = settings.PlaylistPageSize.ToString(); playlistSettings.Children.Add(pageSize);
        Button(playlistSettings, "Сохранить количество треков", () => {
            if (!int.TryParse(pageSize.Text, out var count) || count is < 1 or > 1000) throw new ArgumentException("Введите число треков от 1 до 1000.");
            settings.PlaylistPageSize = count; settings.Save(); return Task.CompletedTask;
        });
        var cookies = Card(settingsPage, "Cookies и доступ к видео");
        cookieSection = cookies;
        var cookieLinks = Row(cookies);
        HelpLink(cookieLinks, "Когда нужны cookies", "cookies");
        HelpLink(cookieLinks, "Профиль браузера", "cookies-profile");
        HelpLink(cookieLinks, "Экспорт cookies.txt", "cookies-file");
        Label(cookies, "После выбора источника возвращаемся в «Загрузка» и нажимаем «Получить информацию».\nДля задания с ошибкой используем «Повторить с текущими cookies» в разделе «Очередь».");
        Label(cookies, "Браузер"); cookies.Children.Add(browser);
        Label(cookies, "Найденный профиль"); cookies.Children.Add(profiles);
        Label(cookies, "Папка профиля"); cookies.Children.Add(profile);
        Label(cookies, "Папка профиля может быть указана вручную. Пустое поле использует профиль браузера по умолчанию.");
        Button(cookies, "Выбрать папку профиля", () => { var dialog = new OpenFolderDialog(); if (dialog.ShowDialog() == true) profile.Text = dialog.FolderName; cookieFile = ""; cookieLabel.Text = ""; return Task.CompletedTask; });
        Button(cookies, "Найти профили", () => { profiles.ItemsSource = Cookies.Discover().ToArray(); return Task.CompletedTask; });
        profiles.SelectionChanged += (_, _) => { if (profiles.SelectedItem is BrowserProfile found) { browser.SelectedItem = found.Browser; profile.Text = found.Path; cookieFile = ""; cookieLabel.Text = ""; } };
        browser.SelectionChanged += (_, _) => { cookieFile = ""; cookieLabel.Text = ""; };
        Button(cookies, "Выбрать cookies.txt", () => {
            var dialog = new OpenFileDialog { Filter = "Cookies (*.txt)|*.txt|Все файлы|*.*" };
            if (dialog.ShowDialog() == true) { Cookies.Normalize(File.ReadAllText(dialog.FileName)); cookieFile = dialog.FileName; cookieLabel.Text = dialog.FileName; }
            return Task.CompletedTask;
        });
        Button(cookies, "Использовать выбранный профиль", () => {
            if (browser.SelectedIndex <= 0) throw new ArgumentException("Сначала выбираем браузер и его профиль в полях выше.");
            cookieFile = "";
            cookieLabel.Text = "Источник cookies: профиль " + browser.SelectedItem + (profile.Text.Length > 0 ? " · " + profile.Text : " · по умолчанию");
            return Task.CompletedTask;
        });
        cookies.Children.Add(cookieLabel);
        Label(cookies, "При выборе файла его путь появляется под кнопками.\nДля возврата к профилю нажимаем «Использовать выбранный профиль».");
        var queuePage = Card(Page(tabs, "Очередь"), "Очередь загрузок");
        HelpLink(queuePage, "Как пользоваться очередью и найти готовые файлы", "queue");
        jobs.Columns.Add(new DataGridTextColumn { Header = "Задание", Binding = new Binding(nameof(DownloadJob.Name)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        jobs.Columns.Add(new DataGridTextColumn { Header = "Состояние / прогресс", Binding = new Binding(nameof(DownloadJob.Status)), Width = 320 });
        jobs.ItemsSource = queue.Jobs; queuePage.Children.Add(jobs);
        var jobActions = Row(queuePage);
        Button(jobActions, "Отменить", () => { if (jobs.SelectedItem is DownloadJob job) queue.Cancel(job); return Task.CompletedTask; });
        updateLocks.Add(Button(jobActions, "Повторить с текущими cookies", () => {
            if (jobs.SelectedItem is DownloadJob job && job.Status is "Готово" or "Ошибка" or "Частично готово" or "Отменено")
                queue.Retry(job, CookieSelection());
            return Task.CompletedTask;
        }));
        Button(jobActions, "Открыть результат", () => {
            if (jobs.SelectedItem is DownloadJob job) { var file = job.Files.LastOrDefault(File.Exists); if (file != null) Open(file); else Open(job.WorkingDirectory); }
            return Task.CompletedTask;
        });
        Button(jobActions, "Открыть папки результатов", () => {
            var selected = jobs.SelectedItems.Cast<DownloadJob>().ToArray();
            foreach (var folder in selected.SelectMany(job => job.Files).Where(File.Exists).Select(Path.GetDirectoryName).Distinct())
                if (folder != null) Open(folder);
            return Task.CompletedTask;
        });
        queuePage.Children.Add(log);
        log.IsVisibleChanged += (_, _) => { if (log.IsVisible) ScrollLogToEnd(); };
        jobs.SelectionChanged += (_, _) => RefreshLog(); queue.Changed += RefreshLog;
        var tools = Card(settingsPage, "Оформление и компоненты");
        Label(tools, "Тема оформления");
        var themeSelector = new ComboBox { ItemsSource = new[] { "Как в Windows", "Светлая", "Тёмная" }, SelectedIndex = settings.FollowSystemTheme ? 0 : settings.Theme == "Dark" ? 2 : 1, MaxWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
        themeSelector.SelectionChanged += (_, _) => {
            settings.FollowSystemTheme = themeSelector.SelectedIndex == 0;
            settings.Theme = themeSelector.SelectedIndex == 2 ? "Dark" : "Light";
            RefreshTheme();
            try { settings.Save(); } catch (Exception error) { MessageBox.Show(this, error.Message, "Настройки"); }
        };
        tools.Children.Add(themeSelector);
        // Keep the settings section first, and Cookies immediately below it.
        var toolsCard = (UIElement)tools.Parent; settingsPage.Children.Remove(toolsCard); settingsPage.Children.Insert(0, toolsCard);
        var queueTab = tabs.Items[3]; tabs.Items.RemoveAt(3); tabs.Items.Insert(1, queueTab);
        helpPage = new HelpPage(NavigateFromHelp);
        helpTab.Content = helpPage;
        tabs.Items.Add(helpTab);
        toolStatus.LineHeight = 28; tools.Children.Add(toolStatus);
        foreach (var name in new[] { "yt-dlp", "ffmpeg", "ffprobe", "deno" })
        {
            var toolName = name;
            Button(tools, "Указать " + name + ".exe", async () => {
                if (queue.Busy || previewBusy || updating) throw new InvalidOperationException("Дождитесь завершения очереди и предпросмотра.");
                var dialog = new OpenFileDialog { Filter = "Программы (*.exe)|*.exe" };
                if (dialog.ShowDialog() == true)
                {
                    settings.Tools[toolName] = dialog.FileName;
                    if (toolName is "ffmpeg" or "ffprobe")
                    {
                        var folder = Path.GetDirectoryName(dialog.FileName)!;
                        settings.Tools["ffmpeg"] = Path.Combine(folder, "ffmpeg.exe");
                        settings.Tools["ffprobe"] = Path.Combine(folder, "ffprobe.exe");
                    }
                    settings.Save(); await CheckTools();
                }
            });
        }
        Button(tools, "Проверить версии", CheckTools);
        Button(tools, "Обновить комплектный yt-dlp", UpdateYtDlp);
        HelpLink(tools, "Как настроить компоненты и обновления", "tools");
        Label(tools, "Настройки и команды хранятся в «AppData/settings.json». Оформление адаптировано из imsyy/yt-dlp-gui, лицензия MIT.");
        url.TextChanged += (_, _) => { if (!updating) _ = Preview(false, debounce: true); };
        url.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; await Preview(false); } };
        Loaded += async (_, _) => await CheckTools();
        SourceInitialized += (_, _) => RefreshTheme();
        SystemEvents.UserPreferenceChanged += SystemPreferencesChanged;
        Closed += (_, _) => SystemEvents.UserPreferenceChanged -= SystemPreferencesChanged;
        Closing += async (_, e) => {
            if (closing) return;
            e.Cancel = true;
            closing = true;
            IsEnabled = false;
            lifetime.Cancel(); previewCancellation?.Cancel();
            foreach (var job in queue.Jobs) queue.Cancel(job);
            while (queue.Busy || previewBusy || updating) await Task.Delay(50);
            try { SaveFormSettings(); }
            catch (Exception error) { MessageBox.Show(error.Message); }
            _ = Dispatcher.BeginInvoke(new Action(Close));
        };
    }

    private static StackPanel Page(TabControl tabs, string heading)
    {
        var panel = new StackPanel { Margin = new Thickness(28), MaxWidth = 920, HorizontalAlignment = HorizontalAlignment.Stretch };
        tabs.Items.Add(new TabItem { Header = heading, Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } });
        return panel;
    }
    private static StackPanel Card(Panel parent, string heading)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = heading, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 18) });
        var border = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(22), Margin = new Thickness(0, 0, 0, 18), Child = panel };
        border.SetResourceReference(Border.BackgroundProperty, "Surface"); border.SetResourceReference(Border.BorderBrushProperty, "Line");
        parent.Children.Add(border);
        return panel;
    }
    private void PinActions(Panel page, UIElement actions)
    {
        page.Children.Remove(actions);
        var item = (TabItem)tabs.Items[0];
        var scroll = (UIElement)item.Content;
        item.Content = null;
        var dock = new DockPanel();
        var bar = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(28, 12, 28, 8), Child = actions };
        bar.SetResourceReference(Border.BackgroundProperty, "Surface"); bar.SetResourceReference(Border.BorderBrushProperty, "Line");
        DockPanel.SetDock(bar, Dock.Bottom); dock.Children.Add(bar); dock.Children.Add(scroll); item.Content = dock;
    }
    private static WrapPanel Row(Panel parent) { var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) }; parent.Children.Add(row); return row; }
    private static void Help(Panel parent, string heading, string instructions)
    {
        var content = new TextBlock { Text = instructions, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 4, 14), LineHeight = 22 };
        content.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        parent.Children.Add(new Expander { Header = heading, Content = content, Margin = new Thickness(0, 0, 0, 12) });
    }
    private void ShowHelp(string id)
    {
        helpPage.ShowArticle(id);
        helpTab.IsSelected = true;
    }
    private void NavigateFromHelp(string target)
    {
        tabs.SelectedIndex = target == "app:cookies" ? 3 : 0;
        if (target == "app:cookies" && cookieSection != null)
            _ = Dispatcher.BeginInvoke(new Action(() => {
                UpdateLayout();
                var scroll = (ScrollViewer)((TabItem)tabs.Items[3]).Content;
                var top = cookieSection.TransformToAncestor((FrameworkElement)scroll.Content).Transform(new Point()).Y;
                scroll.ScrollToVerticalOffset(Math.Max(0, top - 20));
            }));
    }
    private void HelpLink(Panel parent, string label, string id)
    {
        var link = Button(parent, label, () => { ShowHelp(id); return Task.CompletedTask; });
        link.Content = new TextBlock { Text = label, TextDecorations = TextDecorations.Underline };
        ((TextBlock)link.Content).SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        link.Tag = "help:" + id;
        link.Padding = new Thickness(0, 4, 0, 4);
        link.Margin = new Thickness(0, 0, 18, 8);
        link.MinHeight = 28;
        link.BorderThickness = new Thickness(0);
        link.Background = Brushes.Transparent;
        link.SetResourceReference(ForegroundProperty, "Accent");
        System.Windows.Automation.AutomationProperties.SetName(link, label);
    }
    private static void ChooseFolder(TextBox target)
    {
        var dialog = new OpenFolderDialog(); if (dialog.ShowDialog() == true) target.Text = dialog.FolderName;
    }
    private void SaveFormSettings()
    {
        settings.WorkingDirectory = working.Text;
        settings.VideoDirectory = videoDirectory.Text; settings.AudioDirectory = audioDirectory.Text; settings.Save();
    }
    private void RefreshTheme()
    {
        if (closing) return;
        var mode = settings.FollowSystemTheme ? "System" : settings.Theme;
        ThemePalette.Apply(Resources, mode); ThemePalette.ApplyTitleBar(this, ThemePalette.IsDark(mode));
        foreach (Window child in OwnedWindows) ThemePalette.ApplyTitleBar(child, ThemePalette.IsDark(mode));
    }
    private void SystemPreferencesChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (settings.FollowSystemTheme && !closing) _ = Dispatcher.BeginInvoke(new Action(RefreshTheme));
    }
    private static TextBlock Label(Panel parent, string text)
    {
        var label = new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Muted"); parent.Children.Add(label);
        return label;
    }
    private void Primary(Button button) => button.Style = (Style)FindResource("PrimaryButton");
    private Button Button(Panel parent, string text, Func<Task> action)
    {
        var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += async (_, _) => { try { await action(); } catch (OperationCanceledException) { } catch (Exception error) { MessageBox.Show(this, error.Message, "yt-dlp Desktop"); } };
        parent.Children.Add(button); return button;
    }
    private static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    private string ValidatedUrl()
    {
        if (!Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var value) || value.Scheme is not ("http" or "https"))
            throw new ArgumentException("Вставьте ссылку HTTP или HTTPS.");
        if (value.Host.Equals("open.spotify.com", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Spotify пока не подключён.\nДля импорта каталога требуется OAuth PKCE.\nОфициальный API не предоставляет скачивание треков.\nОткрываем «Помощь» и инструкцию «Spotify».");
        return value.AbsoluteUri;
    }
    private string DirectoryPath()
    {
        var path = Path.GetFullPath(working.Text);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Выберите существующую рабочую папку.");
        return path;
    }
    private CookieSource CookieSelection() => new(browser.SelectedIndex > 0 ? browser.SelectedItem?.ToString() ?? "" : "", profile.Text.Trim(), cookieFile);
    private void RefreshCommands() { saved.ItemsSource = settings.Commands.ToArray(); saved.DisplayMemberPath = nameof(SavedCommand.Name); }
    private void RefreshLog()
    {
        tabs.Tag = queue.Busy ? "Выполняется загрузка · заданий в очереди " + queue.Jobs.Count(j => j.Status == "Ожидает") : "Готово к загрузке";
        if (jobs.SelectedItem is DownloadJob job)
        {
            var text = string.Join(Environment.NewLine, job.Log);
            if (log.Text != text) { log.Text = text; ScrollLogToEnd(); }
        }
    }
    private void ScrollLogToEnd() => _ = log.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => {
        log.CaretIndex = log.Text.Length; log.ScrollToEnd();
    }));
    private void SelectPreset(int code) => preset.SelectedItem = preset.Items.Cast<PresetChoice>().First(item => item.Code == code);
    private void ApplyAdvanced(bool save = true)
    {
        var code = SelectedPreset;
        settings.AdvancedSettings = advanced.IsChecked == true;
        changingFormats = true;
        try
        {
            preset.ItemsSource = Presets.Choices(settings.AdvancedSettings).ToArray();
            SelectPreset(!settings.AdvancedSettings && code is 6 or 7 ? 1 : code);
        }
        finally { changingFormats = false; }
        foreach (var control in advancedControls) control.Visibility = settings.AdvancedSettings ? Visibility.Visible : Visibility.Collapsed;
        fragmentLabel.Visibility = section.Visibility = SelectedPreset is 5 or 8 ? Visibility.Visible : Visibility.Collapsed;
        RefreshStreams();
        if (save) SaveFormSettings();
    }
    private void ResetFormats()
    {
        availableFormats.Clear(); mediaDuration = null;
        videoFormat.ItemsSource = null; audioFormat.ItemsSource = null;
        RefreshStreams();
    }
    private void SetFormats(JsonElement formats)
    {
        availableFormats = MediaPreview.Formats(formats, mediaDuration);
        RefreshStreams();
    }
    private void RefreshStreams()
    {
        var videoId = (videoFormat.SelectedItem as FormatChoice)?.Id ?? "";
        var audioId = (audioFormat.SelectedItem as FormatChoice)?.Id ?? "";
        var videos = availableFormats.Where(item => item.IsVideo).ToList();
        var audios = availableFormats.Where(item => !item.IsVideo).ToList();
        if (audios.Count == 0) audios = videos.Where(item => item.HasAudio || item.AudioCodec.Length == 0).ToList();
        var autoVideo = MediaPreview.AutomaticVideo(videos, SelectedPreset);
        var autoAudio = MediaPreview.AutomaticAudio(audios, SelectedPreset);
        List<FormatChoice> Choices(List<FormatChoice> source, FormatChoice? automatic, string empty) =>
            new[] { automatic?.Display(settings.AdvancedSettings, automatic: true) ?? new FormatChoice("", empty) }
            .Concat(source.AsEnumerable().Reverse().Select(item => item.Display(settings.AdvancedSettings))).ToList();
        var videoChoices = Choices(videos, autoVideo, "Автоматически · видеопоток пока неизвестен");
        var audioChoices = Choices(audios, autoAudio, "Автоматически · аудиопоток пока неизвестен");
        changingFormats = true;
        try
        {
            videoFormat.ItemsSource = videoChoices; videoFormat.SelectedItem = videoChoices.FirstOrDefault(item => item.Id == videoId) ?? videoChoices[0];
            audioFormat.ItemsSource = audioChoices; audioFormat.SelectedItem = audioChoices.FirstOrDefault(item => item.Id == audioId) ?? audioChoices[0];
        }
        finally { changingFormats = false; }
        UpdateEstimate();
    }
    private void UpdateEstimate()
    {
        var mode = (DownloadMode)Math.Max(0, downloadMode.SelectedIndex);
        if (SelectedPreset is 6 or 7) { outputSize.Text = "Информационная операция — файл не создаётся."; return; }
        if (SelectedPreset is 2 or 3 or 4 or 8 && mode != DownloadMode.Separate) mode = DownloadMode.AudioOnly;
        var size = MediaPreview.CombinedSize(videoFormat.SelectedItem as FormatChoice, audioFormat.SelectedItem as FormatChoice, mode);
        var bytes = size.Bytes;
        var suffix = playlistMode ? " · для текущего трека; общий размер плейлиста неизвестен" : "";
        if (OutputExtension.Length > 0 || (encoder.SelectedIndex > 0))
        {
            outputSize.Text = "Размер результата: неизвестен до преобразования в MP3 (переменный битрейт). Исходные потоки: " + MediaPreview.Size(bytes, true) + suffix;
            return;
        }
        if (SelectedPreset is 5 or 8)
        {
            var times = section.Text.Split('-');
            if (times.Length != 2 || !TimeSpan.TryParse(times[0], out var begin) || !TimeSpan.TryParse(times[1], out var end) || begin < TimeSpan.Zero || end <= begin || mediaDuration is not > 0)
            { outputSize.Text = "Размер фрагмента: неизвестен — проверьте границы и длительность."; return; }
            bytes *= Math.Clamp((Math.Min(end.TotalSeconds, mediaDuration.Value) - begin.TotalSeconds) / mediaDuration.Value, 0, 1);
        }
        outputSize.Text = "Размер результата по параметрам: " + MediaPreview.Size(bytes, true) + suffix;
    }
    private string OutputExtension => outputFormat.SelectedItem is string value && value != "Исходный" ? value : "";
    private static void SetStreamTemplate(ComboBox combo, bool strike)
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding("Label"));
        if (strike) text.SetValue(TextBlock.TextDecorationsProperty, TextDecorations.Strikethrough);
        combo.ItemTemplate = new DataTemplate { VisualTree = text };
    }
    private void RememberTrackFormats()
    {
        if (playlistMode && focusedIndex > 0) trackFormats[focusedIndex] = ((videoFormat.SelectedItem as FormatChoice)?.Id ?? "", (audioFormat.SelectedItem as FormatChoice)?.Id ?? "", (videoFormat.SelectedItem as FormatChoice)?.HasAudio ?? false);
    }
    private IReadOnlyList<MediaCommand> FormCommands(string link)
    {
        MediaOptions Options(string video, string audio, bool hasAudio) => new(Path.GetFullPath(videoDirectory.Text, AppContext.BaseDirectory), Path.GetFullPath(audioDirectory.Text, AppContext.BaseDirectory), video, audio, (DownloadMode)downloadMode.SelectedIndex, hasAudio);
        if (!playlistMode) return Presets.Commands(SelectedPreset, link, section.Text.Trim(), "", Options((videoFormat.SelectedItem as FormatChoice)?.Id ?? "", (audioFormat.SelectedItem as FormatChoice)?.Id ?? "", (videoFormat.SelectedItem as FormatChoice)?.HasAudio ?? false));
        if (!entries.Any(entry => entry.Selected)) throw new ArgumentException("Отметьте позиции плейлиста.");
        RememberTrackFormats();
        return entries.Where(entry => entry.Selected).SelectMany(entry => {
            var stream = trackFormats.GetValueOrDefault(entry.Index, ("", "", false));
            var entryUrl = entry.Url.Length > 0 ? entry.Url : playlistLink;
            var indices = entry.Url.Length > 0 ? "" : entry.Index.ToString();
            return Presets.Commands(SelectedPreset, entryUrl, section.Text.Trim(), indices, Options(stream.Item1, stream.Item2, stream.Item3))
                .Select(command => command with { Label = entry.Title + " · " + command.Label });
        }).ToArray();
    }
    private List<string> FormArguments(string link)
    {
        if (OutputExtension.Length > 0 || encoder.SelectedIndex > 0 || cover.IsChecked == true)
            throw new InvalidOperationException("Для преобразования используем «Добавить в очередь».\nПриложение выполняет загрузку и преобразование отдельными шагами.");
        var commands = FormCommands(link);
        if (commands.Count > 1) throw new InvalidOperationException("Выбрано несколько заданий. Нажмите «Добавить в очередь». Для копирования одной команды выберите один трек и обычный режим видео или аудио.");
        if (commands[0].RemoveAudio) throw new InvalidOperationException("Для сохранения видео без звука нажмите «Добавить в очередь». Аудиодорожка удаляется приложением после загрузки.");
        return commands[0].Arguments;
    }
    private void Enqueue(bool custom)
    {
        if (updating) throw new InvalidOperationException("Идёт обновление yt-dlp.");
        if (!custom)
        {
            var commands = FormCommands(ValidatedUrl());
            var directory = AppContext.BaseDirectory; var cookies = CookieSelection();
            var extension = OutputExtension;
            if (cover.IsChecked == true && downloadMode.SelectedIndex != 2) throw new ArgumentException("Обложку добавляем в режиме «Только аудио».");
            if (cover.IsChecked == true && extension is not ("mp3" or "m4a" or "flac"))
                throw new ArgumentException("Для обложки выбираем MP3, M4A или FLAC.");
            SaveFormSettings();
            foreach (var command in commands)
            {
                var audioOnly = downloadMode.SelectedIndex == 2 || command.Label.EndsWith("Аудио отдельно");
                var targetFormat = downloadMode.SelectedIndex == 3 && audioOnly ? separateAudioFormat.SelectedIndex > 0 ? (string)separateAudioFormat.SelectedItem : "" : extension;
                if (cover.IsChecked == true)
                    command.Arguments.InsertRange(command.Arguments.IndexOf("--"), ["-x", "--audio-format", extension, "--audio-quality", "0", "--embed-thumbnail", "--convert-thumbnails", "jpg"]);
                queue.Add(new DownloadJob { Name = (title.Text.Length > 0 ? title.Text : url.Text) + " · " + command.Label,
                    Executable = settings.Tool("yt-dlp"), Arguments = ToolArguments().Concat(metadata.IsChecked == true ? new[] { "--add-metadata" } : new[] { "--no-embed-metadata" }).Concat(command.Arguments).ToArray(), WorkingDirectory = directory, Cookies = cookies,
                    Conversion = SelectedPreset is 6 or 7 ? null : new Conversion(targetFormat, !audioOnly && encoder.SelectedIndex > 0 ? ((EncoderChoice)encoder.SelectedItem).Id : "", audioOnly, command.RemoveAudio, metadata.IsChecked == true, cover.IsChecked == true), EmbedCover = cover.IsChecked == true,
                    RemoveAudio = false, AllowTikTokIpv4Retry = true, FfmpegExecutable = settings.Tool("ffmpeg") });
            }
            jobs.SelectedIndex = queue.Jobs.Count - 1;
            return;
        }
        var args = CommandLine.Parse(editor.Text);
        if (custom)
        {
            for (var i = 0; i < args.Count; i++) if (args[i] == "URL") args[i] = ValidatedUrl();
            if (args.Count == 0) throw new ArgumentException("Введите команду.");
        }
        SaveFormSettings();
        var source = CookieSelection();
        if (custom)
        {
            for (var i = args.Count - 1; i >= 0; i--)
            {
                var option = args[i].Split('=', 2);
                if (option[0] is not ("--cookies" or "--cookies-from-browser")) continue;
                var value = option.Length == 2 ? option[1] : i + 1 < args.Count ? args[i + 1] : throw new ArgumentException("Укажите значение параметра cookies.");
                if (option[0] == "--cookies") source = new(File: Path.GetFullPath(value, DirectoryPath()));
                else { var parts = value.Split(':', 2); source = new(parts[0], parts.Length == 2 ? parts[1] : ""); }
                args.RemoveAt(i);
                if (option.Length == 1) args.RemoveAt(i);
            }
            // Place instrumentation before user arguments so --simulate retains its meaning.
            args.InsertRange(0, ["--encoding", "utf-8", "--no-simulate", "--newline", "--print", "after_move:GUI_FILE:%(filepath)j"]);
        }
        queue.Add(new DownloadJob { Name = custom ? commandName.Text.Length > 0 ? commandName.Text : "Своя команда" : title.Text.Length > 0 ? title.Text : url.Text,
            Executable = settings.Tool("yt-dlp"), Arguments = ToolArguments().Concat(args).ToArray(), WorkingDirectory = DirectoryPath(), Cookies = source });
        jobs.SelectedIndex = queue.Jobs.Count - 1;
    }
    private List<string> ToolArguments() => ["--ffmpeg-location", settings.Tool("ffmpeg"), "--js-runtimes", "deno:" + settings.Tool("deno")];

    private async Task<JsonElement> ReadMetadata(string link, bool flat, int start, int count, CancellationToken cancellation)
    {
        using var lease = new CookieLease(CookieSelection());
        var args = ToolArguments().Concat(lease.Arguments).Concat(new[] { "--ignore-config", "--encoding", "utf-8", "--dump-single-json", "--skip-download", "--socket-timeout", "20", "--retries", "1", "--extractor-retries", "1" }).ToList();
        if (flat) args.AddRange(["--flat-playlist", "--playlist-items", $"{start}:{start + count - 1}"]);
        else args.Add("--no-playlist");
        args.AddRange(["--", link]);
        var result = await Runner.Run(settings.Tool("yt-dlp"), args, AppContext.BaseDirectory, null, cancellation);
        if (SiteNetwork.RetryTikTokIpv4(args, result))
        {
            previewStatus.Text = "TikTok: повторяем запрос через IPv4 после таймаута DNS…";
            result = await Runner.Run(settings.Tool("yt-dlp"), SiteNetwork.WithIpv4(args), AppContext.BaseDirectory, null, cancellation);
        }
        cancellation.ThrowIfCancellationRequested();
        if (result.ExitCode != 0) throw new InvalidOperationException(Diagnostics.Hint(result.Error) + "\n" + result.Error);
        using var document = JsonDocument.Parse(result.Output);
        return document.RootElement.Clone();
    }
    private async Task Preview(bool more, bool debounce = false)
    {
        if (updating || closing) return;
        previewCancellation?.Cancel();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        previewCancellation = cancellation;
        previewOperations++;
        if (!more)
        {
            entries.Clear(); trackFormats.Clear(); focusedIndex = 0; playlistTotal = 0;
            playlistMode = false; playlistLink = ""; nextPage = 1; hasMorePlaylist = false;
            title.Text = description.Text = sourceSize.Text = ""; previewDetails.Visibility = Visibility.Collapsed;
            thumbnail.Source = null; thumbnail.Visibility = Visibility.Collapsed;
            choosePlaylist.Visibility = playlistSummary.Visibility = playlistNavigation.Visibility = Visibility.Collapsed;
            ResetFormats();
        }
        try
        {
            if (debounce) await Task.Delay(600, cancellation.Token);
            var link = ValidatedUrl();
            previewStatus.Text = "Получение предпросмотра…";
            var count = settings.PlaylistPageSize;
            var root = await ReadMetadata(link, true, nextPage, count, cancellation.Token);
            if (root.TryGetProperty("entries", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                playlistMode = true; playlistLink = link; playlistTitle = Text(root, "title");
                playlistTotal = (int)(MediaPreview.Number(root, "playlist_count") ?? 0);
                choosePlaylist.Visibility = playlistSummary.Visibility = playlistNavigation.Visibility = Visibility.Visible;
                AppendPlaylist(list, count);
                var entry = entries.FirstOrDefault(item => item.Selected);
                if (entry != null)
                {
                    focusedIndex = entry.Index; UpdatePlaylistSummary();
                    await ShowMedia(await ReadMetadata(entry.Url.Length > 0 ? entry.Url : link, false, 1, 1, cancellation.Token), entry.Url.Length > 0 ? entry.Url : link, cancellation.Token);
                }
                else previewStatus.Text = "Нет доступных треков. Выберите другие позиции плейлиста.";
            }
            else await ShowMedia(root, link, cancellation.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { if (previewCancellation == cancellation) previewStatus.Text = error.Message + "\nПресет можно добавить в очередь без предпросмотра. Cookies доступны в настройках."; }
        finally { previewOperations--; if (previewCancellation == cancellation) previewCancellation = null; UpdatePlaylistSummary(); }
    }
    private async Task ShowMedia(JsonElement root, string link, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        title.Text = Text(root, "title"); description.Text = Text(root, "description");
        if (description.Text.Length == 0) description.Text = "Описание отсутствует.";
        mediaDuration = MediaPreview.Number(root, "duration");
        previewDetails.Visibility = Visibility.Visible;
        if (root.TryGetProperty("formats", out var formats) && formats.ValueKind == JsonValueKind.Array) SetFormats(formats);
        else RefreshStreams();
        if (playlistMode && trackFormats.TryGetValue(focusedIndex, out var savedStreams))
        {
            videoFormat.SelectedItem = videoFormat.Items.Cast<FormatChoice>().FirstOrDefault(item => item.Id == savedStreams.Video) ?? videoFormat.Items[0];
            audioFormat.SelectedItem = audioFormat.Items.Cast<FormatChoice>().FirstOrDefault(item => item.Id == savedStreams.Audio) ?? audioFormat.Items[0];
        }
        var bytes = MediaPreview.Number(root, "filesize") ?? MediaPreview.Number(root, "filesize_approx");
        if (bytes is not > 0 && root.TryGetProperty("requested_formats", out var requested) && requested.ValueKind == JsonValueKind.Array)
        {
            var sizes = requested.EnumerateArray().Select(item => MediaPreview.Number(item, "filesize") ?? MediaPreview.Number(item, "filesize_approx")).ToArray();
            if (sizes.Length > 0 && sizes.All(size => size > 0)) bytes = sizes.Sum(size => size ?? 0);
        }
        sourceSize.Text = "Размер исходного файла/потоков: " + MediaPreview.Size(bytes, MediaPreview.Number(root, "filesize") == null);
        previewStatus.Text = mediaDuration is > 0 ? "Длительность " + TimeSpan.FromSeconds(mediaDuration.Value).ToString() : "Предпросмотр готов.";
        if (availableFormats.Count == 0) previewStatus.Text += " Потоки не получены — повторите запрос или проверьте Cookies.";
        UpdateEstimate();
        var addresses = ThumbnailLoader.Candidates(root).Select(address => Uri.TryCreate(new Uri(link), address, out var resolved) ? resolved.AbsoluteUri : address);
        var cover = await ThumbnailLoader.Load(addresses, cancellation);
        cancellation.ThrowIfCancellationRequested();
        thumbnail.Source = cover; thumbnail.Visibility = cover == null ? Visibility.Collapsed : Visibility.Visible;
    }
    private void AppendPlaylist(JsonElement list, int requestedCount)
    {
        var selectNew = entries.Count == 0;
        var existing = entries.Select(entry => entry.Index).ToHashSet();
        var index = nextPage;
        foreach (var item in list.EnumerateArray())
        {
            var position = (int)(MediaPreview.Number(item, "playlist_index") ?? index);
            // Generic extractors may set webpage_url to the parent playlist page.
            var address = Text(item, "url");
            if (!Uri.TryCreate(address, UriKind.Absolute, out var direct) || direct.Scheme is not ("http" or "https")) address = Text(item, "webpage_url");
            if (!Uri.TryCreate(address, UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https"))
            {
                var id = Text(item, "id");
                address = id.Length > 0 && Text(item, "ie_key").StartsWith("Youtube", StringComparison.OrdinalIgnoreCase) ? "https://www.youtube.com/watch?v=" + Uri.EscapeDataString(id) : "";
            }
            if (existing.Add(position)) entries.Add(new PlaylistEntry { Index = position, Url = address, Selected = selectNew && item.ValueKind == JsonValueKind.Object && address.Length > 0, Title = item.ValueKind == JsonValueKind.Object ? Text(item, "title") : "Недоступная позиция" });
            selectNew = false;
            index++;
        }
        nextPage += requestedCount;
        hasMorePlaylist = playlistTotal > 0 ? nextPage <= playlistTotal : list.GetArrayLength() >= requestedCount;
        UpdatePlaylistSummary();
    }
    private void UpdatePlaylistSummary()
    {
        var selected = entries.Where(item => item.Selected).ToList();
        var position = selected.FindIndex(item => item.Index == focusedIndex);
        playlistSummary.Text = $"{playlistTitle} · выбрано {selected.Count} из {entries.Count} загруженных треков" + (playlistTotal > 0 ? $" (всего {playlistTotal})" : "");
        currentTrack.Text = position >= 0 ? $" {position + 1}/{selected.Count} · №{focusedIndex}: {selected[position].Title} " : " Нет выбранных треков ";
        previousTrack.IsEnabled = position > 0 && !previewBusy;
        nextTrack.IsEnabled = position >= 0 && position + 1 < selected.Count && !previewBusy;
        playlistNavigation.Visibility = playlistMode ? Visibility.Visible : Visibility.Collapsed;
    }
    private async Task NavigateTrack(int direction)
    {
        if (previewBusy || closing) return;
        var selected = entries.Where(item => item.Selected).OrderBy(item => item.Index).ToList();
        var target = direction > 0 ? selected.FirstOrDefault(item => item.Index > focusedIndex) : selected.LastOrDefault(item => item.Index < focusedIndex);
        if (target != null) await FocusTrack(target);
    }
    private async Task FocusTrack(PlaylistEntry entry)
    {
        if (updating || closing) return;
        RememberTrackFormats();
        previewCancellation?.Cancel();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        previewCancellation = cancellation; previewOperations++;
        focusedIndex = entry.Index;
        ResetFormats(); title.Text = entry.Title; description.Text = sourceSize.Text = "";
        thumbnail.Source = null; thumbnail.Visibility = Visibility.Collapsed;
        UpdatePlaylistSummary(); previewStatus.Text = "Получение форматов выбранного трека…";
        try
        {
            if (entry.Url.Length == 0) throw new InvalidOperationException("Ссылка на этот трек недоступна.");
            await ShowMedia(await ReadMetadata(entry.Url, false, 1, 1, cancellation.Token), entry.Url, cancellation.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { if (previewCancellation == cancellation) previewStatus.Text = error.Message; }
        finally { previewOperations--; if (previewCancellation == cancellation) previewCancellation = null; UpdatePlaylistSummary(); }
    }
    private async Task<bool> LoadPlaylistPage(CancellationToken cancellation)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.Token);
        var link = playlistLink;
        var count = settings.PlaylistPageSize;
        previewOperations++;
        try
        {
            var root = await ReadMetadata(link, true, nextPage, count, linked.Token);
            if (playlistLink != link || !playlistMode) return false;
            AppendPlaylist(root.GetProperty("entries"), count);
            return hasMorePlaylist;
        }
        finally { previewOperations--; UpdatePlaylistSummary(); }
    }
    private static string Text(JsonElement value, string name) => MediaPreview.Text(value, name);

    private async Task CheckTools()
    {
        var lines = new List<string>();
        foreach (var name in new[] { "yt-dlp", "ffmpeg", "ffprobe", "deno" })
        {
            try
            {
                if (!File.Exists(settings.Tool(name))) { lines.Add(name + " — не установлен"); continue; }
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                var result = await Runner.Run(settings.Tool(name), [name is "ffmpeg" or "ffprobe" ? "-version" : "--version"], AppContext.BaseDirectory, null, timeout.Token);
                lines.Add(name + " — " + (result.ExitCode == 0 ? result.Output.Split('\n')[0] : "не запускается"));
            }
            catch (Exception) { lines.Add(name + " — не запускается. Укажите другой файл или повторите установку компонента."); }
        }
        toolStatus.Text = string.Join("\n", lines);
    }
    private async Task UpdateYtDlp()
    {
        if (queue.Busy || previewBusy || updating) throw new InvalidOperationException("Дождитесь свободной очереди и завершения предпросмотра.");
        if (settings.Tools.ContainsKey("yt-dlp")) throw new InvalidOperationException("Обновление кнопкой доступно для комплектного yt-dlp. Укажите комплектный путь через удаление переопределения в settings.json.");
        updating = true; url.IsEnabled = false;
        foreach (var control in updateLocks) control.IsEnabled = false;
        try
        {
            await ToolUpdater.Update(Path.Combine(AppContext.BaseDirectory, "tools"), lifetime.Token);
            await CheckTools(); toolStatus.Text += "\nОбновление yt-dlp проверено и установлено.";
        }
        finally { updating = false; url.IsEnabled = true; foreach (var control in updateLocks) control.IsEnabled = true; }
    }
}

