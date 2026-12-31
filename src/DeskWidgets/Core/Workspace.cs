using System.Drawing;

namespace DeskWidgets.Core;

/// <summary>Only application identities and relative window geometry; never document titles or command lines.</summary>
public sealed class WorkspaceProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public List<WorkspaceWindowPlacement> Windows { get; set; } = new();
}

public sealed class WorkspaceWindowPlacement
{
    public string Target { get; set; } = "";
    public string AppName { get; set; } = "";
    public string WindowClass { get; set; } = "";
    public int Slot { get; set; }
    public string Monitor { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
}

internal sealed record WorkspaceDisplay(string Name, Rectangle Bounds, Rectangle WorkArea, bool Primary);
internal sealed record WorkspaceCandidate(IntPtr Handle, int ProcessId, string Target, string AppName,
    string WindowClass, int Slot, string Caption, string Monitor, Rectangle NormalBounds, bool Maximized);
internal sealed record WorkspaceRestoreResult(int Placed, int Missing, int Failed, int Launched, int Fallback, bool Cancelled)
{
    public string Summary => (Cancelled ? L.T("Çalışma alanı geri yüklemesi iptal edildi. ") : "") +
        L.F($"{Placed} pencere yerleştirildi · {Launched} uygulama açıldı · {Missing} pencere bulunamadı · {Failed} işlem başarısız · {Fallback} pencere ana ekrana alındı.");
}

internal interface IWorkspaceDesktop
{
    IReadOnlyList<WorkspaceCandidate> ReadWindows();
    IReadOnlyList<WorkspaceDisplay> ReadDisplays();
    void Launch(string target);
    bool Place(WorkspaceCandidate window, WorkspaceDisplay display, Rectangle bounds, bool maximized);
}
