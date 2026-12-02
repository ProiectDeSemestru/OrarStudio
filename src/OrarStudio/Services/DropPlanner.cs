namespace OrarStudio.Services;

/// <summary>Locul în care se eliberează un element tras în grila orarului.</summary>
/// <param name="Entity">Grupa, profesorul sau auditoriul coloanei (într-o grilă cu o singură entitate — entitatea afișată).</param>
/// <param name="LessonId">Lecția peste care s-a eliberat (cartonașul de sub cursor), dacă este cazul.</param>
/// <param name="Half">Jumătatea liberă a celulei (săptămânile impare / pare) peste care s-a eliberat, dacă este cazul.</param>
public sealed record DropTarget(int Day, int Slot, object? Entity, Guid? LessonId = null, WeekParity? Half = null);

/// <summary>
/// Ce se întâmplă la eliberare: culoarea celulei (verde / galben / roșu), explicația afișată în timpul tragerii,
/// mesajul de după și modificarea propriu-zisă. Planificarea nu schimbă datele — doar <see cref="Apply"/>.
/// </summary>
public sealed class DropPlan
{
    public DropState State { get; init; }
    /// <summary>Ce se va întâmpla (afișat sub grilă în timpul tragerii).</summary>
    public string Hint { get; init; } = "";
    /// <summary>Mesajul de confirmare de după eliberare.</summary>
    public string Done { get; init; } = "";
    /// <summary>Confirmarea se arată ca avertisment (ex. activitate deja plasată integral).</summary>
    public bool DoneIsWarning { get; init; }
    /// <summary>Numele pasului în istoricul „Anulează".</summary>
    public string Label { get; init; } = "";
    /// <summary>Lecția selectată după eliberare.</summary>
    public Guid? SelectId { get; init; }
    /// <summary>Modificarea (se execută în <see cref="DataStore.Mutate"/>); null — eliberarea nu are efect.</summary>
    public Action<Dataset>? Apply { get; init; }

    public bool CanDrop => Apply != null;

    /// <summary>Aici nu se poate elibera (explicația i se arată utilizatorului).</summary>
    public static DropPlan Invalid(string hint) => new() { State = DropState.Bad, Hint = hint };

    /// <summary>Nimic de făcut (aceeași poziție, celulă fără lecții pentru un profesor etc.).</summary>
    public static DropPlan Nothing(string hint = "") => new() { State = DropState.None, Hint = hint };
}

/// <summary>
/// Editorul prin „drag &amp; drop": ce înseamnă eliberarea unei discipline (curs / seminar / laborator), a unui profesor,
/// a unui auditoriu, a unei activități din sarcina didactică sau a unei lecții existente într-o celulă a grilei
/// (zi × pereche × grupă / profesor / auditoriu).
/// <list type="bullet">
/// <item>disciplina în celula unei grupe → lecție nouă (profesorul se ia din sarcina didactică sau din lecțiile existente,
/// auditoriul se alege automat); cursul aceleiași discipline din același interval devine curs comun; peste o lecție existentă — o înlocuiește;
/// dacă o subgrupă are deja laborator, lecția nouă este pentru subgrupa liberă;</item>
/// <item>profesorul / auditoriul peste o lecție → i se atribuie (profesorul și lecțiilor identice încă fără profesor);</item>
/// <item>lecția în altă celulă → mutare; peste o altă lecție a aceleiași grupe → schimb de locuri; în coloana altei grupe /
/// alt profesor → lecția trece la acea grupă / acel profesor; Ctrl → copiere.</item>
/// </list>
/// </summary>
public sealed class DropPlanner
{
    private readonly Dataset _d;
    private readonly Lookups _lk;
    private readonly ILookup<(int Day, int Slot), Lesson> _at;
    // în timpul unei trageri datele nu se schimbă: profesorii candidați și sala preferată se calculează o dată pe coloană
    private readonly Dictionary<string, (List<Guid?> Candidates, TeachingActivity? Exact, Guid? Room)> _bySubject = new();

    public DropPlanner(Dataset d, Lookups lk)
    {
        _d = d;
        _lk = lk;
        _at = d.Lessons.ToLookup(l => (l.Day, l.Slot));
    }

    // ───────────────────────── Disciplină (din paletă) ─────────────────────────

    public DropPlan ForSubject(Guid subjectId, LessonType type, DropTarget t)
    {
        var subject = _lk.Subject(subjectId);
        if (subject == null) return DropPlan.Invalid("Disciplina nu mai există.");
        if (t.Entity is not StudentGroup g)
            return DropPlan.Invalid("Disciplina se trage în coloana unei grupe (vizualizarea „Grupe”).");

        var week = t.Half ?? WeekParity.Saptamanal;
        var what = $"„{subject.Name}” ({Ro.TypeLabel(type).ToLowerInvariant()})";
        var where = Where(t.Day, t.Slot, week);

        // lecțiile grupei din acest interval: peste o lecție anume → o înlocuiește; subgrupă liberă → lecția e pentru ea
        var mine = Here(t.Day, t.Slot, week).Where(o => Audience.Concerns(o.Groups, g.Code)).ToList();
        List<string> audience;
        var replaced = new List<Lesson>();
        if (t.LessonId is Guid onId && mine.FirstOrDefault(o => o.Id == onId) is { } on)
        {
            audience = OwnCodes(on, g);
            replaced.Add(on);
        }
        else if (mine.Count == 0)
        {
            audience = new List<string> { g.Code };
        }
        else
        {
            audience = FreeSubgroups(g, mine);
            if (audience.Count == 0)
            {
                audience = new List<string> { g.Code };
                replaced.AddRange(mine);
            }
        }
        var ignore = replaced.Select(r => r.Id).ToHashSet();
        var replacedIds = ignore.ToList();
        var instead = replaced.Count > 0 ? $" în locul {Names(replaced)}" : "";

        // curs comun: aceeași disciplină este deja curs pentru altă grupă în acest interval → grupa se alătură
        if (type == LessonType.Curs && audience.Count == 1 && !Audience.IsSubgroup(audience[0]))
        {
            var join = Here(t.Day, t.Slot, week).FirstOrDefault(o => o.SubjectId == subjectId && o.Type == LessonType.Curs && o.Week == week
                                                                     && !ignore.Contains(o.Id) && !Audience.Concerns(o.Groups, g.Code));
            if (join != null)
            {
                var groups = join.Groups.Append(g.Code).ToList();
                var (roomId, roomNote) = RoomForBiggerAudience(join, groups, ignore);
                var link = join.ActivityId ?? ExactActivity(_d, _lk, subjectId, type, groups)?.Id;
                return new DropPlan
                {
                    State = replaced.Count > 0 ? DropState.Warn : DropState.Ok,
                    Hint = $"{g.Code} se alătură cursului comun {what} ({Audience.Format(join.Groups)}){instead}, {where}{roomNote}",
                    Done = $"Curs comun {what}: {Audience.Format(groups)}, {where}{roomNote}",
                    Label = $"Curs comun „{subject.Short}”",
                    SelectId = join.Id,
                    Apply = d =>
                    {
                        RemoveGroup(d, replacedIds, g.Code);
                        var l = d.Lessons.First(x => x.Id == join.Id);
                        l.Groups = groups;
                        l.RoomId = roomId;
                        l.ActivityId = link;
                    },
                };
            }
        }

        // lecție nouă: profesorul din sarcina didactică / din lecțiile existente, auditoriul ales automat
        var (teacherId, teacherNote, activity) = PickTeacher(subjectId, type, audience, t.Day, t.Slot, week, ignore);
        var lesson = new Lesson
        {
            SubjectId = subjectId, Type = type, Groups = audience, Day = t.Day, Slot = t.Slot, Week = week,
            TeacherId = teacherId, ActivityId = activity?.Id,
        };
        var room = AutoScheduler.SuggestRoom(_d, _lk, lesson, SubjectInfo(subjectId, type, audience).Room, ignore);
        lesson.RoomId = room?.Id;

        var teacher = _lk.Teacher(teacherId);
        bool unavailable = teacher?.IsUnavailable(t.Day, t.Slot) == true;
        bool noRoom = room == null && _d.Rooms.Count > 0;
        var details = (teacher != null ? $" · {teacher.Name}" : "") +
                      (room != null ? $" · aud. {room.Name}" : noRoom ? " · niciun auditoriu potrivit liber" : "") +
                      (unavailable ? " · doleanță: profesorul a cerut să nu aibă ore atunci" : "");
        return new DropPlan
        {
            State = replaced.Count > 0 || unavailable || noRoom ? DropState.Warn : DropState.Ok,
            Hint = $"{what}{instead} → {Audience.Format(audience)}, {where}{details}{teacherNote}",
            Done = $"{what} → {Audience.Format(audience)}, {where}{details}{teacherNote}",
            Label = $"Lecție nouă „{subject.Short}”",
            SelectId = lesson.Id,
            Apply = d =>
            {
                RemoveGroup(d, replacedIds, g.Code);
                d.Lessons.Add(lesson);
            },
        };
    }

    /// <summary>Profesorul lecției noi: din sarcina didactică (activitatea grupei), apoi din lecțiile deja plasate ale disciplinei.</summary>
    private (Guid? Teacher, string Note, TeachingActivity? Activity) PickTeacher(Guid subjectId, LessonType type, List<string> audience,
        int day, int slot, WeekParity week, ICollection<Guid> ignore)
    {
        var (candidates, exact, _) = SubjectInfo(subjectId, type, audience);
        foreach (var c in candidates)
            if (TeacherClash(c, day, slot, week, ignore) == null)
                return (c, "", exact);
        return candidates.Count > 0
            ? (null, $" · {_lk.TeacherName(candidates[0])} are altă lecție atunci — trageți alt profesor peste lecție", exact)
            : (null, " · fără profesor — trageți-l apoi peste lecție", exact);
    }

    /// <summary>
    /// Pentru disciplina și tipul date, la grupele date: profesorii posibili (întâi din activitățile sarcinii didactice,
    /// apoi din lecțiile deja plasate), activitatea cu exact aceleași grupe și auditoriul folosit deja de aceste lecții.
    /// </summary>
    private (List<Guid?> Candidates, TeachingActivity? Exact, Guid? Room) SubjectInfo(Guid subjectId, LessonType type, List<string> audience)
    {
        var key = $"{subjectId}|{type}|{string.Join(",", audience)}";
        if (_bySubject.TryGetValue(key, out var info)) return info;

        var activities = _d.Activities
            .Where(a => a.SubjectId == subjectId && a.Type == type && Audience.FirstOverlap(a.Groups, audience) != null)
            .OrderByDescending(a => SameCodes(a.Groups, audience))
            .ThenByDescending(a => a.HoursPerWeek - _lk.PlacedHoursOf(a.Id))
            .ToList();
        var lessons = _d.Lessons.Where(l => l.SubjectId == subjectId && l.Type == type && Audience.FirstOverlap(l.Groups, audience) != null).ToList();
        var candidates = activities.Select(a => a.TeacherId)
            .Concat(lessons.Select(l => l.TeacherId))
            .Where(id => _lk.Teacher(id) != null)
            .Distinct()
            .ToList();
        info = (candidates, activities.FirstOrDefault(a => SameCodes(a.Groups, audience)), lessons.Select(l => l.RoomId).FirstOrDefault(r => r != null));
        _bySubject[key] = info;
        return info;
    }

    /// <summary>Subgrupele încă libere ale grupei, dacă în interval sunt doar lecții pe subgrupe (ex. laborator pe subgrupa 1).</summary>
    private static List<string> FreeSubgroups(StudentGroup g, List<Lesson> mine)
    {
        var busy = mine.SelectMany(l => l.Groups).Where(c => SameBase(c, g.Code)).ToList();
        if (busy.Count == 0 || busy.Any(c => !Audience.IsSubgroup(c))) return new List<string>();
        var all = g.Subgroups.Select(s => s.Code).Where(c => c.Length > 0).ToList();
        if (all.Count == 0) all = new List<string> { g.Code + "-1", g.Code + "-2" };
        return all.Where(c => !busy.Any(b => Audience.Overlaps(b, c))).ToList();
    }

    /// <summary>La un curs comun mai mare: dacă nu mai încap studenții, se caută un auditoriu mai mare liber.</summary>
    private (Guid? RoomId, string Note) RoomForBiggerAudience(Lesson l, List<string> groups, ICollection<Guid> ignore)
    {
        var room = _lk.Room(l.RoomId);
        int students = _lk.Students(groups);
        if (room == null || students <= 0 || room.Capacity <= 0 || room.Capacity >= students) return (l.RoomId, "");
        var probe = new Lesson { Id = l.Id, SubjectId = l.SubjectId, Type = l.Type, Groups = groups, Day = l.Day, Slot = l.Slot, Week = l.Week };
        var bigger = AutoScheduler.SuggestRoom(_d, _lk, probe, null, ignore.Append(l.Id).ToHashSet());
        return bigger != null && bigger.Id != l.RoomId
            ? (bigger.Id, $" · aud. {bigger.Name} ({bigger.Capacity} locuri pentru {students} studenți)")
            : (l.RoomId, $" · atenție: aud. {room.Name} are {room.Capacity} locuri pentru {students} studenți");
    }

    // ───────────────────────── Profesor / auditoriu (din paletă) ─────────────────────────

    public DropPlan ForTeacher(Guid teacherId, DropTarget t)
    {
        var teacher = _lk.Teacher(teacherId);
        if (teacher == null) return DropPlan.Invalid("Profesorul nu mai există.");
        var targets = Targets(t);
        if (targets.Count == 0) return DropPlan.Nothing("Eliberați profesorul peste o lecție din tabel.");
        if (targets.Count > 1) return DropPlan.Nothing("Aici sunt mai multe lecții — eliberați profesorul exact peste lecția dorită.");
        var l = targets[0];
        var what = Name(l);
        if (l.TeacherId == teacherId) return DropPlan.Nothing($"{what} are deja profesorul {teacher.Name}.");

        var clash = TeacherClash(teacherId, l.Day, l.Slot, l.Week, new[] { l.Id });
        bool unavailable = teacher.IsUnavailable(l.Day, l.Slot);
        // aceeași disciplină, același tip, aceleași grupe, încă fără profesor → primesc și ele profesorul (dacă e liber atunci)
        var twins = _d.Lessons.Where(o => o.Id != l.Id && o.TeacherId == null && o.SubjectId == l.SubjectId && o.Type == l.Type
                                          && SameCodes(o.Groups, l.Groups)
                                          && TeacherClash(teacherId, o.Day, o.Slot, o.Week, new[] { o.Id }) == null)
                              .Select(o => o.Id).ToList();
        var also = twins.Count > 0 ? $" (și încă {Ro.Count(twins.Count, "lecție identică fără profesor", "lecții identice fără profesor")})" : "";
        var problem = clash != null ? $" · conflict: are deja {Name(clash)} cu {Audience.Format(clash.Groups)}"
                    : unavailable ? " · doleanță: a cerut să nu aibă ore atunci" : "";
        var ids = twins.Append(l.Id).ToHashSet();
        return new DropPlan
        {
            State = clash != null ? DropState.Bad : unavailable ? DropState.Warn : DropState.Ok,
            Hint = $"{teacher.Name} → {what}, {Audience.Format(l.Groups)}{also}{problem}",
            Done = $"{teacher.Name} → {what}, {Audience.Format(l.Groups)}{also}",
            Label = $"Profesor: {teacher.Name}",
            SelectId = l.Id,
            Apply = d =>
            {
                foreach (var x in d.Lessons.Where(x => ids.Contains(x.Id))) x.TeacherId = teacherId;
            },
        };
    }

    public DropPlan ForRoom(Guid roomId, DropTarget t)
    {
        var room = _lk.Room(roomId);
        if (room == null) return DropPlan.Invalid("Auditoriul nu mai există.");
        var targets = Targets(t);
        if (targets.Count == 0) return DropPlan.Nothing("Eliberați auditoriul peste o lecție din tabel.");
        if (targets.Count > 1) return DropPlan.Nothing("Aici sunt mai multe lecții — eliberați auditoriul exact peste lecția dorită.");
        var l = targets[0];
        var what = Name(l);
        if (l.RoomId == roomId) return DropPlan.Nothing($"{what} este deja în auditoriul {room.Name}.");

        var clash = RoomClash(roomId, l.Day, l.Slot, l.Week, new[] { l.Id });
        int students = _lk.StudentsOf(l);
        bool unsuitable = !room.Allows(l.Type);
        bool small = students > 0 && room.Capacity > 0 && room.Capacity < students;
        var problem = clash != null ? $" · ocupat de {Name(clash)} ({Audience.Format(clash.Groups)})"
                    : unsuitable ? $" · sala nu este destinată pentru {Ro.TypeLabel(l.Type).ToLowerInvariant()}"
                    : small ? $" · {room.Capacity} locuri pentru {students} studenți" : "";
        return new DropPlan
        {
            State = clash != null ? DropState.Bad : unsuitable || small ? DropState.Warn : DropState.Ok,
            Hint = $"Aud. {room.Name} → {what}, {Audience.Format(l.Groups)}{problem}",
            Done = $"{what}, {Audience.Format(l.Groups)} → aud. {room.Name}",
            Label = $"Auditoriu: {room.Name}",
            SelectId = l.Id,
            Apply = d => d.Lessons.First(x => x.Id == l.Id).RoomId = roomId,
        };
    }

    // ───────────────────────── Activitate din sarcina didactică ─────────────────────────

    public DropPlan ForActivity(TeachingActivity a, DropTarget t)
    {
        switch (t.Entity)
        {
            case StudentGroup g when !Audience.Concerns(a.Groups, g.Code):
                return DropPlan.Invalid($"Activitatea este pentru {Audience.Format(a.Groups)} — trageți-o în coloana uneia dintre aceste grupe.");
            case Teacher tc when a.TeacherId != tc.Id:
                return DropPlan.Invalid("Activitatea se trage în coloana profesorului ei.");
        }
        var subject = _lk.SubjectName(a.SubjectId);
        int remaining = a.HoursPerWeek - _lk.PlacedHoursOf(a.Id);
        var week = t.Half ?? WeekParity.Saptamanal;
        if (t.Half == null && remaining == 1)
        {
            // o singură oră rămasă → o pereche la două săptămâni (impar; par dacă imparul e deja ocupat)
            bool oddTaken = _at[(t.Day, t.Slot)].Any(l => l.Week == WeekParity.Impara && Audience.FirstOverlap(a.Groups, l.Groups) != null);
            week = oddTaken ? WeekParity.Para : WeekParity.Impara;
        }
        var lesson = new Lesson
        {
            ActivityId = a.Id, SubjectId = a.SubjectId, TeacherId = a.TeacherId, Type = a.Type,
            Groups = a.Groups.ToList(), Day = t.Day, Slot = t.Slot, Week = week,
        };
        var fixedRoom = t.Entity as Room;
        var room = fixedRoom ?? AutoScheduler.SuggestRoom(_d, _lk, lesson, PreferredRoom(a));
        lesson.RoomId = room?.Id;

        var none = Array.Empty<Guid>();
        var groupClash = GroupClashes(lesson.Groups, t.Day, t.Slot, week, none).FirstOrDefault();
        var teacherClash = TeacherClash(a.TeacherId, t.Day, t.Slot, week, none);
        var roomClash = fixedRoom != null ? RoomClash(fixedRoom.Id, t.Day, t.Slot, week, none) : null;
        bool unavailable = _lk.Teacher(a.TeacherId)?.IsUnavailable(t.Day, t.Slot) == true;
        bool unsuitable = fixedRoom != null && !fixedRoom.Allows(a.Type);
        bool noRoom = room == null && _d.Rooms.Count > 0;
        var where = Where(t.Day, t.Slot, week);
        return new DropPlan
        {
            State = groupClash != null || teacherClash != null || roomClash != null ? DropState.Bad
                  : unavailable || unsuitable || noRoom ? DropState.Warn : DropState.Ok,
            Hint = $"„{subject}” ({Ro.TypeLabel(a.Type).ToLowerInvariant()}) → {Audience.Format(lesson.Groups)}, {where}" +
                   (room != null ? $", aud. {room.Name}" : "") + Conflicts(groupClash, teacherClash, roomClash, lesson.Groups) +
                   (remaining <= 0 ? " · activitatea este deja plasată integral" : ""),
            Done = remaining <= 0
                ? $"„{subject}” era deja plasată integral — s-a adăugat o lecție suplimentară ({where})"
                : $"„{subject}” → {where}, aud. {_lk.RoomName(lesson.RoomId)}",
            DoneIsWarning = remaining <= 0,
            Label = $"Plasare „{subject}”",
            SelectId = lesson.Id,
            Apply = d => d.Lessons.Add(lesson),
        };
    }

    private Guid? PreferredRoom(TeachingActivity a) =>
        _d.Lessons.Where(l => l.ActivityId == a.Id && l.RoomId != null).Select(l => l.RoomId).FirstOrDefault();

    // ───────────────────────── Lecție existentă (mutare, schimb, copiere) ─────────────────────────

    public DropPlan ForLesson(Lesson l, bool copy, DropTarget t)
    {
        var week = t.Half ?? l.Week;
        var groups = l.Groups.ToList();
        var teacherId = l.TeacherId;
        var fixedRoom = t.Entity as Room;
        bool sameTime = t.Day == l.Day && t.Slot == l.Slot;
        string change = "";
        string? joining = null;

        switch (t.Entity)
        {
            // în coloana altei grupe: lecția trece la acea grupă (Ctrl — o copie pentru ea);
            // o lecție comună trasă în dreptul aceleiași perechi primește și grupa nouă
            case StudentGroup g when !Audience.Concerns(l.Groups, g.Code):
            {
                var bases = l.Groups.Select(Audience.BaseCode).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (bases.Count == 1)
                {
                    groups = l.Groups.Select(c => Retarget(c, g)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    change = copy ? $" pentru {g.Code}" : $" de la {bases[0]} la {g.Code}";
                }
                else if (copy)
                {
                    groups = new List<string> { g.Code };
                    change = $" pentru {g.Code}";
                }
                else if (sameTime && week == l.Week)
                {
                    joining = g.Code;
                    groups = l.Groups.Append(g.Code).ToList();
                }
                else
                {
                    return DropPlan.Invalid($"Lecția comună ({Audience.Format(l.Groups)}) se mută doar în coloanele grupelor ei. " +
                                            $"Trasă în dreptul aceleiași perechi, grupa {g.Code} se alătură lecției.");
                }
                break;
            }
            // în coloana altui profesor: lecția trece la acel profesor
            case Teacher tc when l.TeacherId != tc.Id:
                teacherId = tc.Id;
                change = copy ? $" pentru {tc.Name}" : $" de la {_lk.TeacherName(l.TeacherId)} la {tc.Name}";
                break;
        }

        bool roomChange = fixedRoom != null && fixedRoom.Id != l.RoomId;
        if (!copy && sameTime && week == l.Week && change.Length == 0 && joining == null && !roomChange)
            return DropPlan.Nothing();

        var what = Name(l);
        var ignore = new HashSet<Guid>();
        if (!copy) ignore.Add(l.Id);

        // schimb de locuri: ținta (în aceeași coloană) e ocupată de o singură lecție a aceleiași grupe / a aceluiași profesor
        Lesson? swap = null;
        if (!copy && joining == null && change.Length == 0 && !sameTime)
        {
            var blocking = Here(t.Day, t.Slot, week)
                .Where(o => !ignore.Contains(o.Id) &&
                            (Audience.FirstOverlap(groups, o.Groups) != null || (teacherId != null && o.TeacherId == teacherId)))
                .ToList();
            if (blocking.Count == 1 && !blocking[0].Locked) swap = blocking[0];
        }
        if (swap != null) ignore.Add(swap.Id);

        // auditoriul în noul interval: cel al coloanei, cel vechi dacă e liber (și încap studenții), altfel unul liber potrivit
        var probe = new Lesson
        {
            Id = copy ? Guid.NewGuid() : l.Id, ActivityId = l.ActivityId, SubjectId = l.SubjectId, TeacherId = teacherId,
            Type = l.Type, Groups = groups, Day = t.Day, Slot = t.Slot, Week = week,
        };
        Guid? roomId;
        string roomNote = "";
        if (fixedRoom != null)
        {
            roomId = fixedRoom.Id;
        }
        else if (l.RoomId != null && RoomClash(l.RoomId, t.Day, t.Slot, week, ignore) == null && Fits(l.RoomId, groups))
        {
            roomId = l.RoomId;
        }
        else
        {
            var suggestion = AutoScheduler.SuggestRoom(_d, _lk, probe, l.RoomId, ignore);
            roomId = suggestion?.Id ?? l.RoomId;
            if (suggestion != null && l.RoomId != null && suggestion.Id != l.RoomId)
                roomNote = $" · aud. {_lk.RoomName(l.RoomId)} nu e liber / potrivit — s-a ales {suggestion.Name}";
            else if (suggestion != null && l.RoomId == null)
                roomNote = $" · aud. {suggestion.Name}";
        }

        int oldDay = l.Day, oldSlot = l.Slot;
        Guid? swapRoom = null;
        bool swapProblem = false;
        if (swap != null)
        {
            var back = new Lesson
            {
                Id = swap.Id, ActivityId = swap.ActivityId, SubjectId = swap.SubjectId, TeacherId = swap.TeacherId,
                Type = swap.Type, Groups = swap.Groups, Day = oldDay, Slot = oldSlot, Week = swap.Week,
            };
            swapRoom = swap.RoomId != null && RoomClash(swap.RoomId, oldDay, oldSlot, swap.Week, ignore) == null
                ? swap.RoomId
                : AutoScheduler.SuggestRoom(_d, _lk, back, swap.RoomId, ignore)?.Id ?? swap.RoomId;
            swapProblem = GroupClashes(swap.Groups, oldDay, oldSlot, swap.Week, ignore).Count > 0
                          || TeacherClash(swap.TeacherId, oldDay, oldSlot, swap.Week, ignore) != null;
        }

        var groupClash = GroupClashes(groups, t.Day, t.Slot, week, ignore).FirstOrDefault();
        var teacherClash = TeacherClash(teacherId, t.Day, t.Slot, week, ignore);
        var roomClash = fixedRoom != null ? RoomClash(fixedRoom.Id, t.Day, t.Slot, week, ignore) : null;
        bool unavailable = _lk.Teacher(teacherId)?.IsUnavailable(t.Day, t.Slot) == true;
        bool unsuitable = fixedRoom != null && !fixedRoom.Allows(l.Type);
        bool noRoom = roomId == null && _d.Rooms.Count > 0;
        var state = groupClash != null || teacherClash != null || roomClash != null ? DropState.Bad
                  : swapProblem || unavailable || unsuitable || noRoom ? DropState.Warn : DropState.Ok;

        // legătura cu sarcina didactică urmează grupele lecției
        Guid? activityId = l.ActivityId;
        if (joining != null) activityId ??= ExactActivity(_d, _lk, l.SubjectId, l.Type, groups)?.Id;
        else if (t.Entity is StudentGroup && change.Length > 0) activityId = ExactActivity(_d, _lk, l.SubjectId, l.Type, groups)?.Id;

        var to = Where(t.Day, t.Slot, week);
        var inRoom = fixedRoom != null ? $", aud. {fixedRoom.Name}" : "";
        string hint, done, label;
        var shortName = _lk.SubjectShort(l.SubjectId);
        if (joining != null)
        {
            hint = $"{joining} se alătură lecției comune {what} ({Audience.Format(l.Groups)})";
            done = $"Lecție comună {what}: {Audience.Format(groups)}";
            label = $"Lecție comună „{shortName}”";
        }
        else if (copy)
        {
            hint = $"Copiază {what}{change} în {to}{inRoom}";
            done = $"{what} copiată{change} în {to}{inRoom}";
            label = $"Copiere „{shortName}”";
        }
        else if (swap != null)
        {
            hint = $"Schimbă locurile: {what} ↔ {Name(swap)}";
            done = $"Schimbate: {what} → {to}; {Name(swap)} → {Where(oldDay, oldSlot, swap.Week)}";
            label = $"Schimb „{shortName}” ↔ „{_lk.SubjectShort(swap.SubjectId)}”";
        }
        else
        {
            hint = $"Mută {what}{change}" + (sameTime ? "" : $" în {to}") + inRoom;
            done = $"{what} mutată{change}" + (sameTime ? "" : $" în {to}") + inRoom;
            label = $"Mutare „{shortName}”";
        }
        hint += roomNote + Conflicts(groupClash, teacherClash, roomClash, groups) +
                (swapProblem ? $" · atenție: {Name(swap!)} intră în conflict la ora nouă" : "") +
                (unavailable && teacherClash == null ? " · doleanța profesorului" : "");
        done += roomNote;

        var targetId = probe.Id;
        var swapId = swap?.Id;
        return new DropPlan
        {
            State = state,
            Hint = hint,
            Done = done,
            Label = label,
            SelectId = targetId,
            Apply = d =>
            {
                if (copy)
                {
                    var c = Json.Clone(l);
                    c.Id = targetId;
                    c.Locked = false;
                    Place(c);
                    d.Lessons.Add(c);
                    return;
                }
                Place(d.Lessons.First(x => x.Id == l.Id));
                if (swapId is Guid sid)
                {
                    var y = d.Lessons.First(x => x.Id == sid);
                    y.Day = oldDay;
                    y.Slot = oldSlot;
                    y.RoomId = swapRoom;
                }
            },
        };

        void Place(Lesson x)
        {
            x.Day = t.Day;
            x.Slot = t.Slot;
            x.Week = week;
            x.Groups = groups.ToList();
            x.TeacherId = teacherId;
            x.RoomId = roomId;
            x.ActivityId = activityId;
        }
    }

    /// <summary>Codul echivalent în altă grupă: grupa întreagă sau aceeași subgrupă (ex. I2301-1 → I2302-1).</summary>
    private static string Retarget(string code, StudentGroup g)
    {
        if (!Audience.IsSubgroup(code)) return g.Code;
        var candidate = $"{g.Code}-{Audience.SubgroupSuffix(code)}";
        return g.Subgroups.Count == 0 || g.Subgroups.Any(s => string.Equals(s.Code, candidate, StringComparison.OrdinalIgnoreCase))
            ? candidate
            : g.Code;
    }

    private bool Fits(Guid? roomId, IReadOnlyList<string> groups)
    {
        var room = _lk.Room(roomId);
        int students = _lk.Students(groups);
        return room == null || students <= 0 || room.Capacity <= 0 || room.Capacity >= students;
    }

    // ───────────────────────── Ajutătoare ─────────────────────────

    /// <summary>Activitatea din sarcina didactică cu exact aceleași grupe (pentru legătura lecție → activitate).</summary>
    public static TeachingActivity? ExactActivity(Dataset d, Lookups lk, Guid subjectId, LessonType type, IReadOnlyCollection<string> groups) =>
        d.Activities.Where(a => a.SubjectId == subjectId && a.Type == type && SameCodes(a.Groups, groups))
                    .OrderByDescending(a => a.HoursPerWeek - lk.PlacedHoursOf(a.Id))
                    .FirstOrDefault();

    public static bool SameBase(string code, string groupCode) =>
        string.Equals(Audience.BaseCode(code), groupCode, StringComparison.OrdinalIgnoreCase);

    public static bool SameCodes(IReadOnlyCollection<string> a, IReadOnlyCollection<string> b) =>
        a.Count == b.Count && !a.Except(b, StringComparer.OrdinalIgnoreCase).Any();

    /// <summary>Scoate grupa (și subgrupele ei) din lecții; lecțiile rămase fără grupe se șterg.</summary>
    public static void RemoveGroup(Dataset d, IEnumerable<Guid> lessonIds, string groupCode)
    {
        foreach (var id in lessonIds.ToList())
        {
            var l = d.Lessons.FirstOrDefault(x => x.Id == id);
            if (l == null) continue;
            l.Groups = l.Groups.Where(c => !SameBase(c, groupCode)).ToList();
            if (l.Groups.Count == 0) d.Lessons.Remove(l);
        }
    }

    public static bool Concerns(Lesson l, object? entity) => entity switch
    {
        StudentGroup g => Audience.Concerns(l.Groups, g.Code),
        Teacher t => l.TeacherId == t.Id,
        Room r => l.RoomId == r.Id,
        _ => false,
    };

    private static List<string> OwnCodes(Lesson l, StudentGroup g)
    {
        var own = l.Groups.Where(c => SameBase(c, g.Code)).ToList();
        return own.Count > 0 ? own : new List<string> { g.Code };
    }

    /// <summary>Lecțiile vizate de profesorul / auditoriul eliberat: cea de sub cursor sau cele ale coloanei din celulă.</summary>
    private List<Lesson> Targets(DropTarget t)
    {
        var here = _at[(t.Day, t.Slot)];
        if (t.LessonId is Guid id) return here.Where(o => o.Id == id).ToList();
        return here.Where(o => Concerns(o, t.Entity) && (t.Half is not WeekParity h || ConflictService.WeeksOverlap(o.Week, h))).ToList();
    }

    private IEnumerable<Lesson> Here(int day, int slot, WeekParity week) =>
        _at[(day, slot)].Where(o => ConflictService.WeeksOverlap(o.Week, week));

    private Lesson? TeacherClash(Guid? teacherId, int day, int slot, WeekParity week, ICollection<Guid> ignore) =>
        teacherId == null ? null : Here(day, slot, week).FirstOrDefault(o => !ignore.Contains(o.Id) && o.TeacherId == teacherId);

    private Lesson? RoomClash(Guid? roomId, int day, int slot, WeekParity week, ICollection<Guid> ignore) =>
        roomId == null ? null : Here(day, slot, week).FirstOrDefault(o => !ignore.Contains(o.Id) && o.RoomId == roomId);

    private List<Lesson> GroupClashes(IReadOnlyList<string> groups, int day, int slot, WeekParity week, ICollection<Guid> ignore) =>
        Here(day, slot, week).Where(o => !ignore.Contains(o.Id) && Audience.FirstOverlap(groups, o.Groups) != null).ToList();

    private string Conflicts(Lesson? groupClash, Lesson? teacherClash, Lesson? roomClash, IReadOnlyList<string> groups)
    {
        var parts = new List<string>();
        if (groupClash != null) parts.Add($"grupa {Audience.FirstOverlap(groups, groupClash.Groups)} are deja {Name(groupClash)}");
        if (teacherClash != null) parts.Add($"{_lk.TeacherName(teacherClash.TeacherId)} are deja {Name(teacherClash)} cu {Audience.Format(teacherClash.Groups)}");
        if (roomClash != null) parts.Add($"aud. {_lk.RoomName(roomClash.RoomId)} este ocupat de {Name(roomClash)}");
        return parts.Count == 0 ? "" : " · conflict: " + string.Join("; ", parts);
    }

    private string Name(Lesson l) => $"„{_lk.SubjectName(l.SubjectId)}” ({Ro.TypeLabel(l.Type).ToLowerInvariant()})";

    private string Names(IEnumerable<Lesson> lessons) => string.Join(", ", lessons.Select(Name));

    private static string Where(int day, int slot, WeekParity week) =>
        $"{Ro.Day(day).ToLowerInvariant()}, perechea {Ro.Roman(slot)}" +
        (week != WeekParity.Saptamanal ? $" ({Ro.WeekLabel(week).ToLowerInvariant()})" : "");
}
