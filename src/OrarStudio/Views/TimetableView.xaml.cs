using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using OrarStudio.UI;
using OrarStudio.ViewModels;

namespace OrarStudio.Views;

/// <summary>
/// Editorul de orar — evenimentele de interfață: clic (selecție), dublu-clic (editare / lecție nouă),
/// drag &amp; drop (din paletă: disciplină C/S/L, profesor, auditoriu, activitate; lecții: mutare, schimb,
/// copiere cu Ctrl, scoatere din orar), meniuri contextuale, tastatură, mărirea tabelului.
/// </summary>
public partial class TimetableView : UserControl
{
    private const string PayloadFormat = "OrarStudio.DragPayload";
    private const double ScrollEdge = 40;
    private const double ScrollStep = 22;

    private Point _dragStart;
    private object? _pendingPayload;
    private FrameworkElement? _pendingSource;
    private DragAdorner? _adorner;
    private AdornerLayer? _layer;
    private bool _dragging;

    public TimetableView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Focus();
            if (Vm == null) return;
            Vm.ScrollRequested -= OnScrollRequested;
            Vm.ScrollRequested += OnScrollRequested;
            OnScrollRequested(Vm, EventArgs.Empty);
        };
        Unloaded += (_, _) =>
        {
            if (Vm != null) Vm.ScrollRequested -= OnScrollRequested;
        };
    }

    private TimetableViewModel? Vm => DataContext as TimetableViewModel;

    /// <summary>
    /// Derulează tabelul „Toate …" până la lecția cerută (după ce tabelul are dimensiunile noi) — doar dacă nicio
    /// celulă a ei nu se vede: lecția mutată într-o coloană vizibilă nu „sare" la prima coloană a seriei.
    /// </summary>
    private void OnScrollRequested(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            var targets = Vm?.ScrollTargets;
            var sv = MatrixScroll;
            if (Vm == null || targets == null || targets.Count == 0 || sv == null || !Vm.IsMatrix || !IsLoaded) return;
            Vm.ClearScrollTarget();
            double w = Vm.MatrixCellWidth, h = Vm.MatrixCellHeight;
            double left = sv.HorizontalOffset, top = sv.VerticalOffset;
            double right = left + sv.ViewportWidth, bottom = top + sv.ViewportHeight;
            bool Visible(CellVM c) => c.Col * w >= left - 1 && (c.Col + 1) * w <= right + 1 && c.Row * h >= top - 1 && (c.Row + 1) * h <= bottom + 1;
            if (targets.Any(Visible)) return;
            double cx = (left + right) / 2, cy = (top + bottom) / 2;
            var cell = targets.MinBy(c => Math.Abs((c.Col + 0.5) * w - cx) + 0.25 * Math.Abs((c.Row + 0.5) * h - cy))!;
            double x = cell.Col * w, y = cell.Row * h;
            if (x < sv.HorizontalOffset || x + w > sv.HorizontalOffset + sv.ViewportWidth)
                sv.ScrollToHorizontalOffset(Math.Max(0, x - (sv.ViewportWidth - w) / 2));
            if (y < sv.VerticalOffset || y + h > sv.VerticalOffset + sv.ViewportHeight)
                sv.ScrollToVerticalOffset(Math.Max(0, y - (sv.ViewportHeight - h) / 2));
        });
    }

    // ───────────────────────── Cartonașe de lecții ─────────────────────────

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not LessonCardVM card || Vm == null) return;
        e.Handled = true;
        Focus();
        if (e.ClickCount == 2)
        {
            _pendingPayload = null;
            Vm.EditLesson(card);
            return;
        }
        Vm.Select(card);
        Remember(card, fe, e);
    }

    private void Card_MouseMove(object sender, MouseEventArgs e) => TryStartDrag(e);

    private void Card_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not LessonCardVM card || Vm == null) return;
        e.Handled = true;
        Vm.Select(card);
        var menu = BuildLessonMenu(card);
        menu.PlacementTarget = fe;
        menu.IsOpen = true;
    }

    // ───────────────────────── Paleta: sarcina didactică ─────────────────────────

    private void Activity_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not ActivityItemVM item || Vm == null) return;
        if (e.ClickCount == 2)
        {
            _pendingPayload = null;
            e.Handled = true;
            Vm.AutoPlace(item);
            return;
        }
        Remember(item, fe, e);
    }

    private void Activity_MouseMove(object sender, MouseEventArgs e) => TryStartDrag(e);

    private void Activity_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not ActivityItemVM item || Vm == null) return;
        e.Handled = true;
        var menu = new ContextMenu();
        menu.Items.Add(Item("Plasează automat", "\uE945", () => Vm.AutoPlace(item), "dublu-clic"));
        menu.Items.Add(Item("Editează în sarcina didactică", "\uE70F", () => Vm.EditActivity(item)));
        menu.PlacementTarget = fe;
        menu.IsOpen = true;
    }

    // ───────────────────────── Paleta: discipline (C / S / L), profesori, auditorii ─────────────────────────

    private void Palette_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || Vm == null) return;
        if (fe.Tag is not (SubjectDrag or TeacherItemVM or RoomItemVM)) return;
        // butonul C / S / L este în interiorul rândului: primul care primește clicul decide tipul lecției
        e.Handled = true;
        if (e.ClickCount == 2)
        {
            _pendingPayload = null;
            Vm.OpenPaletteItem(fe.Tag);
            return;
        }
        Remember(fe.Tag, fe, e);
    }

    private void Palette_MouseMove(object sender, MouseEventArgs e) => TryStartDrag(e);

    // ───────────────────────── Drag & drop ─────────────────────────

    private void Remember(object payload, FrameworkElement source, MouseButtonEventArgs e)
    {
        _pendingPayload = payload;
        _pendingSource = source;
        _dragStart = e.GetPosition(this);
    }

    private void TryStartDrag(MouseEventArgs e)
    {
        if (_dragging || _pendingPayload == null || _pendingSource == null) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _pendingPayload = null;
            _pendingSource = null;
            return;
        }
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        StartDrag(_pendingSource, _pendingPayload, e);
    }

    private void StartDrag(FrameworkElement source, object payload, MouseEventArgs e)
    {
        if (Vm == null) return;
        _dragging = true;
        try
        {
            Vm.BeginDrag(payload);
            RevealDropTargets(payload);
            if (payload is LessonCardVM) RemoveZone.Visibility = Visibility.Visible;
            _layer = AdornerLayer.GetAdornerLayer(RootGrid);
            if (_layer != null)
            {
                _adorner = payload switch
                {
                    SubjectDrag s => new DragAdorner(RootGrid, s.Label, TypeBrush(s.Type)),
                    TeacherItemVM t => new DragAdorner(RootGrid, $"Profesor: {t.Name}", Res("Brush.Accent")),
                    RoomItemVM r => new DragAdorner(RootGrid, $"Auditoriul {r.Name}", Res("Brush.Accent")),
                    _ => new DragAdorner(RootGrid, source, e.GetPosition(source)),
                };
                _adorner.Move(e.GetPosition(RootGrid));
                _layer.Add(_adorner);
            }
            var data = new DataObject(PayloadFormat, payload);
            DragDrop.DoDragDrop(source, data, DragDropEffects.Move | DragDropEffects.Copy);
        }
        finally
        {
            if (_adorner != null && _layer != null) _layer.Remove(_adorner);
            _adorner = null;
            _layer = null;
            RemoveZone.Visibility = Visibility.Collapsed;
            _pendingPayload = null;
            _pendingSource = null;
            _dragging = false;
            Vm.EndDrag();
        }
    }

    /// <summary>
    /// Începutul tragerii în tabelul „Toate …": dacă nicio celulă verde nu se vede (coloana grupei activității
    /// este în afara ecranului), tabelul se derulează până la cea mai apropiată — utilizatorul vede imediat unde poate elibera.
    /// Lecțiile din tabel nu derulează: coloana lor se vede deja (și elementul tras rămâne pe loc).
    /// </summary>
    internal void RevealDropTargets(object payload)
    {
        if (Vm == null || !Vm.IsMatrix || payload is LessonCardVM) return;
        var sv = MatrixScroll;
        if (sv == null || sv.ViewportWidth <= 0 || sv.ViewportHeight <= 0) return;
        var targets = Vm.MatrixDropTargets();
        if (targets.Count == 0) return;
        double w = Vm.MatrixCellWidth, h = Vm.MatrixCellHeight;
        double left = sv.HorizontalOffset, top = sv.VerticalOffset;
        double right = left + sv.ViewportWidth, bottom = top + sv.ViewportHeight;
        bool Visible(CellVM c) => c.Col * w >= left - 1 && (c.Col + 1) * w <= right + 1 && c.Row * h >= top - 1 && (c.Row + 1) * h <= bottom + 1;
        if (targets.Any(Visible)) return;
        // cea mai apropiată de ce se vede acum: mai întâi coloana, apoi rândul
        double cx = (left + right) / 2, cy = (top + bottom) / 2;
        var best = targets.MinBy(c => Math.Abs((c.Col + 0.5) * w - cx) + 0.25 * Math.Abs((c.Row + 0.5) * h - cy))!;
        double x = best.Col * w, y = best.Row * h;
        if (x < left || x + w > right) sv.ScrollToHorizontalOffset(Math.Max(0, x - (sv.ViewportWidth - w) / 2));
        if (y < top || y + h > bottom) sv.ScrollToVerticalOffset(Math.Max(0, y - (sv.ViewportHeight - h) / 2));
    }

    private Brush Res(string key) => (Brush)FindResource(key);

    private Brush TypeBrush(LessonType type) => Res(type switch
    {
        LessonType.Seminar => "Brush.Seminar",
        LessonType.Laborator => "Brush.Lab",
        _ => "Brush.Curs",
    });

    private static object? Payload(DragEventArgs e) =>
        e.Data.GetDataPresent(PayloadFormat) ? e.Data.GetData(PayloadFormat) : null;

    private static bool IsCopy(object payload, DragEventArgs e) =>
        payload is LessonCardVM && (e.KeyStates & DragDropKeyStates.ControlKey) != 0;

    /// <summary>
    /// Ce se află exact sub cursor în celulă: un cartonaș (lecția peste care se eliberează)
    /// sau jumătatea liberă a unei celule „fracție" (săptămânile impare / pare).
    /// </summary>
    private static (Guid? LessonId, WeekParity? Half) HitInfo(object? source, DependencyObject cellBorder)
    {
        var d = source as DependencyObject;
        while (d != null && !ReferenceEquals(d, cellBorder))
        {
            if (d is FrameworkElement fe)
            {
                if (fe.Tag is LessonCardVM card) return (card.Id, null);
                if (fe.Tag is WeekParity half) return (null, half);
            }
            d = d is Visual or Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return (null, null);
    }

    private void Root_PreviewDragOver(object sender, DragEventArgs e)
    {
        _adorner?.Move(e.GetPosition(RootGrid));
        AutoScroll(e);
    }

    /// <summary>Tabelul se derulează singur când lecția trasă ajunge la marginea lui (coloanele din dreapta, zilele de jos).</summary>
    private void AutoScroll(DragEventArgs e)
    {
        var sv = Vm?.IsMatrix == true ? MatrixScroll : GridScroll;
        if (sv == null || !sv.IsVisible) return;
        var p = e.GetPosition(sv);
        if (p.X < 0 || p.Y < 0 || p.X > sv.ActualWidth || p.Y > sv.ActualHeight) return;
        if (p.X < ScrollEdge) sv.ScrollToHorizontalOffset(sv.HorizontalOffset - ScrollStep);
        else if (p.X > sv.ActualWidth - ScrollEdge) sv.ScrollToHorizontalOffset(sv.HorizontalOffset + ScrollStep);
        if (p.Y < ScrollEdge) sv.ScrollToVerticalOffset(sv.VerticalOffset - ScrollStep);
        else if (p.Y > sv.ActualHeight - ScrollEdge) sv.ScrollToVerticalOffset(sv.VerticalOffset + ScrollStep);
    }

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        // nicio celulă sub cursor
        e.Effects = DragDropEffects.None;
        Vm?.HoverCell(null);
        e.Handled = true;
    }

    private void Cell_DragOver(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not CellVM cell || Vm == null) return;
        e.Handled = true;
        var payload = Payload(e);
        if (payload == null)
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        bool copy = IsCopy(payload, e);
        var (lessonId, half) = HitInfo(e.OriginalSource, fe);
        e.Effects = !Vm.HoverCell(cell, lessonId, half, copy) ? DragDropEffects.None
                  : copy ? DragDropEffects.Copy : DragDropEffects.Move;
    }

    private void Cell_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not CellVM cell || Vm == null) return;
        e.Handled = true;
        var payload = Payload(e);
        if (payload == null) return;
        bool copy = IsCopy(payload, e);
        var (lessonId, half) = HitInfo(e.OriginalSource, fe);
        Vm.EndDrag();
        Vm.Drop(payload, cell, copy, lessonId, half);
    }

    private void Pending_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = Payload(e) is LessonCardVM ? DragDropEffects.Move : DragDropEffects.None;
        Vm?.HoverCell(null);
        e.Handled = true;
    }

    private void Pending_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (Payload(e) is LessonCardVM card) Vm?.DropOnPending(card);
    }

    // ───────────────────────── Celule ─────────────────────────

    private void Cell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not CellVM cell || Vm == null) return;
        Focus();
        if (e.ClickCount == 2)
        {
            e.Handled = true;
            Vm.NewLessonAt(cell);
        }
        else
        {
            Vm.Select(null);
        }
    }

    private void Cell_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not CellVM cell || Vm == null) return;
        e.Handled = true;
        var menu = new ContextMenu();
        menu.Items.Add(Item($"Adaugă lecție — {Ro.Day(cell.Day)}, perechea {Ro.Roman(cell.Slot)}…", "\uE710", () => Vm.NewLessonAt(cell), "dublu-clic"));
        if (Vm.Mode == ScheduleViewMode.Teacher)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(cell.IsUnavailable
                ? Item("Elimină indisponibilitatea (doleanța)", "\uE785", () => Vm.ToggleUnavailable(cell))
                : Item("Marchează intervalul ca indisponibil", "\uE72E", () => Vm.ToggleUnavailable(cell)));
        }
        menu.PlacementTarget = fe;
        menu.IsOpen = true;
    }

    // ───────────────────────── Vizualizarea „Toate …" ─────────────────────────

    /// <summary>Derularea corpului tabelului (în șablonul lui; panoul virtualizat derulează în pixeli).</summary>
    private ScrollViewer? MatrixScroll => _matrixScroll ??= MatrixBody.Template?.FindName("PART_Scroll", MatrixBody) as ScrollViewer;
    private ScrollViewer? _matrixScroll;

    /// <summary>Antetele (coloanele și perechile) rămân fixe la derularea matricei.</summary>
    private void MatrixBody_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer sv || !ReferenceEquals(sv, MatrixScroll)) return;
        MatrixHeaderScroll.ScrollToHorizontalOffset(e.HorizontalOffset);
        MatrixLeftScroll.ScrollToVerticalOffset(e.VerticalOffset);
    }

    /// <summary>Ctrl + rotița: mărimea celulelor; Shift + rotița: derulare la stânga / dreapta.</summary>
    private void MatrixBody_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Vm == null) return;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            if (e.Delta > 0) Vm.ZoomInCommand.Execute(null);
            else Vm.ZoomOutCommand.Execute(null);
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            e.Handled = true;
            MatrixScroll?.ScrollToHorizontalOffset(MatrixScroll.HorizontalOffset - e.Delta);
        }
    }

    /// <summary>
    /// Clic pe antetul unei coloane: paleta arată doar sarcina acelei grupe / acelui profesor (încă un clic — tot);
    /// dublu-clic: se deschide orarul doar al acelei coloane.
    /// </summary>
    private void EntityHeader_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: EntityHeaderVM header } || Vm == null) return;
        e.Handled = true;
        Focus();
        if (e.ClickCount == 2) Vm.OpenEntity(header.Key);
        else Vm.ToggleFocus(header);
    }

    /// <summary>Clic dreapta pe antetul unei coloane: repartizare automată / golire doar pentru acea grupă / acel profesor.</summary>
    private void EntityHeader_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: EntityHeaderVM header } fe || Vm == null) return;
        e.Handled = true;
        var menu = new ContextMenu();
        if (Vm.Mode != ScheduleViewMode.Room)
            menu.Items.Add(Item($"Repartizează automat sarcina — {header.Label}", "", () => _ = Vm.AutoPlaceFor(header)));
        menu.Items.Add(Item($"Deschide doar {header.Label}", "", () => Vm.OpenEntity(header.Key), "dublu-clic"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item($"Golește orarul — {header.Label}", "", () => Vm.ClearFor(header)));
        menu.PlacementTarget = fe;
        menu.IsOpen = true;
    }

    // ───────────────────────── Meniul unei lecții ─────────────────────────

    private ContextMenu BuildLessonMenu(LessonCardVM card)
    {
        var vm = Vm!;
        var store = AppServices.Store;
        var lesson = card.Model;
        var menu = new ContextMenu();
        menu.Items.Add(Item("Editează…", "\uE70F", () => vm.EditLesson(card), "Enter"));
        menu.Items.Add(new Separator());

        var types = new MenuItem { Header = "Tipul lecției", Icon = Glyph("\uE8EC") };
        foreach (var type in new[] { LessonType.Curs, LessonType.Seminar, LessonType.Laborator })
        {
            var mi = Item(Ro.TypeLabel(type), null, () => vm.SetType(card, type));
            mi.IsChecked = card.Type == type;
            types.Items.Add(mi);
        }
        menu.Items.Add(types);

        var teachers = new MenuItem { Header = "Profesor", Icon = Glyph("\uE77B") };
        var choices = vm.TeacherChoices(card);
        foreach (var (teacher, busy, relevant) in choices.Take(30))
        {
            var mi = Item(teacher.Name + (busy ? " · ocupat atunci" : ""), null, () => vm.SetTeacher(card, teacher.Id));
            mi.IsChecked = lesson.TeacherId == teacher.Id;
            if (relevant && !busy) mi.FontWeight = FontWeights.SemiBold;
            teachers.Items.Add(mi);
        }
        if (choices.Count > 30)
            teachers.Items.Add(new MenuItem { Header = $"… încă {choices.Count - 30} (trageți-i din paleta „Profesori”)", IsEnabled = false });
        if (choices.Count == 0)
            teachers.Items.Add(new MenuItem { Header = "Nu există profesori — adăugați-i din paletă", IsEnabled = false });
        if (lesson.TeacherId != null)
        {
            teachers.Items.Add(new Separator());
            teachers.Items.Add(Item("Fără profesor", null, () => vm.SetTeacher(card, null)));
        }
        menu.Items.Add(teachers);

        var rooms = new MenuItem { Header = "Auditoriu", Icon = Glyph("\uE825") };
        foreach (var (room, free, suitable) in vm.RoomChoices(card).Take(24))
        {
            var label = $"{room.Name} — {room.KindLabel.ToLowerInvariant()}, {room.Capacity} locuri" +
                        (!free ? " · ocupat" : !suitable ? " · nepotrivit" : "");
            var mi = Item(label, null, () => vm.SetRoom(card, room.Id));
            mi.IsChecked = lesson.RoomId == room.Id;
            mi.IsEnabled = free || lesson.RoomId == room.Id;
            rooms.Items.Add(mi);
        }
        if (lesson.RoomId != null)
        {
            rooms.Items.Add(new Separator());
            rooms.Items.Add(Item("Fără auditoriu", null, () => vm.SetRoom(card, null)));
        }
        menu.Items.Add(rooms);

        var weeks = new MenuItem { Header = "Periodicitate", Icon = Glyph("\uE787") };
        foreach (var (week, label) in new[] { (WeekParity.Saptamanal, "În fiecare săptămână"), (WeekParity.Impara, "Doar săptămânile impare"), (WeekParity.Para, "Doar săptămânile pare") })
        {
            var mi = Item(label, null, () => vm.SetWeek(card, week));
            mi.IsChecked = card.Week == week;
            weeks.Items.Add(mi);
        }
        menu.Items.Add(weeks);

        // în coloana unei grupe: pentru toată grupa sau doar pentru o subgrupă; ieșirea dintr-un curs comun
        if (card.Owner is StudentGroup g)
        {
            var own = lesson.Groups.Where(c => DropPlanner.SameBase(c, g.Code)).ToList();
            var audience = new MenuItem { Header = $"Pentru grupa {g.Code}", Icon = Glyph("\uE902") };
            foreach (var (code, label) in TimetableViewModel.AudienceChoices(g))
            {
                var mi = Item(label, null, () => vm.SetAudience(card, g, code));
                mi.IsChecked = own.Count == 1 && string.Equals(own[0], code, StringComparison.OrdinalIgnoreCase);
                audience.Items.Add(mi);
            }
            menu.Items.Add(audience);

            int bases = lesson.Groups.Select(Audience.BaseCode).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (bases > 1)
                menu.Items.Add(Item($"Scoate grupa {g.Code} din lecția comună", "\uE738", () => vm.RemoveGroupFromLesson(card, g)));
        }

        menu.Items.Add(card.Locked
            ? Item("Deblochează", "\uE785", () => vm.ToggleLock(card), "Ctrl+L")
            : Item("Blochează (generatorul nu o mută)", "\uE72E", () => vm.ToggleLock(card), "Ctrl+L"));

        menu.Items.Add(new Separator());
        // în „Toate …" se poate deschide și orarul unei singure coloane de același tip
        if (vm.Mode != ScheduleViewMode.Group || vm.IsMatrix)
            foreach (var code in lesson.Groups.Select(Audience.BaseCode).Distinct(StringComparer.OrdinalIgnoreCase).Take(4))
                menu.Items.Add(Item($"Deschide orarul grupei {code}", "\uE716", () => vm.OpenRelated(ScheduleViewMode.Group, code)));
        if ((vm.Mode != ScheduleViewMode.Teacher || vm.IsMatrix) && lesson.TeacherId is Guid tid)
            menu.Items.Add(Item($"Deschide orarul profesorului {store.Lk.TeacherName(tid)}", "\uE77B", () => vm.OpenRelated(ScheduleViewMode.Teacher, tid.ToString())));
        if ((vm.Mode != ScheduleViewMode.Room || vm.IsMatrix) && lesson.RoomId is Guid rid)
            menu.Items.Add(Item($"Deschide orarul auditoriului {store.Lk.RoomName(rid)}", "\uE825", () => vm.OpenRelated(ScheduleViewMode.Room, rid.ToString())));
        if (lesson.ActivityId is Guid aid && AppServices.Main is { } main)
            menu.Items.Add(Item("Arată în sarcina didactică", "\uE8FD", () => main.Navigate(main.Activities, aid)));

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Scoate din orar", "\uE74D", () => vm.DeleteLesson(card), "Del"));
        return menu;
    }

    private static MenuItem Item(string header, string? glyph, Action action, string? gesture = null)
    {
        var mi = new MenuItem { Header = header, InputGestureText = gesture ?? "" };
        if (glyph != null) mi.Icon = Glyph(glyph);
        mi.Click += (_, _) => action();
        return mi;
    }

    private static TextBlock Glyph(string glyph) => new()
    {
        Text = glyph,
        FontFamily = (FontFamily)Application.Current.FindResource("Font.Icons"),
        FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center,
    };

    // ───────────────────────── Tastatură ─────────────────────────

    private void View_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm == null || e.OriginalSource is TextBox || e.OriginalSource is ComboBox || e.OriginalSource is ComboBoxItem) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var card = Vm.SelectedLesson;

        switch (key)
        {
            case Key.Delete when card != null:
                Vm.DeleteLesson(card);
                e.Handled = true;
                break;
            case Key.Enter when card != null:
                Vm.EditLesson(card);
                e.Handled = true;
                break;
            case Key.Escape:
                Vm.Select(null);
                e.Handled = true;
                break;
            case Key.L when ctrl && card != null:
                Vm.ToggleLock(card);
                e.Handled = true;
                break;
            case Key.OemPlus or Key.Add when ctrl && Vm.IsMatrix:
                Vm.ZoomInCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.OemMinus or Key.Subtract when ctrl && Vm.IsMatrix:
                Vm.ZoomOutCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Left when alt && card != null:
                Vm.MoveSelectedBy(-1, 0);
                e.Handled = true;
                break;
            case Key.Right when alt && card != null:
                Vm.MoveSelectedBy(1, 0);
                e.Handled = true;
                break;
            case Key.Up when alt && card != null:
                Vm.MoveSelectedBy(0, -1);
                e.Handled = true;
                break;
            case Key.Down when alt && card != null:
                Vm.MoveSelectedBy(0, 1);
                e.Handled = true;
                break;
            case Key.PageUp:
                Vm.PrevEntityCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.PageDown:
                Vm.NextEntityCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}
