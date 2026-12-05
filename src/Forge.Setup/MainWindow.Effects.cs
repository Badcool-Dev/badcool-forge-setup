using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

/// <summary>
/// The forged feel (D-014): screens slide in, finished items throw sparks, a clean finish stamps a medallion
/// and rings an anvil. All motion follows Windows' "Show animations" setting; the sound has its own switch.
/// Everything here is feedback on what really happened. Nothing nags, hurries or hides anything.
/// </summary>
public partial class MainWindow
{
    private static readonly Duration Fast = new(TimeSpan.FromMilliseconds(140));
    private static readonly Duration Normal = new(TimeSpan.FromMilliseconds(220));
    private static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };

    private ForgeStats stats = new();
    private DateTime runStarted;

    /// <summary>Windows' own "Show animations in Windows" switch.</summary>
    private static bool Motion => SystemParameters.ClientAreaAnimation;

    private void LoadStats()
    {
        stats = ForgeStats.Load(paths.Stats);
        SoundButton.Content = stats.Sound ? "Sound on" : "Sound off";
        UpdateHints();
    }

    private void SaveStats()
    {
        try
        {
            stats.Save(paths.Stats);
        }
        catch (Exception ex)
        {
            log.Write("Couldn't save local stats: " + ex.Message);
        }
    }

    private void OnSoundClick(object sender, RoutedEventArgs e)
    {
        stats.Sound = !stats.Sound;
        SoundButton.Content = stats.Sound ? "Sound on" : "Sound off";
        SaveStats();
        if (stats.Sound)
        {
            AnvilSound.Play();
        }
    }

    /// <summary>Counts a shortcut; after three uses its hint fades from the bottom bar.</summary>
    private void UsedShortcut(string key)
    {
        var wasLearned = stats.Learned(key);
        stats.Used(key);
        if (!wasLearned && stats.Learned(key))
        {
            UpdateHints();
        }
    }

    private void UpdateHints()
    {
        var hints = new (string Key, string Text)[]
        {
            ("enter", "Enter  next"),
            ("back", "Alt+Left  back"),
            ("space", "Space  tick"),
            ("search", "/  search"),
        };
        var open = hints.Where(h => !stats.Learned(h.Key)).Select(h => h.Text).ToList();
        KeysHint.Text = open.Count > 0 ? string.Join("      ", open) : "Shortcuts learned.";
    }

    /// <summary>The new screen slides in a few pixels and fades up.</summary>
    private static void SlideIn(UIElement panel)
    {
        if (!Motion)
        {
            return;
        }

        var shift = new TranslateTransform(16, 0);
        panel.RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(16, 0, Normal) { EasingFunction = EaseOut });
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Normal) { EasingFunction = EaseOut });
    }

    /// <summary>Sparks fly from the middle of an element and fall away.</summary>
    private void Sparks(FrameworkElement? origin, int count)
    {
        if (!Motion || origin is null || !origin.IsVisible || origin.ActualWidth < 1)
        {
            return;
        }

        Point center;
        try
        {
            center = origin.TranslatePoint(new Point(origin.ActualWidth / 2, origin.ActualHeight / 2), SparkLayer);
        }
        catch (InvalidOperationException)
        {
            return;
        }

        var hot = (Brush)FindResource("SparkHot");
        var warm = (Brush)FindResource("Ember");
        for (var i = 0; i < count; i++)
        {
            var size = 2.5 + Random.Shared.NextDouble() * 2.5;
            var spark = new Ellipse { Width = size, Height = size, Fill = i % 3 == 0 ? warm : hot, IsHitTestVisible = false };
            Canvas.SetLeft(spark, center.X - size / 2);
            Canvas.SetTop(spark, center.Y - size / 2);
            var move = new TranslateTransform();
            spark.RenderTransform = move;
            SparkLayer.Children.Add(spark);

            var angle = Random.Shared.NextDouble() * Math.PI * 2;
            var distance = 18 + Random.Shared.NextDouble() * 38;
            var time = new Duration(TimeSpan.FromMilliseconds(480 + Random.Shared.Next(320)));
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, Math.Cos(angle) * distance, time) { EasingFunction = EaseOut });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Math.Sin(angle) * distance + 14, time) { EasingFunction = EaseOut });
            var fade = new DoubleAnimation(1, 0, time);
            fade.Completed += (_, _) => SparkLayer.Children.Remove(spark);
            spark.BeginAnimation(OpacityProperty, fade);
        }
    }

    /// <summary>The finish medallion drops in with a small overshoot, like a stamp.</summary>
    private void StampMedal(bool celebrate)
    {
        if (!Motion)
        {
            return;
        }

        var scale = new ScaleTransform(1.35, 1.35);
        DoneMedalGroup.RenderTransformOrigin = new Point(0.5, 0.5);
        DoneMedalGroup.RenderTransform = scale;
        var stamp = new DoubleAnimation(1.35, 1, new Duration(TimeSpan.FromMilliseconds(380)))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 },
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, stamp);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, stamp);
        DoneMedalGroup.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Fast));
        if (celebrate)
        {
            var delay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            delay.Tick += (_, _) =>
            {
                delay.Stop();
                Sparks(DoneMedal, 28);
            };
            delay.Start();
        }
    }

    /// <summary>Finds a named element inside a list row's data template.</summary>
    private static FrameworkElement? FindInRow(ListBox list, object item, string name)
    {
        if (list.ItemContainerGenerator.ContainerFromItem(item) is not ListBoxItem container)
        {
            return null;
        }

        var presenter = FindChild<ContentPresenter>(container);
        return presenter?.ContentTemplate?.FindName(name, presenter) as FrameworkElement;
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T hit)
            {
                return hit;
            }

            if (FindChild<T>(child) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }
}
