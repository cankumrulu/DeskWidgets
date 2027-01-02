using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Docking;
using Drawing = System.Drawing;

namespace DeskWidgets.Core;

internal sealed class OnboardingController
{
    private static readonly (string Id, string Name)[] Tabs =
    {
        ("music", "Müzik"), ("calendar", "Takvim"), ("clipboard", "Pano"), ("shelf", "Raf"),
        ("screens", "Ekran görüntüleri"), ("processes", "Programlar"), ("control", "Denetim merkezi")
    };
    private static readonly string[] AppearanceSections =
    {
        "Vurgu rengi", "Kart zemini", "Üst çubuk ve Dock zemini", "Widget köşeleri",
        "Yazı tipi (widget'lar ve üst çubuk)", "Boyut", "Saydamlık (tüm widget'lar)"
    };

    private readonly WidgetManager _manager;
    private readonly CommandEngine _commands;
    private readonly Action _closed;
    private readonly OnboardingState _state = new();
    private readonly OnboardingTooltip _card;
    private readonly DispatcherTimer _tracking = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _advance = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly TextBlock _status = OnboardingTooltip.Label("", 12);
    private readonly HashSet<string> _seenTabs = new();
    private DockWindow? _peek;
    private TourSpotlight? _spotlight;
    private TrackedTarget? _lastTarget;
    private Window? _practice;
    private OnboardingOverlay? _overlay;
    private string _guideKey = "";
    private OnboardingTarget[] _targets = Array.Empty<OnboardingTarget>();
    private int _spot;
    private long _changedSpot;
    private bool _closing;
    private Drawing.Rectangle _cardBounds;

    private sealed record TrackedTarget(string Key, Rect Bounds, string Monitor);

    public OnboardingController(WidgetManager manager, CommandEngine commands, Action closed)
    {
        _manager = manager;
        _commands = commands;
        _closed = closed;
        _card = new OnboardingTooltip(() => Move(-1), Next, () => Move(1), () => Close());
        _card.PreviewKeyDown += Navigate;
        _card.Closed += (_, _) =>
        {
            LeaveStep();
            _closed();
        };
        _card.SizeChanged += (_, _) => PlaceCard();
        _tracking.Tick += (_, _) => Track();
        _advance.Tick += (_, _) => { _advance.Stop(); Move(1); };
    }

    public void Show()
    {
        ShowStep();
        _card.Show();
        PlaceCard();
        Activate();
    }

    public void Activate()
    {
        _card.Activate();
        FocusCard();
        _card.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(FocusCard));
    }

    // Tıklanan düğme sayfa yenilenince silinir; odak pencereye geri alınmazsa Esc ve oklar çalışmaz.
    private void FocusCard()
    {
        if (!_closing && _card.IsActive) Keyboard.Focus(_card);
    }

    public void Close(bool immediate = false)
    {
        if (immediate)
        {
            _closing = true;
            _card.Close();
            return;
        }
        if (_closing) return;
        _closing = true;
        LeaveStep();
        if (!OnboardingAnimations.Enabled) { _card.Close(); return; }
        var fade = new System.Windows.Media.Animation.DoubleAnimation(0, OnboardingAnimations.Duration(220));
        fade.Completed += (_, _) => _card.Close();
        _card.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    private void Next()
    {
        if (_state.IsLast) Close();
        else Move(1);
    }

    private void Move(int delta)
    {
        if (_closing || !_state.Move(delta)) return;
        ShowStep();
        Activate();
    }

    private void Navigate(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (Keyboard.Modifiers == ModifierKeys.None && e.OriginalSource is not TextBox &&
                 e.Key is Key.Left or Key.Right)
        {
            if (e.Key == Key.Left) Move(-1);
            else Next();
        }
        else return;
        e.Handled = true;
    }

    public bool TryShortcut(OnboardingStage stage)
    {
        if (_closing || _state.Step.Stage != stage) return false;
        if (_practice is null) OpenPractice(stage);
        _practice?.Activate();
        if (_practice is CommandWindow command) command.FocusQuery();
        Pass(L.T("Kısayol çalıştı"));
        return true;
    }

    private void ShowStep()
    {
        bool keepSpotlight = _state.Step.Targets is not null || _state.Step.Stage == OnboardingStage.Widgets;
        LeaveStep(keepSpotlight);
        var step = _state.Step;
        _targets = step.Targets ?? Array.Empty<OnboardingTarget>();
        _spot = 0;
        _changedSpot = Environment.TickCount64;
        _status.Text = "";
        if (_status.Parent is Panel parent) parent.Children.Remove(_status);

        var details = new StackPanel();
        var actions = new List<Button>();
        switch (step.Stage)
        {
            case OnboardingStage.Welcome:
                foreach (var (icon, text) in new[] { ("\uE737", "Üst çubuk ve Dock"), ("\uE9D9", "Masaüstü widget’ları"),
                             ("\uE721", "Klavyeden açılan araçlar") })
                    details.Children.Add(OnboardingTooltip.Feature(icon, text));
                break;
            case OnboardingStage.Bar:
            case OnboardingStage.Dock:
            case OnboardingStage.Start:
            case OnboardingStage.Calendar:
            case OnboardingStage.Programs:
            case OnboardingStage.Files:
            case OnboardingStage.Download:
            case OnboardingStage.Wallpaper:
            case OnboardingStage.Screen:
            case OnboardingStage.Phone:
            case OnboardingStage.Focus:
            case OnboardingStage.Tray:
                if (step.Stage == OnboardingStage.Dock)
                {
                    _peek = OnboardingTargetResolver.Find<DockWindow>();
                    _peek?.Peek(true);
                }
                var shown = _targets.Where(target => OnboardingTargetResolver.Resolve(target.Key) is not null).ToArray();
                if (shown.Length > 1)
                    foreach (var target in shown)
                        actions.Add(OnboardingTooltip.ActionButton(target.Label, () =>
                        {
                            _spot = Array.IndexOf(_targets, target);
                            _changedSpot = Environment.TickCount64;
                            Track();
                        }));
                if (step.Stage == OnboardingStage.Screen)
                {
                    AddShortcut(details, L.T("Ekran görüntüsü"), Shortcuts.Capture);
                    AddShortcut(details, L.T("Yazıyı oku (OCR)"), Shortcuts.Ocr);
                    AddShortcut(details, L.T("Pencereyi sabitle"), Shortcuts.Pin);
                }
                if (step.Stage == OnboardingStage.Phone) AddShortcut(details, L.T("Telefona gönder (QR)"), Shortcuts.Phone);
                if (step.Stage == OnboardingStage.Focus)
                {
                    AddShortcut(details, L.T("Odak modu"), Shortcuts.Focus);
                    AddShortcut(details, L.T("Sinematik masaüstü"), Shortcuts.Cinema);
                    AddShortcut(details, L.T("Pencere: sol yarı"), Shortcuts.Left);
                    AddShortcut(details, L.T("Pencere: sağ yarı"), Shortcuts.Right);
                }
                if (step.Stage == OnboardingStage.Files) AddKeys(details, L.T("Dosya önizleme (Explorer’da)"), "Space");
                break;
            case OnboardingStage.Widgets:
                _targets = new[] { new OnboardingTarget("widget", L.T("Masaüstündeki widget · sağ tıkla")) };
                details.Children.Add(OnboardingDemos.Widget(() => Pass(L.T("Widget’ı taşıdın"))));
                break;
            case OnboardingStage.Island:
                foreach (var (id, name) in Tabs)
                    actions.Add(OnboardingTooltip.ActionButton(name, () =>
                    {
                        if (_practice is not IslandWindow) OpenPractice(step.Stage);
                        if (_practice is IslandWindow island) island.SelectOnboardingTab(id);
                    }));
                break;
            case OnboardingStage.Command:
                foreach (var (label, query) in new[] { ("Hesapla", "250*18%"), ("Ara", "not defteri"),
                    ("Not", "not örnek fikir"), ("Hatırlatıcı", "hatırlat yarın 09:00 toplantı") })
                    actions.Add(OnboardingTooltip.ActionButton(label, () =>
                    {
                        if (_practice is not CommandWindow) OpenPractice(step.Stage);
                        if (_practice is CommandWindow command)
                        {
                            command.SetQuery(query);
                            command.Activate();
                            command.FocusQuery();
                        }
                    }));
                break;
            case OnboardingStage.Clipboard:
            case OnboardingStage.Shelf:
                actions.Add(OnboardingTooltip.ActionButton(L.T("Alıştırmayı aç"), () => TryShortcut(step.Stage)));
                break;
            case OnboardingStage.Appearance:
                foreach (var name in AppearanceSections)
                    actions.Add(OnboardingTooltip.ActionButton(name.Replace(" (tüm widget'lar)", "").Replace(" (widget'lar ve üst çubuk)", ""),
                        () => GuideAppearance(name)));
                break;
            case OnboardingStage.Complete:
                foreach (var id in new[] { Shortcuts.Start, Shortcuts.Panel, Shortcuts.Command, Shortcuts.Clipboard, Shortcuts.Shelf, Shortcuts.Capture })
                    AddShortcut(details, Shortcuts.All.First(s => s.Id == id).Name, id);
                Pass(L.F($"{OnboardingStep.All.Count} adımlık tur tamamlandı"));
                break;
        }
        details.Children.Add(_status);
        _card.Render(_state, details, actions.ToArray());
        if (_targets.Length > 0) _tracking.Start();
        if (step.Stage is OnboardingStage.Island or OnboardingStage.Command or OnboardingStage.Clipboard or OnboardingStage.Shelf or OnboardingStage.Appearance)
            OpenPractice(step.Stage);
        Track();
    }

    /// <summary>Kullanıcının seçtiği tuşları gösterir; kapattığı kısayol listelenmez.</summary>
    private static void AddShortcut(Panel panel, string label, string id)
    {
        if (Shortcuts.Text(id) is { Length: > 0 } keys) AddKeys(panel, label, keys);
    }

    private static void AddKeys(Panel panel, string label, string keys)
    {
        var row = new DockPanel();
        var shortcut = OnboardingTooltip.Keycaps(keys);
        DockPanel.SetDock(shortcut, Dock.Right);
        row.Children.Add(shortcut);
        var text = OnboardingTooltip.Label(label, 12);
        text.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(text);
        panel.Children.Add(row);
    }

    private void OpenPractice(OnboardingStage stage)
    {
        if (_practice is not null) return;
        var before = _state.Index;
        Window? window = stage switch
        {
            OnboardingStage.Command => new CommandWindow(_commands, practice: true),
            OnboardingStage.Appearance => new PanelWindow(_manager, onboarding: true),
            OnboardingStage.Island => IslandWindow.CreateOnboarding("music"),
            OnboardingStage.Clipboard => IslandWindow.CreateOnboarding("clipboard"),
            OnboardingStage.Shelf => IslandWindow.CreateOnboarding("shelf"),
            _ => null,
        };
        if (window is null) return;
        _practice = window;
        window.DpiChanged += PracticeDpiChanged;
        window.PreviewKeyDown += Navigate;
        window.SizeChanged += PracticeResized;
        window.Closed += (_, _) =>
        {
            window.PreviewKeyDown -= Navigate;
            window.SizeChanged -= PracticeResized;
            window.DpiChanged -= PracticeDpiChanged;
            if (_practice != window) return;
            _overlay?.Dispose();
            _overlay = null;
            _practice = null;
            PlaceCard();
        };
        if (window is IslandWindow island && stage == OnboardingStage.Island)
        {
            _guideKey = "music";
            island.OnboardingTabSelected += id =>
            {
                if (_seenTabs.Add(id) && _seenTabs.Count == Tabs.Length) PassAndAdvance("Yedi sekmeyi keşfettin");
                else Pass(L.T("Sekme açıldı"));
                GuideIsland(island, id);
            };
        }
        if (window is CommandWindow command)
        {
            command.SetQuery("250*18%");
            command.PracticeSucceeded += () => PassAndAdvance("Komut önizlendi");
        }
        window.Show();
        FitPractice(window);
        window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (_practice != window || _state.Index != before || _closing) return;
            if (window is IslandWindow host && stage == OnboardingStage.Island)
            {
                _seenTabs.Add("music");
                GuideIsland(host, _guideKey);
            }
            else if (window is PanelWindow)
            {
                GuideAppearance(AppearanceSections[0]);
                _tracking.Start();
            }
            PlaceCard(raise: true);
        }));
    }

    private void PracticeResized(object sender, SizeChangedEventArgs args) => PlaceCard(raise: true);

    private void PracticeDpiChanged(object sender, DpiChangedEventArgs args)
    {
        if (sender is Window window) FitPractice(window);
        PlaceCard(raise: true);
    }

    private static void FitPractice(Window window)
    {
        var screen = OnboardingTargetResolver.ScreenFor(OnboardingTargetResolver.Bounds(window)).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(window);
        window.MaxWidth = Math.Max(1, screen.Width / dpi.DpiScaleX);
        window.MaxHeight = Math.Max(1, screen.Height / dpi.DpiScaleY);
    }

    private void GuideIsland(IslandWindow island, string id)
    {
        _guideKey = id;
        if (island.FindOnboardingTab(id) is not { } target) return;
        // Navigation remains clickable across the actual tab strip.
        _overlay ??= new OnboardingOverlay(island.OnboardingHost, interactive: false);
        _overlay.Guide(target, _state.Step);
        PlaceCard(raise: true);
    }

    private void GuideAppearance(string name)
    {
        if (_practice is not PanelWindow) OpenPractice(OnboardingStage.Appearance);
        if (_practice is not PanelWindow panel || panel.FindAppearanceTarget(name) is not { } target) return;
        _guideKey = name;
        target.BringIntoView();
        _overlay ??= new OnboardingOverlay(panel.OnboardingHost, interactive: false);
        _overlay.Guide(target, _state.Step);
        PlaceCard(raise: true);
    }

    private void Track()
    {
        if (_closing) return;
        if (_state.Step.Stage == OnboardingStage.Appearance && _practice is PanelWindow panel &&
            panel.FindAppearanceTarget(_guideKey) is { } heading)
            _overlay?.Guide(heading, _state.Step);
        if (_targets.Length == 0)
        {
            PlaceCard();
            return;
        }

        var present = _targets.Select(target => (Target: target, Bounds: OnboardingTargetResolver.Resolve(target.Key)))
            .Where(target => target.Bounds is not null).ToArray();
        if (present.Length == 0 && _state.Step.Stage == OnboardingStage.Bar && OnboardingTargetResolver.Resolve("bar") is { } bar)
            present = new[] { (new OnboardingTarget("bar", L.T("DeskWidgets üst çubuğu")), (Rect?)bar) };
        if (present.Length == 0 && _state.Step.Stage == OnboardingStage.Tray && OnboardingTargetResolver.Resolve("bar:menu") is { } menu)
            present = new[] { (new OnboardingTarget("bar:menu", L.T("Görev çubuğu gizli: komutlar bu menüde")), (Rect?)menu) };
        if (present.Length == 0)
        {
            CloseSpotlight();
            if (_status.Text.Length == 0) _status.Text = L.T("Hedef şu anda görünmüyor · İleri ile devam edebilirsin.");
            PlaceCard();
            return;
        }
        if (_status.Text.StartsWith("Hedef", StringComparison.Ordinal)) _status.Text = "";
        int index = Math.Max(0, Array.FindIndex(present, item => item.Target.Key == _targets[_spot].Key));
        if (present.Length > 1 && OnboardingAnimations.Enabled && Environment.TickCount64 - _changedSpot > 2600)
        {
            index = (index + 1) % present.Length;
            _spot = Array.IndexOf(_targets, present[index].Target);
            _changedSpot = Environment.TickCount64;
        }
        var (target, area) = present[index];
        var bounds = area!.Value;
        var monitor = OnboardingTargetResolver.ScreenFor(bounds);
        var point = new TrackedTarget(target.Key, bounds, monitor.DeviceName);
        if (_lastTarget != point)
        {
            bool newTarget = _lastTarget?.Key != point.Key;
            if (_spotlight is null)
            {
                _spotlight = new TourSpotlight(onboarding: true) { ShowActivated = false };
                _spotlight.Show();
                if (OnboardingAnimations.Enabled)
                    _spotlight.BeginAnimation(UIElement.OpacityProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(0, 1, OnboardingAnimations.Duration(230)));
            }
            _spotlight.PointOnMonitor(bounds, monitor.Bounds, target.Label, newTarget);
            _lastTarget = point;
            PlaceCard(raise: true);
        }
    }

    private void PlaceCard(bool raise = false)
    {
        if (!_card.IsVisible || _card.ActualHeight <= 0) return;
        var focus = OnboardingTargetResolver.Bounds(_practice) ?? _lastTarget?.Bounds;
        // Kart, vurgulanan öğenin balonunu da örtmesin.
        if (_practice is null && focus is { } hole && _spotlight?.LabelBounds is { } label) focus = Rect.Union(hole, label);
        var area = OnboardingTargetResolver.ScreenFor(focus).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(_card);
        _card.MaxHeight = Math.Max(1, area.Height / dpi.DpiScaleY);
        _card.Width = Math.Min(420, Math.Max(1, area.Width / dpi.DpiScaleX));
        var size = new Drawing.Size((int)Math.Ceiling(_card.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(_card.ActualHeight * dpi.DpiScaleY));
        var box = OnboardingTargetResolver.CardPosition(area, size,
            focus is { } target ? OnboardingTargetResolver.Pixels(target) : null, (int)(12 * dpi.DpiScaleX));
        if (box == _cardBounds && !raise) return;
        _cardBounds = box;
        OnboardingTargetResolver.Place(_card, box, raise: raise);
    }

    private void Pass(string text)
    {
        _status.Text = "✓ " + text;
        _status.Foreground = OnboardingTooltip.ReadableAccent();
        OnboardingAnimations.Enter(_status, 5);
    }

    private void PassAndAdvance(string text)
    {
        Pass(text);
        _advance.Start();
    }

    private void CloseSpotlight()
    {
        _spotlight?.Close();
        _spotlight = null;
        _lastTarget = null;
    }

    private void LeaveStep(bool keepSpotlight = false)
    {
        _tracking.Stop();
        _advance.Stop();
        if (!keepSpotlight) CloseSpotlight();
        _peek?.Peek(false);
        _peek = null;
        _overlay?.Dispose();
        _overlay = null;
        var practice = _practice;
        _practice = null;
        practice?.Close();
        _seenTabs.Clear();
        _guideKey = "";
        _cardBounds = Drawing.Rectangle.Empty;
    }
}
