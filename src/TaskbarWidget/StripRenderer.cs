using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace TaskbarWidget;

/// <summary>
/// Paints the strip (spec 2.2): two lines, two columns, fixed width, values aligned.
///
///   CPU 53°   GPU 63°
///   SYS 39°   Gaming
/// </summary>
internal static class StripRenderer
{
    const string FontName = "Segoe UI";
    const float LabelPx = 11, ValuePx = 12, ColumnGapPx = 13.5f, RowNudgePx = 1, LabelAlpha = 165;

    /// <summary>The widest a value can be; columns are sized for it so the strip never moves.</summary>
    const string WidestValue = "88°";

    static readonly string[] PresetWords = Enum.GetNames<Preset>().Append(StripView.Missing).ToArray();

    public static Color TextColour(bool lightTheme) => lightTheme ? Color.FromArgb(20, 20, 20) : Color.White;

    /// <summary>Blue and red, chosen for a colourblind user (spec 2.3). Colour is used only for temperatures.</summary>
    public static readonly Color Warm = Color.FromArgb(90, 165, 255), Hot = Color.FromArgb(255, 107, 107);

    public static Color ValueColour(int? celsius, Color text) => Temperatures.LevelOf(celsius) switch
    {
        TemperatureLevel.Hot => Hot,
        TemperatureLevel.Warm => Warm,
        _ => text,
    };

    /// <summary>Draws the strip at the given scale (DPI / 96) and height, on a transparent background.</summary>
    public static Bitmap Render(StripView view, float scale, int height, bool lightTheme)
    {
        using var label = new Font(FontName, LabelPx * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        using var value = new Font(FontName, ValuePx * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

        var layout = Measure(label, value, format, scale);
        var bitmap = new Bitmap(layout.Width, Math.Max(1, height), PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        // Almost invisible (alpha 1) rather than transparent: layered windows ignore clicks on alpha-0 pixels,
        // and the whole strip, gaps included, must take clicks.
        g.Clear(Color.FromArgb(1, 0, 0, 0));
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        Color text = TextColour(lightTheme), dim = Color.FromArgb((int)LabelAlpha, text);
        float labelHeight = label.GetHeight(g);
        float row1 = height / 2f - labelHeight / 2 - RowNudgePx * scale;
        float row2 = height / 2f + labelHeight / 2 + RowNudgePx * scale;

        void Draw(string s, Font f, Color c, float x, float rowCentre)
        {
            using var brush = new SolidBrush(c);
            g.DrawString(s, f, brush, x, rowCentre - f.GetHeight(g) / 2, format);
        }

        Draw("CPU ", label, dim, layout.Column1, row1);
        Draw(StripView.FormatTemperature(view.CpuCelsius), value, ValueColour(view.CpuCelsius, text), layout.Column1Values, row1);
        Draw("SYS ", label, dim, layout.Column1, row2);
        Draw(StripView.FormatTemperature(view.SystemCelsius), value, ValueColour(view.SystemCelsius, text), layout.Column1Values, row2);
        Draw("GPU ", label, dim, layout.Column2, row1);
        Draw(StripView.FormatTemperature(view.GpuCelsius), value, ValueColour(view.GpuCelsius, text), layout.Column2Values, row1);
        Draw(StripView.FormatPreset(view.ActivePreset), label, view.PresetDimmed ? dim : text, layout.Column2, row2);
        return bitmap;
    }

    internal readonly record struct Layout(float Column1, float Column1Values, float Column2, float Column2Values, int Width);

    static Layout Measure(Font label, Font value, StringFormat format, float scale)
    {
        using var probe = new Bitmap(1, 1);
        using var g = Graphics.FromImage(probe);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        float W(string s, Font f) => g.MeasureString(s, f, 10_000, format).Width;

        // Column 1: labels share one width, so the CPU and SYS values start at the same x.
        float column1 = 1;
        float column1Values = column1 + Math.Max(W("CPU ", label), W("SYS ", label));
        float column2 = column1Values + W(WidestValue, value) + ColumnGapPx * scale;
        float column2Values = column2 + W("GPU ", label);
        float right = Math.Max(column2Values + W(WidestValue, value), column2 + PresetWords.Max(p => W(p, label)));
        return new Layout(column1, column1Values, column2, column2Values, (int)Math.Ceiling(right) + 2);
    }
}
