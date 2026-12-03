using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace YtDlpDesktop;

public sealed class PlaylistEntry : INotifyPropertyChanged
{
    private bool selected = true;
    public bool Selected { get => selected; set { if (selected == value) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public int Index { get; init; }
    public string Title { get; init; } = "";
    public string Url { get; init; } = "";
    public event PropertyChangedEventHandler? PropertyChanged;
}

public static class PlaylistSelection
{
    public static string Indices(IEnumerable<PlaylistEntry> entries)
    {
        var indices = entries.Where(entry => entry.Selected).Select(entry => entry.Index).Distinct().Order().ToArray();
        var ranges = new List<string>();
        for (var i = 0; i < indices.Length; i++)
        {
            var start = indices[i]; var end = start;
            while (i + 1 < indices.Length && indices[i + 1] == end + 1) end = indices[++i];
            ranges.Add(start == end ? start.ToString() : $"{start}-{end}");
        }
        return string.Join(',', ranges);
    }
}

public sealed class PlaylistWindow : Window
{
    private readonly ObservableCollection<PlaylistEntry> entries;
    private readonly Func<CancellationToken, Task<bool>> loadNext;
    private readonly CancellationTokenSource cancellation = new();
    private CancellationTokenSource? activeLoad;
    private readonly Button toggle = new();
    private readonly Button next = new();
    private readonly Button all = new() { Content = "Загрузить весь плейлист" };
    private readonly Button cancelLoad = new() { Content = "Остановить загрузку списка" };
    private readonly TextBlock status = new() { Margin = new Thickness(0, 12, 0, 12) };
    private readonly DataGrid grid;
    private bool loading;
    private bool toggling;
    private bool more;

    public PlaylistWindow(Window owner, ObservableCollection<PlaylistEntry> entries, bool hasMore, Func<CancellationToken, Task<bool>> loadNext, int pageSize = 50)
    {
        Owner = owner; Resources = owner.Resources; Title = "Выбор треков плейлиста";
        Width = 820; Height = 650; MinWidth = 620; MinHeight = 420; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = owner.FontFamily; FontSize = owner.FontSize;
        SetResourceReference(BackgroundProperty, "Canvas"); SetResourceReference(ForegroundProperty, "Ink");
        this.entries = entries; this.loadNext = loadNext; more = hasMore;
        next.Content = $"Ещё {pageSize} треков";
        var root = new Grid(); root.SetResourceReference(Panel.BackgroundProperty, "Canvas"); Content = root;
        var dock = new DockPanel { Margin = new Thickness(24) }; root.Children.Add(dock);
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); dock.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "Выберите треки для загрузки", FontSize = 22, FontWeight = FontWeights.SemiBold });
        header.Children.Add(new TextBlock { Text = $"Загрузите весь список или следующие {pageSize} треков. Количество меняется в настройках. Галочки сохраняются при переходе между треками.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 12) });
        var actions = new WrapPanel(); header.Children.Add(actions); actions.Children.Add(toggle); actions.Children.Add(next); actions.Children.Add(all); header.Children.Add(status);
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var previousTrack = new Button { Content = "Назад по плейлисту" };
        var position = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        var nextTrack = new Button { Content = "Далее по плейлисту" };
        footer.Children.Add(previousTrack); footer.Children.Add(position); footer.Children.Add(nextTrack);
        var done = new Button { Content = "Готово", IsDefault = true }; done.Click += (_, _) => Close(); footer.Children.Add(done);
        cancelLoad.Click += (_, _) => activeLoad?.Cancel(); footer.Children.Add(cancelLoad);
        DockPanel.SetDock(footer, Dock.Bottom); dock.Children.Add(footer);
        grid = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, ItemsSource = entries, SelectionMode = DataGridSelectionMode.Extended };
        grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Скачать", ElementStyle = (Style)FindResource(typeof(CheckBox)), EditingElementStyle = (Style)FindResource(typeof(CheckBox)), Binding = new Binding(nameof(PlaylistEntry.Selected)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged } });
        grid.Columns.Add(new DataGridTextColumn { Header = "№", Binding = new Binding(nameof(PlaylistEntry.Index)), IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = "Название", Binding = new Binding(nameof(PlaylistEntry.Title)), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) }); dock.Children.Add(grid);
        void UpdatePosition()
        {
            position.Text = grid.SelectedIndex >= 0 ? $"{grid.SelectedIndex + 1}/{entries.Count}" : $"0/{entries.Count}";
            previousTrack.IsEnabled = grid.SelectedIndex > 0;
            nextTrack.IsEnabled = grid.SelectedIndex + 1 < entries.Count;
        }
        void Move(int step)
        {
            var index = grid.SelectedIndex + step;
            if (index >= 0 && index < entries.Count) { grid.SelectedIndex = index; grid.ScrollIntoView(grid.SelectedItem); }
        }
        previousTrack.Click += (_, _) => Move(-1); nextTrack.Click += (_, _) => Move(1);
        grid.SelectionChanged += (_, _) => UpdatePosition();
        entries.CollectionChanged += UpdatePositionOnChange;
        void UpdatePositionOnChange(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => UpdatePosition();
        Closed += (_, _) => entries.CollectionChanged -= UpdatePositionOnChange;
        if (entries.Count > 0) grid.SelectedIndex = 0;
        UpdatePosition();
        foreach (var entry in entries) entry.PropertyChanged += SelectionChanged;
        entries.CollectionChanged += EntriesChanged;
        toggle.Click += (_, _) => {
            grid.CommitEdit(DataGridEditingUnit.Cell, true); grid.CommitEdit(DataGridEditingUnit.Row, true);
            var select = !entries.All(entry => entry.Selected);
            toggling = true; foreach (var entry in entries) entry.Selected = select; toggling = false; UpdateStatus();
        };
        next.Click += async (_, _) => await Load(false);
        all.Click += async (_, _) => await Load(true);
        SourceInitialized += (_, _) => ThemePalette.ApplyTitleBar(this, ((System.Windows.Media.SolidColorBrush)FindResource("Canvas")).Color.R < 128);
        Closing += (_, _) => { cancellation.Cancel(); grid.CommitEdit(DataGridEditingUnit.Cell, true); grid.CommitEdit(DataGridEditingUnit.Row, true); };
        Closed += (_, _) => { entries.CollectionChanged -= EntriesChanged; foreach (var entry in entries) entry.PropertyChanged -= SelectionChanged; };
        UpdateStatus();
    }

    private void SelectionChanged(object? sender, PropertyChangedEventArgs e) { if (!toggling) UpdateStatus(); }
    private void EntriesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null) foreach (PlaylistEntry entry in e.NewItems) entry.PropertyChanged += SelectionChanged;
        UpdateStatus();
    }
    private void UpdateStatus()
    {
        toggle.Content = entries.Count > 0 && entries.All(entry => entry.Selected) ? "Убрать всё" : "Выбрать всё";
        status.Text = $"Выбрано {entries.Count(entry => entry.Selected)} из {entries.Count} загруженных треков";
        next.IsEnabled = all.IsEnabled = more && !loading && !cancellation.IsCancellationRequested;
        cancelLoad.IsEnabled = loading;
    }
    private async Task Load(bool entire)
    {
        if (loading) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
        activeLoad = operation;
        loading = true; UpdateStatus();
        try
        {
            do { status.Text = $"Загрузка списка… Получено {entries.Count} треков"; more = await loadNext(operation.Token); }
            while (entire && more && !operation.IsCancellationRequested);
            if (entire && !operation.IsCancellationRequested)
                foreach (var entry in entries) entry.Selected = true;
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { MessageBox.Show(this, error.Message, "Плейлист"); }
        finally { loading = false; activeLoad = null; UpdateStatus(); }
    }
}
