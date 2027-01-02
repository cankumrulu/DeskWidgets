using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DeskWidgets.Core;

/// <summary>Kısayollar sekmesi: her eylemin tuşları tıklanıp yeniden tuşlanabilir.</summary>
public sealed partial class PanelWindow
{
    private string? _capturing;
    private string _shortcutNote = "";

    public static void OpenShortcuts(WidgetManager manager)
    {
        Open(manager);
        _open!.SelectTab("Kısayollar");
    }

    private void HookShortcutCapture()
    {
        PreviewKeyDown += (_, e) => Capture(e, down: true);
        // PrtSc yalnızca tuş bırakılınca gelir.
        PreviewKeyUp += (_, e) => Capture(e, down: false);
        Deactivated += (_, _) =>
        {
            if (_capturing is null) return;
            EndCapture();
            Build();
        };
        Closed += (_, _) => EndCapture();
    }

    private void BuildShortcuts()
    {
        _body.Children.Add(Text(L.T("Bir kısayola tıkla, sonra yeni tuşlara birlikte bas. Esc vazgeçer, Backspace ya da Delete kısayolu kapatır. Bastığın tuşlara tepki gelmiyorsa onları başka bir program kullanıyordur."), 12, faded: true));
        if (_shortcutNote.Length > 0) _body.Children.Add(Text(_shortcutNote, 12));

        foreach (var info in Shortcuts.All)
        {
            var id = info.Id;
            if (id == Shortcuts.Left) _body.Children.Add(Heading(L.T("Pencere düzeni")));
            var chord = Button(Shortcuts.Text(id) is { Length: > 0 } text ? text : L.T("Kapalı"), () => { });
            chord.MinWidth = 170;
            chord.Click += (_, _) => StartCapture(id, chord);
            var reset = Button(L.T("Varsayılan"), () => Assign(id, info.Default));
            reset.IsEnabled = Shortcuts.Get(id) != info.Default;
            reset.Opacity = reset.IsEnabled ? 1 : 0.4;
            reset.Margin = new Thickness(8, 0, 0, 0);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            actions.Children.Add(chord);
            actions.Children.Add(reset);

            var row = new DockPanel();
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(Text(info.Name, 14));
            if (Shortcuts.IsBlocked(id)) texts.Children.Add(Text(L.T("Başka bir uygulama kullanıyor; başka tuş seç."), 11, faded: true));
            row.Children.Add(texts);
            _body.Children.Add(Card(row, new Thickness(0, 0, 8, 8)));
        }

        _body.Children.Add(Wrap(Button(L.T("Hepsini varsayılana döndür"), () =>
        {
            Shortcuts.Reset();
            _shortcutNote = "Bütün kısayollar varsayılana döndü.";
            Build();
        })));
    }

    private void StartCapture(string id, Button button)
    {
        if (_capturing is not null) return;
        _capturing = id;
        button.Content = L.T("Tuşlara bas…");
        button.Focus();
        Shortcuts.Suspend(true);
    }

    private void EndCapture()
    {
        if (_capturing is null) return;
        _capturing = null;
        Shortcuts.Suspend(false);
    }

    private void Capture(KeyEventArgs e, bool down)
    {
        if (_capturing is not { } id) return;
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            var other => other,
        };
        e.Handled = true;
        if (down == (key == Key.Snapshot)) return;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.None) return;

        var modifiers = Keyboard.Modifiers;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) modifiers |= ModifierKeys.Windows;

        if (modifiers == ModifierKeys.None && key == Key.Escape)
        {
            EndCapture();
            _shortcutNote = "";
            Build();
        }
        else if (modifiers == ModifierKeys.None && key is Key.Back or Key.Delete) Assign(id, "");
        else if (Shortcuts.Validate(modifiers, key) is { } problem)
        {
            // Kayıt sürer; kullanıcı başka bir birleşim deneyebilir.
            _shortcutNote = problem;
            EndCapture();
            Build();
        }
        else Assign(id, Shortcuts.Format(modifiers, key));
    }

    private void Assign(string id, string chord)
    {
        EndCapture();
        var error = Shortcuts.Set(id, chord);
        var name = Shortcuts.All.First(s => s.Id == id).Name;
        if (error is not null) _shortcutNote = error;
        else if (chord.Length == 0) _shortcutNote = L.F($"“{name}” kısayolu kapatıldı.");
        else
        {
            _shortcutNote = L.F($"“{name}” artık {Shortcuts.Text(id)}.");
            if (Shortcuts.TypedCharacter(chord) is { } typed)
                _shortcutNote += L.F($" Dikkat: bu tuşlar klavyende “{typed}” yazar; kısayol açıkken o karakteri yazamazsın.");
        }
        Build();
    }
}
