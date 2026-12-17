// AeroScout addition (not part of upstream FPV Studio): the Scanning view.
// Each channel can switch between the plain Goggles view and the Scanning view,
// which marks people, vehicles and animals and beeps when a person appears.
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Rectangle = System.Windows.Shapes.Rectangle;
using AeroScout.Vision;

namespace Goggles3.Multi.Windows;

public sealed partial class MainWindow
{
    private static readonly Brush PersonInk = new SolidColorBrush(Color.FromRgb(255, 70, 70));
    private static readonly Brush VehicleInk = new SolidColorBrush(Color.FromRgb(80, 180, 255));
    private static readonly Brush AnimalInk = new SolidColorBrush(Color.FromRgb(255, 190, 60));
    private static readonly Brush LabelInk = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0));
    private static readonly ScanTier scanTier = ScanTier.FromName(Environment.GetEnvironmentVariable("AEROSCOUT_TIER"));
    private ScanState[]? scans;

    private sealed class ScanState
    {
        public readonly Canvas Boxes = new() { Width = 1920, Height = 1080, IsHitTestVisible = false };
        public readonly Viewbox Layer;
        public readonly Button Toggle = Button("");
        public readonly TextBlock Summary = Text("", 13, Brushes.White, true);
        public readonly Border SummaryBadge;
        public readonly AlertPolicy Alerts = new();
        public ScanWorker? Worker;
        public ScanResult? Drawn;
        public string? Problem;
        public bool On;

        public ScanState(Border summaryBadge)
        {
            Layer = new Viewbox { Child = Boxes, Stretch = Stretch.Uniform, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            SummaryBadge = summaryBadge;
        }
    }

    /// <summary>Adds the Scan button and the box layer to every channel. Called once after the tiles exist.</summary>
    private void SetupScanning()
    {
        scans = new ScanState[tiles.Length];
        foreach (var tile in tiles)
        {
            var summaryBadge = Badge(new TextBlock(), HorizontalAlignment.Center, VerticalAlignment.Bottom);
            var scan = scans[tile.Index] = new ScanState(summaryBadge);
            summaryBadge.Child = scan.Summary;
            summaryBadge.Visibility = Visibility.Collapsed;
            scan.Summary.FontFamily = new FontFamily("Consolas");

            // Boxes sit directly above the video and scale with it (same 16:9 frame, Uniform stretch).
            if (tile.Video.Parent is Grid grid) grid.Children.Insert(grid.Children.IndexOf(tile.Video) + 1, scan.Layer);

            scan.Toggle.HorizontalAlignment = HorizontalAlignment.Center; scan.Toggle.VerticalAlignment = VerticalAlignment.Top;
            scan.Toggle.Margin = new Thickness(12); scan.Toggle.Padding = new Thickness(12, 8, 12, 8);
            scan.Toggle.Background = OverlayInk; scan.Toggle.FontFamily = new FontFamily("Consolas");
            scan.Toggle.ToolTip = "Switch between the Goggles view and the Scanning view (people, vehicles, animals). Shortcut: S";
            scan.Toggle.Click += (_, _) => ToggleScan(tile);
            tile.Overlay.Children.Add(scan.Toggle);
            tile.Overlay.Children.Add(summaryBadge);
        }
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.S || home || Keyboard.Modifiers != ModifierKeys.None || Keyboard.FocusedElement is TextBoxBase or ComboBox or ComboBoxItem) return;
            var target = tiles.FirstOrDefault(t => t.HasVideo && (focus == null || t.Index == focus)) ?? tiles[0];
            ToggleScan(target); e.Handled = true;
        };
        RefreshScanning();
    }

    private void ToggleScan(Tile tile)
    {
        if (scans == null) return;
        var scan = scans[tile.Index];
        scan.On = !scan.On;
        scan.Problem = null;
        if (scan.On && scan.Worker == null)
        {
            var worker = new ScanWorker(() => new Detector(Path.Combine(AppContext.BaseDirectory, "models", scanTier.ModelFile), scanTier));
            worker.Failed += message => Dispatcher.BeginInvoke(() =>
            {
                scan.Problem = message; scan.On = false;
                if (ReferenceEquals(scan.Worker, worker)) { scan.Worker = null; _ = worker.DisposeAsync().AsTask(); }
                RefreshScanning();
            });
            scan.Worker = worker;
        }
        scan.Drawn = null; scan.Boxes.Children.Clear();
        RefreshScanning();
    }

    /// <summary>Called from the decoder thread for every frame; hands the frame to the scanner if this channel is scanning.</summary>
    private void ScanFrame(Tile tile, byte[] pixels, long timestamp)
    {
        var scan = scans?[tile.Index];
        if (scan is { On: true, Worker: { } worker }) worker.Submit(pixels, timestamp);
    }

    /// <summary>Called on every UI tick: draws new results and beeps.</summary>
    private void DrawScans()
    {
        if (scans == null) return;
        foreach (var tile in tiles)
        {
            var scan = scans[tile.Index];
            bool show = scan.On && tile.HasVideo;
            scan.Layer.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            scan.SummaryBadge.Visibility = show || scan.Problem != null ? Visibility.Visible : Visibility.Collapsed;
            if (scan.Problem != null) { scan.Summary.Text = "Scanner unavailable: " + scan.Problem; scan.Summary.Foreground = Brushes.Salmon; continue; }
            if (!show) continue;
            var result = scan.Worker?.Latest;
            // Hide boxes that are older than a second (scanner stalled or video froze).
            bool fresh = result != null && Stopwatch.GetElapsedTime(result.FrameTimestamp).TotalSeconds < 1;
            if (!fresh)
            {
                if (scan.Boxes.Children.Count > 0) scan.Boxes.Children.Clear();
                scan.Summary.Foreground = Muted;
                scan.Summary.Text = result == null ? $"Scanning · starting {scanTier.Name.ToLowerInvariant()} model…" : "Scanning · waiting for video";
                continue;
            }
            if (ReferenceEquals(result, scan.Drawn)) continue;
            scan.Drawn = result;
            Draw(scan.Boxes, result!);
            int people = result!.Count(ScanCategory.Person);
            scan.Summary.Foreground = people > 0 ? PersonInk : Brushes.White;
            scan.Summary.Text = $"{(people > 0 ? $"⚠ {people} PERSON{(people > 1 ? "S" : "")}" : "No people")}  ·  " +
                $"{result.Count(ScanCategory.Vehicle)} vehicle  ·  {result.Count(ScanCategory.Animal)} animal  ·  " +
                $"{result.ScansPerSecond:0} scans/s  ·  {result.Device}";
            if (scan.Alerts.Update(people, Stopwatch.GetElapsedTime(0)) == AlertKind.PersonFound) Beep();
        }
    }

    private static void Draw(Canvas canvas, ScanResult result)
    {
        canvas.Children.Clear();
        foreach (var d in result.Detections)
        {
            var ink = d.Category switch { ScanCategory.Person => PersonInk, ScanCategory.Vehicle => VehicleInk, _ => AnimalInk };
            var box = new Rectangle { Width = d.Width, Height = d.Height, Stroke = ink, StrokeThickness = d.Category == ScanCategory.Person ? 5 : 3 };
            Canvas.SetLeft(box, d.X); Canvas.SetTop(box, d.Y);
            canvas.Children.Add(box);
            var label = new Border
            {
                Background = LabelInk, BorderBrush = ink, BorderThickness = new Thickness(2), Padding = new Thickness(6, 1, 6, 1),
                Child = new TextBlock { Text = $"{d.Label} {d.Score:P0}", Foreground = ink, FontSize = 26, FontWeight = FontWeights.SemiBold },
            };
            Canvas.SetLeft(label, d.X); Canvas.SetTop(label, Math.Max(0, d.Y - 40));
            canvas.Children.Add(label);
        }
    }

    /// <summary>Two short rising tones, played off the UI thread so video never stutters.</summary>
    private static void Beep() => Task.Run(() =>
    {
        try { Console.Beep(1100, 140); Console.Beep(1600, 200); }
        catch (Exception error) { Trace.WriteLine("AeroScout: beep failed. " + error.Message); }
    });

    private void RefreshScanning()
    {
        if (scans == null) return;
        foreach (var tile in tiles)
        {
            var scan = scans[tile.Index];
            scan.Toggle.Content = scan.On ? "◉  Scanning view" : "◎  Goggles view";
            scan.Toggle.Foreground = scan.On ? PersonInk : Brushes.White;
            scan.Toggle.Visibility = tile.Session != null ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async Task StopScanners()
    {
        if (scans == null) return;
        foreach (var scan in scans)
        {
            var worker = scan.Worker; scan.Worker = null; scan.On = false;
            if (worker != null) await worker.DisposeAsync();
        }
    }
}
