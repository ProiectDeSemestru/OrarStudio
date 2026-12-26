using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using OrarStudio.UI;
using OrarStudio.ViewModels;
using OrarStudio.Views;

namespace OrarStudio;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Error(ex.Exception, "Eroare UI");
            ex.Handled = true;
            try
            {
                AppServices.Toasts.Show("A apărut o eroare neașteptată: " + ex.Exception.GetBaseException().Message, ToastKind.Error, "Jurnal",
                    () => Dialogs.OpenPath(AppPaths.LogFile), 8);
            }
            catch { /* ignorat */ }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
            Log.Error(ex.ExceptionObject as Exception ?? new Exception("Eroare necunoscută"), "Eroare fatală");
        TaskScheduler.UnobservedTaskException += (_, ex) =>
        {
            Log.Error(ex.Exception, "Task");
            ex.SetObserved();
        };

        // formatare românească (date, procente) în toată interfața
        CultureInfo.DefaultThreadCurrentCulture = Ro.Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Ro.Culture;
        Thread.CurrentThread.CurrentCulture = Ro.Culture;
        Thread.CurrentThread.CurrentUICulture = Ro.Culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(Ro.Culture.IetfLanguageTag)));

        var settings = AppSettings.Load();
        AppServices.Settings = settings;
        ThemeService.Apply(settings.Theme);

        // Linia de comandă: OrarStudio.exe [proiect.orar] [--snapshot <dosar> [--import <fișier>]]
        var (fileArg, options) = ParseArgs(e.Args);
        options.TryGetValue("--snapshot", out var snapshotDir);
        options.TryGetValue("--import", out var importSample);

        // OrarStudio.exe --date-fmi <fișier.orar>: scrie proiectul cu datele FMI importate (orar gol) și se închide
        if (options.TryGetValue("--date-fmi", out var fmiFile) && fmiFile.Length > 0)
        {
            try { AppPaths.WriteAllTextAtomic(Path.GetFullPath(fmiFile), Json.Serialize(FacultyData.Create())); }
            catch (Exception ex) { Log.Error(ex, "--date-fmi"); }
            Shutdown();
            return;
        }

        var store = AppServices.Store;
        bool fresh = false, facultyData = false;
        try
        {
            if (snapshotDir != null)
            {
                // diagnostic: se lucrează pe o copie în dosarul capturilor — nici fișierul original,
                // nici spațiul de lucru al utilizatorului nu sunt modificate
                Directory.CreateDirectory(snapshotDir);
                var data = fileArg != null ? DataStore.ReadFile(fileArg) : new Dataset();
                store.Load(data, Path.Combine(snapshotDir, fileArg != null ? Path.GetFileName(fileArg) : "Proiect nou.orar"), saveNow: false);
                fresh = fileArg == null;
            }
            else if (fileArg != null)
            {
                store.Open(fileArg);
                settings.LastFile = fileArg;
            }
            else if (snapshotDir == null && settings.LastFile != null && File.Exists(settings.LastFile))
                store.Open(settings.LastFile);
            else if (snapshotDir == null && File.Exists(AppPaths.WorkspaceFile))
                store.Load(DataStore.ReadFile(AppPaths.WorkspaceFile), null);
            else
            {
                // prima pornire: datele FMI (auditorii, discipline, profesori, grupe, sarcina didactică) se importă automat;
                // orarul rămâne gol — profesorul îl repartizează automat sau îl face în editor
                store.Load(FacultyData.Create(), null, saveNow: true);
                facultyData = true;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Încărcarea datelor la pornire");
            fresh = true;
        }

        var main = new MainViewModel();
        AppServices.Main = main;
        var window = new MainWindow { DataContext = main };
        MainWindow = window;
        window.Show();

        options.TryGetValue("--ffmpeg", out var ffmpeg);
        _ = StartAsync(main, fresh, facultyData, snapshotDir, importSample, options.ContainsKey("--dragtest"), options.ContainsKey("--demo"), ffmpeg);
    }

    private static async Task StartAsync(MainViewModel main, bool fresh, bool facultyData, string? snapshotDir, string? importSample,
                                         bool dragTest, bool demo, string? ffmpeg)
    {
        if (facultyData)
        {
            var d = AppServices.Store.Data;
            AppServices.Toasts.Show($"Bun venit! Datele {FacultyData.Title} sunt importate: {Ro.Count(d.Groups.Count, "grupă", "grupe")}, " +
                                    $"{Ro.Count(d.Teachers.Count, "profesor", "profesori")}, {Ro.Count(d.Activities.Count, "activitate", "activități")} de plasat. " +
                                    "Orarul este gol.", ToastKind.Info, "Repartizează automat", () => main.AutoPlaceAllCommand.Execute(null), 12);
        }
        else if (fresh && snapshotDir == null)
            AppServices.Toasts.Show("Bun venit în Orar Studio! Începeți prin importul sarcinii didactice a departamentelor (.xlsx, .docx, .csv).",
                ToastKind.Info, "Importă", () => main.ImportCommand.Execute(null), 10);

        var settings = AppServices.Settings;
        if (settings.ApiAutoStart && snapshotDir == null)
            await AppServices.Api.StartAsync(settings.ApiPort, settings.ApiLan);

        // --snapshot <dosar> --dragtest: drag & drop cu mouse-ul real (în locul capturilor)
        // --snapshot <dosar> --demo [--ffmpeg <ffmpeg.exe>]: videoclipul de prezentare (tur al aplicației, cadre desenate de WPF)
        if (snapshotDir != null && demo)
            await DemoRecorder.RunAsync(main, snapshotDir, string.IsNullOrEmpty(ffmpeg) ? null : ffmpeg);
        else if (snapshotDir != null && dragTest)
            await RealInputTest.RunAsync(main, snapshotDir);
        else if (snapshotDir != null)
            await SnapshotRunner.RunAsync(main, snapshotDir, importSample);
    }

    /// <summary>Separă fișierul de proiect de opțiunile de forma „--nume valoare".</summary>
    private static (string? File, Dictionary<string, string> Options) ParseArgs(string[] args)
    {
        string? file = null;
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a.StartsWith("--"))
            {
                options[a] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "";
            }
            else if (file == null && File.Exists(a))
            {
                file = a;
            }
        }
        return (file, options);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { AppServices.Store.SaveNow(); } catch { /* ignorat */ }
        try { AppServices.Api.StopAsync().Wait(TimeSpan.FromSeconds(2)); } catch { /* ignorat */ }
        base.OnExit(e);
    }
}
