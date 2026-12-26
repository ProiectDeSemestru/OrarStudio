using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OrarStudio.ViewModels;
using OrarStudio.Views;

namespace OrarStudio.UI;

/// <summary>
/// Diagnostic (<c>--snapshot &lt;dosar&gt; --demo [--ffmpeg &lt;ffmpeg.exe&gt;]</c>): înregistrează videoclipul de prezentare —
/// un tur al aplicației reale, pe copia proiectului din dosar, cu un cursor desenat, subtitrări și cadre de titlu.
/// Cadrele (1920×1080, 25 pe secundă) le desenează WPF — fără captură de ecran; mouse-ul utilizatorului nu este folosit —
/// și merg direct la ffmpeg (MP4, H.264). Fără ffmpeg, cadrele se salvează ca imagini PNG în dosar.
/// </summary>
public sealed class DemoRecorder
{
    private const int W = 1920, H = 1080, Fps = 25;
    private static readonly string AppVersion =
        System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    private readonly MainViewModel _main;
    private readonly Window _win;
    private readonly FrameworkElement _root;
    private readonly Overlay _ov = new();
    private readonly FrameSink _sink;
    private Visual _source;
    private FrameworkElement _sourceElement;
    private byte[]? _last;
    private int _frame;

    private DemoRecorder(MainViewModel main, Window win, FrameSink sink)
    {
        _main = main;
        _win = win;
        _root = (FrameworkElement)win.Content;
        _sink = sink;
        _source = win;
        _sourceElement = win;
    }

    private static double OffScreenLeft => SystemParameters.VirtualScreenLeft - 1536 - 200;

    public static async Task RunAsync(MainViewModel main, string dir, string? ffmpeg)
    {
        var report = new StringBuilder();
        var win = Application.Current.MainWindow!;
        var userTheme = ThemeService.Current;
        Directory.CreateDirectory(dir);
        string output = Path.Combine(dir, "Prezentare video - Orar Studio.mp4");
        var sink = new FrameSink(ffmpeg != null && File.Exists(ffmpeg) ? ffmpeg : null, output, dir);
        try
        {
            ThemeService.Apply("Light");
            main.IsDark = false;
            // fereastra se mută în afara ecranului: cadrele le desenează WPF, nu ecranul — utilizatorul poate lucra în continuare
            win.WindowState = WindowState.Normal;
            win.Left = OffScreenLeft;
            win.Top = 0;
            win.Width = 1536;
            win.Height = 864;
            await Idle(1200);
            report.AppendLine($"fereastra: {win.ActualWidth}×{win.ActualHeight}");

            var rec = new DemoRecorder(main, win, sink);
            await rec.Script();
            report.AppendLine($"cadre: {sink.Count} ({sink.Count / (double)Fps:0.0} s)");
        }
        catch (Exception ex)
        {
            report.AppendLine("EROARE: " + ex);
            Log.Error(ex, "Demo");
        }
        finally
        {
            report.AppendLine(await sink.FinishAsync());
            report.AppendLine("video: " + output);
            ThemeService.Apply(userTheme);
            main.IsDark = userTheme == "Dark";
            File.WriteAllText(Path.Combine(dir, "raport-demo.txt"), report.ToString());
            Application.Current.Shutdown();
        }
    }

    // ───────────────────────── scenariul ─────────────────────────

    private async Task Script()
    {
        var store = AppServices.Store;
        var d = store.Data;
        var tt = _main.Timetable;
        int activities = d.Activities.Count, groups = d.Groups.Count, teachers = d.Teachers.Count, rooms = d.Rooms.Count, subjects = d.Subjects.Count;

        // 0. titlul, peste panoul de control
        _main.Navigate(_main.Dashboard);
        await Idle(900);
        _ov.ShowCursor = false;
        _ov.SetCard(new Card("Orar Studio", "Planificatorul de orar universitar",
            new[]
            {
                "Auditorii · discipline · profesori · grupe · sarcina didactică",
                "Repartizare automată dintr-un clic · drag & drop · verificare în timp real",
                "Export PDF / Excel · server API pentru site · panou informativ",
            },
            "C# · .NET 10 · WPF — proiect de semestru, Tehnologii de Programare"), _frame);
        await Hold(4.2);
        await FadeCard(0.8, show: false);

        // 1. panoul de control: datele facultății sunt deja importate
        _ov.Cursor = new Point(1010, 520);
        _ov.ShowCursor = true;
        Caption("Datele facultății se importă automat",
            $"La prima pornire: {Ro.Count(activities, "activitate", "activități")}, {Ro.Count(subjects, "disciplină", "discipline")}, " +
            $"{Ro.Count(teachers, "profesor", "profesori")} cu doleanțe, {Ro.Count(groups, "grupă", "grupe")} și {Ro.Count(rooms, "auditoriu", "auditorii")} — orarul este gol.");
        await Hold(0.8);
        if (Find(t => t.Text.StartsWith("Datele sunt importate", StringComparison.Ordinal)) is { } card)
            await MoveTo(Center(card));
        await Hold(3.0);

        // 2–4. datele: auditorii, profesori, sarcina didactică
        await GoTo("Auditorii", _main.Rooms, "Auditoriile și destinația lor",
            "Curs / seminar / laborator, capacitate, calculatoare, proiector — la repartizare se alege sala potrivită.");
        await Hold(2.6);
        await GoTo("Profesori", _main.Teachers, "Profesorii și doleanțele lor",
            "Intervalele în care profesorul nu poate sunt respectate automat.");
        await Hold(2.6);
        await GoTo("Sarcina didactică", _main.Activities, "Sarcina didactică — direct din fișierele departamentelor",
            "Import din .xlsx și .docx (DI_sem_1 / 3 / 5, „Date orar f-tea Mat&Inf”), cu previzualizare și verificare.");
        await Hold(2.8);

        // 5. editorul: toate grupele într-un singur tabel, orar gol
        await GoTo("Editor orar", tt, "Editorul: toate grupele într-un singur tabel",
            "Zi × pereche × grupă. Orarul este gol — se face automat sau manual, prin drag & drop.",
            () => _main.Navigate(tt, new TimetableTarget(ScheduleViewMode.Group, "*")));
        await Hold(1.2);
        var view = RealInputTest.Descendants(_win).OfType<TimetableView>().First();

        // 6. manual: activitatea din paletă → celula verde a grupei (tabelul se derulează singur până la ea)
        if (FindButton("Pun manual") is { } manual)
        {
            await MoveTo(Center(manual));
            await Click(() => tt.DismissAutoBannerCommand.Execute(null));
            await Hold(0.4);
        }
        Caption("Manual: drag & drop",
            "Activitatea trasă din paletă se pune în celula grupei: verde = liber, roșu = conflict (profesor, grupă, sală).");
        await Hold(0.6);
        var activity = RealInputTest.Descendants(_win).FirstOrDefault(fe => fe.Tag is ActivityItemVM a && !a.IsComplete && RealInputTest.Visible(_win, fe));
        if (activity?.Tag is ActivityItemVM item)
        {
            bool OfGroup(CellVM c) => c.Entity is StudentGroup g && Audience.Concerns(item.Model.Groups, g.Code);
            await DragDropDemo(view, activity, item, OfGroup);
            await Hold(1.6);
        }

        // 7. automat: restul sarcinii dintr-un clic
        Caption("Repartizare automată — un clic",
            "„Repartizează” pune toată sarcina rămasă: profesori, grupe, sălile potrivite și doleanțele profesorilor.");
        await Hold(0.8);
        if (FindButton("Repartizează") is { } auto)
        {
            await MoveTo(Center(auto));
            int before = d.Lessons.Count;
            _ov.Ripple(_ov.Cursor, _frame);
            await Frames(3);
            var run = tt.AutoPlaceEntityCommand.ExecuteAsync(null);
            while (!run.IsCompleted) await Frame();
            await run;
            await Hold(0.5);
            Caption($"{Ro.Count(d.Lessons.Count, "lecție", "lecții")}, {Ro.Count(store.Report.Errors, "conflict", "conflicte")} — în mai puțin de o secundă",
                $"Orarul întregii facultăți: {Ro.Count(groups, "grupă", "grupe")}, {Ro.Count(teachers, "profesor", "profesori")}, {Ro.Count(rooms, "auditoriu", "auditorii")}. " +
                "Totul se poate ajusta manual; Ctrl+Z anulează.");
            await MoveTo(new Point(1080, 470), 1.0);
            await Hold(2.8);
        }

        // 8. o lecție se mută prin drag & drop
        Caption("Lecțiile se mută prin drag & drop",
            "În celulă liberă = mutare · peste altă lecție = schimb de locuri · Ctrl = copiere · în paletă = scoatere din orar.");
        await Hold(0.6);
        await MoveLessonDemo(view, tt);
        await Hold(1.6);

        // 9. aceleași lecții — din perspectiva profesorilor
        if (Find(t => t.Text == "Profesori", r => r.X > 600 && r.Y < 118) is { } teachersTab)
        {
            await MoveTo(Center(teachersTab));
            await Click();
        }
        await Cut(() => _main.Navigate(tt, new TimetableTarget(ScheduleViewMode.Teacher, "*")), 900);
        Caption("Toți profesorii — același orar, altă perspectivă",
            "Grupe, profesori sau auditorii: fiecare are tabelul lui; conflictele se văd imediat.");
        await Hold(3.0);

        // 10. orarul unei singure grupe
        var group = TimetableBuilder.OrderedGroups(d).FirstOrDefault(g => g.Code == "I2301") ?? TimetableBuilder.OrderedGroups(d).FirstOrDefault();
        if (group != null)
        {
            if (Find(t => t.Text == "Toți profesorii", r => r.X > 600 && r.Y < 118) is { } combo)
            {
                await MoveTo(Center(combo));
                await Click();
            }
            await Cut(() => _main.Navigate(tt, new TimetableTarget(ScheduleViewMode.Group, group.Code)), 900);
            Caption($"Orarul unei grupe — {group.Code}",
                "Săptămâni pare / impare, subgrupe, cursuri comune pe serii, lecții blocate; dublu-clic = editare.");
            await MoveTo(new Point(900, 470), 0.9);
            await Hold(2.6);
        }

        // 11–13. orarul general, exportul, API-ul
        await GoTo("Orarul general", _main.Overview, "Orarul general al facultății",
            "Toate grupele pe o singură foaie, seriile unite pe coloane — gata de tipărit (A3).", wait: 1500);
        await Hold(2.6);
        await GoTo("Export & publicare", _main.Export, "Export: PDF, Excel, CSV, iCalendar, JSON, site static",
            "Orarul fiecărei grupe, al fiecărui profesor și auditoriu — cu previzualizare PDF.", wait: 7000);
        await Hold(3.0);
        await GoTo("Web & API", _main.WebApi, "Server API REST integrat",
            "Site-ul public al orarului, panou web și documentație — pentru site-ul facultății.", wait: 900);
        await Hold(2.6);

        // 14. panoul informativ (ecranele de pe hol)
        if (Find(t => t.Text == "Panou informativ", r => r.X < 290) is { } boardItem)
        {
            await MoveTo(Center(boardItem));
            await Click();
        }
        var s = d.Settings;
        var bvm = new BoardViewModel
        {
            SimDate = SemesterCalendar.MondayOf(s.SemesterStart).AddDays(7 * 4 + 1),
            SimTime = "10:05",
            Simulate = true,
        };
        var board = new BoardWindow { DataContext = bvm, Width = 1536, Height = 864, Left = OffScreenLeft, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false };
        await Cut(() =>
        {
            board.Show();
            _source = board;
            _sourceElement = board;
            _ov.ShowCursor = false;
            _ov.CaptionLeft = 40;
        }, 1600);
        Caption("Panoul informativ — pentru ecranele de pe hol",
            "Ce are loc ACUM și ce URMEAZĂ în fiecare auditoriu; se actualizează singur (F11 — ecran complet).");
        await Hold(3.6);
        await Cut(() =>
        {
            board.Close();
            _source = _win;
            _sourceElement = _win;
            _ov.ShowCursor = true;
            _ov.CaptionLeft = 324;
            _main.Navigate(_main.SettingsPage);
        }, 900);

        // 15. setările: datele demo și ștergerea datelor
        Caption("Setări: datele demo și ștergerea datelor",
            "Datele FMI se reimportă dintr-un clic; orarul, sarcina didactică sau tot proiectul se șterg cu confirmare și Ctrl+Z.");
        if (FindButton("Importă datele demo") is { } demo)
            await MoveTo(Center(demo));
        await Hold(1.6);
        if (Find(t => t.Text == "Ștergerea datelor") is { } erase)
            await MoveTo(Center(erase));
        await Hold(1.8);

        // 16. tema întunecată
        if (Find(t => t.Text == "Temă întunecată", r => r.X < 290) is { } dark)
        {
            await MoveTo(Center(dark));
            await Click();
        }
        await Cut(() =>
        {
            ThemeService.Apply("Dark");
            _main.IsDark = true;
            _main.Navigate(tt, new TimetableTarget(ScheduleViewMode.Group, "*"));
        }, 1200);
        Caption("Temă luminoasă sau întunecată",
            "Interfață modernă, în limba română; salvare automată, Undo / Redo până la 80 de pași.");
        await MoveTo(new Point(980, 430), 1.0);
        await Hold(2.4);

        // 17. final
        _ov.HideCaption(_frame);
        _ov.ShowCursor = false;
        _ov.SetCard(new Card("Orar Studio", "Orarul facultății — automat, fără conflicte",
            new[]
            {
                $"{Ro.Count(d.Lessons.Count, "lecție", "lecții")} repartizate în mai puțin de o secundă",
                "Drag & drop · export PDF / Excel · API web · panou informativ",
                $"github.com/ProiectDeSemestru/OrarStudio — Releases: OrarStudio-{AppVersion}-win-x64.zip",
            },
            "Proiect de semestru — Tehnologii de Programare"), _frame);
        await FadeCard(0.8, show: true);
        await Hold(4.6);
    }

    /// <summary>Navigare din bara laterală: cursorul merge la element, clic, apoi tranziție la pagina nouă și subtitrarea ei.</summary>
    private async Task GoTo(string navText, PageViewModel page, string title, string text, Action? navigate = null, int wait = 700)
    {
        if (Find(t => t.Text == navText, r => r.X < 290) is { } item)
        {
            await MoveTo(Center(item));
            await Click();
        }
        await Cut(navigate ?? (() => _main.Navigate(page)), wait);
        Caption(title, text);
    }

    /// <summary>Tragerea unei activități din paletă: „fantoma" urmează cursorul, tabelul se derulează la celulele verzi, eliberare.</summary>
    private async Task DragDropDemo(TimetableView view, FrameworkElement source, object payload, Func<CellVM, bool> filter)
    {
        var tt = _main.Timetable;
        var grab = new Point(Math.Min(60, source.ActualWidth / 3), source.ActualHeight / 2);
        await MoveTo(Pos(source, grab));
        _ov.Ripple(_ov.Cursor, _frame, small: true);
        await Frames(4);
        tt.BeginDrag(payload);
        view.RevealDropTargets(payload);
        var layer = AdornerLayer.GetAdornerLayer(view.RootGrid);
        var ghost = new DragAdorner(view.RootGrid, source, grab);
        layer?.Add(ghost);
        void Follow(Point p) => ghost.Move(_root.TranslatePoint(p, view.RootGrid));
        try
        {
            Follow(_ov.Cursor);
            await MoveTo(new Point(_ov.Cursor.X + 70, _ov.Cursor.Y + 10), 0.3, Follow);
            await Frames(4);
            var target = OkCell(filter);
            if (target == null) return;
            var (cell, element) = target.Value;
            await MoveTo(Center(element), 1.1, Follow);
            tt.HoverCell(cell);
            await Hold(0.9);
            layer?.Remove(ghost);
            tt.EndDrag();
            tt.Drop(payload, cell, false);
        }
        finally
        {
            layer?.Remove(ghost);
            if (tt.IsDragging) tt.EndDrag();
        }
    }

    /// <summary>Mutarea unei lecții vizibile într-o celulă liberă (verde) a aceleiași coloane.</summary>
    private async Task MoveLessonDemo(TimetableView view, TimetableViewModel tt)
    {
        var cards = RealInputTest.Descendants(_win)
            .Where(fe => fe.Name == "Card" && fe.Tag is LessonCardVM && RealInputTest.Visible(_win, fe) && RealInputTest.AwayFromEdges(fe))
            .Take(14).ToList();
        foreach (var el in cards)
        {
            var card = (LessonCardVM)el.Tag;
            tt.BeginDrag(card);
            var target = OkCell(c => ReferenceEquals(c.Entity, card.Owner));
            tt.EndDrag();
            if (target == null) continue;

            var grab = new Point(el.ActualWidth / 2, el.ActualHeight / 2);
            await MoveTo(Pos(el, grab));
            _ov.Ripple(_ov.Cursor, _frame, small: true);
            await Frames(4);
            tt.Select(card);
            tt.BeginDrag(card);
            var layer = AdornerLayer.GetAdornerLayer(view.RootGrid);
            var ghost = new DragAdorner(view.RootGrid, el, grab);
            layer?.Add(ghost);
            void Follow(Point p) => ghost.Move(_root.TranslatePoint(p, view.RootGrid));
            try
            {
                Follow(_ov.Cursor);
                await Frames(3);
                var (cell, element) = target.Value;
                await MoveTo(Center(element), 1.0, Follow);
                tt.HoverCell(cell);
                await Hold(0.8);
                layer?.Remove(ghost);
                tt.EndDrag();
                tt.Drop(card, cell, false);
            }
            finally
            {
                layer?.Remove(ghost);
                if (tt.IsDragging) tt.EndDrag();
            }
            return;
        }
    }

    /// <summary>O celulă verde, liberă, vizibilă, departe de marginile tabelului (calculul real al editorului).</summary>
    private (CellVM Cell, FrameworkElement Element)? OkCell(Func<CellVM, bool> filter)
    {
        _win.UpdateLayout();
        foreach (var fe in RealInputTest.Descendants(_win))
        {
            if (fe.Name != "CellBorder" || fe.Tag is not CellVM c) continue;
            if (c.DropState != DropState.Ok || c.HasLessons || !filter(c)) continue;
            if (!RealInputTest.Visible(_win, fe) || !RealInputTest.AwayFromEdges(fe)) continue;
            return (c, fe);
        }
        return null;
    }

    // ───────────────────────── cadre, mișcare, tranziții ─────────────────────────

    private async Task Frame()
    {
        await Dispatcher.Yield(DispatcherPriority.Background);
        _win.UpdateLayout();
        Emit(Grab());
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await Frame();
    }

    private Task Hold(double seconds) => Frames((int)Math.Round(seconds * Fps));

    private void Emit(byte[] frame)
    {
        _sink.Add(frame);
        _last = frame;
        _frame++;
    }

    private byte[] Grab()
    {
        double sw = _sourceElement.ActualWidth, sh = _sourceElement.ActualHeight;
        var rtb = new RenderTargetBitmap(W, H, 96.0 * W / sw, 96.0 * H / sh, PixelFormats.Pbgra32);
        rtb.Render(_source);
        rtb.Render(_ov.Render(_frame, new Size(sw, sh), W / sw));
        var buffer = new byte[W * H * 4];
        rtb.CopyPixels(buffer, W * 4, 0);
        return buffer;
    }

    /// <summary>Cursorul se mișcă lin (accelerare / frânare, ușor arcuit) până la punct.</summary>
    private async Task MoveTo(Point target, double seconds = 0, Action<Point>? follow = null)
    {
        var from = _ov.Cursor;
        double dx = target.X - from.X, dy = target.Y - from.Y, dist = Math.Sqrt(dx * dx + dy * dy);
        if (seconds <= 0) seconds = Math.Clamp(0.35 + dist / 1500, 0.45, 1.15);
        int n = Math.Max(1, (int)Math.Round(seconds * Fps));
        for (int k = 1; k <= n; k++)
        {
            double t = k / (double)n;
            double e = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
            var p = new Point(from.X + dx * e, from.Y + dy * e);
            if (dist > 1)
            {
                double arc = Math.Sin(Math.PI * e) * Math.Min(50, dist * 0.07);
                p = new Point(p.X - dy / dist * arc, p.Y + dx / dist * arc);
            }
            _ov.Cursor = p;
            follow?.Invoke(p);
            await Frame();
        }
    }

    private async Task Click(Action? action = null)
    {
        _ov.Ripple(_ov.Cursor, _frame);
        await Frames(3);
        action?.Invoke();
        await Frames(5);
    }

    /// <summary>Tranziție: ultimul cadru se topește în cadrul de după schimbare (pagina nouă, deja desenată).</summary>
    private async Task Cut(Action change, int waitMs, double seconds = 0.45)
    {
        var a = _last ?? Grab();
        change();
        await Idle(waitMs);
        _win.UpdateLayout();
        var b = Grab();
        int n = Math.Max(2, (int)Math.Round(seconds * Fps));
        for (int k = 1; k < n; k++) Emit(Blend(a, b, k / (double)n));
        Emit(b);
    }

    private async Task FadeCard(double seconds, bool show)
    {
        int n = Math.Max(1, (int)Math.Round(seconds * Fps));
        for (int k = 1; k <= n; k++)
        {
            double t = k / (double)n;
            _ov.CardOpacity = show ? t : 1 - t;
            await Frame();
        }
        if (!show) _ov.ClearCard();
    }

    private static byte[] Blend(byte[] a, byte[] b, double t)
    {
        var r = new byte[a.Length];
        int tb = (int)Math.Round(t * 256), ta = 256 - tb;
        for (int i = 0; i < r.Length; i++) r[i] = (byte)((a[i] * ta + b[i] * tb) >> 8);
        return r;
    }

    private void Caption(string title, string text) => _ov.SetCaption(title, text, _frame);

    // ───────────────────────── elementele interfeței ─────────────────────────

    private FrameworkElement? Find(Func<TextBlock, bool> match, Func<Rect, bool>? where = null) =>
        RealInputTest.Descendants(_win).OfType<TextBlock>()
            .FirstOrDefault(t => t.IsVisible && t.ActualWidth > 0 && match(t) && (where == null || where(Bounds(t))));

    /// <summary>Butonul cu textul dat (centrul lui — ținta cursorului).</summary>
    private FrameworkElement? FindButton(string text)
    {
        var label = Find(t => t.Text == text);
        DependencyObject? d = label;
        while (d != null && d is not Button) d = VisualTreeHelper.GetParent(d);
        return d as Button ?? label;
    }

    private Rect Bounds(FrameworkElement fe)
    {
        var p = fe.TranslatePoint(new Point(0, 0), _root);
        return new Rect(p, new Size(fe.ActualWidth, fe.ActualHeight));
    }

    private Point Center(FrameworkElement fe) => Pos(fe, new Point(fe.ActualWidth / 2, fe.ActualHeight / 2));

    private Point Pos(FrameworkElement fe, Point local) => fe.TranslatePoint(local, _root);

    private static async Task Idle(int ms)
    {
        if (ms > 0) await Task.Delay(ms);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    // ───────────────────────── stratul desenat peste cadre: cursor, subtitrări, cadre de titlu ─────────────────────────

    private sealed record Card(string Title, string Subtitle, string[] Lines, string Footer);

    private sealed class Overlay
    {
        public Point Cursor = new(768, 432);
        public bool ShowCursor = true;
        public double CaptionLeft = 324;
        public double CardOpacity = 1;

        private Point _ripple;
        private int _rippleFrame = -1000;
        private bool _rippleSmall;
        private (string Title, string Text)? _caption, _previous;
        private int _captionFrame = -1000;
        private Card? _card;
        private int _cardFrame;

        private static readonly FontFamily Family = Application.Current?.TryFindResource("Font.UI") as FontFamily ?? new FontFamily("Segoe UI");
        private static readonly Brush Accent = Frozen(new SolidColorBrush(Color.FromRgb(0x81, 0x8C, 0xF8)));
        private static readonly Brush CaptionBack = Frozen(new SolidColorBrush(Color.FromArgb(238, 15, 23, 42)));
        private static readonly Brush CaptionText = Frozen(new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1)));
        private static readonly ImageSource? Logo = LoadLogo();

        public void SetCaption(string title, string text, int frame)
        {
            _previous = _caption;
            _caption = (title, text);
            _captionFrame = frame;
        }

        public void HideCaption(int frame)
        {
            _previous = _caption;
            _caption = null;
            _captionFrame = frame;
        }

        public void Ripple(Point at, int frame, bool small = false)
        {
            _ripple = at;
            _rippleFrame = frame;
            _rippleSmall = small;
        }

        public void SetCard(Card card, int frame)
        {
            _card = card;
            _cardFrame = frame;
        }

        public void ClearCard()
        {
            _card = null;
            CardOpacity = 1;
        }

        public DrawingVisual Render(int frame, Size size, double pixelsPerDip)
        {
            var visual = new DrawingVisual();
            using var dc = visual.RenderOpen();

            // subtitrarea: cea veche dispare (5 cadre), cea nouă apare urcând ușor (9 cadre)
            int age = frame - _captionFrame;
            if (_previous is { } prev && age < 5)
                DrawCaption(dc, prev, size, pixelsPerDip, 1 - age / 5.0, 0);
            if (_caption is { } cap && age >= 4)
            {
                double t = Math.Clamp((age - 4) / 9.0, 0, 1);
                double e = 1 - Math.Pow(1 - t, 3);
                DrawCaption(dc, cap, size, pixelsPerDip, e, (1 - e) * 14);
            }

            if (_card != null) DrawCard(dc, _card, frame - _cardFrame, size, pixelsPerDip);

            if (ShowCursor && _card == null)
            {
                int ra = frame - _rippleFrame;
                if (ra >= 0 && ra < 12)
                {
                    double t = ra / 12.0;
                    double radius = (_rippleSmall ? 5 : 8) + (_rippleSmall ? 14 : 24) * t;
                    var fill = new SolidColorBrush(Color.FromArgb((byte)(70 * (1 - t)), 0x63, 0x66, 0xF1));
                    var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(210 * (1 - t)), 0x63, 0x66, 0xF1)), 2.5);
                    dc.DrawEllipse(fill, pen, _ripple, radius, radius);
                }
                DrawCursor(dc, Cursor);
            }
            return visual;
        }

        private static void DrawCursor(DrawingContext dc, Point p)
        {
            var pts = new[] { new Point(0, 0), new Point(0, 19), new Point(4.8, 14.6), new Point(8.2, 22), new Point(11.2, 20.7), new Point(7.9, 13.5), new Point(14, 13.5) };
            StreamGeometry Arrow(double ox, double oy)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(p.X + pts[0].X + ox, p.Y + pts[0].Y + oy), true, true);
                    c.PolyLineTo(pts.Skip(1).Select(q => new Point(p.X + q.X + ox, p.Y + q.Y + oy)).ToList(), true, true);
                }
                g.Freeze();
                return g;
            }
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), null, Arrow(1.6, 2.2));
            dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1.3) { LineJoin = PenLineJoin.Round }, Arrow(0, 0));
        }

        private void DrawCaption(DrawingContext dc, (string Title, string Text) cap, Size size, double ppd, double alpha, double shift)
        {
            if (alpha <= 0.01) return;
            double maxW = Math.Min(660, size.Width - CaptionLeft - 80);
            var title = Text(cap.Title, 22, FontWeights.SemiBold, Brushes.White, maxW, ppd);
            var text = Text(cap.Text, 15.5, FontWeights.Normal, CaptionText, maxW, ppd);
            text.LineHeight = 22;
            double w = Math.Max(title.Width, text.Width) + 50, h = title.Height + text.Height + 38;
            var rect = new Rect(CaptionLeft, size.Height - 40 - h + shift, w, h);
            dc.PushOpacity(alpha);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), null, new Rect(rect.X + 2, rect.Y + 4, rect.Width, rect.Height), 15, 15);
            dc.DrawRoundedRectangle(CaptionBack, null, rect, 14, 14);
            dc.DrawRoundedRectangle(Accent, null, new Rect(rect.X + 12, rect.Y + 16, 4, rect.Height - 32), 2, 2);
            dc.DrawText(title, new Point(rect.X + 30, rect.Y + 15));
            dc.DrawText(text, new Point(rect.X + 30, rect.Y + 21 + title.Height));
            dc.Pop();
        }

        private void DrawCard(DrawingContext dc, Card card, int age, Size size, double ppd)
        {
            dc.PushOpacity(CardOpacity);
            var bg = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop(Color.FromRgb(0x14, 0x12, 0x3A), 0),
                    new GradientStop(Color.FromRgb(0x31, 0x2E, 0x81), 0.55),
                    new GradientStop(Color.FromRgb(0x5B, 0x21, 0xB6), 1),
                },
            };
            dc.DrawRectangle(bg, null, new Rect(size));

            // motivul: o grilă discretă de „lecții" (curs / seminar / laborator), ca un orar în fundal
            var rnd = new Random(7);
            var colors = new[] { Color.FromRgb(0x63, 0x66, 0xF1), Color.FromRgb(0x10, 0xB9, 0x81), Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xFF, 0xFF, 0xFF) };
            double cw = 92, ch = 46, gap = 10;
            for (double y = 18; y < size.Height; y += ch + gap)
            for (double x = 18; x < size.Width; x += cw + gap)
            {
                int k = rnd.Next(10);
                byte a = (byte)(k < 3 ? 34 : 12);
                var col = k < 3 ? colors[k] : colors[3];
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(a, col.R, col.G, col.B)), null, new Rect(x, y, cw, ch), 8, 8);
            }
            var vignette = new RadialGradientBrush(Color.FromArgb(200, 0x14, 0x12, 0x3A), Color.FromArgb(0, 0x14, 0x12, 0x3A))
            {
                RadiusX = 0.42,
                RadiusY = 0.5,
            };
            dc.DrawRectangle(vignette, null, new Rect(size));

            double In(int delay) => Math.Clamp((age - delay) / 14.0, 0, 1);
            double cx = size.Width / 2, y0 = size.Height / 2 - 190;

            double a0 = In(0);
            dc.PushOpacity(a0);
            if (Logo != null) dc.DrawImage(Logo, new Rect(cx - 44, y0 + (1 - a0) * 16, 88, 88));
            dc.Pop();

            var title = Text(card.Title, 68, FontWeights.Bold, Brushes.White, 1200, ppd, TextAlignment.Center);
            double a1 = In(4);
            dc.PushOpacity(a1);
            dc.DrawText(title, new Point(cx - 600, y0 + 104 + (1 - a1) * 18));
            dc.Pop();

            var subtitle = Text(card.Subtitle, 27, FontWeights.Normal, new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xFE)), 1200, ppd, TextAlignment.Center);
            double a2 = In(9);
            dc.PushOpacity(a2);
            dc.DrawText(subtitle, new Point(cx - 600, y0 + 196 + (1 - a2) * 18));
            dc.Pop();

            double ly = y0 + 268;
            for (int i = 0; i < card.Lines.Length; i++)
            {
                var line = Text(card.Lines[i], 19, FontWeights.Normal, new SolidColorBrush(Color.FromRgb(0xE0, 0xE7, 0xFF)), 1200, ppd);
                double ai = In(15 + i * 5);
                double lx = cx - line.Width / 2 + 9;
                dc.PushOpacity(ai);
                dc.DrawEllipse(Accent, null, new Point(lx - 16, ly + 13 + (1 - ai) * 12), 4, 4);
                dc.DrawText(line, new Point(lx, ly + (1 - ai) * 12));
                dc.Pop();
                ly += 38;
            }

            var footer = Text(card.Footer, 15, FontWeights.Normal, new SolidColorBrush(Color.FromRgb(0xA5, 0xB4, 0xFC)), 1200, ppd, TextAlignment.Center);
            dc.PushOpacity(In(30));
            dc.DrawText(footer, new Point(cx - 600, size.Height - 64));
            dc.Pop();
            dc.Pop();
        }

        private static FormattedText Text(string s, double size, FontWeight weight, Brush brush, double maxWidth, double ppd, TextAlignment align = TextAlignment.Left)
        {
            var ft = new FormattedText(s, CultureInfo.GetCultureInfo("ro-RO"), FlowDirection.LeftToRight,
                new Typeface(Family, FontStyles.Normal, weight, FontStretches.Normal), size, brush, ppd)
            {
                MaxTextWidth = maxWidth,
                TextAlignment = align,
            };
            return ft;
        }

        private static ImageSource? LoadLogo()
        {
            try
            {
                var img = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png"));
                img.Freeze();
                return img;
            }
            catch { return null; }
        }

        private static Brush Frozen(SolidColorBrush b)
        {
            b.Freeze();
            return b;
        }
    }

    // ───────────────────────── ieșirea: ffmpeg (MP4) sau imagini PNG ─────────────────────────

    private sealed class FrameSink
    {
        private readonly BlockingCollection<byte[]> _queue = new(boundedCapacity: 6);
        private readonly Task _writer;
        private readonly Process? _ffmpeg;
        private readonly StringBuilder _errors = new();
        public int Count { get; private set; }

        public FrameSink(string? ffmpeg, string output, string dir)
        {
            if (ffmpeg != null)
            {
                var psi = new ProcessStartInfo(ffmpeg)
                {
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };
                foreach (var a in new[]
                         {
                             "-y", "-hide_banner", "-loglevel", "error",
                             "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{W}x{H}", "-framerate", Fps.ToString(CultureInfo.InvariantCulture), "-i", "-",
                             "-c:v", "libx264", "-preset", "medium", "-crf", "19", "-pix_fmt", "yuv420p", "-movflags", "+faststart", output,
                         })
                    psi.ArgumentList.Add(a);
                _ffmpeg = Process.Start(psi)!;
                _ffmpeg.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data == null) return;
                    lock (_errors) _errors.AppendLine(e.Data);
                };
                _ffmpeg.BeginErrorReadLine();
                var stdin = _ffmpeg.StandardInput.BaseStream;
                _writer = Task.Run(() =>
                {
                    foreach (var f in _queue.GetConsumingEnumerable()) stdin.Write(f, 0, f.Length);
                    stdin.Flush();
                    stdin.Close();
                });
            }
            else
            {
                var frames = Path.Combine(dir, "cadre");
                Directory.CreateDirectory(frames);
                _writer = Task.Run(() =>
                {
                    int i = 0;
                    foreach (var f in _queue.GetConsumingEnumerable())
                    {
                        var bmp = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, f, W * 4);
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(bmp));
                        using var fs = File.Create(Path.Combine(frames, $"{i++:00000}.png"));
                        enc.Save(fs);
                    }
                });
            }
        }

        public void Add(byte[] frame)
        {
            _queue.Add(frame);
            Count++;
        }

        public async Task<string> FinishAsync()
        {
            _queue.CompleteAdding();
            try { await _writer; }
            catch (Exception ex) { return "scriere: " + ex.Message; }
            if (_ffmpeg == null) return "ffmpeg lipsă: cadrele PNG sunt în dosarul „cadre”";
            await _ffmpeg.WaitForExitAsync();
            lock (_errors) return $"ffmpeg: cod {_ffmpeg.ExitCode}" + (_errors.Length > 0 ? " — " + _errors : "");
        }
    }
}
