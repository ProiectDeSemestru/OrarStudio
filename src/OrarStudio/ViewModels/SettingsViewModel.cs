using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OrarStudio.UI;

namespace OrarStudio.ViewModels;

/// <summary>Setările orarului (instituție, semestru, perechi) și ale aplicației (temă, culori, date).</summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    public override string Title => "Setări";
    public override string Icon => "";
    public override string Subtitle => "Instituția, semestrul, perechile, aspectul aplicației, fișierul de date, datele demo și ștergerea datelor";

    [ObservableProperty] private ScheduleSettings? _draft;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private bool _isDark;
    [ObservableProperty] private bool _colorBySubject;
    [ObservableProperty] private string _dataPath = "";
    [ObservableProperty] private string _dataInfo = "";

    public IReadOnlyList<int> DayOptions { get; } = new[] { 5, 6 };
    public IReadOnlyList<int> WeekOptions { get; } = Enumerable.Range(8, 13).ToArray();

    public override void Refresh()
    {
        Draft = Json.Clone(Store.Data.Settings);
        Error = null;
        IsDark = ThemeService.Current == "Dark";
        ColorBySubject = AppServices.Settings.ColorBySubject;
        DataPath = Store.EffectivePath;
        DataInfo = Store.LastSaved is DateTime t
            ? $"Salvare automată activă · ultima salvare la {t:HH:mm:ss}"
            : "Salvare automată activă";
        RefreshCounts();
    }

    partial void OnIsDarkChanged(bool value)
    {
        var theme = value ? "Dark" : "Light";
        if (ThemeService.Current == theme) return;
        ThemeService.Apply(theme);
        AppServices.Settings.Theme = theme;
        AppServices.Settings.Save();
        if (AppServices.Main != null) AppServices.Main.IsDark = value;
    }

    partial void OnColorBySubjectChanged(bool value)
    {
        if (AppServices.Settings.ColorBySubject == value) return;
        AppServices.Settings.ColorBySubject = value;
        AppServices.Settings.Save();
        Store.Touch();
    }

    [RelayCommand]
    private void Save()
    {
        if (Draft == null) return;
        var slots = Draft.TimeSlots.ToList();
        if (slots.Count == 0) { Error = "Definiți cel puțin o pereche."; return; }
        TimeSpan previousEnd = TimeSpan.Zero;
        foreach (var s in slots)
        {
            if (!TimeSpan.TryParse(s.Start.Replace('.', ':'), out var st) || !TimeSpan.TryParse(s.End.Replace('.', ':'), out var en))
            {
                Error = $"Ora perechii {Ro.Roman(s.Number)} nu este validă (format HH:mm).";
                return;
            }
            if (en <= st) { Error = $"Perechea {Ro.Roman(s.Number)}: ora de sfârșit trebuie să fie după cea de început."; return; }
            if (st < previousEnd) { Error = $"Perechea {Ro.Roman(s.Number)} se suprapune cu perechea anterioară."; return; }
            previousEnd = en;
            s.Start = st.ToString(@"hh\:mm");
            s.End = en.ToString(@"hh\:mm");
        }
        if (string.IsNullOrWhiteSpace(Draft.Institution)) { Error = "Introduceți denumirea instituției."; return; }
        int maxUsedSlot = Store.Data.Lessons.Select(l => l.Slot).DefaultIfEmpty(0).Max();
        if (maxUsedSlot > slots.Count &&
            !Dialogs.Confirm("Perechi folosite", $"Există lecții în perechea {Ro.Roman(maxUsedSlot)}, care nu va mai exista. Lecțiile vor rămâne, dar nu vor fi afișate. Continuați?", "Continuă"))
            return;
        int maxUsedDay = Store.Data.Lessons.Select(l => l.Day).DefaultIfEmpty(0).Max();
        if (maxUsedDay >= Draft.DaysPerWeek &&
            !Dialogs.Confirm("Zile folosite", $"Există lecții {Ro.Day(maxUsedDay).ToLowerInvariant()}, zi care nu va mai fi afișată. Continuați?", "Continuă"))
            return;

        for (int i = 0; i < slots.Count; i++) slots[i].Number = i + 1;
        var copy = Json.Clone(Draft);
        Store.Mutate("Modificare setări", d => d.Settings = copy);
        Toasts.Show("Setările au fost salvate.", ToastKind.Success, "Anulează", () => Store.Undo(), 4);
    }

    [RelayCommand]
    private void Reset() => Refresh();

    [RelayCommand]
    private void AddSlot()
    {
        if (Draft == null) return;
        var last = Draft.TimeSlots.LastOrDefault();
        var start = last != null ? last.EndTime + TimeSpan.FromMinutes(15) : new TimeSpan(8, 0, 0);
        Draft.TimeSlots.Add(new TimeSlot { Number = Draft.TimeSlots.Count + 1, Start = start.ToString(@"hh\:mm"), End = (start + TimeSpan.FromMinutes(90)).ToString(@"hh\:mm") });
    }

    [RelayCommand]
    private void RemoveSlot(TimeSlot? slot)
    {
        if (Draft == null || slot == null) return;
        Draft.TimeSlots.Remove(slot);
        for (int i = 0; i < Draft.TimeSlots.Count; i++) Draft.TimeSlots[i].Number = i + 1;
    }

    [RelayCommand]
    private void DefaultSlots()
    {
        if (Draft != null) Draft.TimeSlots = ScheduleSettings.DefaultSlots();
        OnPropertyChanged(nameof(Draft));
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        var path = Store.EffectivePath;
        if (File.Exists(path)) Dialogs.ShowInFolder(path);
        else Dialogs.OpenPath(Path.GetDirectoryName(path) ?? AppPaths.DataDir);
    }

    // ───────────────────────── Datele demonstrative (FMI) și ștergerea datelor ─────────────────────────

    [ObservableProperty] private string _dataCounts = "";
    [ObservableProperty] private bool _hasLessons;
    [ObservableProperty] private bool _hasLoad;
    [ObservableProperty] private bool _hasData;

    public string DemoTitle => FacultyData.Title;

    /// <summary>Fișierele facultății incluse în aplicație (din ele se importă datele demonstrative).</summary>
    public string DemoFiles { get; } = string.Join("\n", FacultyData.Files.Select(f => "•  " + f));

    private void RefreshCounts()
    {
        var d = Store.Data;
        HasLessons = d.Lessons.Count > 0;
        HasLoad = d.Activities.Count > 0;
        HasData = HasLessons || HasLoad || d.Groups.Count + d.Teachers.Count + d.Subjects.Count + d.Rooms.Count > 0;
        DataCounts = HasData
            ? string.Join(" · ", Ro.Count(d.Lessons.Count, "lecție", "lecții"), Ro.Count(d.Activities.Count, "activitate", "activități"),
                Ro.Count(d.Groups.Count, "grupă", "grupe"), Ro.Count(d.Teachers.Count, "profesor", "profesori"),
                Ro.Count(d.Subjects.Count, "disciplină", "discipline"), Ro.Count(d.Rooms.Count, "auditoriu", "auditorii"))
            : "Proiectul este gol.";
    }

    /// <summary>Importă datele FMI incluse (auditorii, discipline, profesori cu doleanțe, grupe, sarcina didactică) — orarul rămâne gol.</summary>
    [RelayCommand]
    private async Task ImportDemo()
    {
        if (AppServices.Main != null) await AppServices.Main.LoadFacultyDataCommand.ExecuteAsync(null);
    }

    /// <summary>Șterge doar lecțiile: sarcina didactică și resursele rămân (orarul se repartizează din nou dintr-un clic).</summary>
    [RelayCommand]
    private void ClearTimetable()
    {
        int n = Store.Data.Lessons.Count;
        if (n == 0) { Toasts.Show("Orarul este deja gol.", ToastKind.Info); return; }
        if (!Dialogs.Confirm("Golirea orarului",
                $"Se șterg toate cele {Ro.Count(n, "lecție", "lecții")} din orar, inclusiv cele blocate.\n\n" +
                "Sarcina didactică, grupele, profesorii, disciplinele și auditoriile rămân — orarul se poate repartiza din nou dintr-un clic. Ctrl+Z anulează.",
                "Golește orarul", danger: true))
            return;
        Store.Mutate("Golirea orarului", d => d.Lessons.Clear());
        Toasts.Show($"Orarul a fost golit ({Ro.Count(n, "lecție ștearsă", "lecții șterse")}).", ToastKind.Success, "Anulează", () => Store.Undo(), 8);
    }

    /// <summary>Șterge sarcina didactică și orarul construit din ea; grupele, profesorii, disciplinele și auditoriile rămân.</summary>
    [RelayCommand]
    private void ClearLoad()
    {
        var d0 = Store.Data;
        int acts = d0.Activities.Count, lessons = d0.Lessons.Count;
        if (acts == 0 && lessons == 0) { Toasts.Show("Nu există sarcină didactică.", ToastKind.Info); return; }
        if (!Dialogs.Confirm("Ștergerea sarcinii didactice",
                $"Se șterg sarcina didactică ({Ro.Count(acts, "activitate", "activități")}) și orarul ({Ro.Count(lessons, "lecție", "lecții")}).\n\n" +
                "Grupele, profesorii (cu doleanțele lor), disciplinele și auditoriile rămân. Ctrl+Z anulează.",
                "Șterge sarcina", danger: true))
            return;
        Store.Mutate("Ștergerea sarcinii didactice", d =>
        {
            d.Lessons.Clear();
            d.Activities.Clear();
        });
        Toasts.Show("Sarcina didactică și orarul au fost șterse.", ToastKind.Success, "Anulează", () => Store.Undo(), 8);
    }

    /// <summary>Șterge tot conținutul proiectului (setările — instituția, semestrul, perechile — rămân).</summary>
    [RelayCommand]
    private void ClearAll()
    {
        if (!HasData) { Toasts.Show("Proiectul este deja gol.", ToastKind.Info); return; }
        if (!Dialogs.Confirm("Ștergerea tuturor datelor",
                $"Se șterg toate datele proiectului: {DataCounts}.\n\n" +
                "Rămân doar setările (instituția, semestrul, perechile). Datele FMI se pot importa din nou oricând (butonul „Importă datele demo”). Ctrl+Z anulează.",
                "Șterge tot", danger: true))
            return;
        Store.Mutate("Ștergerea tuturor datelor", d =>
        {
            d.Lessons.Clear();
            d.Activities.Clear();
            d.Groups.Clear();
            d.Teachers.Clear();
            d.Subjects.Clear();
            d.Rooms.Clear();
        });
        Toasts.Show("Toate datele au fost șterse.", ToastKind.Success, "Anulează", () => Store.Undo(), 10);
    }
}
