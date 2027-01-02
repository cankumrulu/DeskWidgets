using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.Note;

public partial class NoteWidget : WidgetBase
{
    // Her tuşta diske yazma; yazma durunca kaydet.
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };

    public NoteWidget()
    {
        InitializeComponent();
        _saveTimer.Tick += (_, _) => Flush();
    }

    public override void OnStart()
    {
        NoteBox.Text = GetSetting("text", "");
        Count();
        NoteBox.TextChanged += (_, _) =>
        {
            Count();
            // Metin hemen ayarlara yazılır; kaldırma ya da çıkışta kaybolmaz.
            Config.Settings["text"] = NoteBox.Text;
            _saveTimer.Stop();
            _saveTimer.Start();
        };
    }

    private void Count()
    {
        int words = NoteBox.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        CountText.Text = words == 0 ? "" : L.F($"{words} kelime");
    }

    /// <summary>Notun sonuna yeni satır ekler.</summary>
    public void Append(string line)
    {
        NoteBox.Text = NoteBox.Text.Length == 0 ? line : NoteBox.Text.TrimEnd() + Environment.NewLine + line;
    }

    public override void OnStop()
    {
        if (_saveTimer.IsEnabled) Flush();
    }

    private void Flush()
    {
        _saveTimer.Stop();
        SaveSettings();
    }
}
