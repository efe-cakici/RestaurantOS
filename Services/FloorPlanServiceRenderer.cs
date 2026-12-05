using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RestaurantOS.Services;

// Packages 03/04: render the authoritative service snapshot, never write to SQL.
public sealed class FloorPlanServiceRenderer
{
    private static readonly Duration FadeDuration = new(TimeSpan.FromMilliseconds(180));
    private readonly Canvas _trayLayer;
    private readonly Canvas _waiterLayer;
    private readonly Image?[] _trayImages = new Image?[3];

    private Image? _waiter;
    private FloorPlanWaiterPlacement? _currentPose;
    private long? _currentJobId;
    private FloorPlanWaiterPlacement? _desiredPose;
    private long? _desiredJobId;
    private bool _isFadingOut;
    private long _version;

    public FloorPlanServiceRenderer(Canvas trayLayer, Canvas waiterLayer)
    {
        _trayLayer = trayLayer;
        _waiterLayer = waiterLayer;
    }

    public void ApplySnapshot(FloorPlanServiceSnapshot snapshot)
    {
        for (int i = 0; i < _trayImages.Length; i++)
        {
            bool show = snapshot.SlotJobs[i].HasValue;
            if (show && _trayImages[i] == null)
            {
                var slot = FloorPlanReadyTrayLayout.Slots[i];
                _trayImages[i] = AddAnchoredImage(_trayLayer,
                    FloorPlanReadyTrayPlacement.AssetPath,
                    FloorPlanReadyTrayPlacement.SourceBaseContact,
                    slot.BaseContact,
                    FloorPlanReadyTrayPlacement.VisibleWidth, byWidth: true);
                if (_trayImages[i] is { } newTray) FadeIn(newTray);
            }
            else if (!show && _trayImages[i] is { } oldTray)
            {
                // Remove immediately: pickup has ended, so no duplicate tray.
                _trayImages[i] = null;
                oldTray.BeginAnimation(UIElement.OpacityProperty, null);
                _trayLayer.Children.Remove(oldTray);
            }
        }

        _desiredPose = snapshot.WaiterPose;
        _desiredJobId = snapshot.WaiterPose == null ? null : snapshot.ActiveJobId;
        if (_isFadingOut) return; // completion will show the latest desired pose
        if (_waiter == null)
        {
            ShowDesiredWaiter();
            return;
        }
        if (Equals(_currentPose, _desiredPose) && _currentJobId == _desiredJobId)
            return; // a stable pose does not restart its fade
        FadeOutWaiter();
    }

    private void ShowDesiredWaiter()
    {
        if (_waiter != null || _desiredPose is not { } pose) return;
        _waiter = AddAnchoredImage(_waiterLayer, pose.AssetPath,
            pose.SourceAnchor, pose.TargetAnchor, pose.VisibleHeight,
            byWidth: false, occlusion: pose.Occlusion);
        if (_waiter == null) return; // retry next snapshot if an asset was unavailable
        _currentPose = pose;
        _currentJobId = _desiredJobId;
        if (Equals(pose, FloorPlanWaiterLayout.Stairs))
            PlayStairsPreview(_waiter);
        else
            FadeIn(_waiter);
    }

    private void FadeOutWaiter()
    {
        if (_waiter is not { } outgoing) return;
        _isFadingOut = true;
        long version = ++_version;
        double currentOpacity = outgoing.Opacity;
        outgoing.BeginAnimation(UIElement.OpacityProperty, null);
        outgoing.Opacity = 0;
        var animation = new DoubleAnimation
        {
            From = currentOpacity, To = 0, Duration = FadeDuration,
            FillBehavior = FillBehavior.Stop
        };
        animation.Completed += (_, _) =>
        {
            // Navigation/minimize/closing may have invalidated this callback.
            if (version != _version || !ReferenceEquals(_waiter, outgoing)) return;
            _waiterLayer.Children.Remove(outgoing);
            _waiter = null;
            _currentPose = null;
            _currentJobId = null;
            _isFadingOut = false;
            try { ShowDesiredWaiter(); }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Service renderer] Fade transition failed: {ex}");
            }
        };
        outgoing.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    // The stairs pose is visible for at most 1.5 real seconds, including fades.
    // Keep the same image until the scheduler changes pose so subsequent
    // snapshots cannot restart this animation during the same stairs phase.
    private static void PlayStairsPreview(Image image)
    {
        image.Opacity = 0;
        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = new Duration(TimeSpan.FromMilliseconds(1500)),
            FillBehavior = FillBehavior.Stop
        };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0,
            KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(1,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(1,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1320))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1500))));
        image.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    private static void FadeIn(Image image)
    {
        image.Opacity = 1;
        image.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
        {
            From = 0, To = 1, Duration = FadeDuration,
            FillBehavior = FillBehavior.Stop
        });
    }

    public void Suspend()
    {
        ++_version;
        var oldWaiter = _waiter;
        _waiter = null;
        _currentPose = null;
        _currentJobId = null;
        _desiredPose = null;
        _desiredJobId = null;
        _isFadingOut = false;
        oldWaiter?.BeginAnimation(UIElement.OpacityProperty, null);
        foreach (var tray in _trayImages)
            tray?.BeginAnimation(UIElement.OpacityProperty, null);
        _trayLayer.Children.Clear();
        _waiterLayer.Children.Clear();
        Array.Clear(_trayImages, 0, _trayImages.Length);
    }

    private static Image? AddAnchoredImage(Canvas layer, string path,
        Point sourceAnchor, Point targetAnchor, double visibleSize,
        bool byWidth, string occlusion = "")
    {
        var bitmap = VisualAssetService.GetImage(path);
        var metrics = VisualAssetMetricsService.GetMetrics(path);
        if (bitmap == null || metrics == null || !metrics.HasVisiblePixels)
        {
            Debug.WriteLine($"[Service preview] Missing visual asset: {path}");
            return null;
        }

        double scale = visibleSize /
            (byWidth ? metrics.VisibleWidth : metrics.VisibleHeight);
        double width = metrics.PixelWidth * scale;
        double height = metrics.PixelHeight * scale;
        double left = targetAnchor.X -
            sourceAnchor.X * metrics.PixelWidth / 1024.0 * scale;
        double top = targetAnchor.Y -
            sourceAnchor.Y * metrics.PixelHeight / 1024.0 * scale;

        var image = new Image
        {
            Source = bitmap,
            Width = width,
            Height = height,
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        Canvas.SetLeft(image, left);
        Canvas.SetTop(image, top);

        if (!string.IsNullOrWhiteSpace(occlusion))
        {
            var mask = Geometry.Parse(occlusion).Clone();
            mask.Transform = new TranslateTransform(-left, -top);
            var clip = new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(0, 0, width, height)), mask);
            if (clip.CanFreeze) clip.Freeze();
            image.Clip = clip;
        }

        layer.Children.Add(image);
        return image;
    }
}
