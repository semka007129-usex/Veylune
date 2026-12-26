using System.Windows.Shapes;
using ShapePath = System.Windows.Shapes.Path;

namespace Veylune.UI;

/// <summary>Силуэт ёлки под штатными элементами управления. Прозрачные углы пропускают мышь.</summary>
internal sealed class WinterIsland : Canvas
{
    readonly Canvas[] _lights = [new(), new()];

    internal void Illuminate(double seconds, double beat)
    {
        var glow = seconds > 0 && SystemParameters.ClientAreaAnimation ? 0.2 : 0;
        var wave = glow * Math.Sin(seconds * 2.2);
        _lights[0].Opacity = Math.Min(1, glow + wave + beat);
        _lights[1].Opacity = Math.Min(1, glow - wave + beat);
    }

    internal WinterIsland()
    {
        // С учётом обводки укладываемся в обычные 390 × 76.
        RenderTransform = new ScaleTransform(1, 0.96, 225, 59);
        var ice = Theme.B("Text");
        var blue = Theme.B("Accent");
        var sky = Theme.B("Accent2");
        var navy = Theme.B("Popup");

        ShapePath Branch(string data, Brush? fill, Brush? edge = null, double thickness = 1, double opacity = 1)
        {
            var path = new ShapePath
            {
                Data = Geometry.Parse(data), Fill = fill, Stroke = edge, StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, Opacity = opacity,
            };
            Children.Add(path);
            return path;
        }

        // Ствол и три яруса заснеженных ветвей.
        Branch("M64,47 H44 Q37,47 37,54 V64 Q37,71 44,71 H64 Z", navy, sky, 1.4);
        Branch("M44,52 H58 M41,58 H49 M45,65 H59", null, sky, 2, 0.6);
        const string canopy = "M53,21 Q108,24 168,36 L144,23 Q207,25 274,39 L249,26 Q327,33 408,59 " +
                              "Q327,85 249,92 L274,79 Q207,93 144,95 L168,82 Q108,94 53,97 " +
                              "Q66,60 53,21 Z";
        Branch(canopy, navy, sky, 1.6);
        Branch("M53,21 Q108,24 168,36 L144,23 Q207,25 274,39 L249,26 Q327,33 408,59 " +
               "Q343,42 287,41 L305,48 Q223,32 181,34 L196,42 Q116,29 60,31 Z", Theme.AccentGrad, opacity: 0.46);
        Branch("M53,97 Q108,94 168,82 L144,95 Q207,93 274,79 L249,92 Q327,85 408,59 " +
               "Q336,77 289,79 L303,71 Q226,85 181,86 L196,78 Q121,90 59,88 Z", Theme.AccentGrad, opacity: 0.32);
        Branch("M54,22 Q82,22 115,28 M146,24 Q184,25 222,31 M251,27 Q307,31 359,45", null, ice, 2.2);
        Branch("M61,29 Q98,39 142,33 M162,30 Q209,42 246,35 M278,35 Q309,47 339,41 " +
               "M61,85 Q100,96 150,85 M171,88 Q219,93 253,82 M270,85 Q304,86 329,77", null, sky, 0.85, 0.9);

        void Dot(Canvas layer, double x, double y, double radius, Brush fill, double opacity = 1)
        {
            var dot = new Ellipse { Width = 2 * radius, Height = 2 * radius, Fill = fill, Opacity = opacity };
            SetLeft(dot, x - radius);
            SetTop(dot, y - radius);
            layer.Children.Add(dot);
        }
        int bulb = 0;
        void Light(double x, double y, Brush fill, double r)
        {
            var group = _lights[bulb++ % 2];
            Dot(group, x, y, r * 2.4, fill, 0.16);
            Dot(group, x, y, r * 1.6, fill, 0.36);
            Dot(this, x, y, r, fill);
            Dot(this, x - r * 0.27, y - r * 0.28, r * 0.32, ice);
        }
        Light(73, 31, sky, 3.2);
        Light(108, 35, ice, 1.6);
        Light(178, 33, ice, 2);
        Light(218, 37, blue, 3.4);
        Light(294, 39, ice, 1.8);
        Light(323, 42, sky, 2.5);
        Light(83, 89, ice, 2);
        Light(124, 89, blue, 3.4);
        Light(192, 89, sky, 2.5);
        Light(237, 86, ice, 1.5);
        Light(287, 85, sky, 2.8);
        Light(317, 80, ice, 1.6);
        Branch("M405,47 L408,55 L417,55 L410,61 L413,70 L405,65 L397,70 L400,61 L393,55 L402,55 Z", ice, sky, 1.6);
        Dot(_lights[0], 405, 59, 12, sky, 0.25);
        foreach (var group in _lights)
        {
            group.IsHitTestVisible = false;
            group.Opacity = 0;
            Children.Add(group);
        }
    }
}
