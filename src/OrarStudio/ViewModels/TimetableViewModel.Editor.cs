using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OrarStudio.Import;
using OrarStudio.UI;

namespace OrarStudio.ViewModels;

/// <summary>Fila paletei din stânga editorului.</summary>
public enum PaletteTab { Load, Subjects, Teachers, Rooms }

/// <summary>Disciplină din paletă: se trage în celula grupei ca un curs (C), seminar (S) sau laborator (L).</summary>
public sealed class SubjectItemVM
{
    public SubjectItemVM(Subject model)
    {
        Model = model;
        Curs = new SubjectDrag(this, LessonType.Curs);
        Seminar = new SubjectDrag(this, LessonType.Seminar);
        Lab = new SubjectDrag(this, LessonType.Laborator);
    }

    public Subject Model { get; }
    public string Name => Model.Name;
    public string Color => Model.Color;
    public string Detail { get; init; } = "";
    public string Tooltip { get; init; } = "";
    public SubjectDrag Curs { get; }
    public SubjectDrag Seminar { get; }
    public SubjectDrag Lab { get; }
}

/// <summary>Ce se trage din paletă: disciplina împreună cu tipul lecției.</summary>
public sealed record SubjectDrag(SubjectItemVM Item, LessonType Type)
{
    public string Label => $"{Item.Name} · {Ro.TypeLabel(Type)}";
}

/// <summary>Profesor din paletă: se trage peste o lecție din tabel.</summary>
public sealed class TeacherItemVM
{
    public Teacher Model { get; init; } = null!;
    public string Name => Model.Name;
    public string Initials { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Tooltip { get; init; } = "";
}

/// <summary>Auditoriu din paletă: se trage peste o lecție din tabel.</summary>
public sealed class RoomItemVM
{
    public Room Model { get; init; } = null!;
    public string Name => Model.Name;
    public string Detail { get; init; } = "";
    public string Tooltip { get; init; } = "";
}

/// <summary>
/// Editorul simplu: paleta din stânga (sarcina didactică, discipline, profesori, auditorii) din care se trage în tabel,
/// adăugarea rapidă (disciplină, profesor, auditoriu, grupă), filtrele și mărimea tabelului „Toate …"
/// și logica de drag &amp; drop (ce înseamnă fiecare eliberare decide <see cref="DropPlanner"/>).
/// </summary>
public sealed partial class TimetableViewModel
{
    private static readonly int[] ColWidths = { 124, 156, 206 };
    private static readonly int[] RowHeights = { 52, 72, 98 };
    private static readonly string[] ZoomNames = { "mici", "normale", "mari" };

    private bool? _hadLoad;
    private DropPlanner? _planner;
    private object? _dragPayload;
    private CellVM? _targetCell;
    private (CellVM? Cell, Guid? Lesson, WeekParity? Half, bool Copy) _hover;
    private DropPlan? _hoverPlan;

    // ───────────────────────── Paleta ─────────────────────────

    private static readonly Option<PaletteTab> LoadTab = new(PaletteTab.Load, "Sarcina");
    private static readonly Option<PaletteTab>[] BaseTabs =
    {
        new(PaletteTab.Subjects, "Discipline"),
        new(PaletteTab.Teachers, "Profesori"),
        new(PaletteTab.Rooms, "Auditorii"),
    };

    /// <summary>Filele paletei; „Sarcina" apare doar când proiectul are sarcină didactică.</summary>
    [ObservableProperty] private IReadOnlyList<Option<PaletteTab>> _paletteTabs = BaseTabs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoadTab), nameof(IsSubjectsTab), nameof(IsTeachersTab), nameof(IsRoomsTab),
        nameof(PaletteHint), nameof(SearchPlaceholder), nameof(PaletteEmpty), nameof(ShowLoadEmpty))]
    private PaletteTab _tab = PaletteTab.Subjects;

    public bool IsLoadTab => Tab == PaletteTab.Load;
    public bool IsSubjectsTab => Tab == PaletteTab.Subjects;
    public bool IsTeachersTab => Tab == PaletteTab.Teachers;
    public bool IsRoomsTab => Tab == PaletteTab.Rooms;

    public ObservableCollection<SubjectItemVM> SubjectItems { get; } = new();
    public ObservableCollection<TeacherItemVM> TeacherItems { get; } = new();
    public ObservableCollection<RoomItemVM> RoomItems { get; } = new();

    [ObservableProperty] private string _paletteSearch = "";
    /// <summary>„Adaugă disciplina „…"" — butonul apare când textul căutat nu există încă.</summary>
    [ObservableProperty] private string _quickAddLabel = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowLoadEmpty))] private bool _hasLoad;
    /// <summary>Coloana aleasă cu un clic pe antet (paleta „Sarcina" arată doar activitățile ei).</summary>
    [ObservableProperty] private string? _focusKey;
    [ObservableProperty] private string _focusLabel = "";

    public string PaletteHint => Tab switch
    {
        PaletteTab.Load => "Trageți activitatea în tabel; dublu-clic — plasare automată.",
        PaletteTab.Subjects => "Trageți C (curs), S (seminar) sau L (laborator) în celula grupei.",
        PaletteTab.Teachers => "Trageți profesorul peste o lecție din tabel.",
        _ => "Trageți auditoriul peste o lecție din tabel.",
    };

    public string SearchPlaceholder => Tab switch
    {
        PaletteTab.Load => "Caută disciplină, grupă, profesor…",
        PaletteTab.Subjects => "Caută sau scrie o disciplină nouă…",
        PaletteTab.Teachers => "Caută sau scrie un profesor nou…",
        _ => "Caută sau scrie un auditoriu nou…",
    };

    /// <summary>Textul listei goale din paletă (fără discipline / profesori / auditorii sau fără rezultate la căutare).</summary>
    public string PaletteEmpty
    {
        get
        {
            bool searching = SearchText.Length > 0;
            return Tab switch
            {
                PaletteTab.Subjects when SubjectItems.Count == 0 => searching
                    ? "Nu există — apăsați Enter pentru a adăuga disciplina."
                    : "Nicio disciplină.\nScrieți numele mai sus și apăsați Enter pentru a o adăuga.",
                PaletteTab.Teachers when TeacherItems.Count == 0 => searching
                    ? "Nu există — apăsați Enter pentru a adăuga profesorul."
                    : "Niciun profesor.\nScrieți numele (ex. „Popescu Ion, conf. univ.”) și apăsați Enter.",
                PaletteTab.Rooms when RoomItems.Count == 0 => searching
                    ? "Nu există — apăsați Enter pentru a adăuga auditoriul."
                    : "Niciun auditoriu.\nScrieți numărul sălii (ex. 405 sau „Lab. 2”) și apăsați Enter.",
                PaletteTab.Load when HasLoad && Pending.Count == 0 => searching ? "Nicio activitate găsită." : "",
                _ => "",
            };
        }
    }

    /// <summary>Fila „Sarcina" fără sarcină didactică: se arată cum se poate lucra fără ea.</summary>
    public bool ShowLoadEmpty => IsLoadTab && !HasLoad;

    partial void OnTabChanged(PaletteTab value) => UpdateQuickAdd();

    partial void OnPaletteSearchChanged(string value)
    {
        BuildPending();
        BuildPalette();
    }

    partial void OnFocusKeyChanged(string? value)
    {
        foreach (var h in MatrixHeaderItems.OfType<EntityHeaderVM>()) h.IsFocused = h.Key == value;
        var option = value == null ? null : Entities.FirstOrDefault(e => e.Key == value && !e.IsAll);
        FocusLabel = option?.Label ?? "";
        if (option != null && Store.Data.Activities.Count > 0) Tab = PaletteTab.Load;
        if (!_suppress) BuildPending();
    }

    /// <summary>Clic pe antetul unei coloane: paleta arată sarcina doar pentru ea (al doilea clic anulează).</summary>
    public void ToggleFocus(EntityHeaderVM header) => FocusKey = FocusKey == header.Key ? null : header.Key;

    [RelayCommand]
    private void ClearFocus() => FocusKey = null;

    private object? FocusEntity() =>
        FocusKey == null ? null : Entities.FirstOrDefault(e => e.Key == FocusKey && !e.IsAll)?.Model;

    /// <summary>Fila implicită: „Sarcina" dacă există sarcină didactică, altfel „Discipline" (și la apariția / dispariția ei).</summary>
    private void ChooseTab()
    {
        bool hasLoad = Store.Data.Activities.Count > 0;
        if (_hadLoad == hasLoad) return;
        bool first = _hadLoad == null;
        _hadLoad = hasLoad;
        if (!hasLoad)
        {
            // fără sarcină didactică fila „Sarcina" dispare: orarul se face din discipline, profesori și auditorii
            if (Tab == PaletteTab.Load) Tab = PaletteTab.Subjects;
            PaletteTabs = BaseTabs;
            return;
        }
        PaletteTabs = new[] { LoadTab }.Concat(BaseTabs).ToArray();
        // la deschidere: sarcina didactică, dacă mai are ceva de plasat; altfel disciplinele (orarul se completează / ajustează direct)
        bool pending = Store.Data.Activities.Any(a => a.HoursPerWeek > Store.Lk.PlacedHoursOf(a.Id));
        Tab = first && !pending ? PaletteTab.Subjects : PaletteTab.Load;
    }

    private void BuildPalette()
    {
        var d = Store.Data;
        var culture = StringComparer.Create(Ro.Culture, true);
        var search = PaletteSearch;

        var bySubject = d.Lessons.GroupBy(l => l.SubjectId).ToDictionary(g => g.Key, g => g.Count());
        var subjects = new List<SubjectItemVM>();
        foreach (var s in d.Subjects.Where(s => Ro.Matches(s.Name, search) || Ro.Matches(s.Short, search)).OrderBy(s => s.Name, culture))
        {
            int n = bySubject.TryGetValue(s.Id, out var c) ? c : 0;
            subjects.Add(new SubjectItemVM(s)
            {
                Detail = n == 0 ? "încă nu este în orar" : $"{Ro.Count(n, "lecție", "lecții")} în orar",
                Tooltip = $"{s.Name}\nTrageți în tabel, în celula grupei: C — curs, S — seminar, L — laborator (rândul întreg — curs).\n" +
                          "Cursul aceleiași discipline pus în același interval altor grupe devine curs comun.",
            });
        }
        Sync(SubjectItems, subjects, x => x.Model.Id, x => $"{x.Name}\u001f{x.Color}\u001f{x.Detail}\u001f{x.Tooltip}");

        var byTeacher = d.Lessons.Where(l => l.TeacherId != null).GroupBy(l => l.TeacherId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Hours));
        var teachers = new List<TeacherItemVM>();
        foreach (var t in d.Teachers.Where(t => Ro.Matches(t.Name, search) || Ro.Matches(t.Title, search) || Ro.Matches(t.Department, search))
                                    .OrderBy(t => t.Name, culture))
        {
            int hours = byTeacher.TryGetValue(t.Id, out var h) ? h : 0;
            var title = string.IsNullOrWhiteSpace(t.Title) ? "" : t.Title + " · ";
            teachers.Add(new TeacherItemVM
            {
                Model = t,
                Initials = Initials(t.Name),
                Detail = title + (hours == 0 ? "fără ore în orar" : Ro.Count(hours, "oră/săpt.", "ore/săpt.")),
                Tooltip = $"{t.FullLabel}\nTrageți peste o lecție din tabel pentru a i-o atribui · dublu-clic: orarul profesorului",
            });
        }
        Sync(TeacherItems, teachers, x => x.Model.Id, x => $"{x.Name}\u001f{x.Initials}\u001f{x.Detail}\u001f{x.Tooltip}");

        var byRoom = d.Lessons.Where(l => l.RoomId != null).GroupBy(l => l.RoomId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var rooms = new List<RoomItemVM>();
        foreach (var r in d.Rooms.Where(r => Ro.Matches(r.Name, search) || Ro.Matches(r.Building, search) || Ro.Matches(r.KindLabel, search))
                                 .OrderBy(r => r.Name, culture))
        {
            int n = byRoom.TryGetValue(r.Id, out var c) ? c : 0;
            rooms.Add(new RoomItemVM
            {
                Model = r,
                Detail = $"{r.KindLabel} · {r.Capacity} locuri" + (n > 0 ? $" · {Ro.Count(n, "lecție", "lecții")}" : ""),
                Tooltip = $"Auditoriul {r.Name} — {r.KindLabel.ToLowerInvariant()}, {r.Capacity} locuri ({r.UsageLabel})\n" +
                          "Trageți peste o lecție din tabel · dublu-clic: orarul auditoriului",
            });
        }
        Sync(RoomItems, rooms, x => x.Model.Id, x => $"{x.Name}\u001f{x.Detail}\u001f{x.Tooltip}");
        UpdateQuickAdd();
        OnPropertyChanged(nameof(PaletteEmpty));
    }

    private static string Initials(string name)
    {
        var parts = name.Split(new[] { ' ', '.', '-' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "?";
        return parts.Length == 1
            ? parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant()
            : (parts[0][..1] + parts[1][..1]).ToUpperInvariant();
    }

    // ───────────────────────── Adăugare rapidă ─────────────────────────

    private string SearchText => Ro.CollapseSpaces(PaletteSearch ?? "").Trim();

    private void UpdateQuickAdd()
    {
        var text = SearchText;
        var d = Store.Data;
        if (text.Length == 0)
        {
            QuickAddLabel = "";
            return;
        }
        var key = Ro.Key(text);
        QuickAddLabel = Tab switch
        {
            PaletteTab.Subjects when !d.Subjects.Any(s => Ro.Key(s.Name) == key) => $"Adaugă disciplina „{text}”",
            PaletteTab.Teachers when LoadImporter.ParseTeacher(text) is { } p && !d.Teachers.Any(t => Ro.Key(t.Name) == Ro.Key(p.Name))
                => $"Adaugă profesorul „{p.Name}”",
            PaletteTab.Rooms when !d.Rooms.Any(r => Ro.Key(r.Name) == key) => $"Adaugă auditoriul „{text}”",
            _ => "",
        };
    }

    /// <summary>Enter în câmpul de căutare: adaugă disciplina / profesorul / auditoriul scris, dacă nu există.</summary>
    [RelayCommand]
    private void QuickAdd()
    {
        var text = SearchText;
        if (text.Length == 0 || QuickAddLabel.Length == 0) return;
        switch (Tab)
        {
            case PaletteTab.Subjects:
            {
                var s = new Subject { Name = text, Color = Palette.SubjectColor(Store.Data.Subjects.Count) };
                Store.Mutate($"Disciplină nouă „{text}”", d => d.Subjects.Add(s));
                Toasts.Show($"Disciplina „{text}” a fost adăugată. Trageți-o în tabel: C — curs, S — seminar, L — laborator.", ToastKind.Success, seconds: 5);
                break;
            }
            case PaletteTab.Teachers:
            {
                if (LoadImporter.ParseTeacher(text) is not { } p) return;
                var t = new Teacher { Name = p.Name, Title = p.Title, Department = p.Department };
                Store.Mutate($"Profesor nou „{t.Name}”", d => d.Teachers.Add(t));
                Toasts.Show($"Profesorul {t.Name} a fost adăugat. Trageți-l peste lecțiile pe care le predă.", ToastKind.Success, seconds: 5);
                PaletteSearch = t.Name;
                break;
            }
            case PaletteTab.Rooms:
            {
                var r = NewRoom(text);
                Store.Mutate($"Auditoriu nou „{text}”", d => d.Rooms.Add(r));
                Toasts.Show($"Auditoriul {text} ({r.KindLabel.ToLowerInvariant()}, {r.Capacity} locuri) a fost adăugat — detaliile se pot schimba în pagina „Auditorii”.",
                    ToastKind.Success, seconds: 6);
                break;
            }
        }
    }

    /// <summary>Auditoriu nou după denumire: „Lab…" → laborator de informatică, „Amf…" → amfiteatru, altfel sală de seminar.</summary>
    private static Room NewRoom(string name)
    {
        var key = Ro.RemoveDiacritics(name).ToLowerInvariant();
        var kind = key.Contains("lab") ? RoomKind.LaboratorInformatica
                 : key.Contains("amf") ? RoomKind.Amfiteatru
                 : RoomKind.SalaSeminar;
        var (curs, seminar, lab) = Room.DefaultUsage(kind);
        return new Room
        {
            Name = name,
            Kind = kind,
            Capacity = kind switch { RoomKind.Amfiteatru => 120, RoomKind.LaboratorInformatica => 24, _ => 30 },
            Building = Store.Data.Rooms.FirstOrDefault()?.Building ?? "",
            AllowsCurs = curs,
            AllowsSeminar = seminar,
            AllowsLaborator = lab,
        };
    }

    [ObservableProperty] private string _newGroupCode = "";

    public bool CanAddGroup => IsMatrix && Mode == ScheduleViewMode.Group;

    /// <summary>Adaugă grupe direct din editor (ex. „I2301, I2302"); specialitatea și anul se deduc din cod.</summary>
    [RelayCommand]
    private void AddGroup()
    {
        var codes = (NewGroupCode ?? "").ToUpperInvariant()
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Distinct().ToList();
        if (codes.Count == 0) return;
        var bad = codes.Where(c => !Regex.IsMatch(c, @"^[A-Z]{1,8}\d{3,5}$")).ToList();
        if (bad.Count > 0)
        {
            Toasts.Show($"Cod de grupă nevalid: {string.Join(", ", bad)}. Scrieți litere urmate de cifre (ex. I2301, IA2302).", ToastKind.Warning);
            return;
        }
        var existing = codes.Where(c => Store.Data.Groups.Any(g => string.Equals(g.Code, c, StringComparison.OrdinalIgnoreCase))).ToList();
        var groups = codes.Except(existing).Select(c => LoadImporter.NewGroup(c, Store.Data.Settings.AcademicYear)).ToList();
        if (groups.Count == 0)
        {
            Toasts.Show(existing.Count == 1 ? $"Grupa {existing[0]} există deja." : $"Grupele {string.Join(", ", existing)} există deja.", ToastKind.Info);
            return;
        }
        // grupele noi trebuie să se vadă: filtrul pe ani se anulează dacă le-ar ascunde
        if (YearFilterActive && groups.Any(g => $"{g.Cycle}|{g.Year}" != MatrixYear?.Value))
        {
            _suppress = true;
            MatrixYear = MatrixYears.FirstOrDefault();
            _suppress = false;
        }
        Store.Mutate(groups.Count == 1 ? $"Grupă nouă {groups[0].Code}" : "Grupe noi", d =>
        {
            foreach (var g in groups) d.Groups.Add(g);
        });
        NewGroupCode = "";
        var list = string.Join(", ", groups.Select(g => g.Code));
        Toasts.Show((groups.Count == 1 ? $"Grupa {list} a fost adăugată" : $"Grupele {list} au fost adăugate") +
                    " — trageți disciplinele în coloana ei din tabel." + (existing.Count > 0 ? $" ({string.Join(", ", existing)} exista deja.)" : ""),
            ToastKind.Success, seconds: 5);
    }

    // ───────────────────────── Filtrele și mărimea tabelului „Toate …" ─────────────────────────

    public ObservableCollection<Option<string>> MatrixYears { get; } = new();
    [ObservableProperty] private Option<string>? _matrixYear;
    [ObservableProperty] private bool _showYearFilter;
    public ObservableCollection<Option<int>> MatrixDays { get; } = new();
    [ObservableProperty] private Option<int>? _matrixDay;
    [ObservableProperty] private string _matrixEmptyText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomLabel))]
    private int _zoom = Math.Clamp(AppServices.Settings.EditorZoom, 0, 2);

    public string ZoomLabel => $"Celule {ZoomNames[Math.Clamp(Zoom, 0, ZoomNames.Length - 1)]}";

    partial void OnMatrixYearChanged(Option<string>? value)
    {
        if (_suppress || value == null) return;
        FocusKey = null;
        BuildContent();
    }

    partial void OnMatrixDayChanged(Option<int>? value)
    {
        if (_suppress || value == null || !IsMatrix) return;
        EnsureMatrix();
        FillMatrix();
    }

    partial void OnZoomChanged(int value)
    {
        AppServices.Settings.EditorZoom = value;
        AppServices.Settings.Save();
        if (_suppress || !IsMatrix) return;
        EnsureMatrix();
        FillMatrix();
    }

    [RelayCommand]
    private void ZoomIn()
    {
        if (Zoom < ColWidths.Length - 1) Zoom++;
    }

    [RelayCommand]
    private void ZoomOut()
    {
        if (Zoom > 0) Zoom--;
    }

    private bool YearFilterActive => Mode == ScheduleViewMode.Group && MatrixYear is { Value: not "all" };

    /// <summary>Coloanele afișate în „Toate …" (cu filtrul pe ani pentru grupe).</summary>
    private List<EntityOption> VisibleColumns()
    {
        var all = Entities.Where(e => !e.IsAll);
        if (YearFilterActive)
            all = all.Where(e => e.Model is StudentGroup g && $"{g.Cycle}|{g.Year}" == MatrixYear!.Value);
        return all.ToList();
    }

    private List<int> VisibleDays()
    {
        int days = TimetableBuilder.Days(Store.Data);
        return MatrixDay is { Value: >= 0 } md && md.Value < days ? new List<int> { md.Value } : Enumerable.Range(0, days).ToList();
    }

    private string EmptyMatrixText() => Mode switch
    {
        ScheduleViewMode.Group when Store.Data.Groups.Count > 0 => "Nicio grupă pentru filtrul ales.",
        ScheduleViewMode.Group => "Nu există încă grupe.\nScrieți codurile lor în câmpul „Grupă nouă” de mai sus (ex. I2301, I2302) și apăsați Enter —\n" +
                                  "sau importați sarcina didactică (Ctrl+I), care aduce grupele, disciplinele și profesorii.",
        ScheduleViewMode.Teacher => "Nu există încă profesori.\nAdăugați-i din paleta din stânga (fila „Profesori”) sau importați sarcina didactică (Ctrl+I).",
        _ => "Nu există încă auditorii.\nAdăugați-le din paleta din stânga (fila „Auditorii”) sau din pagina „Auditorii”.",
    };

    /// <summary>Opțiunile filtrelor (anii grupelor, zilele); selecția se păstrează la reîmprospătare.</summary>
    private void BuildFilters()
    {
        bool was = _suppress;
        _suppress = true;
        var keepYear = MatrixYear?.Value ?? "all";
        MatrixYears.Clear();
        if (Mode == ScheduleViewMode.Group)
        {
            MatrixYears.Add(new Option<string>("all", "Toți anii"));
            foreach (var (cycle, year) in TimetableBuilder.OrderedGroups(Store.Data).Select(g => (g.Cycle, g.Year)).Distinct())
                MatrixYears.Add(new Option<string>($"{cycle}|{year}", cycle == "Licență" ? $"Anul {year}" : $"{cycle} {year}"));
        }
        MatrixYear = MatrixYears.FirstOrDefault(y => y.Value == keepYear) ?? MatrixYears.FirstOrDefault();
        ShowYearFilter = MatrixYears.Count > 2;

        int days = TimetableBuilder.Days(Store.Data);
        var keepDay = MatrixDay?.Value ?? -1;
        if (MatrixDays.Count != days + 1)
        {
            MatrixDays.Clear();
            MatrixDays.Add(new Option<int>(-1, "Toate zilele"));
            for (int i = 0; i < days; i++) MatrixDays.Add(new Option<int>(i, Ro.Day(i)));
        }
        MatrixDay = MatrixDays.FirstOrDefault(x => x.Value == keepDay) ?? MatrixDays[0];
        _suppress = was;
    }

    // ───────────────────────── Drag & drop ─────────────────────────

    private DropPlan PlanFor(DropPlanner planner, object payload, CellVM cell, Guid? lessonId, WeekParity? half, bool copy)
    {
        var target = new DropTarget(cell.Day, cell.Slot, EntityOf(cell), lessonId, half);
        return payload switch
        {
            ActivityItemVM a => planner.ForActivity(a.Model, target),
            LessonCardVM c => planner.ForLesson(c.Model, copy, target),
            SubjectDrag s => planner.ForSubject(s.Item.Model.Id, s.Type, target),
            TeacherItemVM t => planner.ForTeacher(t.Model.Id, target),
            RoomItemVM r => planner.ForRoom(r.Model.Id, target),
            _ => DropPlan.Nothing(),
        };
    }

    /// <summary>
    /// Actualizează o listă afișată fără a o reface de la zero: elementele neschimbate rămân pe loc (lista nu sare la început
    /// și nu se redesenează tot), cele schimbate se înlocuiesc, cele noi se inserează, cele dispărute se scot.
    /// </summary>
    private static void Sync<T>(ObservableCollection<T> target, IReadOnlyList<T> items, Func<T, Guid> id, Func<T, string> signature)
    {
        var wanted = items.Select(id).ToHashSet();
        for (int i = target.Count - 1; i >= 0; i--)
            if (!wanted.Contains(id(target[i]))) target.RemoveAt(i);
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (i < target.Count && id(target[i]) == id(item))
            {
                if (signature(target[i]) != signature(item)) target[i] = item;
                continue;
            }
            for (int k = i + 1; k < target.Count; k++)
            {
                if (id(target[k]) != id(item)) continue;
                target.RemoveAt(k);
                break;
            }
            target.Insert(i, item);
        }
        while (target.Count > items.Count) target.RemoveAt(target.Count - 1);
    }

    private static int Rank(DropState s) => s switch { DropState.Ok => 3, DropState.Warn => 2, DropState.Bad => 1, _ => 0 };

    /// <summary>Începutul tragerii: fiecare celulă se colorează după ce s-ar întâmpla la eliberare.</summary>
    public void BeginDrag(object payload)
    {
        IsDragging = true;
        _dragPayload = payload;
        _planner = new DropPlanner(Store.Data, Store.Lk);
        _hover = default;
        _hoverPlan = null;
        _targetCell = null;
        foreach (var cell in AllCells)
        {
            // profesorul / auditoriul se eliberează peste o lecție: celula e verde dacă măcar una dintre lecțiile ei îl poate primi
            cell.DropState = payload is TeacherItemVM or RoomItemVM && cell.Cards.Skip(1).Any()
                ? cell.Cards.Select(c => PlanFor(_planner, payload, cell, c.Id, null, false).State).OrderByDescending(Rank).First()
                : PlanFor(_planner, payload, cell, null, null, false).State;
        }
        DragHint = GeneralHint(payload);
    }

    private static string GeneralHint(object payload) => payload switch
    {
        SubjectDrag s => $"„{s.Item.Name}” ({Ro.TypeLabel(s.Type).ToLowerInvariant()}): eliberați în celula grupei · verde = liber · galben = înlocuiește lecția existentă · roșu = nu se poate",
        TeacherItemVM t => $"{t.Name}: eliberați peste o lecție · verde = liber · galben = doleanță · roșu = are deja altă lecție atunci",
        RoomItemVM r => $"Auditoriul {r.Name}: eliberați peste o lecție · verde = liber · galben = nepotrivit sau prea mic · roșu = ocupat",
        LessonCardVM => "În celulă liberă = mutare · peste altă lecție = schimb de locuri · în altă coloană = trece la acea grupă / acel profesor · Ctrl = copiere · în paletă = scoatere din orar",
        _ => "Verde = liber · galben = fără sală potrivită / doleanță · roșu = profesorul sau grupa sunt ocupați",
    };

    /// <summary>
    /// În timpul tragerii: celulele tabelului „Toate …" în care se poate elibera — verzi (dacă nu există, galbene).
    /// Editorul derulează tabelul la ele când niciuna nu se vede (de ex. coloana grupei este mai la dreapta).
    /// </summary>
    public IReadOnlyList<CellVM> MatrixDropTargets()
    {
        if (!IsMatrix || !IsDragging) return Array.Empty<CellVM>();
        var ok = _matrixCells.Where(c => c.DropState == DropState.Ok).ToList();
        return ok.Count > 0 ? ok : _matrixCells.Where(c => c.DropState == DropState.Warn).ToList();
    }

    public void EndDrag()
    {
        IsDragging = false;
        DragHint = "";
        _planner = null;
        _dragPayload = null;
        _hoverPlan = null;
        _hover = default;
        _targetCell = null;
        foreach (var cell in AllCells)
        {
            cell.DropState = DropState.None;
            cell.IsDropTarget = false;
        }
    }

    /// <summary>Cursorul trece peste o celulă (sau peste un cartonaș / o jumătate liberă din ea).</summary>
    /// <returns>Dacă se poate elibera aici.</returns>
    public bool HoverCell(CellVM? cell, Guid? lessonId = null, WeekParity? half = null, bool copy = false)
    {
        if (!ReferenceEquals(_targetCell, cell))
        {
            if (_targetCell != null) _targetCell.IsDropTarget = false;
            if (cell != null) cell.IsDropTarget = true;
            _targetCell = cell;
        }
        if (cell == null || _dragPayload == null || _planner == null)
        {
            if (_dragPayload != null) DragHint = GeneralHint(_dragPayload);
            _hover = default;
            _hoverPlan = null;
            return false;
        }
        var key = (cell, lessonId, half, copy);
        if (_hoverPlan == null || key != _hover)
        {
            _hover = key;
            _hoverPlan = PlanFor(_planner, _dragPayload, cell, lessonId, half, copy);
            DragHint = _hoverPlan.Hint.Length > 0 ? _hoverPlan.Hint : GeneralHint(_dragPayload);
        }
        return _hoverPlan.CanDrop;
    }

    /// <summary>Eliberarea: se aplică planul (un singur pas în istoricul „Anulează").</summary>
    public void Drop(object payload, CellVM cell, bool copy, Guid? lessonId = null, WeekParity? half = null)
    {
        var plan = PlanFor(new DropPlanner(Store.Data, Store.Lk), payload, cell, lessonId, half, copy);
        Execute(plan);
    }

    private void Execute(DropPlan plan)
    {
        if (plan.Apply == null)
        {
            if (plan.Hint.Length > 0)
                Toasts.Show(plan.Hint, plan.State == DropState.Bad ? ToastKind.Warning : ToastKind.Info, seconds: 5);
            return;
        }
        if (plan.SelectId is Guid id) _selectedId = id;
        Store.Mutate(plan.Label, plan.Apply);
        var error = plan.SelectId is Guid sid ? Store.Report.ByLesson[sid].FirstOrDefault(i => i.Severity == IssueSeverity.Error) : null;
        if (error != null)
            Toasts.Show($"{plan.Done}. Atenție: {error.Message}", ToastKind.Warning, "Anulează", () => Store.Undo(), 7);
        else
            Toasts.Show(plan.Done, plan.DoneIsWarning ? ToastKind.Warning : ToastKind.Success, "Anulează", () => Store.Undo(), plan.DoneIsWarning ? 6 : 4);
    }

    public void DropOnPending(object payload)
    {
        if (payload is LessonCardVM c) DeleteLesson(c, confirm: false);
    }

    /// <summary>Dublu-clic pe un profesor / auditoriu din paletă: orarul lui.</summary>
    public void OpenPaletteItem(object item)
    {
        var target = item switch
        {
            TeacherItemVM t => new TimetableTarget(ScheduleViewMode.Teacher, t.Model.Id.ToString()),
            RoomItemVM r => new TimetableTarget(ScheduleViewMode.Room, r.Model.Id.ToString()),
            _ => null,
        };
        if (target != null) AppServices.Main?.Navigate(this, target);
    }
}
