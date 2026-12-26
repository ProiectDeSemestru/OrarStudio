using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OrarStudio.ViewModels;

namespace OrarStudio.UI;

/// <summary>
/// Diagnostic (<c>--snapshot &lt;dosar&gt; --dragtest</c>): drag &amp; drop cu mouse-ul real al sistemului (SendInput) —
/// exact ca un utilizator: apăsare pe element, tragere peste tabel, eliberare pe celulă. Verifică apoi în date
/// că lecția a apărut / s-a mutat. Lucrează pe copia proiectului din dosarul capturilor.
/// </summary>
public static class RealInputTest
{
    public static async Task RunAsync(MainViewModel main, string dir)
    {
        var report = new StringBuilder();
        var win = Application.Current.MainWindow!;
        GetCursorPos(out var originalCursor);
        try
        {
            win.WindowState = WindowState.Normal;
            win.Left = 40;
            win.Top = 40;
            win.Width = 1480;
            win.Height = 920;
            win.Topmost = true;
            win.Activate();
            await Idle(900);

            var store = AppServices.Store;
            var tt = main.Timetable;
            main.Navigate(tt, new TimetableTarget(ScheduleViewMode.Group, "*"));
            await Idle(1200);
            report.AppendLine($"start: {store.Data.Lessons.Count} lecții, {store.Data.Activities.Count} activități, mesajul „orar gol” {(tt.ShowAutoBanner ? "vizibil" : "ascuns")}");

            // 1) activitate din paleta „Sarcina” → celulă liberă a grupei ei (coloana poate fi în afara ecranului:
            //    la pornirea tragerii tabelul se derulează singur până la celulele verzi)
            if (tt.HasLoad)
            {
                tt.Tab = PaletteTab.Load;
                await Idle(500);
                var source = Find(win, fe => fe.Tag is ActivityItemVM a && !a.IsComplete && Visible(win, fe));
                if (source?.Tag is ActivityItemVM item)
                {
                    Func<CellVM, bool> ofGroup = c => c.Entity is StudentGroup g && Audience.Concerns(item.Model.Groups, g.Code);
                    bool visibleBefore = OkCell(win, tt, item, ofGroup) != null;
                    var cell = await Drag(win, source, ofGroup, Path.Combine(dir, "drag-1-activitate.png"));
                    if (cell == null) report.AppendLine("1) activitate → celulă: nicio celulă verde vizibilă nici după pornirea tragerii — EȘEC");
                    else
                    {
                        bool ok = store.Data.Lessons.Any(l => l.ActivityId == item.Model.Id && l.Day == cell.Day && l.Slot == cell.Slot);
                        report.AppendLine($"1) activitate „{item.Title}” → {Ro.Day(cell.Day)}, perechea {cell.Slot}: {(ok ? "OK" : "EȘEC")} (lecții: {store.Data.Lessons.Count}; " +
                                          (visibleBefore ? "celula verde se vedea deja)" : "coloana grupei era în afara ecranului — tabelul s-a derulat singur la ea)"));
                    }
                }
                else report.AppendLine("1) activitate → celulă: nicio activitate vizibilă în paletă");
            }

            // 2) mutarea unei lecții în altă celulă liberă a aceleiași coloane
            await Idle(600);
            var cardEl = Find(win, fe => fe.Tag is LessonCardVM && fe.Name == "Card" && Visible(win, fe));
            if (cardEl?.Tag is LessonCardVM card)
            {
                var owner = card.Owner;
                var id = card.Id;
                var (day0, slot0) = (card.Model.Day, card.Model.Slot);
                var cell = await Drag(win, cardEl, c => ReferenceEquals(c.Entity, owner) && !(c.Day == day0 && c.Slot == slot0), Path.Combine(dir, "drag-2-mutare.png"));
                if (cell == null) report.AppendLine("2) mutare lecție: nicio celulă verde vizibilă în aceeași coloană");
                else
                {
                    var moved = store.Data.Lessons.FirstOrDefault(l => l.Id == id);
                    bool ok = moved != null && moved.Day == cell.Day && moved.Slot == cell.Slot;
                    report.AppendLine($"2) mutare lecție → {Ro.Day(cell.Day)}, perechea {cell.Slot}: {(ok ? "OK" : "EȘEC")}" +
                                      (moved == null ? " (lecția nu mai există)" : $" (acum: ziua {moved.Day}, perechea {moved.Slot})"));
                }
            }
            else report.AppendLine("2) mutare lecție: nicio lecție vizibilă");

            // 3) disciplina din paletă: „S” (seminar) → celulă liberă
            tt.Tab = PaletteTab.Subjects;
            await Idle(600);
            var pill = Find(win, fe => fe.Tag is SubjectDrag s && s.Type == LessonType.Seminar && Visible(win, fe));
            if (pill?.Tag is SubjectDrag drag)
            {
                int before = store.Data.Lessons.Count;
                var cell = await Drag(win, pill, c => c.Entity is StudentGroup, Path.Combine(dir, "drag-3-disciplina.png"));
                if (cell == null) report.AppendLine("3) disciplină S → celulă: nicio celulă verde vizibilă");
                else
                {
                    bool ok = store.Data.Lessons.Any(l => l.SubjectId == drag.Item.Model.Id && l.Type == LessonType.Seminar && l.Day == cell.Day && l.Slot == cell.Slot);
                    report.AppendLine($"3) disciplina „{drag.Item.Name}” (S) → {Ro.Day(cell.Day)}, perechea {cell.Slot}: {(ok ? "OK" : "EȘEC")} (lecții: {before} → {store.Data.Lessons.Count})");
                }
            }
            else report.AppendLine("3) disciplină S → celulă: niciun buton S vizibil");

            // 4) orarul unei singure grupe (fără „Toate …"): activitate → celulă
            var group = TimetableBuilder.OrderedGroups(store.Data).FirstOrDefault(g => store.Data.Activities.Any(a => Audience.Concerns(a.Groups, g.Code)
                                                                                         && Store(a) < a.HoursPerWeek));
            if (group != null)
            {
                main.Navigate(tt, new TimetableTarget(ScheduleViewMode.Group, group.Code));
                await Idle(900);
                tt.Tab = PaletteTab.Load;
                await Idle(500);
                var source = Find(win, fe => fe.Tag is ActivityItemVM a && !a.IsComplete && Visible(win, fe));
                if (source?.Tag is ActivityItemVM item)
                {
                    var cell = await Drag(win, source, _ => true, Path.Combine(dir, "drag-4-grupa.png"));
                    if (cell == null) report.AppendLine($"4) grupa {group.Code}: nicio celulă verde vizibilă");
                    else
                    {
                        bool ok = store.Data.Lessons.Any(l => l.ActivityId == item.Model.Id && l.Day == cell.Day && l.Slot == cell.Slot);
                        report.AppendLine($"4) grupa {group.Code}: activitate „{item.Title}” → {Ro.Day(cell.Day)}, perechea {cell.Slot}: {(ok ? "OK" : "EȘEC")}");
                    }
                }
                else report.AppendLine($"4) grupa {group.Code}: nicio activitate vizibilă");
            }

            report.AppendLine($"final: {store.Data.Lessons.Count} lecții, conflicte {store.Report.Errors}");
        }
        catch (Exception ex)
        {
            report.AppendLine("EROARE: " + ex);
            Log.Error(ex, "Test drag & drop");
        }
        finally
        {
            Send(MouseUp);
            SetCursorPos(originalCursor.X, originalCursor.Y);
            win.Topmost = false;
            File.WriteAllText(Path.Combine(dir, "raport-dragtest.txt"), report.ToString());
            Application.Current.Shutdown();
        }

        static int Store(TeachingActivity a) => AppServices.Store.Lk.PlacedHoursOf(a.Id);
    }

    /// <summary>Înainte de tragere: prima celulă vizibilă pe care elementul ar fi „verde" (calculul real al editorului).</summary>
    private static (CellVM Cell, FrameworkElement Element)? OkCell(Window win, TimetableViewModel tt, object payload, Func<CellVM, bool> filter)
    {
        tt.BeginDrag(payload);
        try
        {
            win.UpdateLayout();
            foreach (var fe in Descendants(win))
            {
                if (fe.Name != "CellBorder" || fe.Tag is not CellVM c) continue;
                if (c.DropState != DropState.Ok || c.HasLessons || !filter(c) || !Visible(win, fe)) continue;
                return (c, fe);
            }
            return null;
        }
        finally { tt.EndDrag(); }
    }

    /// <summary>
    /// Tragere reală, ca un utilizator: mouse-ul sistemului apasă pe sursă și pornește tragerea (câțiva pixeli);
    /// ținta — o celulă verde, liberă, vizibilă, care trece filtrul — se alege abia în timpul tragerii (ce se vede
    /// după derularea automată a tabelului), apoi mouse-ul merge în pași până la ea, se corectează dacă tabelul
    /// s-a mișcat între timp, și eliberează. Întoarce celula țintă (null — nicio celulă verde vizibilă; tragerea se anulează).
    /// </summary>
    private static async Task<CellVM?> Drag(Window win, FrameworkElement source, Func<CellVM, bool> filter, string capture)
    {
        var from = Center(source);
        var disp = win.Dispatcher;
        CellVM? target = null;
        await Task.Run(async () =>
        {
            Move(from);
            await Task.Delay(250);
            Send(MouseDown);
            await Task.Delay(120);
            var start = from;
            for (int i = 1; i <= 8; i++)
            {
                start = new Point(from.X + i * 2.5, from.Y + i);
                Move(start);
                await Task.Delay(25);
            }
            await Task.Delay(600); // tragerea a început: celulele s-au colorat, tabelul s-a derulat la cele verzi

            var found = await disp.InvokeAsync<(CellVM Cell, Point At)?>(() =>
            {
                win.UpdateLayout();
                foreach (var fe in Descendants(win))
                {
                    if (fe.Name != "CellBorder" || fe.Tag is not CellVM c) continue;
                    if (c.DropState != DropState.Ok || c.HasLessons || !filter(c) || !Visible(win, fe) || !AwayFromEdges(fe)) continue;
                    return (c, Center(fe));
                }
                return null;
            });
            if (found == null)
            {
                Move(from);
                await Task.Delay(200);
                Send(MouseUp); // peste paletă: tragerea se anulează
                await Task.Delay(600);
                return;
            }
            target = found.Value.Cell;
            var to = found.Value.At;
            const int steps = 36;
            for (int i = 1; i <= steps; i++)
            {
                double t = i / (double)steps;
                Move(new Point(start.X + (to.X - start.X) * t, start.Y + (to.Y - start.Y) * t));
                await Task.Delay(18);
            }
            // tabelul se poate derula puțin când cursorul trece pe lângă marginea lui: ochiul (aici — o nouă căutare) corectează
            var again = await disp.InvokeAsync<Point?>(() =>
            {
                var fe = Descendants(win).FirstOrDefault(x => x.Name == "CellBorder" && ReferenceEquals(x.Tag, target) && Visible(win, x));
                return fe == null ? null : Center(fe);
            });
            if (again is { } p) to = p;
            for (int i = 0; i < 6; i++)
            {
                Move(new Point(to.X + (i % 2), to.Y));
                await Task.Delay(60);
            }
            try { await disp.InvokeAsync(() => Capture(win, capture)); } catch { /* captura este opțională */ }
            await Task.Delay(150);
            Send(MouseUp);
            await Task.Delay(700);
        });
        await Idle(500);
        return target;
    }

    /// <summary>Celula nu este lângă marginea tabelului (acolo tabelul se derulează singur în timpul tragerii).</summary>
    internal static bool AwayFromEdges(FrameworkElement fe)
    {
        DependencyObject? d = fe;
        while (d != null && d is not System.Windows.Controls.ScrollViewer) d = VisualTreeHelper.GetParent(d);
        if (d is not System.Windows.Controls.ScrollViewer sv) return true;
        var p = fe.TranslatePoint(new Point(fe.ActualWidth / 2, fe.ActualHeight / 2), sv);
        const double margin = 52;
        return p.X >= margin && p.Y >= margin && p.X <= sv.ViewportWidth - margin && p.Y <= sv.ViewportHeight - margin;
    }

    private static Point Center(FrameworkElement fe) => fe.PointToScreen(new Point(fe.ActualWidth / 2, fe.ActualHeight / 2));

    /// <summary>Elementul se vede și nu este acoperit: testul de lovire din centrul lui ajunge chiar la el.</summary>
    internal static bool Visible(Window win, FrameworkElement fe)
    {
        if (!fe.IsVisible || fe.ActualWidth < 8 || fe.ActualHeight < 8) return false;
        var p = fe.TranslatePoint(new Point(fe.ActualWidth / 2, fe.ActualHeight / 2), win);
        if (p.X < 0 || p.Y < 0 || p.X > win.ActualWidth || p.Y > win.ActualHeight) return false;
        var hit = win.InputHitTest(p) as DependencyObject;
        while (hit != null)
        {
            if (ReferenceEquals(hit, fe)) return true;
            hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit);
        }
        return false;
    }

    private static FrameworkElement? Find(DependencyObject root, Func<FrameworkElement, bool> predicate) =>
        Descendants(root).FirstOrDefault(predicate);

    internal static IEnumerable<FrameworkElement> Descendants(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = n - 1; i >= 0; i--)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is FrameworkElement fe) yield return fe;
                stack.Push(c);
            }
        }
    }

    private static async Task Idle(int ms)
    {
        await Task.Delay(ms);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void Capture(Window window, string path)
    {
        if (window.Content is not FrameworkElement root || root.ActualWidth < 1) return;
        var dpi = VisualTreeHelper.GetDpi(window);
        var rtb = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        rtb.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    // ───────────────────────── mouse-ul sistemului (SendInput) ─────────────────────────

    private const uint MouseMove = 0x0001, MouseDown = 0x0002, MouseUp = 0x0004, Absolute = 0x8000, VirtualDesk = 0x4000;

    private static void Move(Point screen)
    {
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
        int nx = (int)Math.Round((screen.X - vx) * 65535.0 / Math.Max(1, vw - 1));
        int ny = (int)Math.Round((screen.Y - vy) * 65535.0 / Math.Max(1, vh - 1));
        SendRaw(nx, ny, MouseMove | Absolute | VirtualDesk);
    }

    private static void Send(uint flags) => SendRaw(0, 0, flags);

    private static void SendRaw(int dx, int dy, uint flags)
    {
        var input = new INPUT { type = 0, mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags } };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public MOUSEINPUT mi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);
}
