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

    internal CommandWindow(CommandEngine engine, bool practice)
    {
        _engine = engine;
        _practice = practice;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        Width = 600;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + area.Height * 0.18;

        _input = new TextBox { Style = (Style)Application.Current.FindResource("CardTextBox"), FontSize = 18, MaxLength = 200 };
        var panel = new StackPanel();
        panel.Children.Add(_input);
        panel.Children.Add(_list);
        Content = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Child = panel };

        _input.TextChanged += (_, _) => Update();
        PreviewKeyDown += OnKey;
        if (!practice) Deactivated += (_, _) => Dismiss();
        Closed += (_, _) =>
        {
            if (_open == this) _open = null;
        };
        Loaded += async (_, _) =>
        {
            Update();
            var files = FileIndex.GetAsync();
            _apps = await AppIndex.GetAsync();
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
        _commands = _engine.Query(_input.Text, _apps);
        _list.Children.Clear();
        for (int i = 0; i < _commands.Count; i++)
        {
            var command = _commands[i];
            var row = new DockPanel();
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
            texts.Children.Add(new TextBlock { Text = command.Detail, FontSize = 11, Opacity = 0.6 });
            row.Children.Add(texts);

            var index = i;
            var item = new Border { Child = row, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 6, 8, 6), Cursor = Cursors.Hand };
            item.MouseEnter += (_, _) => Select(index);
            item.MouseLeftButtonUp += (_, _) => Run(index);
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
    }

    private void Run(int index)
    {
        if (index < 0 || index >= _commands.Count) return;
        var command = _commands[index];

        // Boş kutudaki örnekler: metni kutuya yazıp bekle.
        if (_input.Text.Trim().Length == 0) return;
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
}
