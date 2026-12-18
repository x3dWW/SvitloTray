using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SvitloTray;

/// <summary>Смуга на 24 години з відключеннями, поділками і маркером «зараз».</summary>
public sealed class TimelineControl : FrameworkElement
{
    const double BarH = 20;
    const double Radius = 5;

    public List<(int start, int end, bool possible)> Outages { get; set; } = new();
    /// <summary>Хвилина доби для маркера «зараз» (null — не показувати).</summary>
    public int? NowMinute { get; set; }

    public TimelineControl()
    {
        Height = BarH + 18;
        SnapsToDevicePixels = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        if (w <= 0) return;
        double X(int m) => Math.Round(m / 1440.0 * w);

        var bar = new Rect(0, 0, w, BarH);
        dc.DrawRoundedRectangle(Theme.Brush("PowerOn"), null, bar, Radius, Radius);

        dc.PushClip(new RectangleGeometry(bar, Radius, Radius));
        var outage = Theme.Brush("PowerOff");
        var possible = Theme.Brush("Possible");
        foreach (var (s, e, p) in Outages)
            dc.DrawRectangle(p ? possible : outage, null, new Rect(X(s), 0, Math.Max(1, X(e) - X(s)), BarH));

        // погодинні розділювачі
        var sepColor = Theme.Color("CardBg");
        var sep = new Pen(new SolidColorBrush(sepColor), 1);
        for (int h = 1; h < 24; h++)
        {
            double x = X(h * 60) + 0.5;
            dc.DrawLine(sep, new Point(x, 0), new Point(x, BarH));
        }

        if (NowMinute is int now)
        {
            // минуле — притемнене
            var dim = new SolidColorBrush(Color.FromArgb(Theme.IsLight ? (byte)110 : (byte)70, sepColor.R, sepColor.G, sepColor.B));
            dc.DrawRectangle(dim, null, new Rect(0, 0, X(now), BarH));
        }
        dc.Pop();
        dc.DrawRoundedRectangle(null, new Pen(Theme.Brush("PowerOnStroke"), 1), new Rect(0.5, 0.5, w - 1, BarH - 1), Radius, Radius);

        if (NowMinute is int n)
        {
            double x = X(n);
            var fg = Theme.Brush("NowMarker");
            dc.DrawRoundedRectangle(fg, null, new Rect(x - 1, -3, 2, BarH + 6), 1, 1);
        }

        // підписи годин
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var tf = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var labelBrush = Theme.Brush("TextTertiary");
        for (int h = 0; h <= 24; h += 3)
        {
            var ft = new FormattedText(h.ToString("00"), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 10, labelBrush, dip);
            double x = X(h * 60) - ft.Width / 2;
            x = Math.Max(0, Math.Min(w - ft.Width, x));
            dc.DrawText(ft, new Point(x, BarH + 3));
        }
    }
}
