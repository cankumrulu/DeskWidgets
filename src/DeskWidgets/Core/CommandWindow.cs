using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using DeskWidgets.Tools;

namespace DeskWidgets.Core;

/// <summary>Ctrl+Alt+K ile açılan komut kutusu.</summary>
public sealed class CommandWindow : Window
{
    private static CommandWindow? _open;

    private readonly CommandEngine _engine;
    private readonly TextBox _input;
    private readonly StackPanel _list = new() { Margin = new Thickness(0, 8, 0, 0) };
    private IReadOnlyList<Command> _commands = Array.Empty<Command>();
    private IReadOnlyList<InstalledApp> _apps = Array.Empty<InstalledApp>();
    private int _selected;
    private bool _closing;
    private readonly bool _practice;
    internal event Action? PracticeSucceeded;

    /// <summary>Kapalıysa açar, açıksa kapatır.</summary>
    public static void Toggle(CommandEngine engine)
    {
        if (_open is not null)
        {
            _open.Dismiss();
            return;
        }
        // Seçim, komut kutusu öne gelmeden önceki pencereden okunur.
        var before = GetForegroundWindow();
        engine.Selection = null;
        _open = new CommandWindow(engine);
        _open.ReadSelection(before);
        _open.Show();
        _open.Activate();
        _open._input.Focus();
    }

    /// <summary>Kabuk nesneleri STA ister ve yavaş olabilir: ayrı iş parçacığında okunur.</summary>
    private void ReadSelection(IntPtr window)
    {
        var thread = new Thread(() =>
        {
            var paths = FileSelection.Read(window);
            Dispatcher.BeginInvoke(() =>
            {
                if (_open != this) return;
                _engine.Selection = paths;
                Update();
            });
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    public CommandWindow(CommandEngine engine) : this(engine, false) { }

    internal CommandWindow(CommandEngine engine, bool practice, IReadOnlyList<InstalledApp>? apps = null)
    {
        _engine = engine;
        _practice = practice;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var area = SystemParameters.WorkArea;
        Width = Math.Min(600, Math.Max(240, area.Width - 24));
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + area.Height * 0.18;

        _input = new TextBox { Style = (Style)Application.Current.FindResource("CardTextBox"), FontSize = 18, MaxLength = 200 };
        var panel = new StackPanel();
        panel.Children.Add(_input);
        var header = new DockPanel { Margin = new Thickness(0, 7, 0, 0) };
        var manage = new Button { Content = L.T("Komutlarım"), Style = (Style)Application.Current.FindResource("PanelButton"), IsEnabled = !practice };
        manage.Click += (_, _) => { Dismiss(); _engine.OpenLibrary(); };
        DockPanel.SetDock(manage, Dock.Right); header.Children.Add(manage);
        var hint = new TextBlock { Text = L.T("↑ ↓ seç  ·  Enter aç  ·  Ctrl+D favori"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary"); header.Children.Add(hint);
        panel.Children.Add(header);
        panel.Children.Add(new ScrollViewer { Content = _list,
            MaxHeight = Math.Min(430, Math.Max(80, area.Height - (Top - area.Top) - 155)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Child = panel };

        _input.TextChanged += (_, _) => Update();
        PreviewKeyDown += OnKey;
        if (!practice) Deactivated += (_, _) => Dismiss();
        // Alt+F4 ile kapanırken de odak kaybı gelir; ikinci Close() uygulamayı düşürür.
        Closing += (_, _) => _closing = true;
        Closed += (_, _) =>
        {
            _closing = true;
            _engine.Library.Changed -= Update;
            if (_open == this) _open = null;
        };
        _engine.Library.Changed += Update;
        Loaded += async (_, _) =>
        {
            if (apps is not null) { _apps = apps; Update(); return; }
            Update();
            var files = FileIndex.GetAsync();
            _apps = await AppIndex.GetAsync();
            if (_closing) return;
            Update();
            await files; // Dizin hazır olunca yazılmış arama yenilenir.
            if (!_closing) Update();
        };
    }

    /// <summary>Metni yazılmış gibi ayarlar (deneme ve dış çağrılar için).</summary>
    public void SetQuery(string text) => _input.Text = text;
    internal void FocusQuery() => _input.Focus();

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (!_practice && _selected >= 0 && _selected < _commands.Count) ToggleFavorite(_commands[_selected]);
            e.Handled = true; return;
        }
        switch (e.Key)
        {
            case Key.Escape:
                if (!_practice || !OnboardingService.TryClose()) Dismiss();
                break;
            case Key.Down: Select(_selected + 1); break;
            case Key.Up: Select(_selected - 1); break;
            case Key.Enter: Run(_selected); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Update()
    {
        _commands = _engine.Query(_input.Text, _apps, _input.Text.Trim().Length == 0 ? 24 : 8);
        _list.Children.Clear();
        for (int i = 0; i < _commands.Count; i++)
        {
            var command = _commands[i];
            var row = new DockPanel();
            var favorite = new Button { Content = command.Reference is { } reference && _engine.Library.IsFavorite(reference) ? "★" : "☆",
                Visibility = command.Reference is null ? Visibility.Collapsed : Visibility.Visible,
                IsEnabled = !_practice && command.Reference is not null, ToolTip = command.Reference is null ? L.T("Bu sonuç geçmişe veya favorilere kaydedilmez") : L.T("Favoriyi değiştir · Ctrl+D"),
                Style = (Style)Application.Current.FindResource("PanelButton"), Padding = new Thickness(7, 2, 7, 2), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(favorite, "Favori · " + command.Title);
            favorite.Click += (_, e) => { e.Handled = true; ToggleFavorite(command); };
            DockPanel.SetDock(favorite, Dock.Right); row.Children.Add(favorite);
            var icon = new TextBlock
            {
                Text = command.Icon,
                FontFamily = (FontFamily)Application.Current.FindResource("IconFont"),
                FontSize = 16,
                Width = 30,
                VerticalAlignment = VerticalAlignment.Center,
            };
            icon.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            row.Children.Add(icon);

            var texts = new StackPanel();
            texts.Children.Add(new TextBlock { Text = command.Title, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
            texts.Children.Add(new TextBlock { Text = command.Detail, FontSize = 11, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(texts);

            var index = i;
            var item = new Border { Child = row, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 6, 8, 6), Cursor = Cursors.Hand };
            item.MouseEnter += (_, _) => Select(index);
            item.MouseLeftButtonUp += (_, _) => Run(index);
            if (!_practice && command.Target is { } target)
            {
                var menu = new ContextMenu(); var alias = new MenuItem { Header = L.T("Takma ad / birlikte açma komutu oluştur…") };
                alias.Click += (_, _) => { Dismiss(); _engine.OpenLibrary(new CommandLink(command.Title, target)); };
                menu.Items.Add(alias); item.ContextMenu = menu;
                if (File.Exists(target) || Directory.Exists(target))
                {
                    var phone = new MenuItem { Header = L.T("Telefona gönder (QR)") };
                    phone.Click += (_, _) => { Dismiss(); PhoneShare.ShowFor(target); };
                    menu.Items.Add(phone);
                }
            }
            _list.Children.Add(item);
        }
        Select(0);
    }

    private void Select(int index)
    {
        if (_commands.Count == 0) return;
        _selected = (index + _commands.Count) % _commands.Count;
        for (int i = 0; i < _list.Children.Count; i++)
            ((Border)_list.Children[i]).Background = i == _selected
                ? (Brush)Application.Current.FindResource("SubtleFill")
                : Brushes.Transparent;
        ((Border)_list.Children[_selected]).BringIntoView();
    }

    private void Run(int index)
    {
        if (_closing) return;
        if (index < 0 || index >= _commands.Count) return;
        var command = _commands[index];

        // Boş kutudaki örnekler: metni kutuya yazıp bekle.
        if (command.IsExample) { _input.Text = command.Title; _input.Focus(); return; }
        if (_practice)
        {
            PracticeSucceeded?.Invoke();
            return;
        }

        Dismiss();
        try
        {
            command.Run();
        }
        catch (Exception ex)
        {
            Logger.Error("Komut başarısız", ex);
        }
    }

    private void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    private void ToggleFavorite(Command command)
    {
        if (command.Reference is not { } reference) return;
        try { _engine.Library.ToggleFavorite(reference); }
        catch (InvalidDataException ex) { ToastWindow.Show(L.T("Favoriler"), ex.Message); }
    }
}
