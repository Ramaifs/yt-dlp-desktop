using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace YtDlpDesktop;

public sealed class HelpPage : UserControl
{
    private readonly Action<string> navigateApp;
    private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    public string? CurrentArticleId { get; private set; }

    public HelpPage(Action<string> navigateApp)
    {
        this.navigateApp = navigateApp;
        Content = scroll;
        ShowOverview();
    }

    public void ShowOverview()
    {
        CurrentArticleId = null;
        var panel = NewPage("Помощь");
        foreach (var group in HelpContent.Groups) AddCard(panel, group.Title, group.Summary, group.Links);
        ResetScroll();
    }

    public void ShowArticle(string id)
    {
        var article = HelpContent.Find(id);
        CurrentArticleId = article.Id;
        var panel = NewPage("Помощь");
        var back = new Button { Content = "Все инструкции", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 18), Tag = "help:overview" };
        back.Click += (_, _) => ShowOverview(); panel.Children.Add(back);
        AddCard(panel, article.Title, article.Body, article.Links);
        ResetScroll();
    }

    private void ResetScroll() => _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(scroll.ScrollToTop));

    private StackPanel NewPage(string title)
    {
        var panel = new StackPanel { Margin = new Thickness(28), MaxWidth = 920, HorizontalAlignment = HorizontalAlignment.Stretch };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 22) });
        scroll.Content = panel;
        return panel;
    }

    private void AddCard(Panel parent, string title, string body, IReadOnlyList<HelpReference> links)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var text = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, LineHeight = 24, Margin = new Thickness(0, 0, 0, 12) };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Muted"); content.Children.Add(text);
        var actions = new WrapPanel(); content.Children.Add(actions);
        foreach (var link in links)
        {
            var button = new Button { Content = link.Label, Tag = "help:" + link.Target, HorizontalAlignment = HorizontalAlignment.Left };
            button.Click += (_, _) => {
                try
                {
                    if (link.Target.StartsWith("app:", StringComparison.Ordinal)) navigateApp(link.Target);
                    else if (Uri.TryCreate(link.Target, UriKind.Absolute, out var address) && address.Scheme is "https" or "http")
                        Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
                    else ShowArticle(link.Target);
                }
                catch (Exception error) { MessageBox.Show(Window.GetWindow(this), error.Message, "yt-dlp Desktop"); }
            };
            actions.Children.Add(button);
        }
        var border = new Border { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Padding = new Thickness(24), Margin = new Thickness(0, 0, 0, 16), Child = content };
        border.SetResourceReference(Border.BackgroundProperty, "Surface"); border.SetResourceReference(Border.BorderBrushProperty, "Line");
        parent.Children.Add(border);
    }
}
