using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace WestiePet
{
    internal sealed class SilhouetteHitArea : FrameworkElement
    {
        Geometry hitGeometry;
        Func<Point, bool> alphaHit;

        internal void SetAlphaHit(Func<Point, bool> test) { alphaHit = test; InvalidateVisual(); }

        internal void SetShape(Point[] points)
        {
            if (points == null || points.Length < 3) throw new ArgumentException("A hit shape needs at least three points.");
            List<Point> remaining = new List<Point>();
            for (int i = 1; i < points.Length; i++) remaining.Add(points[i]);
            PathFigure figure = new PathFigure { StartPoint = points[0], IsClosed = true, IsFilled = true };
            figure.Segments.Add(new PolyLineSegment(remaining, true));
            hitGeometry = new PathGeometry(new[] { figure });
            hitGeometry.Freeze();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context) { }

        protected override HitTestResult HitTestCore(PointHitTestParameters parameters)
        {
            return (alphaHit != null ? alphaHit(parameters.HitPoint) : hitGeometry != null && hitGeometry.FillContains(parameters.HitPoint))
                ? new PointHitTestResult(this, parameters.HitPoint) : null;
        }
    }

    // Capture the entire gesture, including presses on the track. WPF's
    // IsMoveToPointEnabled handles the press without starting a thumb drag.
    internal sealed class SizeSlider : Slider
    {
        Track dragTrack;
        double dragStartX, dragStartValue;

        internal bool BeginPointerDrag(Point position)
        {
            ApplyTemplate();
            Track track = Template.FindName("PART_Track", this) as Track;
            if (track == null || track.Thumb == null) return false;
            Focus();
            if (!CaptureMouse()) return false;
            dragTrack = track;
            Point thumbPoint = TranslatePoint(position, track.Thumb);
            bool onThumb = new Rect(track.Thumb.RenderSize).Contains(thumbPoint);
            dragStartX = onThumb ? TranslatePoint(position, track).X : track.Thumb.ActualWidth / 2;
            dragStartValue = onThumb ? Value : (track.IsDirectionReversed ? Maximum : Minimum);
            ContinuePointerDrag(position);
            return true;
        }

        internal void ContinuePointerDrag(Point position)
        {
            if (dragTrack == null || !IsMouseCaptured) return;
            double halfThumb = dragTrack.Thumb.ActualWidth / 2;
            double travel = dragTrack.ActualWidth - halfThumb * 2;
            if (travel <= 0) return;
            double delta = (TranslatePoint(position, dragTrack).X - dragStartX) / travel * (Maximum - Minimum);
            if (dragTrack.IsDirectionReversed) delta = -delta;
            SetCurrentValue(ValueProperty, Math.Max(Minimum, Math.Min(Maximum, dragStartValue + delta)));
        }

        internal void EndPointerDrag()
        {
            dragTrack = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (BeginPointerDrag(e.GetPosition(this))) e.Handled = true;
            else base.OnPreviewMouseLeftButtonDown(e);
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            if (dragTrack == null) { base.OnPreviewMouseMove(e); return; }
            if (e.LeftButton == MouseButtonState.Pressed) ContinuePointerDrag(e.GetPosition(this));
            else EndPointerDrag();
            e.Handled = true;
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (dragTrack == null) { base.OnPreviewMouseLeftButtonUp(e); return; }
            ContinuePointerDrag(e.GetPosition(this));
            EndPointerDrag();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            dragTrack = null;
            base.OnLostMouseCapture(e);
        }
    }

    public sealed class PetWindow : Window
    {
        readonly PetSettings settings;
        readonly bool verify;
        WestieModel model;
        readonly Dictionary<string, WestieModel> models = new Dictionary<string, WestieModel>();
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Random random = new Random();
        readonly Grid design = new Grid { Width = 320, Height = 350 };
        readonly TextBlock bubbleText = new TextBlock();
        readonly Border bubble = new Border();
        readonly Popup dialogue = new Popup();
        readonly Grid dialogueShell = new Grid { IsHitTestVisible = false };
        readonly Polygon dialogueTail = new Polygon { IsHitTestVisible = false };
        readonly Border toolbar = new Border();
        readonly Popup quickActions = new Popup();
        readonly TextBlock effect = new TextBlock();
        readonly Canvas effects = new Canvas { IsHitTestVisible = false };
        readonly Ellipse shadow = new Ellipse();
        readonly Viewport3D viewport;
        readonly Border petHitArea = new Border();
        readonly SilhouetteHitArea pointerHitArea = new SilhouetteHitArea();
        Forms.NotifyIcon tray;
        Drawing.Icon trayIcon;
        Window home;
        ContextMenu petContextMenu;
        Viewport3D homePreview;
        TextBlock homeStatus;
        TextBlock homeTitle;
        TextBlock homeBreedDescription;
        TextBox homePetName;
        SizeSlider homeSize;
        bool updatingHomeSize;
        Button toolbarSleepButton, homeSleepButton, toolbarPetButton, toolbarHomeButton, homePetActionButton;
        ListBox breedChoice;
        readonly TextBlock[] companionNames = new TextBlock[2], companionDetails = new TextBlock[2];
        Forms.ToolStripMenuItem trayShow, trayHide, trayHome, trayRecover;
        Point[] westieHitShape;
        Point3D[] generatedHitPoints;
        byte[] generatedHitMask;
        readonly byte[] generatedHitCenters = new byte[314 * 268];
        bool hitFacesLeft;
        CheckBox startup;
        CheckBox roamOption;
        string mode = "idle";
        double stateStart, stateUntil, bubbleUntil = 9, nextAction = 22, lastTick;
        string frameStatsMode;
        int frameStatsCount;
        double frameStatsStart, frameStatsSum, frameStatsMax, frameStatsGapMax;
        double nextGeneratedFrame;
        double nextSleepingModelFrame;
        bool generatedRenderingAttached;
        double heading = 52, targetHeading = 52, walkDirection = -1;
        double toolbarHideAt;
        bool pressed, dragging, closing, menuOpen;
        bool manuallyHidden, fullscreenHidden;
        bool homeMoving;
        double homeMoveStarted;
        System.Windows.Interop.HwndSource homeSource;
        double nextFullscreenCheck;
        static readonly uint CurrentProcessId = (uint)Process.GetCurrentProcess().Id;
        bool lastCorgiRecovering;
        Point dragPoint;
        double dragLeft, dragTop;
        int affection, treats;
        public bool TestFailed { get; private set; }
        static readonly Brush Ink = Brush("#2B443D"), Muted = Brush("#5F6B63"), Sage = Brush("#4F7A64"), Paper = Brush("#FCFBF6");
        static readonly Brush TreatEffect = Brush("#C4A165"), HeartEffect = Brush("#D98D87");

        public PetWindow(PetSettings settings, bool verify, bool startQuietly = false, bool runSelfTest = true)
        {
            this.settings = settings; this.verify = verify;
            settings.Breed = PetSettings.ReadBreed(settings.Breed);
            model = new WestieModel(settings.Breed); models.Add(settings.Breed, model);
            affection = settings.Affection; treats = settings.Treats;
            Title = PetName + " · " + BreedName + "桌面宠物";
            Icon = HomeWindowIcon;
            Width = 320 * settings.Size; Height = 350 * settings.Size;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = settings.Topmost;
            // Automated render checks must not look like a frozen desktop pet.
            // Keep the live visual tree for rendering, but outside all monitors.
            if (verify)
            {
                ShowActivated = false;
                Left = SystemParameters.VirtualScreenLeft - Width - 100;
                Top = SystemParameters.VirtualScreenTop;
            }
            FontFamily = new FontFamily("Microsoft YaHei UI");
            UseLayoutRounding = true;
            Content = new Viewbox { Child = design, Stretch = Stretch.Uniform };

            // Only the visible dog and controls accept mouse input; the rest is transparent.
            shadow.Width = 210; shadow.Height = 27; shadow.HorizontalAlignment = HorizontalAlignment.Center;
            shadow.VerticalAlignment = VerticalAlignment.Top; shadow.Margin = new Thickness(0, 267, 0, 0);
            shadow.Fill = new RadialGradientBrush(Color.FromArgb(62, 36, 47, 40), Colors.Transparent);
            shadow.IsHitTestVisible = false; design.Children.Add(shadow);
            viewport = CreateViewport(model);
            // The Border owns all pointer gestures. Ray-testing the animated
            // ~200k-triangle model on every mouse move can starve those gestures.
            viewport.IsHitTestVisible = false;
            viewport.Width = 306; viewport.Height = 260;
            viewport.HorizontalAlignment = HorizontalAlignment.Center;
            viewport.VerticalAlignment = VerticalAlignment.Top;
            viewport.Cursor = Cursors.Hand;
            // A nearly transparent 2D input surface prevents fine fur and 3D backfaces
            // from passing pointer input through the layered desktop window.
            petHitArea.Width = 306; petHitArea.Height = 260; petHitArea.CornerRadius = new CornerRadius(65);
            petHitArea.HorizontalAlignment = HorizontalAlignment.Center; petHitArea.VerticalAlignment = VerticalAlignment.Top;
            petHitArea.Margin = new Thickness(0, 40, 0, 0); petHitArea.Cursor = Cursors.Hand;
            petHitArea.Background = Brushes.Transparent; petHitArea.IsHitTestVisible = false;
            petHitArea.Child = viewport; design.Children.Add(petHitArea);
            pointerHitArea.Width = 306; pointerHitArea.Height = 260;
            pointerHitArea.HorizontalAlignment = HorizontalAlignment.Center; pointerHitArea.VerticalAlignment = VerticalAlignment.Top;
            pointerHitArea.Margin = new Thickness(0, 40, 0, 0); pointerHitArea.Cursor = Cursors.Hand;
            westieHitShape = new[] {
                new Point(28,180), new Point(34,151), new Point(46,132), new Point(63,122), new Point(88,123),
                new Point(108,130), new Point(137,122), new Point(162,111), new Point(183,100), new Point(194,78),
                new Point(202,48), new Point(213,34), new Point(225,54), new Point(231,82), new Point(247,70),
                new Point(263,79), new Point(276,97), new Point(274,119), new Point(261,141), new Point(251,165),
                new Point(250,195), new Point(260,220), new Point(251,239), new Point(226,241), new Point(208,230),
                new Point(194,208), new Point(177,206), new Point(166,230), new Point(151,242), new Point(126,239),
                new Point(110,228), new Point(94,213), new Point(76,222), new Point(55,218), new Point(42,205)
            };
            UpdateBreedHitArea();
            design.Children.Add(pointerHitArea);
            pointerHitArea.MouseLeftButtonDown += BeginDrag;
            pointerHitArea.MouseMove += MoveDrag;
            pointerHitArea.MouseLeftButtonUp += EndDrag;
            pointerHitArea.LostMouseCapture += delegate { pressed = false; dragging = false; };
            pointerHitArea.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { OpenMenu(); e.Handled = true; };
            pointerHitArea.MouseWheel += delegate(object s, MouseWheelEventArgs e) { ChangeSize(settings.Size + (e.Delta > 0 ? .1 : -.1)); e.Handled = true; };

            bubble.Background = Paper; bubble.CornerRadius = new CornerRadius(17);
            bubble.BorderBrush = Brush("#E4E7DE"); bubble.BorderThickness = new Thickness(1);
            bubble.Padding = new Thickness(15, 10, 15, 10); bubble.MaxWidth = 286;
            bubble.HorizontalAlignment = HorizontalAlignment.Center; bubble.VerticalAlignment = VerticalAlignment.Top;
            bubble.IsHitTestVisible = false;
            bubble.Margin = new Thickness(0, 0, 0, 14);
            bubbleText.Text = "你好呀，我是" + PetName + "。右键看看我的小窝！";
            bubbleText.FontSize = 14; bubbleText.Foreground = Ink; bubbleText.TextWrapping = TextWrapping.Wrap;
            TextOptions.SetTextFormattingMode(bubbleText, TextFormattingMode.Display);
            bubble.Child = bubbleText;
            // Dialogue lives outside the scaled model, so its text and padding stay readable.
            dialogueTail.Fill = Paper; dialogueTail.Stroke = bubble.BorderBrush; dialogueTail.StrokeThickness = 1;
            dialogueTail.Width = 20; dialogueTail.Height = 15; dialogueTail.Stretch = Stretch.Fill;
            dialogueTail.HorizontalAlignment = HorizontalAlignment.Left; dialogueTail.VerticalAlignment = VerticalAlignment.Top;
            dialogueShell.Children.Add(dialogueTail); dialogueShell.Children.Add(bubble);
            dialogue.Child = dialogueShell; dialogue.PlacementTarget = this;
            dialogue.Placement = PlacementMode.Relative; dialogue.StaysOpen = true;
            dialogue.AllowsTransparency = true; dialogue.IsHitTestVisible = false;
            dialogue.Focusable = false;
            LocationChanged += delegate { PositionDialogue(); };
            SizeChanged += delegate { PositionDialogue(); };

            effects.Width = 320; effects.Height = 350;
            effect.FontFamily = new FontFamily("Segoe UI Symbol"); effect.FontSize = 29;
            effect.Foreground = Brush("#D98D87"); effect.Text = "♥"; effect.Visibility = Visibility.Hidden;
            Canvas.SetLeft(effect, 222); Canvas.SetTop(effect, 100); effects.Children.Add(effect);
            design.Children.Add(effects);

            toolbar.CornerRadius = new CornerRadius(19); toolbar.Background = Brush("#ECF1E9");
            toolbar.BorderBrush = Brush("#D6E0D2"); toolbar.BorderThickness = new Thickness(1);
            toolbar.Padding = new Thickness(5, 3, 5, 3); toolbar.HorizontalAlignment = HorizontalAlignment.Center;
            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal };
            toolbarPetButton = SmallButton("摸摸", "摸摸" + PetName + " (空格)", delegate { Act("pet"); });
            actions.Children.Add(toolbarPetButton);
            actions.Children.Add(SmallButton("喂食", "给一块小饼干 (F)", delegate { Act("feed"); }));
            actions.Children.Add(SmallButton("玩球", "一起玩球 (B)", delegate { Act("play"); }));
            toolbarSleepButton = SmallButton("睡觉", "睡觉 / 叫醒 (S)", delegate { Act(mode == "sleep" ? "wake" : "sleep"); });
            actions.Children.Add(toolbarSleepButton);
            toolbarHomeButton = SmallButton("小窝", "打开" + PetName + "的小窝", ShowHome);
            actions.Children.Add(toolbarHomeButton);
            foreach (Button button in actions.Children) { button.MinWidth = 50; button.MinHeight = 34; }
            toolbar.Child = actions;
            // A separate popup keeps its hit area and text size even at the smallest pet size.
            // The grace period lets the pointer cross transparent space to the buttons.
            quickActions.Child = toolbar; quickActions.PlacementTarget = this;
            quickActions.Placement = PlacementMode.Bottom; quickActions.StaysOpen = true;
            quickActions.AllowsTransparency = true;
            MouseEnter += delegate { ShowQuickActions(); };
            MouseLeave += delegate { toolbarHideAt = clock.Elapsed.TotalSeconds + 1.5; };
            toolbar.MouseEnter += delegate { toolbarHideAt = double.PositiveInfinity; };
            toolbar.MouseLeave += delegate { toolbarHideAt = clock.Elapsed.TotalSeconds + 1.5; };
            toolbar.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            { if (e.Key == Key.Escape) { quickActions.IsOpen = false; e.Handled = true; } };
            KeyDown += HandleKey;
            Loaded += delegate
            {
                if (!verify) PositionInitially();
                TraceState("loaded");
                if (verify)
                {
                    if (runSelfTest) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(SelfTest));
                }
                else { CreateTray(); timer.Start(); UpdateRenderingSubscription(); if (!startQuietly) ShowHome(); UpdateDialogue(); }
            };
            timer.Interval = TimeSpan.FromMilliseconds(model.GeneratedPet != null ? 33 : model.CorgiPet != null ? 83 : 56);
            timer.Tick += Tick;
            Closing += delegate
            {
                TraceState("closing");
                closing = true; timer.Stop(); UpdateRenderingSubscription();
                if (petContextMenu != null) { petContextMenu.IsOpen = false; petContextMenu = null; }
                quickActions.IsOpen = false;
                dialogue.IsOpen = false;
                if (home != null) home.Close();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (trayIcon != null) trayIcon.Dispose();
                if (!verify) SaveSettings();
            };
        }

        internal static Rect DialogueBounds(Rect pet, Size size, Rect area)
        {
            const double gap = 8;
            double left = Math.Max(area.Left + 6, Math.Min(pet.Left + pet.Width * .75 - size.Width * .6,
                area.Right - 6 - size.Width));
            double top = pet.Top - size.Height - gap;
            // At the top edge, put the entire bubble below the dog instead of over its face.
            if (top < area.Top + 6) top = pet.Bottom + gap;
            return new Rect(new Point(left, top), size);
        }

        Rect VisibleDogBounds()
        {
            OrthographicCamera camera = (OrthographicCamera)viewport.Camera;
            Vector3D forward = camera.LookDirection; forward.Normalize();
            Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection); right.Normalize();
            Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
            Rect3D modelBounds = model.DogBounds;
            Rect projected = Rect.Empty;
            double pixels = viewport.ActualWidth / camera.Width;
            for (int corner = 0; corner < 8; corner++)
            {
                Point3D point = new Point3D(modelBounds.X + ((corner & 1) == 0 ? 0 : modelBounds.SizeX),
                    modelBounds.Y + ((corner & 2) == 0 ? 0 : modelBounds.SizeY),
                    modelBounds.Z + ((corner & 4) == 0 ? 0 : modelBounds.SizeZ));
                Vector3D delta = point - camera.Position;
                projected.Union(new Point(viewport.ActualWidth / 2 + Vector3D.DotProduct(delta, right) * pixels,
                    viewport.ActualHeight / 2 - Vector3D.DotProduct(delta, up) * pixels));
            }
            return viewport.TransformToAncestor(this).TransformBounds(projected);
        }

        void PositionDialogue()
        {
            if (!dialogue.IsOpen) return;
            // Measure the text directly; a previous popup layout must not retain extra blank space.
            bubbleText.Measure(new Size(254, double.PositiveInfinity));
            double width = bubbleText.DesiredSize.Width + 32, height = bubbleText.DesiredSize.Height + 36;
            bubble.Width = width; bubble.Height = height - 14;
            Rect pet = VisibleDogBounds();
            Point mouth = petHitArea.TransformToAncestor(this).Transform(new Point(235, 140));
            if (model.CorgiPet != null)
            {
                OrthographicCamera camera = (OrthographicCamera)viewport.Camera;
                Vector3D forward = camera.LookDirection; forward.Normalize();
                Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection); right.Normalize();
                Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
                Vector3D delta = model.CorgiPet.Mouth - camera.Position;
                double pixels = 306 / camera.Width;
                mouth = viewport.TransformToAncestor(this).Transform(new Point(
                    153 + Vector3D.DotProduct(delta, right) * pixels,
                    130 - Vector3D.DotProduct(delta, up) * pixels));
            }
            Rect area = CurrentArea();
            Rect bounds = DialogueBounds(new Rect(Left + pet.Left, Top + pet.Top, pet.Width, pet.Height),
                new Size(width, height), area);
            double offset = bounds.Left - Left;
            bool below = bounds.Top > Top + pet.Bottom;
            bubble.Margin = below ? new Thickness(0, 14, 0, 0) : new Thickness(0, 0, 0, 14);
            double tip = Math.Max(18, Math.Min(width - 18, mouth.X - offset));
            dialogueShell.Width = width; dialogueShell.Height = height;
            dialogueTail.Margin = new Thickness(tip - 10, below ? 0 : height - 15, 0, 0);
            dialogueTail.Points = below
                ? new PointCollection { new Point(0, 15), new Point(10, 0), new Point(20, 15) }
                : new PointCollection { new Point(0, 0), new Point(10, 15), new Point(20, 0) };
            // WPF popups need an offset change to follow a moving owner window.
            dialogue.HorizontalOffset = offset + .01;
            dialogue.HorizontalOffset = offset;
            dialogue.VerticalOffset = bounds.Top - Top;
        }

        void UpdateDialogue()
        {
            bool visible = !verify && !closing && IsLoaded && bubble.Visibility == Visibility.Visible;
            if (dialogue.IsOpen == visible) return;
            dialogue.IsOpen = visible;
            PositionDialogue();
        }

        void ShowQuickActions()
        {
            if (verify || !IsLoaded || closing || pressed || menuOpen || (home != null && home.IsMouseOver)) return;
            toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            // Position in window coordinates so the Viewbox does not scale the offset again.
            Rect petBounds = pointerHitArea.TransformToAncestor(this).TransformBounds(new Rect(pointerHitArea.RenderSize));
            quickActions.PlacementRectangle = petBounds;
            quickActions.HorizontalOffset = (petBounds.Width - toolbar.DesiredSize.Width) / 2;
            quickActions.VerticalOffset = -8 * settings.Size;
            quickActions.IsOpen = true;
            toolbarHideAt = clock.Elapsed.TotalSeconds + 1.5;
        }

        bool PointerInQuickActionArea()
        {
            if (!quickActions.IsOpen || !toolbar.IsVisible) return false;
            PresentationSource source = PresentationSource.FromVisual(toolbar);
            if (source == null) return false;
            Matrix fromDevice = source.CompositionTarget.TransformFromDevice;
            Point start = fromDevice.Transform(toolbar.PointToScreen(new Point(0, 0)));
            Point end = fromDevice.Transform(toolbar.PointToScreen(new Point(toolbar.ActualWidth, toolbar.ActualHeight)));
            Rect area = Rect.Union(new Rect(Left, Top, Width, Height), new Rect(start, end));
            area.Inflate(8, 8);
            return area.Contains(CursorPosition());
        }

        static Color BrushColor(string value) { return (Color)ColorConverter.ConvertFromString(value); }
        static Brush Brush(string value) { var b = new SolidColorBrush(BrushColor(value)); b.Freeze(); return b; }
        static readonly ImageSource HomeWindowIcon = LoadEmbeddedImage("WestiePet.HomeIcon");
        static readonly ImageSource WestiePortrait = LoadEmbeddedImage("WestiePet.CompanionWestie");
        static readonly ImageSource CorgiPortrait = LoadEmbeddedImage("WestiePet.CompanionCorgi");
        static ImageSource LoadEmbeddedImage(string resource)
        {
            using (Stream stream = typeof(PetWindow).Assembly.GetManifestResourceStream(resource))
            {
                if (stream == null) return null;
                BitmapFrame icon = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                icon.Freeze();
                return icon;
            }
        }
        public static Viewport3D CreateViewport(WestieModel dog)
        {
            Viewport3D view = new Viewport3D { IsHitTestVisible = false };
            view.Camera = new OrthographicCamera(new Point3D(0, 1.76, 6), new Vector3D(0, -.66, -6), new Vector3D(0, 1, 0), 2.95);
            view.Children.Add(new ModelVisual3D { Content = dog.Scene });
            RenderOptions.SetEdgeMode(view, EdgeMode.Unspecified);
            return view;
        }
        static Button SmallButton(string text, string tip, Action action)
        {
            Button b = new Button { Content = text, ToolTip = tip, FontSize = 14, Foreground = Ink,
                Padding = new Thickness(10, 5, 10, 5), Cursor = Cursors.Hand,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            b.Template = ButtonTemplate();
            b.Click += delegate { action(); }; return b;
        }
        static ControlTemplate ButtonTemplate()
        {
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Button.PaddingProperty));
            border.AppendChild(content);
            ControlTemplate t = new ControlTemplate(typeof(Button)); t.VisualTree = border;
            Trigger hover = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Button.BackgroundProperty, Brush("#DCE6D7"))); t.Triggers.Add(hover);
            Trigger down = new Trigger { Property = Button.IsPressedProperty, Value = true };
            down.Setters.Add(new Setter(Button.OpacityProperty, .65)); t.Triggers.Add(down);
            return t;
        }

        public static Point ClampToWorkArea(double left, double top, double width, double height, Rect area)
        {
            return new Point(Math.Max(area.Left, Math.Min(left, area.Right - width)), Math.Max(area.Top, Math.Min(top, area.Bottom - height)));
        }
        Rect CurrentArea()
        {
            Forms.Screen screen = Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            Drawing.Rectangle a = screen.WorkingArea;
            PresentationSource source = PresentationSource.FromVisual(this);
            Matrix fromDevice = source == null ? Matrix.Identity : source.CompositionTarget.TransformFromDevice;
            Point p = fromDevice.Transform(new Point(a.Left, a.Top));
            Point end = fromDevice.Transform(new Point(a.Right, a.Bottom));
            return new Rect(p, end);
        }
        void PositionInitially()
        {
            Rect area = CurrentArea();
            double left = double.IsNaN(settings.Left) ? area.Right - Width - 70 : settings.Left;
            double top = double.IsNaN(settings.Top) ? area.Bottom - Height - 10 : settings.Top;
            // Saved positions may belong to a monitor that has since been disconnected.
            bool onScreen = false;
            foreach (Forms.Screen monitor in Forms.Screen.AllScreens)
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                Matrix matrix = src == null ? Matrix.Identity : src.CompositionTarget.TransformFromDevice;
                Point p = matrix.Transform(new Point(monitor.WorkingArea.Left, monitor.WorkingArea.Top));
                Point q = matrix.Transform(new Point(monitor.WorkingArea.Right, monitor.WorkingArea.Bottom));
                if (new Rect(p, q).Contains(new Point(left + Width / 2, top + Height / 2))) { onScreen = true; break; }
            }
            if (!onScreen) { left = area.Right - Width - 70; top = area.Bottom - Height - 10; }
            Left = left; Top = top; ClampPosition();
        }
        void ClampPosition()
        {
            Point point = ClampToWorkArea(Left, Top, Width, Height, CurrentArea()); Left = point.X; Top = point.Y;
        }
        Point CursorPosition()
        {
            Drawing.Point p = Forms.Cursor.Position;
            PresentationSource src = PresentationSource.FromVisual(this);
            return src.CompositionTarget.TransformFromDevice.Transform(new Point(p.X, p.Y));
        }
        void BeginDrag(object sender, MouseButtonEventArgs e)
        {
            quickActions.IsOpen = false;
            pressed = true; dragging = false; dragPoint = PointerPosition(e); dragLeft = Left; dragTop = Top;
            pointerHitArea.CaptureMouse(); e.Handled = true;
            TraceState("pointer-down");
        }
        void MoveDrag(object sender, MouseEventArgs e)
        {
            if (!pressed) return;
            if (e.LeftButton != MouseButtonState.Pressed) { FinishPointerInteraction(PointerPosition(e)); return; }
            UpdateDragPosition(PointerPosition(e));
        }
        Point PointerPosition(MouseEventArgs e)
        {
            Point position = e.GetPosition(this);
            return new Point(Left + position.X, Top + position.Y);
        }
        void UpdateDragPosition(Point position)
        {
            Vector delta = position - dragPoint;
            if (!dragging && delta.Length > 4) { dragging = true; Say("被你抱起来啦～", 2); }
            if (dragging) { Left = dragLeft + delta.X; Top = dragTop + delta.Y; }
        }
        void EndDrag(object sender, MouseButtonEventArgs e)
        {
            if (!pressed) return;
            FinishPointerInteraction(PointerPosition(e)); e.Handled = true;
        }
        void FinishPointerInteraction(Point? releasePosition = null)
        {
            // WPF can coalesce mouse moves while the animated mesh is rendering.
            // A short drag may arrive as down/up only: use the release position
            // before deciding whether this gesture was a click or a drag.
            UpdateDragPosition(releasePosition ?? CursorPosition());
            bool moved = dragging; pressed = false; dragging = false; pointerHitArea.ReleaseMouseCapture();
            TraceState(moved ? "drag-finished" : "pointer-up");
            if (moved) { ClampPosition(); SetState("idle", 0); nextAction = clock.Elapsed.TotalSeconds + 20; SaveSettings(); }
            else Act("pet");
            ShowQuickActions();
        }
        void ChangeSize(double size, bool save = true)
        {
            quickActions.IsOpen = false;
            double oldHeight = Height, oldWidth = Width;
            settings.Size = Math.Round(PetSettings.ClampSize(size), 2);
            Width = 320 * settings.Size; Height = 350 * settings.Size;
            Left -= (Width - oldWidth) / 2; Top -= Height - oldHeight;
            ClampPosition();
            if (homeSize != null && homeSize.Value != settings.Size)
            {
                updatingHomeSize = true;
                try { homeSize.Value = settings.Size; }
                finally { updatingHomeSize = false; }
            }
            if (save) SaveSettings();
        }
        void SaveSettings()
        {
            settings.Left = Left; settings.Top = Top;
            settings.Affection = affection; settings.Treats = treats;
            if (!verify) settings.Save();
        }
        string PetName { get { return settings.Name; } }
        string BreedName { get { return settings.Breed == "corgi" ? "柯基" : "西高地"; } }
        string ModelDescription { get { return model.IsPreRendered ? "喜欢摸摸、点心和一起玩球。" : "喜欢摸摸、小饼干，也可以自由散步。"; } }

        void CommitHomeName()
        {
            if (homePetName == null) return;
            settings.Name = PetSettings.ReadName(homePetName.Text, PetSettings.DefaultName(settings.Breed));
            homePetName.Text = settings.Name;
        }

        void UpdateActionLabels()
        {
            string label = mode == "sleep" ? "叫醒" : "睡觉";
            if (toolbarSleepButton != null) toolbarSleepButton.Content = label;
            if (homeSleepButton != null) homeSleepButton.Content = label;
        }

        void RefreshNameSurfaces()
        {
            Title = PetName + " · " + BreedName + "桌面宠物";
            if (tray != null) tray.Text = Title;
            if (home != null) home.Title = PetName + "的小窝";
            if (homeTitle != null) homeTitle.Text = PetName + "的小窝";
            if (homePetName != null) homePetName.Text = PetName;
            if (trayShow != null) trayShow.Text = "显示" + PetName;
            if (trayHide != null) trayHide.Text = "暂时隐藏" + PetName;
            if (trayHome != null) trayHome.Text = "打开" + PetName + "的小窝";
            if (trayRecover != null) trayRecover.Text = "找回" + PetName;
            if (toolbarPetButton != null) toolbarPetButton.ToolTip = "摸摸" + PetName + " (空格)";
            if (toolbarHomeButton != null) toolbarHomeButton.ToolTip = "打开" + PetName + "的小窝";
            if (homePetActionButton != null) homePetActionButton.ToolTip = "摸摸" + PetName;
            if (bubbleText != null && bubbleText.Text.StartsWith("你好呀，我是", StringComparison.Ordinal))
                bubbleText.Text = "你好呀，我是" + PetName + "。右键看看我的小窝！";
            if (homeStatus != null) homeStatus.Text = StatusText();
            RefreshCompanionCards();
        }

        void RefreshCompanionCards()
        {
            if (breedChoice == null) return;
            for (int index = 0; index < 2; index++)
            {
                string breed = index == 1 ? "corgi" : "westie";
                string name = PetSettings.ReadName(settings.ProfileForBreed(breed).Name, PetSettings.DefaultName(breed));
                string kind = index == 1 ? "柯基" : "西高地";
                if (companionNames[index] != null) companionNames[index].Text = name;
                if (companionDetails[index] != null)
                    companionDetails[index].Text = kind + (settings.Breed == breed ? " · 陪伴中" : "");
                ListBoxItem card = breedChoice.Items[index] as ListBoxItem;
                if (card != null)
                {
                    card.ToolTip = name + " · " + kind;
                    System.Windows.Automation.AutomationProperties.SetName(card, name + " · " + kind);
                }
            }
        }

        void RefreshPartnerUi()
        {
            RefreshNameSurfaces();
            if (breedChoice != null) breedChoice.SelectedIndex = settings.Breed == "corgi" ? 1 : 0;
            if (homeBreedDescription != null) homeBreedDescription.Text = ModelDescription;
            RefreshRoamingOption();
            UpdateActionLabels();
        }

        void RefreshRoamingOption()
        {
            if (roamOption == null) return;
            roamOption.Visibility = model.IsPreRendered ? Visibility.Collapsed : Visibility.Visible;
            roamOption.IsEnabled = !model.IsPreRendered;
            roamOption.IsChecked = settings.Roam && !model.IsPreRendered;
        }

        void SetRoaming(bool enabled)
        {
            if (model.IsPreRendered) return;
            settings.Roam = enabled;
            if (!enabled && mode == "walk") SetState("idle", 0);
            RefreshRoamingOption();
            SaveSettings();
        }

        internal void SwitchBreed(string breed)
        {
            breed = PetSettings.ReadBreed(breed);
            CommitHomeName();
            settings.Affection = affection; settings.Treats = treats;
            settings.Breed = breed;
            affection = settings.Affection; treats = settings.Treats;
            if (model.Breed != breed)
            {
                WestieModel next;
                if (!models.TryGetValue(breed, out next))
                { next = new WestieModel(breed); models.Add(breed, next); }
                double now = clock.Elapsed.TotalSeconds;
                next.Heading.Angle = heading; next.WalkingPaused = model.WalkingPaused;
                next.BeginAction(mode);
                // Settle the new skin into the current pose before it becomes visible.
                // UI state and the interaction clock continue without a restart.
                double age = Math.Max(0, now - stateStart);
                if (next.GeneratedPet != null) next.GeneratedPet.Settle(now, mode, age, heading, next.WalkingPaused);
                next.Animate(now, mode, age);
                model = next;
                if (model.IsPreRendered && !double.IsPositiveInfinity(stateUntil) && model.TimedActionDuration > 0)
                    stateUntil = stateStart + model.TimedActionDuration;
                if (model.IsPreRendered && mode == "walk") { SetState("idle", 0); heading = targetHeading = 52; model.Heading.Angle = 52; }
                ((ModelVisual3D)viewport.Children[0]).Content = model.Scene;
                ((OrthographicCamera)viewport.Camera).Width = 2.95;
                if (homePreview != null) ((ModelVisual3D)homePreview.Children[0]).Content = model.Scene;
                if (homePreview != null) ((OrthographicCamera)homePreview.Camera).Width = model.IsPreRendered ? 3.20 : 3.50;
            }
            UpdateBreedHitArea();
            RefreshPartnerUi();
            if (!verify) SaveSettings();
            PositionDialogue();
            UpdateRenderingSubscription();
        }

        void UpdateBreedHitArea()
        {
            hitFacesLeft = heading < 0;
            generatedHitPoints = null; generatedHitMask = null;
            if (model.GeneratedPet != null) { UpdateGeneratedHitArea(); return; }
            if (!model.IsPreRendered) { pointerHitArea.SetAlphaHit(null); pointerHitArea.SetShape(westieHitShape); return; }
            pointerHitArea.SetAlphaHit(delegate(Point point) {
                // Invert the orthographic camera onto the artwork's z=0 plane.
                // Sampling the cached bitmap alpha keeps desktop clicks cheap.
                OrthographicCamera camera = (OrthographicCamera)viewport.Camera;
                double pixels = 306 / camera.Width;
                Vector3D forward = camera.LookDirection; forward.Normalize();
                Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection); right.Normalize();
                Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
                double x = camera.Position.X + (point.X - 153) / pixels;
                double y = (130 - point.Y) / pixels + Vector3D.DotProduct((Vector3D)camera.Position, up);
                y /= up.Y;
                return model.ArtworkHitTest(x, y);
            });
        }

        void UpdateGeneratedHitArea()
        {
            GeneratedWestie pet = model.GeneratedPet;
            if (pet == null) return;
            // Rasterize a sparse set of actual, already-skinned surface points.
            // This path never asks WPF to synchronously render the whole dog.
            // Reusable buffers also avoid allocating a bitmap/pose cache per tick.
            if (generatedHitPoints == null || generatedHitPoints.Length != pet.HitPointCount)
            {
                generatedHitPoints = new Point3D[pet.HitPointCount];
                generatedHitMask = new byte[306 * 260];
                byte[] hitMask = generatedHitMask;
                pointerHitArea.SetAlphaHit(delegate(Point point) {
                    int x = (int)Math.Floor(point.X), y = (int)Math.Floor(point.Y);
                    return x >= 0 && x < 306 && y >= 0 && y < 260 && hitMask[y * 306 + x] != 0;
                });
            }
            Array.Clear(generatedHitMask, 0, generatedHitMask.Length);
            Array.Clear(generatedHitCenters, 0, generatedHitCenters.Length);
            pet.CopyHitPoints(generatedHitPoints);
            OrthographicCamera camera = (OrthographicCamera)viewport.Camera;
            Vector3D forward = camera.LookDirection; forward.Normalize();
            Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection); right.Normalize();
            Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
            double pixels = 306 / camera.Width;
            foreach (Point3D point in generatedHitPoints)
            {
                Vector3D delta = point - camera.Position;
                int x = (int)Math.Floor(153 + Vector3D.DotProduct(delta, right) * pixels);
                int y = (int)Math.Floor(130 - Vector3D.DotProduct(delta, up) * pixels);
                // Many surface vertices project onto the same pixel. A disk
                // is idempotent, so stamp each center only once per frame.
                if (x < -4 || x >= 310 || y < -4 || y >= 264) continue;
                int center = (y + 4) * 314 + x + 4;
                if (generatedHitCenters[center] != 0) continue;
                generatedHitCenters[center] = 1;
                // A small disk bridges surface-sample spacing, including thin
                // fur edges, while preserving the gaps between moving legs.
                for (int dy = -4; dy <= 4; dy++)
                {
                    int py = y + dy;
                    if (py < 0 || py >= 260) continue;
                    int half = Math.Abs(dy) == 4 ? 0 : Math.Abs(dy) == 3 ? 2 : Math.Abs(dy) == 0 ? 4 : 3;
                    int first = Math.Max(0, x - half), last = Math.Min(305, x + half), row = py * 306;
                    for (int px = first; px <= last; px++) generatedHitMask[row + px] = 1;
                }
            }
        }
        void Say(string text, double seconds)
        {
            bubbleText.Text = text; bubble.Visibility = Visibility.Visible; bubbleUntil = clock.Elapsed.TotalSeconds + seconds;
            UpdateDialogue(); PositionDialogue();
        }
        void SetState(string state, double seconds)
        {
            mode = state; stateStart = clock.Elapsed.TotalSeconds;
            model.BeginAction(state);
            if (seconds > 0 && model.CorgiPet != null && model.TimedActionDuration > 0)
                seconds = model.TimedActionDuration;
            stateUntil = seconds <= 0 ? double.PositiveInfinity : stateStart + seconds;
            targetHeading = state == "play" && model.GeneratedPet != null ? heading
                : state == "walk" ? (walkDirection < 0 ? -68 : 68) : 52;
            if (homeStatus != null) homeStatus.Text = StatusText();
            UpdateActionLabels();
            nextGeneratedFrame = 0;
            nextSleepingModelFrame = 0;
            UpdateRenderingSubscription();
        }
        string StatusText()
        {
            string state = mode == "sleep" ? "正在做一个饼干味的梦" : mode == "walk" ? "正在认真巡视桌面" : mode == "feed" ? "咔嚓咔嚓，真好吃" : mode == "play" ? "今天也要开心玩耍" : mode == "pet" ? "被摸摸了，心情很好" : "今天也在这里陪你";
            if (model.CorgiPet != null && model.CorgiPet.IsRecovering) state = "正在伸个懒腰，醒来再陪你";
            return PetName + " · " + state + "\n摸摸 " + affection + " 次  ·  小饼干 " + treats + " 块";
        }
        void Act(string action)
        {
            nextAction = clock.Elapsed.TotalSeconds + 22;
            if (action == "pet") { if (affection < int.MaxValue) affection++; SaveSettings(); SetState("pet", 3.6); Say(new[] { "嘿嘿，再摸一下嘛。", "最喜欢和你待在一起了。", "尾巴已经藏不住开心啦！" }[random.Next(3)], 3.6); }
            else if (action == "feed") { if (treats < int.MaxValue) treats++; SaveSettings(); SetState("feed", 4.5); Say("咔嚓咔嚓……小饼干真好吃！", 4.5); }
            else if (action == "play") { SetState("play", 6); Say("接住！这次换你来捡球～", 5); }
            else if (action == "sleep") { SetState("sleep", 0); Say("我眯一会儿，你忙你的。 z Z", 5); }
            else if (action == "wake") { SetState("idle", 0); Say("醒啦！今天有什么好玩的？", 4); }
            else if (action == "walk") {
                if (model.IsPreRendered) { Say("柯基还不能散步。", 4); return; }
                walkDirection = random.Next(2) == 0 ? -1 : 1; SetState("walk", 6); Say("出发，巡视一下我的领地！", 3); }
            if (homeStatus != null) homeStatus.Text = StatusText();
        }
        internal static double AdvanceWalk(double left, ref double direction, double distance, double minimum, double maximum)
        {
            if (maximum <= minimum) return minimum;
            double next = left + direction * distance;
            // Bounce only against the edge being approached. A clamped position
            // at the opposite edge must not reverse direction again next frame.
            if (direction < 0 && next <= minimum) { direction = 1; return minimum; }
            if (direction > 0 && next >= maximum) { direction = -1; return maximum; }
            return Math.Max(minimum, Math.Min(maximum, next));
        }

        void UpdateRenderingSubscription()
        {
            bool required = !verify && !closing && IsLoaded && IsVisible && !homeMoving && UsesSmoothRendering;
            if (required == generatedRenderingAttached) return;
            generatedRenderingAttached = required;
            if (required) CompositionTarget.Rendering += RenderGeneratedFrame;
            else CompositionTarget.Rendering -= RenderGeneratedFrame;
        }

        void RenderGeneratedFrame(object sender, EventArgs e)
        {
            if (!closing && IsVisible && !homeMoving && UsesSmoothRendering
                && clock.Elapsed.TotalSeconds >= nextGeneratedFrame) Tick(sender, e);
        }

        bool UsesSmoothRendering { get { return model.GeneratedPet != null || model.CorgiPet != null; } }

        void Tick(object sender, EventArgs e)
        {
            long frameStarted = Stopwatch.GetTimestamp();
            if (Program.OpenRequested != null && Program.OpenRequested.WaitOne(0)) ShowHome();
            double t = clock.Elapsed.TotalSeconds;
            if (settings.AutoHideFullscreen && t >= nextFullscreenCheck)
            {
                // Visibility is a service check, not a per-render operation.
                // Keep polling while hidden so leaving fullscreen restores us.
                nextFullscreenCheck = t + .20;
                bool covered = IsAnotherProcessFullscreen();
                if (covered != fullscreenHidden) { fullscreenHidden = covered; ApplyPetVisibility(); }
            }
            else if (!settings.AutoHideFullscreen && fullscreenHidden) { fullscreenHidden = false; ApplyPetVisibility(); }
            if (!IsVisible) { timer.Interval = TimeSpan.FromMilliseconds(350); return; }
            if (homeMoving) { timer.Interval = TimeSpan.FromMilliseconds(100); return; }
            double gap = t - lastTick;
            if (UsesSmoothRendering)
            {
                // Display callbacks and the service timer share one deadline.
                // No duplicate updates or bursts after a delayed frame.
                if (t < nextGeneratedFrame || (lastTick > 0 && gap < .020)) return;
                nextGeneratedFrame = (Math.Floor(t * 30) + 1) / 30.0;
            }
            if (lastTick > 0 && gap > 2) TraceState("dispatcher-delay-seconds=" + gap.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            double dt = Math.Min(.08, gap); lastTick = t;
            if (t >= nextHeartbeat) { nextHeartbeat = t + 30; TraceState("heartbeat"); }
            if (pressed && (Forms.Control.MouseButtons & Forms.MouseButtons.Left) == Forms.MouseButtons.None)
                FinishPointerInteraction();
            // Moving a layered window already repaints its retained visual.
            // Keep the held pose stable and let input move it without also
            // skinning/uploading the dog on each animation callback.
            if (dragging) return;
            if (!pressed && t >= stateUntil) SetState("idle", 0);
            if (!pressed && IsMouseOver && !quickActions.IsOpen) ShowQuickActions();
            if (quickActions.IsOpen)
            {
                if (PointerInQuickActionArea() || toolbar.IsMouseCaptureWithin)
                    toolbarHideAt = t + 1.5;
                else if (t >= toolbarHideAt) quickActions.IsOpen = false;
            }
            bool blocked = pressed || IsMouseOver || quickActions.IsOpen || (home != null && home.IsVisible);
            double nextWalkLeft = double.NaN;
            if (mode == "walk" && !blocked && !model.IsPreRendered)
            {
                Rect area = CurrentArea();
                double minimum = area.Left + 5, maximum = area.Right - Width - 5;
                if (maximum <= minimum)
                {
                    SetState("idle", 0); nextAction = t + 24;
                }
                else
                {
                    nextWalkLeft = AdvanceWalk(Left, ref walkDirection, 27 * dt, minimum, maximum);
                    targetHeading = walkDirection < 0 ? -68 : 68;
                }
            }
            if (settings.Roam && mode == "idle" && !blocked && !model.IsPreRendered && t > nextAction)
            {
                nextAction = t + 24 + random.Next(18);
                walkDirection = random.Next(2) == 0 ? -1 : 1; SetState("walk", 4 + random.Next(5));
            }
            double turn = (targetHeading - heading) * (1 - Math.Exp(-dt * 4));
            heading += Math.Max(-70 * dt, Math.Min(70 * dt, turn)); model.Heading.Angle = heading;
            if (settings.Breed == "corgi" && hitFacesLeft != (heading < 0)) UpdateBreedHitArea();
            double attentionX, attentionY;
            if (home != null && home.IsVisible && homePreview != null)
            {
                Point cursor = Mouse.GetPosition(homePreview);
                attentionX = (cursor.X - homePreview.ActualWidth * .63) / 170;
                attentionY = (homePreview.ActualHeight * .43 - cursor.Y) / 180;
            }
            else
            {
                Point cursor = CursorPosition();
                attentionX = (cursor.X - Left - Width * .63) / (Width * 1.5);
                attentionY = (Top + Height * .45 - cursor.Y) / (Height * 1.5);
            }
            double proximity = Math.Max(0, Math.Min(1, 1.45 - Math.Sqrt(attentionX * attentionX + attentionY * attentionY) * .55));
            model.LookAt(attentionX, attentionY, proximity);
            model.WalkingPaused = blocked && mode == "walk";
            // Descent and wake remain at 30 Hz. Only the settled sleeping mesh
            // slows down; the light overlay keeps moving at the UI cadence.
            bool settledSleep = model.GeneratedPet != null && mode == "sleep"
                && t - stateStart >= 3 && model.GeneratedPet.SleepPose > .999;
            bool updateModel = !settledSleep || t >= nextSleepingModelFrame;
            if (updateModel)
            {
                model.Animate(t, mode, t - stateStart);
                if (model.GeneratedPet != null) UpdateGeneratedHitArea();
                nextSleepingModelFrame = t + .15;
            }
            bool recovering = model.CorgiPet != null && model.CorgiPet.IsRecovering;
            if (lastCorgiRecovering != recovering)
            {
                lastCorgiRecovering = recovering;
                if (homeStatus != null) homeStatus.Text = StatusText();
            }
            // Moving a transparent HWND can synchronously flush its visual.
            // Submit this frame's model first, then move once. LocationChanged
            // positions the dialogue using the same finished pose.
            if (!double.IsNaN(nextWalkLeft) && nextWalkLeft != Left) Left = nextWalkLeft;
            else PositionDialogue();
            UpdateEffects(t);
            if (t > bubbleUntil) bubble.Visibility = Visibility.Hidden;
            UpdateDialogue();
            TimeSpan desiredInterval = TimeSpan.FromMilliseconds(UsesSmoothRendering ? 33 : mode == "sleep" ? 150 : 56);
            if (timer.Interval != desiredInterval) timer.Interval = desiredInterval;
            RecordFrameStats(t, (Stopwatch.GetTimestamp() - frameStarted) * 1000.0 / Stopwatch.Frequency, gap);
        }
        void RecordFrameStats(double time, double updateMs, double gapSeconds)
        {
            if (verify) return;
            if (frameStatsCount > 0 && (frameStatsMode != mode || time - frameStatsStart >= 10))
            {
                double elapsed = Math.Max(.001, time - frameStatsStart);
                TraceState(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "frame-stats action={0} samples={1} avg-update-ms={2:F2} max-update-ms={3:F2} max-gap-ms={4:F2} tick-rate={5:F1} render-tier={6}",
                    frameStatsMode, frameStatsCount, frameStatsSum / frameStatsCount,
                    frameStatsMax, frameStatsGapMax, frameStatsCount / elapsed, RenderCapability.Tier >> 16));
                frameStatsCount = 0;
            }
            if (frameStatsCount == 0)
            {
                frameStatsMode = mode; frameStatsStart = time;
                frameStatsSum = frameStatsMax = frameStatsGapMax = 0;
            }
            frameStatsCount++; frameStatsSum += updateMs;
            frameStatsMax = Math.Max(frameStatsMax, updateMs);
            frameStatsGapMax = Math.Max(frameStatsGapMax, gapSeconds * 1000);
        }
        void UpdateEffects(double t)
        {
            if (model.CorgiPet != null && model.CorgiPet.IsRecovering)
            { effect.Visibility = Visibility.Hidden; return; }
            bool heart = mode == "pet", sleep = mode == "sleep", feed = mode == "feed";
            effect.Visibility = heart || sleep || feed ? Visibility.Visible : Visibility.Hidden;
            if (!heart && !sleep && !feed) return;
            effect.Text = sleep ? "z Z" : feed ? "✦" : "♥";
            effect.FontSize = sleep ? 21 / settings.Size : 29;
            effect.Foreground = sleep ? Sage : feed ? TreatEffect : HeartEffect;
            Canvas.SetTop(effect, 100 - (t * 18 % 26)); effect.Opacity = .6 + Math.Sin(t * 3) * .3;
        }
        void HandleKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                pressed = false; dragging = false; pointerHitArea.ReleaseMouseCapture(); quickActions.IsOpen = false;
                e.Handled = true; return;
            }
            if (e.Key == Key.Space) Act("pet");
            else if (e.Key == Key.F) Act("feed");
            else if (e.Key == Key.B) Act("play");
            else if (e.Key == Key.S) Act(mode == "sleep" ? "wake" : "sleep");
            else if (e.Key == Key.R) {
                if (model.IsPreRendered) { Say("柯基还不能散步。", 4); }
                else { SetRoaming(!settings.Roam); Say(settings.Roam ? "好耶，可以自由散步啦。" : "我会乖乖待在这里。", 3); } }
            else return;
            e.Handled = true;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError = true)] static extern bool GetWindowRect(IntPtr window, out NativeRect rectangle);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        internal static bool BoundsFillMonitor(int left, int top, int right, int bottom, int monitorLeft, int monitorTop, int monitorRight, int monitorBottom)
        {
            const int tolerance = 2;
            return right > left && bottom > top
                && Math.Abs(left - monitorLeft) <= tolerance && Math.Abs(top - monitorTop) <= tolerance
                && Math.Abs(right - monitorRight) <= tolerance && Math.Abs(bottom - monitorBottom) <= tolerance;
        }

        bool IsAnotherProcessFullscreen()
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;
            uint processId;
            GetWindowThreadProcessId(foreground, out processId);
            if (processId == CurrentProcessId) return false;
            NativeRect window;
            if (!GetWindowRect(foreground, out window)) return false;
            foreach (Forms.Screen screen in Forms.Screen.AllScreens)
            {
                Drawing.Rectangle monitor = screen.Bounds;
                if (BoundsFillMonitor(window.Left, window.Top, window.Right, window.Bottom,
                    monitor.Left, monitor.Top, monitor.Right, monitor.Bottom)) return true;
            }
            return false;
        }

        void ApplyPetVisibility()
        {
            bool shouldShow = !manuallyHidden && !fullscreenHidden;
            if (shouldShow && !IsVisible)
            {
                bool activate = ShowActivated;
                ShowActivated = false; Show(); ShowActivated = activate;
                TraceState("shown");
            }
            else if (!shouldShow && IsVisible) { Hide(); TraceState("hidden"); }
            UpdateRenderingSubscription();
        }

        void ShowPet()
        {
            manuallyHidden = false;
            ApplyPetVisibility();
        }

        void HidePet()
        {
            manuallyHidden = true;
            ApplyPetVisibility();
        }
        MenuItem AddMenu(ContextMenu menu, string title, Action action, string gesture = null)
        {
            MenuItem item = new MenuItem { Header = title, InputGestureText = gesture, Padding = new Thickness(12, 7, 12, 7) };
            item.Click += delegate { action(); }; menu.Items.Add(item);
            return item;
        }
        void OpenMenu()
        {
            TraceState("context-menu");
            quickActions.IsOpen = false; menuOpen = true;
            ContextMenu menu = new ContextMenu { FontFamily = FontFamily, FontSize = 13, Background = Paper, Foreground = Ink, Padding = new Thickness(5) };
            petContextMenu = menu;
            menu.Closed += delegate { menuOpen = false; if (ReferenceEquals(petContextMenu, menu)) petContextMenu = null; };
            AddMenu(menu, PetName + "的小窝…", ShowHome);
            menu.Items.Add(new Separator());
            AddMenu(menu, "摸摸", delegate { Act("pet"); }, "空格");
            AddMenu(menu, "喂食", delegate { Act("feed"); }, "F");
            AddMenu(menu, "玩球", delegate { Act("play"); }, "B");
            AddMenu(menu, mode == "sleep" ? "叫醒" : "睡觉", delegate { Act(mode == "sleep" ? "wake" : "sleep"); }, "S");
            if (!model.IsPreRendered) AddMenu(menu, "散步一圈", delegate { Act("walk"); });
            menu.Items.Add(new Separator());
            MenuItem breedMenu = new MenuItem { Header = "换个伙伴", Padding = new Thickness(12, 7, 12, 7) };
            foreach (string breed in new[] { "westie", "corgi" })
            {
                string selectedBreed = breed;
                PetProfileSettings profile = settings.ProfileForBreed(breed);
                MenuItem item = new MenuItem { Header = profile.Name + " · " + (breed == "corgi" ? "柯基" : "西高地"),
                    IsCheckable = true, IsChecked = settings.Breed == breed, Padding = new Thickness(12, 7, 12, 7) };
                item.Click += delegate { SwitchBreed(selectedBreed); }; breedMenu.Items.Add(item);
            }
            menu.Items.Add(breedMenu);
            if (!model.IsPreRendered)
            {
                MenuItem roam = AddMenu(menu, "自由散步", delegate { SetRoaming(!settings.Roam); }, "R");
                roam.IsCheckable = true; roam.IsChecked = settings.Roam;
            }
            MenuItem topmost = AddMenu(menu, "始终在最上面", delegate { Topmost = settings.Topmost = !settings.Topmost; SaveSettings(); });
            topmost.IsCheckable = true; topmost.IsChecked = settings.Topmost;
            AddMenu(menu, "变大", delegate { ChangeSize(settings.Size + .1); }, "滚轮向上");
            AddMenu(menu, "变小", delegate { ChangeSize(settings.Size - .1); }, "滚轮向下");
            AddMenu(menu, "回到屏幕右下角", ResetPosition);
            AddMenu(menu, "暂时隐藏" + PetName, HidePet);
            menu.Items.Add(new Separator());
            AddMenu(menu, "退出", Close);
            menu.PlacementTarget = viewport; menu.IsOpen = true;
        }
        void ResetPosition()
        {
            Rect area = CurrentArea(); Left = area.Right - Width - 30; Top = area.Bottom - Height - 10;
            ClampPosition(); SetState("idle", 0); SaveSettings(); Say("我回来啦！", 3);
        }

        void CreateTray()
        {
            tray = new Forms.NotifyIcon();
            using (Stream stream = typeof(PetWindow).Assembly.GetManifestResourceStream("WestiePet.HomeIcon"))
            using (Drawing.Icon source = new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize))
            {
                trayIcon = (Drawing.Icon)source.Clone();
                tray.Icon = trayIcon;
            }
            tray.Text = Title;
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            trayShow = (Forms.ToolStripMenuItem)menu.Items.Add("显示" + PetName, null, delegate { Dispatcher.BeginInvoke(new Action(ShowPet)); });
            trayHide = (Forms.ToolStripMenuItem)menu.Items.Add("暂时隐藏" + PetName, null, delegate { Dispatcher.BeginInvoke(new Action(HidePet)); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            trayHome = (Forms.ToolStripMenuItem)menu.Items.Add("打开" + PetName + "的小窝", null, delegate { Dispatcher.BeginInvoke(new Action(ShowHome)); });
            trayRecover = (Forms.ToolStripMenuItem)menu.Items.Add("找回" + PetName, null, delegate { Dispatcher.BeginInvoke(new Action(delegate { ShowPet(); ResetPosition(); })); });
            menu.Items.Add("退出", null, delegate { Dispatcher.BeginInvoke(new Action(Close)); });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { Dispatcher.BeginInvoke(new Action(ShowHome)); };
            tray.Visible = true;
        }

        ListBox CreateCompanionChoice()
        {
            ListBox choice = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(0), Margin = new Thickness(-3, 0, -3, 10), SelectionMode = SelectionMode.Single };
            ScrollViewer.SetHorizontalScrollBarVisibility(choice, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(choice, ScrollBarVisibility.Disabled);
            System.Windows.Automation.AutomationProperties.SetName(choice, "换个伙伴");
            FrameworkElementFactory columns = new FrameworkElementFactory(typeof(UniformGrid));
            columns.SetValue(UniformGrid.ColumnsProperty, 2);
            choice.ItemsPanel = new ItemsPanelTemplate(columns);
            choice.ItemContainerStyle = CompanionCardStyle();
            for (int index = 0; index < 2; index++)
            {
                Grid card = new Grid { Height = 52 };
                card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Border portrait = new Border { Width = 40, Height = 48, HorizontalAlignment = HorizontalAlignment.Left,
                    Background = Brush("#ECF1E9"), CornerRadius = new CornerRadius(10),
                    Child = new Image { Source = index == 1 ? CorgiPortrait : WestiePortrait, Stretch = Stretch.UniformToFill,
                        Clip = new RectangleGeometry(new Rect(0, 0, 40, 48), 10, 10) } };
                card.Children.Add(portrait);
                StackPanel identity = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
                companionNames[index] = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Ink,
                    TextTrimming = TextTrimming.CharacterEllipsis };
                companionDetails[index] = new TextBlock { FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 3, 0, 0) };
                identity.Children.Add(companionNames[index]); identity.Children.Add(companionDetails[index]);
                Grid.SetColumn(identity, 1); card.Children.Add(identity);
                choice.Items.Add(new ListBoxItem { Content = card });
            }
            choice.SelectedIndex = settings.Breed == "corgi" ? 1 : 0;
            choice.SelectionChanged += delegate {
                if (choice.SelectedIndex < 0) return;
                string selected = choice.SelectedIndex == 1 ? "corgi" : "westie";
                if (selected != settings.Breed) SwitchBreed(selected);
            };
            return choice;
        }

        static Style CompanionCardStyle()
        {
            Style style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(3, 0, 3, 0)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8)));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brush("#D8DED5")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(2)));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            ControlTemplate template = new ControlTemplate(typeof(ListBoxItem)); template.VisualTree = border;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#EFF4EA"))); style.Triggers.Add(hover);
            Trigger selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#E4EDDF")));
            selected.Setters.Add(new Setter(Control.BorderBrushProperty, Sage)); style.Triggers.Add(selected);
            Trigger focused = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focused.Setters.Add(new Setter(Control.BorderBrushProperty, Ink)); style.Triggers.Add(focused);
            return style;
        }

        void ShowHome()
        {
            TraceState("open-home");
            ShowPet();
            quickActions.IsOpen = false;
            if (home != null) { home.Activate(); return; }
            home = new Window { Title = PetName + "的小窝", Icon = HomeWindowIcon, Width = 414,
                Height = Math.Min(714, Math.Max(480, SystemParameters.WorkArea.Height - 50)), ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = Brush("#F8F8F1"),
                FontFamily = FontFamily, Foreground = Ink, Topmost = false };
            home.SourceInitialized += delegate {
                homeSource = System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(home).Handle);
                if (homeSource != null) homeSource.AddHook(HomeWindowMessage);
            };
            StackPanel page = new StackPanel { Margin = new Thickness(26, 19, 26, 18) };
            home.Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            page.Children.Add(new TextBlock { Text = "你的伙伴", FontSize = 12, Foreground = Sage, FontWeight = FontWeights.SemiBold });
            homeTitle = new TextBlock { Text = PetName + "的小窝", FontSize = 26, FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2) };
            page.Children.Add(homeTitle);
            homeBreedDescription = new TextBlock { Text = ModelDescription, FontSize = 13, Foreground = Muted };
            page.Children.Add(homeBreedDescription);
            Grid stage = new Grid { Height = 174, Margin = new Thickness(0, 6, 0, 0) };
            Ellipse floor = new Ellipse { Width = 130, Height = 19, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 10),
                Fill = new RadialGradientBrush(Color.FromArgb(48, 66, 88, 69), Colors.Transparent) };
            stage.Children.Add(floor);
            Viewport3D preview = CreateViewport(model);
            homePreview = preview;
            preview.Width = 270; preview.Height = 174;
            ((OrthographicCamera)preview.Camera).Width = model.IsPreRendered ? 3.20 : 3.50;
            stage.Children.Add(preview); page.Children.Add(stage);
            Border statusCard = new Border { Background = Brush("#EFF3EB"), BorderBrush = Brush("#DCE5D8"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 12) };
            homeStatus = new TextBlock { Text = StatusText(), FontSize = 13, Foreground = Ink, TextAlignment = TextAlignment.Center,
                LineHeight = 22, TextWrapping = TextWrapping.Wrap };
            statusCard.Child = homeStatus; page.Children.Add(statusCard);
            StackPanel nameRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            nameRow.Children.Add(new TextBlock { Text = "伙伴名字", FontSize = 13, Width = 92, VerticalAlignment = VerticalAlignment.Center });
            homePetName = new TextBox { Text = PetName, MaxLength = 12, Width = 230, FontSize = 14, Foreground = Ink,
                Background = Brushes.White, BorderBrush = Brush("#D8DED5"), Padding = new Thickness(8, 5, 8, 5),
                VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "每只伙伴的名字分别保存" };
            homePetName.LostKeyboardFocus += delegate { CommitHomeName(); SaveSettings(); RefreshNameSurfaces(); };
            homePetName.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { Keyboard.ClearFocus(); e.Handled = true; } };
            nameRow.Children.Add(homePetName); page.Children.Add(nameRow);
            page.Children.Add(new TextBlock { Text = "换个伙伴", FontSize = 13, Margin = new Thickness(0, 1, 0, 5) });
            breedChoice = CreateCompanionChoice();
            page.Children.Add(breedChoice);
            RefreshCompanionCards();
            UniformGridButtons(page);
            Border rule = new Border { Height = 1, Background = Brush("#DDE3D9"), Margin = new Thickness(0, 16, 0, 13) }; page.Children.Add(rule);
            StackPanel sizeRow = new StackPanel { Orientation = Orientation.Horizontal };
            sizeRow.Children.Add(new TextBlock { Text = "桌面大小", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Width = 92 });
            SizeSlider size = new SizeSlider { Minimum = PetSettings.MinimumSize, Maximum = PetSettings.MaximumSize, Value = settings.Size,
                SmallChange = .01, LargeChange = .1, IsSnapToTickEnabled = false,
                Width = 230, VerticalAlignment = VerticalAlignment.Center };
            homeSize = size;
            size.ValueChanged += delegate { if (!updatingHomeSize && home != null && home.IsLoaded) ChangeSize(size.Value, !size.IsMouseCaptured); };
            size.LostMouseCapture += delegate { SaveSettings(); };
            sizeRow.Children.Add(size); page.Children.Add(sizeRow);
            CheckBox roam = new CheckBox { Content = "自由散步（西高地）", IsChecked = settings.Roam && !model.IsPreRendered,
                IsEnabled = !model.IsPreRendered, Visibility = model.IsPreRendered ? Visibility.Collapsed : Visibility.Visible,
                FontSize = 13, Margin = new Thickness(0, 14, 0, 0), Foreground = Ink };
            roamOption = roam;
            roam.Click += delegate { SetRoaming(roam.IsChecked == true); }; page.Children.Add(roam);
            CheckBox avoidFullscreen = new CheckBox { Content = "全屏应用时隐藏桌面宠物", IsChecked = settings.AutoHideFullscreen, FontSize = 13, Margin = new Thickness(0, 12, 0, 0), Foreground = Ink };
            avoidFullscreen.Click += delegate { settings.AutoHideFullscreen = avoidFullscreen.IsChecked == true; SaveSettings(); if (!settings.AutoHideFullscreen && fullscreenHidden) { fullscreenHidden = false; ApplyPetVisibility(); } };
            page.Children.Add(avoidFullscreen);
            startup = new CheckBox { Content = "开机自启动", FontSize = 13, Margin = new Thickness(0, 12, 0, 0), Foreground = Ink,
                ToolTip = "默认关闭。开启后，登录 Windows 时桌面宠物会自动出现。" };
            startup.Click += delegate
            {
                try { StartupRegistration.SetEnabled(startup.IsChecked == true); }
                catch (Exception error)
                {
                    if (!IsStartupAccessError(error)) throw;
                    MessageBox.Show(home, "无法更改开机自启动设置，请重试。\n" + error.Message, "桌面宠物设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                RefreshStartupSetting();
            };
            page.Children.Add(startup);
            page.Children.Add(new TextBlock { Text = "拖动桌面宠物移动位置 · 右键打开菜单 · 滚轮调整大小\n关闭小窝后，桌面宠物仍会继续陪伴你。", FontSize = 12, Foreground = Muted, Margin = new Thickness(0, 14, 0, 0), LineHeight = 19, TextWrapping = TextWrapping.Wrap });
            home.Activated += delegate { RefreshStartupSetting(); };
            home.Closing += delegate { CommitHomeName(); SaveSettings(); RefreshNameSurfaces(); };
            home.Closed += delegate {
                if (homeSource != null) { homeSource.RemoveHook(HomeWindowMessage); homeSource = null; }
                SetHomeMoving(false);
                home = null; homeStatus = null; homeTitle = null; homePetName = null; homeSize = null; homeSleepButton = null; homePreview = null; breedChoice = null;
                homeBreedDescription = null; homePetActionButton = null; roamOption = null; startup = null;
                Array.Clear(companionNames, 0, companionNames.Length); Array.Clear(companionDetails, 0, companionDetails.Length);
                if (!closing) nextAction = clock.Elapsed.TotalSeconds + 20; };
            if (verify) {
                home.WindowStartupLocation = WindowStartupLocation.Manual; home.ShowActivated = false; home.ShowInTaskbar = false;
                home.Left = SystemParameters.VirtualScreenLeft - home.Width - 100;
                home.Top = SystemParameters.VirtualScreenTop;
            }
            home.Show(); if (!verify) home.Activate();
        }

        IntPtr HomeWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Native title-bar dragging uses a nested message loop. Retain the
            // rendered pose so that geometry uploads do not compete with it.
            if (message == 0x0231) SetHomeMoving(true); // WM_ENTERSIZEMOVE
            else if (message == 0x0232) SetHomeMoving(false); // WM_EXITSIZEMOVE
            return IntPtr.Zero;
        }

        void SetHomeMoving(bool moving)
        {
            if (homeMoving == moving) return;
            double now = clock.Elapsed.TotalSeconds;
            homeMoving = moving;
            if (moving) homeMoveStarted = now;
            else
            {
                double paused = Math.Max(0, now - homeMoveStarted);
                stateStart += paused;
                if (!double.IsInfinity(stateUntil)) stateUntil += paused;
                bubbleUntil += paused; nextAction += paused;
                lastTick = now; nextGeneratedFrame = 0; nextSleepingModelFrame = 0;
            }
            timer.Interval = TimeSpan.FromMilliseconds(moving ? 100 : 33);
            UpdateRenderingSubscription();
            TraceState(moving ? "home-move-start" : "home-move-end");
        }

        double nextHeartbeat = 30;
        void TraceState(string reason)
        {
            if (verify) return;
            RuntimeLog.Write(reason + " mode=" + mode + " position="
                + Left.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + ","
                + Top.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                + " visible=" + IsVisible + " pressed=" + pressed + " dragging=" + dragging
                + " home=" + (home != null && home.IsVisible));
        }

        static bool IsStartupAccessError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException;
        }

        void RefreshStartupSetting()
        {
            if (startup == null) return;
            try
            {
                startup.IsChecked = StartupRegistration.IsEnabled;
                startup.IsEnabled = true;
                startup.ToolTip = "默认关闭。开启后，登录 Windows 时桌面宠物会自动出现。";
            }
            catch (Exception error)
            {
                if (!IsStartupAccessError(error)) throw;
                startup.IsChecked = false; startup.IsEnabled = false;
                startup.ToolTip = "无法读取开机自启动设置：" + error.Message;
            }
        }
        void UniformGridButtons(StackPanel page)
        {
            System.Windows.Controls.Primitives.UniformGrid row = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
            homePetActionButton = SmallButton("♥ 摸摸", "摸摸" + PetName, delegate { Act("pet"); });
            row.Children.Add(homePetActionButton);
            row.Children.Add(SmallButton("✦ 喂食", "一块小饼干", delegate { Act("feed"); }));
            row.Children.Add(SmallButton("● 玩球", "一起玩球", delegate { Act("play"); }));
            homeSleepButton = SmallButton(mode == "sleep" ? "叫醒" : "睡觉", "睡觉 / 叫醒 (S)", delegate { Act(mode == "sleep" ? "wake" : "sleep"); });
            row.Children.Add(homeSleepButton);
            page.Children.Add(row);
        }

        void SelfTest()
        {
            string directory = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "qa");
            Directory.CreateDirectory(directory);
            List<string> log = new List<string>();
            try
            {
                Rect area = new Rect(-1920, 0, 1920, 1080);
                Point p = ClampToWorkArea(400, -200, 320, 350, area);
                if (p != new Point(-320, 0)) throw new InvalidOperationException("Negative-monitor clamp failed.");
                p = ClampToWorkArea(-9999, 9999, 320, 350, new Rect(0, 0, 1920, 1040));
                if (p != new Point(0, 690)) throw new InvalidOperationException("Off-screen recovery failed.");
                log.Add("PASS: monitor bounds and off-screen recovery");
                if (model.TriangleCount < 10000 || model.TriangleCount > 200000) throw new InvalidOperationException("Unexpected mesh complexity.");
                log.Add("PASS: articulated model, " + model.TriangleCount + " triangles");
                HashSet<string> hashes = new HashSet<string>();
                foreach (string state in new[] { "idle", "pet", "feed", "play", "sleep", "walk" })
                {
                    mode = state;
                    model.Heading.Angle = state == "walk" ? -68 : 52;
                    for (int frame = 0; frame < 45; frame++)
                        model.Animate(1.1 + frame * .042, state, frame * .042);
                    stateStart = 0; UpdateEffects(44 * .042);
                    Say(state == "idle" ? "你好呀，我是" + PetName + "。" : PetName + " · " + state, 10);
                    design.UpdateLayout();
                    RenderTargetBitmap bitmap = new RenderTargetBitmap(640, 700, 192, 192, PixelFormats.Pbgra32);
                    bitmap.Render(design);
                    PngBitmapEncoder encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    string file = System.IO.Path.Combine(directory, state + ".png");
                    using (FileStream stream = File.Create(file)) encoder.Save(stream);
                    byte[] pixels = new byte[640 * 700 * 4]; bitmap.CopyPixels(pixels, 640 * 4, 0);
                    int opaque = 0, transparent = 0;
                    for (int i = 3; i < pixels.Length; i += 4) { if (pixels[i] == 0) transparent++; else opaque++; }
                    if (opaque < 10000 || transparent < 10000) throw new InvalidOperationException("Transparency/render failed: " + state);
                    using (var sha = System.Security.Cryptography.SHA256.Create()) hashes.Add(Convert.ToBase64String(sha.ComputeHash(pixels)));
                    log.Add("PASS: " + state + " renders with transparent background (" + opaque + " visible pixels)");
                }
                if (hashes.Count != 6) throw new InvalidOperationException("Action frames are not distinct.");
                log.Add("PASS: six visually distinct action frames");
                mode = "play"; stateStart = 0; bubble.Visibility = Visibility.Hidden; model.Heading.Angle = 52;
                for (int frame = 0; frame < 60; frame++) model.Animate(4 + frame * .042, "play", 0);
                for (int frame = 0; frame < 24; frame++)
                {
                    double actionTime = frame / 6.0;
                    for (int tick = 0; tick < 4; tick++) model.Animate(7 + actionTime + tick / 24.0, "play", actionTime + tick / 24.0);
                    UpdateEffects(actionTime + 3 / 24.0); design.UpdateLayout();
                    RenderTargetBitmap bitmap = new RenderTargetBitmap(640, 700, 192, 192, PixelFormats.Pbgra32); bitmap.Render(design);
                    PngBitmapEncoder encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (FileStream stream = File.Create(System.IO.Path.Combine(directory, "play-motion-" + frame.ToString("00") + ".png"))) encoder.Save(stream);
                }
                log.Add("PASS: 24 synchronized play frames using production ball and model motion");
                foreach (string action in new[] { "pet", "feed" })
                {
                    // Render the actual model without dialogue or floating symbols:
                    // text alone must never count as evidence of an action animation.
                    mode = "idle";
                    for (int tick = 0; tick < 60; tick++) model.Animate(20 + tick / 24.0, "idle", tick / 24.0);
                    mode = action; bubble.Visibility = Visibility.Hidden; effect.Visibility = Visibility.Hidden;
                    HashSet<string> motionHashes = new HashSet<string>();
                    for (int frame = 0; frame < (action == "feed" ? 28 : 23); frame++)
                    {
                        for (int tick = 0; tick < 4; tick++)
                            model.Animate(24 + frame / 6.0 + tick / 24.0, action, frame / 6.0 + tick / 24.0);
                        design.UpdateLayout();
                        RenderTargetBitmap bitmap = new RenderTargetBitmap(640, 700, 192, 192, PixelFormats.Pbgra32); bitmap.Render(design);
                        byte[] pixels = new byte[640 * 700 * 4]; bitmap.CopyPixels(pixels, 640 * 4, 0);
                        using (var sha = System.Security.Cryptography.SHA256.Create()) motionHashes.Add(Convert.ToBase64String(sha.ComputeHash(pixels)));
                        PngBitmapEncoder encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using (FileStream stream = File.Create(System.IO.Path.Combine(directory, action + "-motion-" + frame.ToString("00") + ".png"))) encoder.Save(stream);
                    }
                    if (motionHashes.Count < 20) throw new InvalidOperationException("Model animation is missing: " + action);
                    log.Add("PASS: " + action + " animates without dialogue or effect overlays (" + motionHashes.Count + " distinct frames)");
                }
                // Exercise the same transition paths used by toolbar and menu actions.
                foreach (string action in new[] { "pet", "feed", "play", "sleep", "wake", "walk" })
                {
                    Act(action);
                    string expected = action == "wake" ? "idle" : action;
                    if (mode != expected) throw new InvalidOperationException("Action failed: " + action);
                }
                if (affection != 1 || treats != 1) throw new InvalidOperationException("Interaction counters failed.");
                log.Add("PASS: action transitions, wake, interaction counters");
                File.WriteAllLines(System.IO.Path.Combine(directory, "results.txt"), log.ToArray());
            }
            catch (Exception e)
            {
                TestFailed = true; log.Add("FAIL: " + e); File.WriteAllLines(System.IO.Path.Combine(directory, "results.txt"), log.ToArray());
            }
            Close();
        }
    }
}
