using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OrarStudio.Import;
using OrarStudio.ViewModels;
using OrarStudio.Views;

namespace OrarStudio.UI;

/// <summary>
/// Mod de diagnostic (<c>OrarStudio.exe proiect.orar --snapshot &lt;dosar&gt; [--import &lt;fișier&gt;]</c>):
/// parcurge toate paginile și ferestrele pe o copie a proiectului, le salvează ca imagini PNG și verifică
/// serverul API. Fără proiect, arată stările inițiale (proiect gol). Util pentru testare și documentație.
/// </summary>
public static class SnapshotRunner
{
    public static async Task RunAsync(MainViewModel main, string dir, string? importSample)
    {
        var report = new StringBuilder();
        try
        {
            Directory.CreateDirectory(dir);
            // capturile se fac în tema luminoasă (tema utilizatorului se restabilește la final, fără a fi salvată)
            var userTheme = ThemeService.Current;
            ThemeService.Apply("Light");
            main.IsDark = false;
            var win = Application.Current.MainWindow!;
            win.WindowState = WindowState.Normal;
            win.Width = 1480;
            win.Height = 920;
            await Idle(900);

            int i = 1;
            foreach (var nav in main.NavItems.Where(n => n.Page != null))
            {
                main.Navigate(nav.Page!);
                await Idle(nav.Page is ExportViewModel ? 7000 : 700);
                Capture(win, Path.Combine(dir, $"{i++:00}-{nav.Key}.png"));
            }

            // editorul: alte perspective + o lecție selectată
            var store = AppServices.Store;

            // orar gol cu sarcină didactică: repartizarea automată dintr-un clic
            if (store.Data.Lessons.Count == 0 && store.Data.Activities.Count > 0)
            {
                main.Navigate(main.Timetable);
                await Idle(500);
                bool banner = main.Timetable.ShowAutoBanner;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                await main.AutoPlaceAllCommand.ExecuteAsync(null);
                long ms = watch.ElapsedMilliseconds;
                await Idle(1500);
                var lk = new Lookups(store.Data);
                int incomplete = store.Data.Activities.Count(a => lk.PlacedHoursOf(a.Id) < a.HoursPerWeek);
                report.AppendLine($"repartizare automată: mesaj în editor {(banner ? "da" : "NU")} → {store.Data.Lessons.Count} lecții în {ms} ms, " +
                                  $"activități neplasate {incomplete}, conflicte {store.Report.Errors}, avertismente {store.Report.Warnings}, mesaj ascuns {(!main.Timetable.ShowAutoBanner ? "da" : "NU")}");
                Capture(win, Path.Combine(dir, $"{i++:00}-repartizare-automata.png"));
            }
            var teacher = store.Data.Teachers.OrderByDescending(t => store.Data.Lessons.Count(l => l.TeacherId == t.Id)).FirstOrDefault();
            if (teacher != null)
            {
                main.Navigate(main.Timetable, new TimetableTarget(ScheduleViewMode.Teacher, teacher.Id.ToString()));
                await Idle(700);
                Capture(win, Path.Combine(dir, $"{i++:00}-orar-profesor.png"));
            }
            var room = store.Data.Rooms.FirstOrDefault(r => r.AllowsLaborator);
            if (room != null)
            {
                main.Navigate(main.Timetable, new TimetableTarget(ScheduleViewMode.Room, room.Id.ToString()));
                await Idle(700);
                Capture(win, Path.Combine(dir, $"{i++:00}-orar-auditoriu.png"));
            }
            var group = TimetableBuilder.OrderedGroups(store.Data).FirstOrDefault(g => g.Code.StartsWith("I2"));
            if (group != null)
            {
                var lesson = store.Data.Lessons.FirstOrDefault(l => Audience.Concerns(l.Groups, group.Code) && l.Type == LessonType.Laborator);
                main.Navigate(main.Timetable, new TimetableTarget(ScheduleViewMode.Group, group.Code, lesson?.Id));
                await Idle(700);
                Capture(win, Path.Combine(dir, $"{i++:00}-orar-grupa-selectie.png"));

                // simulare drag & drop (evidențierea celulelor)
                var pending = store.Data.Activities.FirstOrDefault(a => Audience.Concerns(a.Groups, group.Code));
                if (pending != null && main.Timetable.Pending.Count == 0)
                    main.Timetable.ShowCompleted = true;
                var item = main.Timetable.Pending.FirstOrDefault();
                if (item != null)
                {
                    main.Timetable.BeginDrag(item);
                    await Idle(400);
                    Capture(win, Path.Combine(dir, $"{i++:00}-orar-drag.png"));
                    main.Timetable.EndDrag();
                }

                if (lesson != null)
                {
                    var editor = new LessonEditorWindow { DataContext = LessonEditorViewModel.ForExisting(lesson) };
                    editor.Show();
                    await Idle(700);
                    Capture(editor, Path.Combine(dir, $"{i++:00}-dialog-editare.png"));
                    editor.Close();
                }
            }

            // deschiderea editorului din meniu: întotdeauna „Toate …" (nu prima grupă / primul profesor), în perspectiva curentă
            foreach (var probe in new[] { group == null ? null : new TimetableTarget(ScheduleViewMode.Group, group.Code),
                                          teacher == null ? null : new TimetableTarget(ScheduleViewMode.Teacher, teacher.Id.ToString()) })
            {
                if (probe == null) continue;
                main.Navigate(main.Timetable, probe);
                await Idle(300);
                string before = main.Timetable.SelectedEntity?.Label ?? "—";
                main.Navigate(main.Dashboard);
                await Idle(300);
                main.Navigate(main.Timetable);
                await Idle(500);
                report.AppendLine($"editor: deschis „{before}”, apoi din meniu → „{main.Timetable.SelectedEntity?.Label}”");
            }

            // vizualizarea „Toate grupele / Toți profesorii / Toate auditoriile"
            foreach (var (mode, name) in new[] { (ScheduleViewMode.Group, "toate-grupele"), (ScheduleViewMode.Teacher, "toti-profesorii"), (ScheduleViewMode.Room, "toate-auditoriile") })
            {
                main.Navigate(main.Timetable, new TimetableTarget(mode, "*"));
                await Idle(1500);
                Capture(win, Path.Combine(dir, $"{i++:00}-orar-{name}.png"));
            }
            var labCard = main.Timetable.MatrixCellItems.OfType<CellVM>().SelectMany(c => c.Cards).FirstOrDefault(c => c.Type == LessonType.Laborator);
            if (labCard != null)
            {
                main.Timetable.Select(labCard);
                main.Timetable.BeginDrag(labCard);
                await Idle(600);
                Capture(win, Path.Combine(dir, $"{i++:00}-orar-toate-auditoriile-drag.png"));
                main.Timetable.EndDrag();
            }

            // proiect gol: orarul se construiește direct în tabel — grupe, auditorii, profesor, disciplină, apoi tragere
            if (store.Data.Groups.Count == 0)
            {
                main.Navigate(main.Timetable, new TimetableTarget(ScheduleViewMode.Group, "*"));
                await Idle(800);
                var z = main.Timetable;
                z.NewGroupCode = "I2301, I2302";
                z.AddGroupCommand.Execute(null);
                z.Tab = PaletteTab.Rooms;
                foreach (var name in new[] { "Amf. 101", "305", "Lab 401" })
                {
                    z.PaletteSearch = name;
                    z.QuickAddCommand.Execute(null);
                }
                z.Tab = PaletteTab.Teachers;
                z.PaletteSearch = "A. Ionescu, conf. univ.";
                z.QuickAddCommand.Execute(null);
                z.Tab = PaletteTab.Subjects;
                z.PaletteSearch = "Programarea calculatoarelor";
                z.QuickAddCommand.Execute(null);
                z.PaletteSearch = "";
                await Idle(500);

                CellVM? At(string code, int day, int slot) => z.MatrixCellItems.OfType<CellVM>()
                    .FirstOrDefault(c => c.Day == day && c.Slot == slot && c.Entity is StudentGroup g && g.Code == code);
                var subj = z.SubjectItems.FirstOrDefault();
                if (subj != null && At("I2301", 0, 1) != null)
                {
                    z.Drop(subj.Curs, At("I2301", 0, 1)!, false);
                    z.Drop(subj.Curs, At("I2302", 0, 1)!, false);     // același interval → curs comun
                    z.Drop(subj.Lab, At("I2301", 0, 2)!, false);
                    z.Drop(subj.Seminar, At("I2302", 0, 2)!, false);
                    var course = store.Data.Lessons.FirstOrDefault(l => l.Type == LessonType.Curs);
                    z.Tab = PaletteTab.Teachers;
                    var prof = z.TeacherItems.FirstOrDefault();
                    if (course != null && prof != null) z.Drop(prof, At("I2301", 0, 1)!, false, course.Id);
                }
                await Idle(900);
                Capture(win, Path.Combine(dir, $"{i++:00}-editor-de-la-zero.png"));
                report.AppendLine($"de la zero: {store.Data.Groups.Count} grupe, {store.Data.Lessons.Count} lecții, conflicte: {store.Report.Errors} — " +
                                  string.Join("; ", store.Data.Lessons.Select(l =>
                                      $"{Ro.TypeShort(l.Type)} {Audience.Format(l.Groups)} {Ro.Day(l.Day)} {l.Slot} prof. {store.Lk.TeacherName(l.TeacherId)} aud. {store.Lk.RoomName(l.RoomId)}")));
            }

            // editorul simplu: „Toate grupele" + paleta (disciplina C/S/L, profesorul) trase în tabel; modificarea se anulează
            main.Navigate(main.Timetable, new TimetableTarget(ScheduleViewMode.Group, "*"));
            await Idle(1200);
            var tt = main.Timetable;
            tt.Tab = PaletteTab.Subjects;
            await Idle(500);
            Capture(win, Path.Combine(dir, $"{i++:00}-editor-discipline.png"));
            var subjectItem = tt.SubjectItems.FirstOrDefault();
            if (subjectItem != null)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                tt.BeginDrag(subjectItem.Seminar);
                report.AppendLine($"editor: colorarea a {tt.MatrixCellItems.OfType<CellVM>().Count()} celule la începutul tragerii: {watch.ElapsedMilliseconds} ms");
                var free =tt.MatrixCellItems.OfType<CellVM>().FirstOrDefault(c => !c.HasLessons && c.DropState == DropState.Ok);
                if (free != null) tt.HoverCell(free);
                await Idle(600);
                Capture(win, Path.Combine(dir, $"{i++:00}-editor-drag-disciplina.png"));
                tt.EndDrag();
                if (free != null)
                {
                    int before = store.Data.Lessons.Count;
                    tt.Drop(subjectItem.Seminar, free, false);
                    await Idle(900);
                    Capture(win, Path.Combine(dir, $"{i++:00}-editor-lectie-noua.png"));
                    var added = store.Data.Lessons.LastOrDefault();
                    report.AppendLine($"editor: „{subjectItem.Name}” (seminar) → {Ro.Day(free.Day)}, perechea {free.Slot}: lecții {before} → {store.Data.Lessons.Count}, " +
                                      $"profesor: {store.Lk.TeacherName(added?.TeacherId)}, auditoriu: {store.Lk.RoomName(added?.RoomId)}");
                    store.Undo();
                    await Idle(500);
                }
            }
            tt.Tab = PaletteTab.Teachers;
            await Idle(400);
            var teacherItem = tt.TeacherItems.FirstOrDefault();
            if (teacherItem != null)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                tt.BeginDrag(teacherItem);
                report.AppendLine($"editor: colorarea pentru profesor: {watch.ElapsedMilliseconds} ms");
                await Idle(600);
                Capture(win, Path.Combine(dir, $"{i++:00}-editor-drag-profesor.png"));
                tt.EndDrag();
            }
            var header = tt.MatrixHeaderItems.OfType<EntityHeaderVM>().FirstOrDefault();
            if (header != null && tt.HasLoad)
            {
                tt.ToggleFocus(header);
                await Idle(600);
                Capture(win, Path.Combine(dir, $"{i++:00}-editor-sarcina-grupei.png"));
                tt.ClearFocusCommand.Execute(null);
            }
            int zoom = tt.Zoom;
            tt.Zoom = 2;
            await Idle(900);
            Capture(win, Path.Combine(dir, $"{i++:00}-editor-celule-mari.png"));
            tt.Zoom = zoom;
            await Idle(400);

            // performanța editorului (diagnostic): începutul tragerii, trecerea peste celule, eliberarea, anularea
            var dropCell = tt.MatrixCellItems.OfType<CellVM>().FirstOrDefault(c => !c.HasLessons);
            if (subjectItem != null && dropCell != null)
            {
                var disp = Application.Current.Dispatcher;
                var w = System.Diagnostics.Stopwatch.StartNew();
                async Task<long> Drawn()
                {
                    await disp.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    return w.ElapsedMilliseconds;
                }
                tt.BeginDrag(subjectItem.Lab);
                long begin = w.ElapsedMilliseconds, beginDrawn = await Drawn();
                var path = tt.MatrixCellItems.OfType<CellVM>().Take(60).ToList();
                w.Restart();
                foreach (var c in path)
                {
                    tt.HoverCell(c);
                    await Drawn();
                }
                long hover = w.ElapsedMilliseconds;
                tt.EndDrag();
                await Drawn();
                w.Restart();
                tt.Drop(subjectItem.Lab, dropCell, false);
                long drop = w.ElapsedMilliseconds, dropDrawn = await Drawn();
                w.Restart();
                store.Undo();
                long undo = w.ElapsedMilliseconds, undoDrawn = await Drawn();
                w.Restart();
                Json.Serialize(store.Data, false);
                long ser = w.ElapsedMilliseconds;
                w.Restart();
                var lkProbe = new Lookups(store.Data);
                long lkMs = w.ElapsedMilliseconds;
                w.Restart();
                ConflictService.Analyze(store.Data, lkProbe);
                long analyze = w.ElapsedMilliseconds;
                w.Restart();
                tt.Refresh();
                long refresh = w.ElapsedMilliseconds, refreshDrawn = await Drawn();
                w.Restart();
                tt.Mode = ScheduleViewMode.Teacher;
                long teachers = w.ElapsedMilliseconds, teachersDrawn = await Drawn();
                w.Restart();
                tt.Mode = ScheduleViewMode.Group;
                long groups = w.ElapsedMilliseconds, groupsDrawn = await Drawn();
                report.AppendLine($"perf: început tragere {begin} ms (+desen {beginDrawn - begin}) · 60 de celule {hover} ms · " +
                                  $"eliberare {drop} ms (+desen {dropDrawn - drop}) · anulare {undo} ms (+desen {undoDrawn - undo}) · " +
                                  $"serializare {ser} ms · Lookups {lkMs} ms · conflicte {analyze} ms · Refresh {refresh} ms (+desen {refreshDrawn - refresh}) · " +
                                  $"„Toți profesorii” {teachers} ms (+desen {teachersDrawn - teachers}) · „Toate grupele” {groups} ms (+desen {groupsDrawn - groups})");
            }

            // import (previzualizare): fișierul dat cu --import
            if (importSample != null && File.Exists(importSample))
            {
                var preview = LoadImporter.Parse(new[] { importSample }, store.Data.Settings);
                var import = new ImportWindow { DataContext = new ImportViewModel(preview, store.Data) };
                import.Show();
                await Idle(900);
                Capture(import, Path.Combine(dir, $"{i++:00}-dialog-import.png"));
                import.Close();
                report.AppendLine($"import {Path.GetFileName(importSample)}: {preview.Rows.Count} rânduri, {preview.Messages.Count} mesaje, doleanțe: {preview.SuggestedUnavailable.Count}");
            }

            var auto = new AutoScheduleWindow { DataContext = new AutoScheduleViewModel() };
            auto.Show();
            await Idle(500);
            Capture(auto, Path.Combine(dir, $"{i++:00}-dialog-generare.png"));
            auto.Close();

            var msg = new MessageWindow("Ștergere lecție", "Scoateți „Fundamentele Programării” din orar?", "Șterge", "Anulează", MessageKind.Danger);
            msg.Show();
            await Idle(300);
            Capture(msg, Path.Combine(dir, $"{i++:00}-dialog-confirmare.png"));
            msg.Close();

            // panoul informativ (simulare: o zi din semestru, ora 10:05)
            var s = store.Data.Settings;
            var bvm = new BoardViewModel();
            bvm.SimDate = SemesterCalendar.MondayOf(s.SemesterStart).AddDays(7 * 4 + 1);
            bvm.SimTime = "10:05";
            bvm.Simulate = true;
            var board = new BoardWindow { DataContext = bvm, Width = 1600, Height = 920 };
            board.Show();
            await Idle(1200);
            Capture(board, Path.Combine(dir, $"{i++:00}-panou.png"));
            board.Close();

            // tema întunecată
            var originalTheme = userTheme;
            ThemeService.Apply("Dark");
            main.IsDark = true;
            main.Navigate(main.Dashboard);
            await Idle(700);
            Capture(win, Path.Combine(dir, $"{i++:00}-dark-dashboard.png"));
            main.Navigate(main.Timetable);
            await Idle(700);
            Capture(win, Path.Combine(dir, $"{i++:00}-dark-orar.png"));
            ThemeService.Apply(originalTheme);
            main.IsDark = originalTheme == "Dark";

            // API
            const int port = 5099;
            if (await AppServices.Api.StartAsync(port, false))
            {
                using var http = new HttpClient();
                var g = group?.Code ?? "I2301";
                foreach (var (name, url) in new[]
                         {
                             ("health", "/api/health"), ("info", "/api/info"), ("groups", "/api/groups"),
                             ("schedule-group", $"/api/schedule/group/{g}"), ("now", "/api/now?mode=rooms&at=" + Uri.EscapeDataString($"{bvm.SimDate:yyyy-MM-dd}T10:05")),
                             ("lessons-filter", $"/api/lessons?group={g}&day=1"), ("index", "/"), ("board", "/board"), ("docs", "/docs"),
                         })
                {
                    try
                    {
                        var resp = await http.GetAsync($"http://localhost:{port}{url}");
                        var body = await resp.Content.ReadAsStringAsync();
                        File.WriteAllText(Path.Combine(dir, $"api-{name}.txt"), body.Length > 20000 ? body[..20000] : body);
                        report.AppendLine($"API {url}: {(int)resp.StatusCode} {resp.Content.Headers.ContentType} {body.Length} bytes");
                    }
                    catch (Exception ex) { report.AppendLine($"API {url}: EROARE {ex.Message}"); }
                }
                try
                {
                    var pdf = await http.GetByteArrayAsync($"http://localhost:{port}/api/pdf/group/{g}");
                    File.WriteAllBytes(Path.Combine(dir, "api-group.pdf"), pdf);
                    report.AppendLine($"API pdf: {pdf.Length} bytes");
                }
                catch (Exception ex) { report.AppendLine($"API pdf: EROARE {ex.Message}"); }
                await AppServices.Api.StopAsync();
            }
            else report.AppendLine("API: nu a pornit");

            // Setări: ștergerea datelor (trei niveluri, fiecare anulat apoi cu Ctrl+Z) și importul datelor demo
            {
                var sp = main.SettingsPage;
                var dd = store.Data;
                main.Navigate(sp);
                await Idle(600);
                Capture(win, Path.Combine(dir, $"{i++:00}-setari-date.png"));
                int lessons0 = dd.Lessons.Count, acts0 = dd.Activities.Count, groups0 = dd.Groups.Count, rooms0 = dd.Rooms.Count;
                var sb = new StringBuilder("setări: ");
                Dialogs.AutoAnswer = true;
                try
                {
                    sp.ClearTimetableCommand.Execute(null);
                    sb.Append($"golește orarul {lessons0} → {dd.Lessons.Count} (sarcina {dd.Activities.Count}) → Ctrl+Z ");
                    store.Undo();
                    sb.Append($"{dd.Lessons.Count} · ");

                    sp.ClearLoadCommand.Execute(null);
                    sb.Append($"șterge sarcina {acts0} → {dd.Activities.Count} (lecții {dd.Lessons.Count}, grupe {dd.Groups.Count}) → Ctrl+Z ");
                    store.Undo();
                    sb.Append($"{dd.Activities.Count} · ");

                    sp.ClearAllCommand.Execute(null);
                    await Idle(500);
                    sb.Append($"șterge tot → {dd.Lessons.Count + dd.Activities.Count + dd.Groups.Count + dd.Teachers.Count + dd.Subjects.Count + dd.Rooms.Count} elemente · ");
                    Capture(win, Path.Combine(dir, $"{i++:00}-setari-proiect-gol.png"));

                    await sp.ImportDemoCommand.ExecuteAsync(null);
                    await Idle(700);
                    sb.Append($"import demo → {dd.Activities.Count} activități, {dd.Groups.Count} grupe, {dd.Teachers.Count} profesori, {dd.Rooms.Count} auditorii, {dd.Lessons.Count} lecții · ");
                    Capture(win, Path.Combine(dir, $"{i++:00}-dupa-import-demo.png"));

                    store.Undo();
                    store.Undo();
                    bool restored = dd.Lessons.Count == lessons0 && dd.Activities.Count == acts0 && dd.Groups.Count == groups0 && dd.Rooms.Count == rooms0;
                    sb.Append($"Ctrl+Z ×2 → {dd.Lessons.Count} lecții, {dd.Activities.Count} activități: {(restored ? "restaurat" : "NU s-a restaurat")}");
                }
                finally { Dialogs.AutoAnswer = null; }
                report.AppendLine(sb.ToString());
            }

            report.AppendLine($"lecții: {store.Data.Lessons.Count}, conflicte: {store.Report.Errors}, avertismente: {store.Report.Warnings}");
            report.AppendLine("OK");
        }
        catch (Exception ex)
        {
            report.AppendLine("EROARE: " + ex);
            Log.Error(ex, "Snapshot");
        }
        finally
        {
            File.WriteAllText(Path.Combine(dir, "raport.txt"), report.ToString());
            Application.Current.Shutdown();
        }
    }

    private static async Task Idle(int ms)
    {
        await Task.Delay(ms);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void Capture(Window window, string path)
    {
        window.UpdateLayout();
        if (window.Content is not FrameworkElement root || root.ActualWidth < 1) return;
        var dpi = VisualTreeHelper.GetDpi(window);
        var m = root.Margin;
        double fullW = root.ActualWidth + m.Left + m.Right, fullH = root.ActualHeight + m.Top + m.Bottom;
        int w = (int)Math.Ceiling(fullW * dpi.DpiScaleX);
        int h = (int)Math.Ceiling(fullH * dpi.DpiScaleY);
        var rtb = new RenderTargetBitmap(w, h, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            if (window.Background is SolidColorBrush bg && bg.Color.A > 0)
                dc.DrawRectangle(bg, null, new Rect(0, 0, fullW, fullH));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(m.Left, m.Top, root.ActualWidth, root.ActualHeight));
        }
        rtb.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }
}
