using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.Robot;

/// <summary>
/// Yandan-üstten görünen yuvarlak robot süpürge. Yerdeki her şey önce yönüne göre döndürülüp sonra basıklaştırılır,
/// böylece robot olduğu yerde dönebilir. Ön taraf: tampon, yan fırçalar.
/// </summary>
public sealed class VacuumArt : Canvas
{
    public const double Squash = 0.56;
    private const double Radius = 60, Thickness = 17;

    /// <summary>Üst kapağın ve yere değen dairenin merkezi.</summary>
    private static readonly Point Top_ = new(80, 56);
    public static readonly Point Floor = new(80, 56 + Thickness);

    private readonly List<RotateTransform> _turns = new(), _brushes = new();
    private readonly RotateTransform _lidar = new();
    private readonly Canvas _turret = new();
    private double _heading;

    public VacuumArt()
    {
        Width = 160;
        Height = 120;

        Add(Disc(Radius + 8, Radial("#80000000", "#00000000"), squash: Squash), Floor.X, Floor.Y + 5);

        var brushes = Plane(Floor);
        foreach (var side in new[] { -1, 1 }) brushes.Children.Add(Spinner(43, side * 43, side));

        // Gövde: taban elipsi, yan duvar, üst kapak. Daire olduğu için dönünce değişmez.
        Add(Disc(Radius, Solid("#FF0B0C0F"), squash: Squash), Floor.X, Floor.Y);
        Add(new Rectangle { Width = Radius * 2, Height = Thickness, Fill = Sides() }, Top_.X - Radius, Top_.Y);
        Add(Disc(Radius, Linear("#FF444852", "#FF141519"), Solid("#FF666B73"), Squash), Top_.X, Top_.Y);

        var lid = Plane(Top_);
        lid.Children.Add(Centered(Disc(Radius - 9, Dots()), 0, 0));
        // Ön tampon: hangi yöne baktığı buradan belli olur.
        lid.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 30,-48 A 57,57 0 0 1 30,48"), Stroke = Solid("#FFB9C0CC"), StrokeThickness = 5,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        });
        foreach (var y in new[] { -9.0, 9.0 })
            lid.Children.Add(Centered(Disc(5, Solid("#FF08090B"), Solid("#FF9096A0")), 27, y));

        // Lazer kulesi
        _turret.Children.Add(Centered(Disc(25, Solid("#FF08090B"), squash: Squash), 0, 0));
        _turret.Children.Add(Centered(new Rectangle { Width = 40, Height = 11, Fill = Sides() }, 0, -5.5));
        _turret.Children.Add(Centered(Disc(20, Linear("#FF353943", "#FF0B0C0F"), Solid("#FF6A6F77"), Squash), 0, -11));
        var head = new Canvas { RenderTransform = new ScaleTransform(1, Squash) };
        var spin = new Canvas { RenderTransform = _lidar };
        var light = new Ellipse { Width = 7, Height = 7 };
        light.SetResourceReference(Shape.FillProperty, "Accent");
        SetLeft(light, 7);
        SetTop(light, -3.5);
        spin.Children.Add(light);
        head.Children.Add(spin);
        SetTop(head, -11);
        _turret.Children.Add(head);
        Children.Add(_turret);

        Heading = 90;
    }

    /// <summary>Yerdeki yön (derece): 0 sağ, 90 izleyiciye doğru.</summary>
    public double Heading
    {
        get => _heading;
        set
        {
            _heading = value;
            foreach (var turn in _turns) turn.Angle = value;
            // Kule merkezin biraz gerisinde; robotla birlikte döner.
            double radians = value * Math.PI / 180;
            SetLeft(_turret, Top_.X - 14 * Math.Cos(radians));
            SetTop(_turret, Top_.Y - 14 * Math.Sin(radians) * Squash);
        }
    }

    public void SetRunning(bool running)
    {
        foreach (var (brush, index) in _brushes.Select((b, i) => (b, i)))
            brush.BeginAnimation(RotateTransform.AngleProperty, running ? Spin(index == 0 ? 360 : -360, 800) : null);
        _lidar.BeginAnimation(RotateTransform.AngleProperty, running ? Spin(360, 1400) : null);
    }

    private static DoubleAnimation Spin(double to, int milliseconds) =>
        new(0, to, TimeSpan.FromMilliseconds(milliseconds)) { RepeatBehavior = RepeatBehavior.Forever };

    /// <summary>Merkezine göre döndürülen, sonra basıklaştırılan yer düzlemi.</summary>
    private Canvas Plane(Point center)
    {
        var turn = new RotateTransform();
        _turns.Add(turn);
        var canvas = new Canvas { RenderTransform = new TransformGroup { Children = { turn, new ScaleTransform(1, Squash) } } };
        Add(canvas, center.X, center.Y);
        return canvas;
    }

    private Canvas Spinner(double x, double y, int side)
    {
        var bristles = new Canvas();
        for (int arm = 0; arm < 3; arm++)
        {
            var group = new Canvas { RenderTransform = new RotateTransform(arm * 120) };
            group.Children.Add(new Line { X2 = 15, Stroke = Solid("#FF6B717C"), StrokeThickness = 3 });
            foreach (var spread in new[] { -5.0, -2.0, 1.0, 4.0 })
                group.Children.Add(new Line { X1 = 13, X2 = 27, Y2 = spread, Stroke = Solid("#FFB4BAC6"), StrokeThickness = 1.2 });
            bristles.Children.Add(group);
        }
        var spin = new RotateTransform();
        bristles.RenderTransform = spin;
        _brushes.Add(spin);
        SetLeft(bristles, x);
        SetTop(bristles, y);
        return bristles;
    }

    private static Ellipse Disc(double radius, Brush fill, Brush? stroke = null, double squash = 1) => new()
    {
        Width = radius * 2, Height = radius * 2 * squash, Fill = fill, Stroke = stroke, StrokeThickness = 1,
    };

    private static FrameworkElement Centered(FrameworkElement element, double x, double y)
    {
        SetLeft(element, x - element.Width / 2);
        SetTop(element, y - element.Height / 2);
        return element;
    }

    private void Add(FrameworkElement element, double x, double y)
    {
        // Elipsler merkezinden, diğerleri sol üst köşesinden yerleştirilir.
        if (element is Ellipse) Centered(element, x, y);
        else
        {
            SetLeft(element, x);
            SetTop(element, y);
        }
        Children.Add(element);
    }

    private static SolidColorBrush Solid(string hex) => ThemeService.Brush(hex);

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Brush Linear(string from, string to) => new LinearGradientBrush(Parse(from), Parse(to), 60);

    private static Brush Radial(string inner, string outer) => new RadialGradientBrush(Parse(inner), Parse(outer));

    private static Brush Sides() => new LinearGradientBrush(new GradientStopCollection
    {
        new(Parse("#FF07080A"), 0), new(Parse("#FF4B4F58"), 0.22), new(Parse("#FF101115"), 0.55),
        new(Parse("#FF2B2E35"), 0.82), new(Parse("#FF07080A"), 1),
    }, 0);

    /// <summary>Kapaktaki küçük noktalı desen.</summary>
    private static Brush Dots() => new DrawingBrush(new GeometryDrawing(Solid("#24FFFFFF"), null, new EllipseGeometry(new Point(3, 3), 1.2, 1.2)))
    {
        TileMode = TileMode.Tile,
        Viewbox = new Rect(0, 0, 8, 8),
        ViewboxUnits = BrushMappingMode.Absolute,
        Viewport = new Rect(0, 0, 8, 8),
        ViewportUnits = BrushMappingMode.Absolute,
    };
}
