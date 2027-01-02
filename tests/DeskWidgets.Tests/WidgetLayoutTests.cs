using System.Windows;
using DeskWidgets.Core;

internal static class WidgetLayoutTests
{
    internal static void Run(Action<string, bool, string> verify)
    {
        void Check(string name, bool ok) => verify("Ekrana göre dizilim: " + name, ok, "");
        // Yaygın dizüstü ve masaüstü ölçüleri (mantıksal birim): 1366×768, %150, %125, tam HD, 2K.
        foreach (var (width, height) in new[] { (1366d, 728d), (1280d, 672d), (1536d, 824d), (1920d, 1040d), (2560d, 1400d) })
        {
            var area = new Rect(0, 32, width, height - 32 - 70);
            // Büyük ekranda sağ altta duran kartlar küçük ekrana taşınmış gibi.
            var boxes = new List<Rect>
            {
                new(0, 40, 324, 260), new(0, 310, 334, 245), new(1600, 50, 324, 214), new(1600, 280, 334, 204), new(1600, 500, 324, 150),
                new(1700, 700, 374, 280),
            };
            var places = WidgetLayout.Arrange(area, boxes);
            var moved = boxes.Select((b, i) => new Rect(places[i], b.Size)).ToList();
            Check($"{width:0}×{height:0} çakışmasız ve ekranın içinde", !WidgetLayout.NeedsArrange(area, moved));
        }
        var screen = new Rect(0, 0, 1536, 760);
        var two = WidgetLayout.Arrange(screen, new[] { new Rect(100, 300, 300, 200), new Rect(900, 100, 300, 200) });
        Check("sol ve sağ taraf korunur", two[0].X == 0 && two[1].X == 1236);
        var robot = new Rect(1290, 500, 230, 260);
        var avoided = WidgetLayout.Arrange(screen, Enumerable.Range(0, 3).Select(i => new Rect(1200, i * 250, 324, 250)).ToList(), new[] { robot });
        Check("robotun üstüne kart konmaz", avoided.All(p => !new Rect(p.X + 12, p.Y + 12, 300, 226).IntersectsWith(robot)));
        Check("üst üste binen kartlar fark edilir",
            WidgetLayout.NeedsArrange(screen, new[] { new Rect(0, 0, 300, 200), new Rect(100, 50, 300, 200) })
            && !WidgetLayout.NeedsArrange(screen, new[] { new Rect(0, 0, 300, 200), new Rect(0, 188, 300, 200) }));
    }
}
