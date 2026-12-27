using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace Halo
{
    /// <summary>The ring that opens around the selected item.</summary>
    public class Ring : Window
    {
        const double Side = 380, Mid = Side / 2, Outer = 172, Inner = 88, DiscRadius = 80;

        static readonly Color Slate = Color.FromRgb(0x26, 0x26, 0x29), Edge = Color.FromRgb(0x48, 0x44, 0x48),
            Mist = Color.FromRgb(0xF0, 0xEC, 0xEE), Alert = Color.FromRgb(0xFF, 0xC9, 0x4D);

        class Segment { public string Name; public Path Shape; public TextBlock Label; public SolidColorBrush Fill, Ink; }

        readonly List<string> files;
        readonly Native.POINT anchor;
        readonly bool onItem;
        readonly Action picked;
        readonly Canvas root = new Canvas { Width = Side, Height = Side };
        readonly Canvas segmentsLayer = new Canvas { Width = Side, Height = Side };
        readonly List<Segment> segments = new List<Segment>();
        readonly Grid disc = new Grid { Width = DiscRadius * 2, Height = DiscRadius * 2 };
        readonly Ellipse discFill = new Ellipse();
        readonly TextBlock title = Text(15, Mist, FontWeights.SemiBold), detail = Text(12, Mist, FontWeights.Normal);
        readonly Border undo = new Border(), gear = new Border();
        readonly TextBlock undoText = Text(13, Mist, FontWeights.SemiBold);
        readonly Path arc = new Path { StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        readonly RotateTransform spin = new RotateTransform(0, Mid, Mid);
        readonly CancellationTokenSource cancel = new CancellationTokenSource();
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        readonly DispatcherTimer leave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };

        enum State { Choosing, Working, Done, Closing }
        State state = State.Choosing;
        enum Menu { Main, Archive, Settings }
        Menu menu = Menu.Main;
        bool spinning, undone;
        int focus = -1;
        string reveal;
        List<string> made = new List<string>();
#if SNAPSHOT
        bool pinned;
#else
        const bool pinned = false;
#endif

        public Ring(List<string> files, Native.POINT anchor, bool onItem, Action picked)
        {
            this.files = files;
            this.anchor = anchor;
            this.onItem = onItem;
            this.picked = picked;
            Title = "Halo";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = Height = Side;
            WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            UseLayoutRounding = true;
            Content = root;

            root.RenderTransformOrigin = new Point(0.5, 0.5);
            root.RenderTransform = new ScaleTransform(0.8, 0.8);
            root.Opacity = 0;
            root.Children.Add(segmentsLayer);

            disc.Children.Add(discFill);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Width = 132 };
            words.Children.Add(title);
            words.Children.Add(detail);
            disc.Children.Add(words);
            Canvas.SetLeft(disc, Mid - DiscRadius);
            Canvas.SetTop(disc, Mid - DiscRadius);
            root.Children.Add(disc);
            arc.RenderTransform = spin;
            arc.IsHitTestVisible = false;
            root.Children.Add(arc);

            disc.MouseLeftButtonUp += (s, e) => DiscClicked();

            Pill(undo, undoText, 104, 34, Mid - 52, Mid + DiscRadius + 18);
            undo.Visibility = Visibility.Collapsed;
            undo.MouseLeftButtonUp += (s, e) => Undo();
            var glyph = Text(15, Mist, FontWeights.Normal);
            glyph.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            glyph.Text = "\uE713";
            Pill(gear, glyph, 34, 34, Side - 46, Side - 46);
            gear.MouseLeftButtonUp += (s, e) => Open(menu == Menu.Settings ? Menu.Main : Menu.Settings);
            SourceInitialized += (s, e) => Place();
            Loaded += (s, e) => { Activate(); Focus(); Appear(); };
            Deactivated += (s, e) => { if (state == State.Choosing && !pinned) Dismiss(); };
            KeyDown += OnKey;
            Closed += (s, e) => { cancel.Cancel(); watch.Stop(); leave.Stop(); };
            leave.Tick += (s, e) => { if (!IsMouseOver) Dismiss(); };
            watch.Tick += (s, e) => { if (state == State.Choosing && !pinned && Native.ButtonDown() && !IsMouseOver) Dismiss(); };
            watch.Start();

            Rebuild();
        }

        void Pill(Border box, TextBlock text, double w, double h, double x, double y)
        {
            text.VerticalAlignment = VerticalAlignment.Center;
            text.HorizontalAlignment = HorizontalAlignment.Center;
            box.Width = w; box.Height = h;
            box.CornerRadius = new CornerRadius(h / 2);
            box.BorderThickness = new Thickness(1);
            box.BorderBrush = new SolidColorBrush(Edge);
            var fill = new SolidColorBrush(Slate);
            box.Background = fill;
            box.Child = text;
            box.Cursor = Cursors.Hand;
            box.MouseEnter += (s, e) => { Fade(fill, Settings.Theme.Fill); Fade((SolidColorBrush)text.Foreground, Settings.Theme.Ink); };
            box.MouseLeave += (s, e) => { Fade(fill, Slate); Fade((SolidColorBrush)text.Foreground, Mist); };
            Canvas.SetLeft(box, x);
            Canvas.SetTop(box, y);
            root.Children.Add(box);
        }

        static bool Quiet(string name) { return name == Formats.Archive || name == Formats.Back; }

        List<string> Choices()
        {
            if (menu != Menu.Settings) return Formats.For(files, menu == Menu.Archive);
            var l = Theme.All.Select(t => t.Name).ToList();
            l.Add(OtherLanguage);
            l.Add(Formats.Back);
            return l;
        }

        // Named in the language it switches to, so it can always be found.
        static string OtherLanguage { get { return Settings.Arabic ? "English" : "العربية"; } }

        void Say(string heading, string line, bool lineIsName = false)
        {
            var flow = Settings.Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            title.FlowDirection = flow;
            detail.FlowDirection = lineIsName ? FlowDirection.LeftToRight : flow;
            title.Text = heading;
            detail.Text = line;
        }

        static TextBlock Text(double size, Color color, FontWeight weight)
        {
            return new TextBlock
            {
                FontSize = size, FontWeight = weight, Foreground = new SolidColorBrush(color),
                TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap, IsHitTestVisible = false
            };
        }

        /// <summary>Explorer starts one process per selected file; late arrivals are added here.</summary>
        public bool Add(string file)
        {
            if (state != State.Choosing) return false;
            if (!files.Contains(file, StringComparer.OrdinalIgnoreCase)) { files.Add(file); Rebuild(); }
            return true;
        }

        void Place()
        {
            var h = new WindowInteropHelper(this).Handle;
            var area = Native.WorkArea(anchor);
            double k = Native.Scale(anchor);
            int side = (int)Math.Round(Side * k);
            int x = Math.Max(area.Left, Math.Min(anchor.X - side / 2, area.Right - side));
            int y = Math.Max(area.Top, Math.Min(anchor.Y - side / 2, area.Bottom - side));
            // Twice: the first move may cross to a monitor with another scale, which resizes the window.
            Native.Move(h, x, y, side);
            Native.Move(h, x, y, side);
        }

        // ---------- drawing ----------

        static Point At(double radius, double angle) { return new Point(Mid + radius * Math.Cos(angle), Mid + radius * Math.Sin(angle)); }

        static Geometry Slice(double from, double to)
        {
            // Equal-width gaps: the angle is wider at the inner edge.
            double o = 2.0 / Outer, i = 2.0 / Inner;
            var f = new PathFigure { StartPoint = At(Outer, from + o), IsClosed = true };
            f.Segments.Add(new ArcSegment(At(Outer, to - o), new Size(Outer, Outer), 0, to - from > Math.PI, SweepDirection.Clockwise, true));
            f.Segments.Add(new LineSegment(At(Inner, to - i), true));
            f.Segments.Add(new ArcSegment(At(Inner, from + i), new Size(Inner, Inner), 0, to - from > Math.PI, SweepDirection.Counterclockwise, true));
            var g = new PathGeometry(new[] { f });
            g.Freeze();
            return g;
        }

        void Rebuild()
        {
            var names = Choices();
            detail.Foreground = new SolidColorBrush(Settings.Theme.Light);
            arc.Stroke = new SolidColorBrush(Settings.Theme.Light);
            undoText.Text = Words.T("Undo");
            segmentsLayer.Children.Clear();
            segments.Clear();
            focus = -1;
            double step = 2 * Math.PI / names.Count;
            for (int i = 0; i < names.Count; i++)
            {
                double a = -Math.PI / 2 - step / 2 + i * step;
                bool quiet = Quiet(names[i]);
                var swatch = menu == Menu.Settings ? Theme.All.FirstOrDefault(t => t.Name == names[i]) : null;
                string label = Words.T(names[i]);
                var s = new Segment { Name = names[i], Fill = new SolidColorBrush(Slate), Ink = new SolidColorBrush(quiet ? Settings.Theme.Light : swatch != null ? swatch.Light : Mist) };
                s.Shape = new Path { Data = Slice(a, a + step), Fill = s.Fill, Stroke = new SolidColorBrush(Edge), StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round, Cursor = Cursors.Hand };
                s.Label = Text(label.Length > 5 ? 13 : 15, Mist, FontWeights.SemiBold);
                s.Label.Foreground = s.Ink;
                s.Label.Text = label;
                s.Label.Measure(new Size(200, 200));
                var c = At((Outer + Inner) / 2, a + step / 2);
                Canvas.SetLeft(s.Label, c.X - s.Label.DesiredSize.Width / 2);
                Canvas.SetTop(s.Label, c.Y - s.Label.DesiredSize.Height / 2);
                int index = i;
                s.Shape.MouseEnter += (o, e) => Highlight(index);
                s.Shape.MouseLeave += (o, e) => { if (focus == index) Highlight(-1); };
                s.Shape.MouseLeftButtonUp += (o, e) => Pick(index);
                segments.Add(s);
                segmentsLayer.Children.Add(s.Shape);
                segmentsLayer.Children.Add(s.Label);
            }
            // One item under the ring: leave the middle clear so its own icon shows through.
            bool clear = onItem && files.Count == 1;
            discFill.Fill = new SolidColorBrush(clear ? Color.FromArgb(1, 0, 0, 0) : Color.FromArgb(0xF2, Slate.R, Slate.G, Slate.B));
            if (menu == Menu.Settings) Say(clear ? "" : Words.T("Settings"), clear ? "" : Words.T("Color and language"));
            else
            {
                Say(clear ? "" : files.Count == 1 ? System.IO.Path.GetFileName(files[0]) : Words.T("{0} items", files.Count), clear ? "" : Words.T("Choose a format"));
                if (files.Count == 1) title.FlowDirection = FlowDirection.LeftToRight;
            }
        }

        void Highlight(int index)
        {
            if (state != State.Choosing) return;
            focus = index;
            for (int i = 0; i < segments.Count; i++)
            {
                var s = segments[i];
                bool on = i == index;
                var swatch = menu == Menu.Settings ? Theme.All.FirstOrDefault(t => t.Name == s.Name) : null;
                var theme = swatch ?? Settings.Theme; // colours preview themselves
                Fade(s.Fill, on ? theme.Fill : Slate);
                Fade(s.Ink, on ? theme.Ink : Quiet(s.Name) || swatch != null ? theme.Light : Mist);
            }
        }

        static void Fade(SolidColorBrush brush, Color to)
        {
            brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(130)));
        }

        static void Animate(IAnimatable target, DependencyProperty property, double to, int ms, IEasingFunction ease, Action done = null)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? ms : 1)) { EasingFunction = ease };
            if (done != null) a.Completed += (s, e) => done();
            target.BeginAnimation(property, a);
        }

        static IEasingFunction Out() { return new CubicEase { EasingMode = EasingMode.EaseOut }; }

        void Appear()
        {
            Animate(root, OpacityProperty, 1, 160, Out());
            var pop = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut };
            Animate(root.RenderTransform, ScaleTransform.ScaleXProperty, 1, 260, pop);
            Animate(root.RenderTransform, ScaleTransform.ScaleYProperty, 1, 260, pop);
        }

        public void Dismiss()
        {
            if (state == State.Closing) return;
            state = State.Closing;
            cancel.Cancel();
            picked();
            Animate(root.RenderTransform, ScaleTransform.ScaleXProperty, 0.88, 130, Out());
            Animate(root.RenderTransform, ScaleTransform.ScaleYProperty, 0.88, 130, Out());
            Animate(root, OpacityProperty, 0, 130, Out(), Close);
        }

        // ---------- input ----------

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { Dismiss(); return; }
            if (state == State.Done && e.Key == Key.Enter) { DiscClicked(); return; }
            if (state != State.Choosing || segments.Count == 0) return;
            int n = segments.Count;
            if (e.Key == Key.Right || e.Key == Key.Down || (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None)) Highlight((focus + 1) % n);
            else if (e.Key == Key.Left || e.Key == Key.Up || e.Key == Key.Tab) Highlight(((focus < 0 ? 0 : focus) - 1 + n) % n);
            else if ((e.Key == Key.Enter || e.Key == Key.Space) && focus >= 0) Pick(focus);
            else return;
            e.Handled = true;
        }

        void Pick(int index)
        {
            if (state != State.Choosing) return;
            var name = segments[index].Name;
            if (menu == Menu.Settings && name != Formats.Back)
            {
                if (name == OtherLanguage) Settings.Arabic = !Settings.Arabic;
                else Settings.Theme = Theme.All.First(t => t.Name == name);
                Settings.Save();
                Open(Menu.Settings);
                return;
            }
            if (Quiet(name)) { Open(name == Formats.Archive ? Menu.Archive : Menu.Main); return; }
            Start(name);
        }

        void Open(Menu next)
        {
            if (state != State.Choosing) return;
            menu = next;
            Animate(segmentsLayer, OpacityProperty, 0, 90, Out(), delegate
            {
                if (state != State.Choosing) return;
                Rebuild();
                Animate(segmentsLayer, OpacityProperty, 1, 150, Out());
            });
        }

        void DiscClicked()
        {
            if (state == State.Working) { cancel.Cancel(); return; }
            if (state != State.Done) return;
            if (reveal != null) Process.Start("explorer.exe", "/select,\"" + reveal + "\"");
            Dismiss();
        }

        // ---------- work ----------

        void Start(string target)
        {
            state = State.Working;
            picked();
            segmentsLayer.IsHitTestVisible = false;
            gear.Visibility = Visibility.Collapsed;
            Animate(segmentsLayer, OpacityProperty, 0, 180, Out());
            Fade((SolidColorBrush)discFill.Fill, Color.FromArgb(0xF7, Slate.R, Slate.G, Slate.B));
            disc.Cursor = Cursors.Hand;
            Say(target == Formats.Extract ? Words.T("Extracting") : target == Formats.Smaller ? Words.T("Shrinking") : Words.T("To {0}", target), Words.T("Click to cancel"));
            Progress(-1);

            var list = files.ToList();
            var worker = new Thread(delegate()
            {
                Result result = null;
                string fatal = null;
                try
                {
                    result = new Engine(cancel.Token, p => Dispatcher.BeginInvoke(new Action(() => { if (state == State.Working) Progress(p); }))).Run(list, target);
                }
                catch (OperationCanceledException) { }
                catch (Exception e) { fatal = e.Message; }
                Dispatcher.BeginInvoke(new Action(() => Finish(result, fatal)));
            });
            worker.SetApartmentState(ApartmentState.STA); // WPF imaging needs it
            worker.Start(); // foreground, so temp files are cleaned even if the ring is closed
        }

        void Progress(double p)
        {
            if (p < 0)
            {
                Arc(0.22);
                if (!spinning)
                {
                    spinning = true;
                    spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
                }
                return;
            }
            StopSpin();
            Arc(Math.Max(0.01, p));
            detail.Text = Math.Round(p * 100) + "%";
        }

        void StopSpin()
        {
            spinning = false;
            spin.BeginAnimation(RotateTransform.AngleProperty, null);
        }

        void Arc(double part)
        {
            const double r = DiscRadius + 5;
            if (part >= 0.999) { arc.Data = new EllipseGeometry(new Point(Mid, Mid), r, r); return; }
            double a = -Math.PI / 2, b = a + part * 2 * Math.PI;
            var f = new PathFigure { StartPoint = At(r, a), IsClosed = false };
            f.Segments.Add(new ArcSegment(At(r, b), new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise, true));
            arc.Data = new PathGeometry(new[] { f });
        }

        void Finish(Result result, string fatal)
        {
            if (state != State.Working) return;
            if (result == null && fatal == null) { Dismiss(); return; } // cancelled
            state = State.Done;
            StopSpin();
            Arc(1);
            int bad = result == null ? 1 : result.Errors.Count;
            if (bad == 0)
            {
                reveal = result.Saved.FirstOrDefault();
                int n = result.Saved.Count;
                if (n == 0) Say(Words.T("Nothing to do"), Words.T("Already that format"));
                else if (n == 1) Say(Words.T("Saved"), System.IO.Path.GetFileName(result.Saved[0]), true);
                else Say(Words.T("{0} saved", n), Words.T("Click to show"));
                OfferUndo(result);
                leave.Interval = TimeSpan.FromSeconds(n == 0 ? 2.2 : 4);
                leave.Start();
                return;
            }
            // Problems stay on screen until clicked.
            arc.Stroke = new SolidColorBrush(Alert);
            detail.Foreground = new SolidColorBrush(Alert);
            detail.TextWrapping = TextWrapping.Wrap;
            detail.MaxHeight = 66;
            int good = result == null ? 0 : result.Saved.Count;
            string first = fatal ?? result.Errors[0];
            if (fatal == null && files.Count == 1) first = first.Substring(first.IndexOf(": ", StringComparison.Ordinal) + 2);
            Say(good > 0 ? Words.T("{0} saved, {1} failed", good, bad) : bad > 1 ? Words.T("{0} failed", bad) : Words.T("Not converted"), first);
            if (result != null) OfferUndo(result);
            disc.ToolTip = fatal ?? string.Join("\n", result.Errors.Take(15));
            if (result != null) reveal = result.Saved.FirstOrDefault();
        }

        void OfferUndo(Result result)
        {
            made = result.Saved;
            undo.Visibility = made.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Sends only the files this run created to the Recycle Bin. Originals are never involved.</summary>
        void Undo()
        {
            if (state != State.Done || undone || made.Count == 0) return;
            undone = true;
            undo.Visibility = Visibility.Collapsed;
            reveal = null;
            bool ok = true;
            foreach (var path in made) ok &= Native.Recycle(path);
            detail.TextWrapping = TextWrapping.Wrap;
            Say(Words.T(ok ? "Undone" : "Could not undo"), ok ? Words.T("Moved to Recycle Bin") : "");
            leave.Stop();
            leave.Interval = TimeSpan.FromSeconds(2.2);
            leave.Start();
        }

#if SNAPSHOT
        public void Snapshot(string path, string stage)
        {
            pinned = true;
            if (stage == "archive") { menu = Menu.Archive; Rebuild(); }
            if (stage == "settings") { menu = Menu.Settings; Rebuild(); }
            if (stage == "hover") Highlight(1);
            if (stage == "work" || stage == "undo") Start("PNG");
            if (stage == "undo")
            {
                var u = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
                u.Tick += delegate { u.Stop(); Undo(); };
                u.Start();
            }
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(stage == "work" || stage == "undo" ? 2600 : 600) };
            t.Tick += delegate
            {
                t.Stop();
                var back = new DrawingVisual();
                using (var dc = back.RenderOpen())
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x5A, 0x6B, 0x75)), null, new Rect(0, 0, Side, Side));
                    dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, Side, Side) }, null, new Rect(0, 0, Side, Side));
                }
                var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Side, (int)Side, 96, 96, PixelFormats.Pbgra32);
                b.Render(back);
                var e = new System.Windows.Media.Imaging.PngBitmapEncoder();
                e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
                using (var s = File.Create(path)) e.Save(s);
                Close();
            };
            t.Start();
        }
#endif
    }

    /// <summary>Finds where the selected icon is on screen, so the ring can open around it.</summary>
    public static class Locator
    {
        public delegate bool Answer(out Native.POINT center);

        /// <summary>Starts looking at once; calling the answer waits for it, but only briefly.</summary>
        public static Answer Begin(string file)
        {
            var found = new Native.POINT();
            bool ok = false;
            var t = new Thread(delegate()
            {
                try
                {
                    var e = AutomationElement.FocusedElement;
                    if (e == null) return;
                    var type = e.Current.ControlType;
                    if (type != ControlType.ListItem && type != ControlType.DataItem && type != ControlType.TreeItem) return;
                    var name = e.Current.Name ?? "";
                    // Explorer may hide extensions, so either form of the name counts.
                    if (!name.Equals(System.IO.Path.GetFileName(file), StringComparison.OrdinalIgnoreCase) &&
                        !name.Equals(System.IO.Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase)) return;
                    var r = e.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width < 4 || r.Height < 4) return;
                    // Rows in list views are wide: centre on the icon at their start, not on the row.
                    double x = r.Width > r.Height * 2.2 ? r.Left + r.Height : r.Left + r.Width / 2;
                    found.X = (int)x;
                    found.Y = (int)(r.Top + r.Height / 2);
                    ok = true;
                }
                catch (Exception) { } // Explorer busy or item gone: the pointer position is used instead
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            return delegate(out Native.POINT center)
            {
                bool done = t.Join(450);
                center = found;
                return done && ok;
            };
        }
    }

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO info);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr Window; public uint Func; public string From, To; public ushort Flags;
            public int Aborted; public IntPtr Mappings; public string Title;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        /// <summary>Recycle Bin only: Windows asks first if an item could not be recovered.</summary>
        public static bool Recycle(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return true;
            // delete; allow undo, no confirmation, no error box, warn before a permanent delete
            var op = new SHFILEOPSTRUCT { Func = 3, From = path + "\0", Flags = 0x40 | 0x10 | 0x400 | 0x4000 };
            return SHFileOperation(ref op) == 0 && op.Aborted == 0;
        }

        public static POINT Cursor() { POINT p; GetCursorPos(out p); return p; }

        public static RECT WorkArea(POINT p)
        {
            var i = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
            GetMonitorInfo(MonitorFromPoint(p, 2), ref i);
            return i.Work;
        }

        public static double Scale(POINT p)
        {
            uint x, y;
            return GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out x, out y) == 0 ? x / 96.0 : 1;
        }

        public static void Move(IntPtr h, int x, int y, int side) { SetWindowPos(h, new IntPtr(-1), x, y, side, side, 0x0010); }

        public static bool ButtonDown() { return GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0; }
    }
}
