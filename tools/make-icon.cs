#:property TargetFramework=net10.0-windows
#:property UseWPF=true
#:property PublishAot=false
#:property PublishTrimmed=false

// Renders the Kreaton Commander icon with WPF and writes a multi-size .ico plus a preview PNG.
//   dotnet run tools/make-icon.cs -- <output folder> [tile colour] [letter colour]
// The colours default to burgundy with a warm, slightly tinted white; the earlier flat blue was #2457E6 with #FFC21A.
// The design is drawn on a 256 x 256 canvas and scaled; the smallest sizes drop the fine details.

using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

var outDir = args.Length > 0 ? args[0] : ".";
var tileColor = args.Length > 1 ? args[1] : "#7A1730";
var letterColor = args.Length > 2 ? args[2] : "#F8ECEE";
Directory.CreateDirectory(outDir);

var thread = new Thread(() =>
{
    int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
    var pngs = sizes.Select(s => (Size: s, Png: Render(s, tileColor, letterColor))).ToList();
    WriteIco(System.IO.Path.Combine(outDir, "KreatonCommander.ico"), pngs);
    File.WriteAllBytes(System.IO.Path.Combine(outDir, "KreatonCommander-256.png"), pngs[^1].Png);
    File.WriteAllBytes(System.IO.Path.Combine(outDir, "preview.png"), RenderPreview(sizes, tileColor, letterColor));
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();
Console.WriteLine($"Icon written to {System.IO.Path.GetFullPath(outDir)}");

static Geometry Poly(params double[] xy)
{
    var fig = new PathFigure { StartPoint = new Point(xy[0], xy[1]), IsClosed = true, IsFilled = true };
    for (int i = 2; i < xy.Length; i += 2) fig.Segments.Add(new LineSegment(new Point(xy[i], xy[i + 1]), true));
    var g = new PathGeometry([fig]);
    g.Freeze();
    return g;
}

static Visual Design(int size, string tileColor, string letterColor)
{
    // Flat: one solid tile and one solid letter, no gradients, gloss or shadows, so it stays crisp at 16 px.
    var canvas = new System.Windows.Controls.Canvas { Width = 256, Height = 256 };

    double inset = size <= 24 ? 4 : 12;
    var tile = new Rectangle
    {
        Width = 256 - 2 * inset, Height = 256 - 2 * inset, RadiusX = 52, RadiusY = 52,
        Fill = Solid(tileColor)
    };
    System.Windows.Controls.Canvas.SetLeft(tile, inset);
    System.Windows.Controls.Canvas.SetTop(tile, inset);
    canvas.Children.Add(tile);

    // The K: the stem, an upper arm that ends in an arrow (moving files to the other panel) and a straight
    // lower leg branching off the arm, as one shape in one flat colour.
    var stem = Poly(62, 46, 106, 46, 106, 210, 62, 210);
    var arm = Poly(100, 125, 158, 74, 140, 58, 212, 42, 196, 114, 180, 98, 100, 170);
    var leg = Poly(122, 150, 152, 123, 210, 210, 160, 210);
    Geometry k = new CombinedGeometry(GeometryCombineMode.Union,
        new CombinedGeometry(GeometryCombineMode.Union, stem, arm), leg);
    canvas.Children.Add(new System.Windows.Shapes.Path { Fill = Solid(letterColor), Data = k.GetFlattenedPathGeometry() });

    canvas.Measure(new Size(256, 256));
    canvas.Arrange(new Rect(0, 0, 256, 256));
    return canvas;
}

static Brush Solid(string color)
{
    var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    b.Freeze();
    return b;
}

static byte[] Render(int size, string tileColor, string letterColor)
{
    var visual = Design(size, tileColor, letterColor);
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

static byte[] RenderPreview(int[] sizes, string tileColor, string letterColor)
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
            var img = BitmapFrame.Create(new MemoryStream(Render(s, tileColor, letterColor)));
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
