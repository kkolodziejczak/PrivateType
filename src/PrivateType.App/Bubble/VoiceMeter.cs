using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Bubble;

// A row of bars, each the loudest of its group of spectrum bands: smoothed between frames, normalised so a quiet
// voice still shows its shape, and capped by the real loudness. The bubble and the walkthrough's microphone
// check draw this same meter.
public sealed class VoiceMeter : StackPanel
{
    internal const int BarCount = 20;
    private const double RestingHeight = 0.15;
    private readonly AdaptiveAudioMeter adaptiveAudioMeter = new();
    private readonly List<ScaleTransform> scales = [];
    private readonly double[] smoothedSpectrum = new double[AudioSpectrumAnalyzer.BandCount];

    public VoiceMeter()
    {
        Orientation = System.Windows.Controls.Orientation.Horizontal;
        Height = 20;
        for (var index = 0; index < BarCount; index++)
        {
            var scale = new ScaleTransform(1, RestingHeight);
            var bar = new System.Windows.Shapes.Rectangle
            {
                Width = 3,
                Height = 20,
                Margin = new Thickness(0.5, 0, 0.5, 0),
                RadiusX = 1.5,
                RadiusY = 1.5,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = scale,
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5)
            };
            bar.SetResourceReference(Shape.FillProperty, "ColorAccent400");
            scales.Add(scale);
            Children.Add(bar);
        }
    }

    public void Show(AudioMeter meter)
    {
        // The gain keeps the spectrum's shape readable; the bars' height still follows the real loudness.
        var loudness = Loudness(meter.Level);
        meter = adaptiveAudioMeter.Normalize(meter);
        var level = Math.Clamp(meter.Level, 0, 1);
        for (var index = 0; index < smoothedSpectrum.Length; index++)
        {
            var target = index < meter.Spectrum.Count ? Math.Clamp(meter.Spectrum[index], 0, 1) * loudness : 0;
            smoothedSpectrum[index] += (target - smoothedSpectrum[index]) * 0.68;
        }

        for (var bar = 0; bar < scales.Count; bar++)
        {
            var start = bar * smoothedSpectrum.Length / BarCount;
            var end = (bar + 1) * smoothedSpectrum.Length / BarCount;
            var loudest = 0.0;
            for (var band = start; band < end; band++)
                loudest = Math.Max(loudest, smoothedSpectrum[band]);
            scales[bar].ScaleY = Math.Max(RestingHeight, loudest);
        }

        Opacity = 0.7 + (level * 0.3);
    }

    public void Reset()
    {
        adaptiveAudioMeter.Reset();
        Array.Fill(smoothedSpectrum, 0.08);
        foreach (var scale in scales)
            scale.ScaleY = RestingHeight;
    }

    // Maps the raw level to a bar ceiling: about -32 dB keeps a quarter of the height, -6 dB and louder the full height.
    internal static double Loudness(double rawLevel)
    {
        var decibels = 20 * Math.Log10(Math.Max(rawLevel, 0.0001));
        return Math.Clamp(0.25 + (0.75 * (decibels + 32) / 26), 0.25, 1);
    }
}
