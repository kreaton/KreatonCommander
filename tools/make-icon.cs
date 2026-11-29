#:property TargetFramework=net10.0-windows
#:property UseWPF=true
#:property PublishAot=false
#:property PublishTrimmed=false

// Renders the Kreaton Commander icon with WPF and writes a multi-size .ico plus a preview PNG.
//   dotnet run tools/make-icon.cs -- <output folder>
// The design is drawn on a 256 x 256 canvas and scaled; the smallest sizes drop the fine details.

using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

var outDir = args.Length > 0 ? args[0] : ".";
Directory.CreateDirectory(outDir);

var thread = new Thread(() =>
{
    int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
    var pngs = sizes.Select(s => (Size: s, Png: Render(s))).ToList();
    WriteIco(System.IO.Path.Combine(outDir, "KreatonCommander.ico"), pngs);
    File.WriteAllBytes(System.IO.Path.Combine(outDir, "KreatonCommander-256.png"), pngs[^1].Png);
    File.WriteAllBytes(System.IO.Path.Combine(outDir, "preview.png"), RenderPreview(sizes));
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();
Console.WriteLine($"Icon written to {System.IO.Path.GetFullPath(outDir)}");

static Brush Gradient(string from, string to, double angle = 45)
{
    var b = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(from),
        (Color)ColorConverter.ConvertFromString(to), angle);
    b.Freeze();
    return b;
}

static Geometry Poly(params double[] xy)
{
    var fig = new PathFigure { StartPoint = new Point(xy[0], xy[1]), IsClosed = true, IsFilled = true };
    for (int i = 2; i < xy.Length; i += 2) fig.Segments.Add(new LineSegment(new Point(xy[i], xy[i + 1]), true));
    var g = new PathGeometry([fig]);
    g.Freeze();
    return g;
}

static Visual Design(int size)
{
    bool detailed = size >= 40;
    var canvas = new System.Windows.Controls.Canvas { Width = 256, Height = 256 };

    // Tile: deep indigo to electric blue, rounded like Windows 11 app icons.
    double inset = size <= 24 ? 4 : 12;
    var tile = new Rectangle
    {
        Width = 256 - 2 * inset, Height = 256 - 2 * inset, RadiusX = 52, RadiusY = 52,
        Fill = Gradient("#1E1B4B", "#2563EB", 50)
    };
    System.Windows.Controls.Canvas.SetLeft(tile, inset);
    System.Windows.Controls.Canvas.SetTop(tile, inset);
    canvas.Children.Add(tile);

    if (detailed)
    {
        // The commander's two panels, faintly, behind the letter.
        foreach (var x in new[] { 40.0, 134.0 })
        {
            var pane = new Rectangle
            {
                Width = 82, Height = 168, RadiusX = 10, RadiusY = 10,
                Fill = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                Stroke = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)), StrokeThickness = 2
            };
            System.Windows.Controls.Canvas.SetLeft(pane, x);
            System.Windows.Controls.Canvas.SetTop(pane, 44);
            canvas.Children.Add(pane);
        }
        // Soft gloss on the upper half.
        var gloss = new Rectangle
        {
            Width = 232, Height = 116, RadiusX = 52, RadiusY = 52,
            Fill = new LinearGradientBrush(Color.FromArgb(60, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90)
        };
        System.Windows.Controls.Canvas.SetLeft(gloss, 12);
        System.Windows.Controls.Canvas.SetTop(gloss, 12);
        canvas.Children.Add(gloss);
    }

    // The K as one solid letter in one warm gold gradient: the stem, an upper arm that ends in an
    // arrow (moving files to the other panel) and a straight lower leg branching off the arm.
    var letter = new System.Windows.Controls.Canvas { Width = 256, Height = 256 };
    var gold = new LinearGradientBrush
    {
        StartPoint = new Point(0, 0), EndPoint = new Point(0.35, 1),
        GradientStops =
        [
            new GradientStop((Color)ColorConverter.ConvertFromString("#FEF3C7"), 0),
            new GradientStop((Color)ColorConverter.ConvertFromString("#FBBF24"), 0.45),
            new GradientStop((Color)ColorConverter.ConvertFromString("#EA8A0C"), 1)
        ]
    };

    var stem = Poly(62, 46, 106, 46, 106, 210, 62, 210);
    // Upper arm: a thick diagonal from the stem with an arrow head pointing up-right.
    var arm = Poly(100, 125, 158, 74, 140, 58, 212, 42, 196, 114, 180, 98, 100, 170);
    // Lower leg: a straight stroke from the underside of the arm down to the baseline.
    var leg = Poly(122, 150, 152, 123, 210, 210, 160, 210);
    Geometry k = new CombinedGeometry(GeometryCombineMode.Union,
        new CombinedGeometry(GeometryCombineMode.Union, stem, arm), leg);
    k = k.GetFlattenedPathGeometry();

    letter.Children.Add(new System.Windows.Shapes.Path
    {
        Fill = gold,
        Data = k,
        // A thin darker edge keeps the shape crisp against the blue at small sizes.
        Stroke = new SolidColorBrush(Color.FromArgb(size >= 32 ? (byte)90 : (byte)0, 0x9A, 0x34, 0x12)),
        StrokeThickness = 2,
        StrokeLineJoin = PenLineJoin.Round
    });

    if (size >= 32)
        letter.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 5, Opacity = 0.45, Direction = 300 };
    canvas.Children.Add(letter);

    canvas.Measure(new Size(256, 256));
    canvas.Arrange(new Rect(0, 0, 256, 256));
    return canvas;
}

static byte[] Render(int size)
{
    var visual = Design(size);
    var dv = new DrawingVisual();
    using (var dc = dv.RenderOpen())
    {
        dc.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
        dc.DrawRectangle(new VisualBrush(visual), null, new Rect(0, 0, 256, 256));
    }
    var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
    RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
    bmp.Render(dv);
    return Png(bmp);
}

static byte[] RenderPreview(int[] sizes)
{
    var dv = new DrawingVisual();
    double width = sizes.Sum() + 20 * (sizes.Length + 1);
    using (var dc = dv.RenderOpen())
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, 276));
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(32, 32, 32)), null, new Rect(0, 276, width, 276));
        double x = 20;
        foreach (var s in sizes)
        {
            var img = BitmapFrame.Create(new MemoryStream(Render(s)));
            dc.DrawImage(img, new Rect(x, 266 - s, s, s));
            dc.DrawImage(img, new Rect(x, 542 - s, s, s));
            x += s + 20;
        }
    }
    var bmp = new RenderTargetBitmap((int)width, 552, 96, 96, PixelFormats.Pbgra32);
    bmp.Render(dv);
    return Png(bmp);
}

static byte[] Png(BitmapSource bmp)
{
    var enc = new PngBitmapEncoder();
    enc.Frames.Add(BitmapFrame.Create(bmp));
    using var ms = new MemoryStream();
    enc.Save(ms);
    return ms.ToArray();
}

static void WriteIco(string path, List<(int Size, byte[] Png)> images)
{
    using var w = new BinaryWriter(File.Create(path));
    w.Write((short)0);
    w.Write((short)1);                  // type: icon
    w.Write((short)images.Count);
    int offset = 6 + 16 * images.Count;
    foreach (var (size, png) in images)
    {
        w.Write((byte)(size >= 256 ? 0 : size));
        w.Write((byte)(size >= 256 ? 0 : size));
        w.Write((byte)0);               // palette
        w.Write((byte)0);
        w.Write((short)1);              // planes
        w.Write((short)32);             // bits per pixel
        w.Write(png.Length);
        w.Write(offset);
        offset += png.Length;
    }
    foreach (var (_, png) in images) w.Write(png);
}
