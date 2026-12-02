using OrarStudio.Import;

namespace OrarStudio.Tests;

/// <summary>
/// Editorul prin „drag &amp; drop" (<see cref="DropPlanner"/>): ce se întâmplă când se eliberează în tabel o disciplină (C/S/L),
/// un profesor, un auditoriu, o activitate din sarcina didactică sau o lecție existentă.
/// </summary>
public class EditorTests
{
    private sealed class World
    {
        public Dataset D { get; } = new();
        public StudentGroup G1 { get; } = new() { Code = "I2301", Students = 25 };
        public StudentGroup G2 { get; } = new() { Code = "I2302", Students = 24 };
        public StudentGroup G3 { get; } = new() { Code = "I2303", Students = 22 };
        public Subject Pc { get; } = new() { Name = "Programarea calculatoarelor" };
        public Subject Alg { get; } = new() { Name = "Algebra liniară" };
        public Teacher T1 { get; } = new() { Name = "A. Ionescu" };
        public Teacher T2 { get; } = new() { Name = "B. Popescu" };
        public TeachingActivity Curs { get; }
        public TeachingActivity SeminarG1 { get; }
        public TeachingActivity SeminarG2 { get; }

        public World()
        {
            foreach (var r in SampleProject.Rooms()) D.Rooms.Add(r);
            D.Groups.Add(G1);
            D.Groups.Add(G2);
            D.Groups.Add(G3);
            D.Subjects.Add(Pc);
            D.Subjects.Add(Alg);
            D.Teachers.Add(T1);
            D.Teachers.Add(T2);
            Curs = Activity(Pc, LessonType.Curs, T1, "I2301", "I2302");
            SeminarG1 = Activity(Pc, LessonType.Seminar, T2, "I2301");
            SeminarG2 = Activity(Pc, LessonType.Seminar, T2, "I2302");
        }

        private TeachingActivity Activity(Subject s, LessonType type, Teacher t, params string[] groups)
        {
            var a = new TeachingActivity { SubjectId = s.Id, Type = type, TeacherId = t.Id, HoursPerWeek = 2, Groups = groups.ToList() };
            D.Activities.Add(a);
            return a;
        }

        public Lesson Add(Subject s, LessonType type, int day, int slot, Teacher? t, params string[] groups)
        {
            var l = new Lesson { SubjectId = s.Id, Type = type, Day = day, Slot = slot, TeacherId = t?.Id, Groups = groups.ToList() };
            D.Lessons.Add(l);
            return l;
        }

        public DropPlanner Planner() => new(D, new Lookups(D));

        public void Apply(DropPlan plan)
        {
            Assert.True(plan.CanDrop, plan.Hint);
            plan.Apply!(D);
        }

        public Room Room(Guid? id) => D.Rooms.First(r => r.Id == id);
    }

    [Fact]
    public void Subject_OnFreeCell_CreatesLessonWithTeacherFromLoadAndSuitableRoom()
    {
        var w = new World();
        var plan = w.Planner().ForSubject(w.Pc.Id, LessonType.Seminar, new DropTarget(0, 1, w.G1));
        Assert.Equal(DropState.Ok, plan.State);
        w.Apply(plan);

        var l = Assert.Single(w.D.Lessons);
        Assert.Equal(new[] { "I2301" }, l.Groups);
        Assert.Equal(w.T2.Id, l.TeacherId);              // profesorul seminarului din sarcina didactică
        Assert.Equal(w.SeminarG1.Id, l.ActivityId);      // lecția se leagă de activitate (se vede progresul)
        Assert.True(w.Room(l.RoomId).Allows(LessonType.Seminar));
        Assert.True(w.Room(l.RoomId).Capacity >= w.G1.Students);
        Assert.Equal(plan.SelectId, l.Id);
    }

    [Fact]
    public void Subject_OutsideGroupColumn_IsRejected()
    {
        var w = new World();
        var plan = w.Planner().ForSubject(w.Pc.Id, LessonType.Curs, new DropTarget(0, 1, w.T1));
        Assert.Equal(DropState.Bad, plan.State);
        Assert.False(plan.CanDrop);
    }

    [Fact]
    public void Subject_CursForSecondGroup_JoinsTheCourseInTheSameSlot()
    {
        var w = new World();
        w.Apply(w.Planner().ForSubject(w.Pc.Id, LessonType.Curs, new DropTarget(0, 1, w.G1)));
        var plan = w.Planner().ForSubject(w.Pc.Id, LessonType.Curs, new DropTarget(0, 1, w.G2));
        Assert.Equal(DropState.Ok, plan.State);
        w.Apply(plan);

        var l = Assert.Single(w.D.Lessons);              // un singur curs comun, nu două lecții în paralel
        Assert.Equal(new[] { "I2301", "I2302" }, l.Groups);
        Assert.Equal(w.T1.Id, l.TeacherId);
        Assert.Equal(w.Curs.Id, l.ActivityId);           // acum grupele corespund exact activității
        Assert.True(w.Room(l.RoomId).Capacity >= w.G1.Students + w.G2.Students);
        Assert.Equal(0, ConflictService.Analyze(w.D, new Lookups(w.D)).Errors);
    }

    [Fact]
    public void Subject_DroppedOverALesson_ReplacesIt()
    {
        var w = new World();
        var old = w.Add(w.Alg, LessonType.Seminar, 1, 2, w.T1, "I2301");
        var plan = w.Planner().ForSubject(w.Pc.Id, LessonType.Seminar, new DropTarget(1, 2, w.G1, old.Id));
        Assert.Equal(DropState.Warn, plan.State);         // galben: se înlocuiește ceva
        w.Apply(plan);

        var l = Assert.Single(w.D.Lessons);
        Assert.NotEqual(old.Id, l.Id);
        Assert.Equal(w.Pc.Id, l.SubjectId);
    }

    [Fact]
    public void Subject_ReplacingAJointCourse_RemovesOnlyThisGroup()
    {
        var w = new World();
        var joint = w.Add(w.Alg, LessonType.Curs, 1, 2, w.T1, "I2301", "I2302");
        w.Apply(w.Planner().ForSubject(w.Pc.Id, LessonType.Seminar, new DropTarget(1, 2, w.G1, joint.Id)));

        Assert.Equal(2, w.D.Lessons.Count);
        Assert.Equal(new[] { "I2302" }, joint.Groups);  // cursul comun rămâne pentru cealaltă grupă
    }

    [Fact]
    public void Subject_WhenOneSubgroupIsBusy_GoesToTheFreeSubgroup()
    {
        var w = new World();
        w.Add(w.Alg, LessonType.Laborator, 2, 3, w.T1, "I2301-1");
        var plan = w.Planner().ForSubject(w.Pc.Id, LessonType.Laborator, new DropTarget(2, 3, w.G1));
        Assert.Equal(DropState.Ok, plan.State);
        w.Apply(plan);

        Assert.Equal(2, w.D.Lessons.Count);
        Assert.Equal(new[] { "I2301-2" }, w.D.Lessons.Single(l => l.SubjectId == w.Pc.Id).Groups);
        Assert.Equal(0, ConflictService.Analyze(w.D, new Lookups(w.D)).Errors);
    }

    [Fact]
    public void Subject_InOddHalf_IsBiweekly()
    {
        var w = new World();
        w.Add(w.Alg, LessonType.Seminar, 0, 4, w.T1, "I2301").Week = WeekParity.Para;
        w.Apply(w.Planner().ForSubject(w.Pc.Id, LessonType.Seminar, new DropTarget(0, 4, w.G1, Half: WeekParity.Impara)));

        Assert.Equal(WeekParity.Impara, w.D.Lessons.Single(l => l.SubjectId == w.Pc.Id).Week);
        Assert.Equal(0, ConflictService.Analyze(w.D, new Lookups(w.D)).Errors);
    }

    [Fact]
    public void Subject_TeacherBusyElsewhere_LessonStaysWithoutTeacher()
    {
        var w = new World();
        w.Add(w.Alg, LessonType.Curs, 0, 1, w.T2, "I2303");   // profesorul seminarului e ocupat atunci
        var plan = w.Planner().ForSubject(w.Pc.Id, LessonType.Seminar, new DropTarget(0, 1, w.G1));
        w.Apply(plan);

        Assert.Null(w.D.Lessons.Single(l => l.SubjectId == w.Pc.Id).TeacherId);
        Assert.Contains("altă lecție", plan.Hint);
        Assert.Equal(0, ConflictService.Analyze(w.D, new Lookups(w.D)).Errors);
    }

    [Fact]
    public void Teacher_DroppedOnALesson_IsAssignedAlsoToIdenticalLessonsWithoutTeacher()
    {
        var w = new World();
        var a = w.Add(w.Alg, LessonType.Seminar, 0, 1, null, "I2301");
        var b = w.Add(w.Alg, LessonType.Seminar, 3, 2, null, "I2301");
        var other = w.Add(w.Alg, LessonType.Seminar, 4, 2, null, "I2302");
        var plan = w.Planner().ForTeacher(w.T2.Id, new DropTarget(0, 1, w.G1, a.Id));
        Assert.Equal(DropState.Ok, plan.State);
        w.Apply(plan);

        Assert.Equal(w.T2.Id, a.TeacherId);
        Assert.Equal(w.T2.Id, b.TeacherId);
        Assert.Null(other.TeacherId);                     // altă grupă — rămâne neatinsă
    }

    [Fact]
    public void Teacher_BusyAtThatTime_IsRedButStillPossible()
    {
        var w = new World();
        w.Add(w.Alg, LessonType.Curs, 0, 1, w.T1, "I2302");
        var x = w.Add(w.Pc, LessonType.Seminar, 0, 1, null, "I2301");
        var plan = w.Planner().ForTeacher(w.T1.Id, new DropTarget(0, 1, w.G1, x.Id));
        Assert.Equal(DropState.Bad, plan.State);
        Assert.True(plan.CanDrop);
    }

    [Fact]
    public void Teacher_OnCellWithSeveralLessons_NeedsTheExactLesson()
    {
        var w = new World();
        w.Add(w.Alg, LessonType.Laborator, 0, 1, null, "I2301-1");
        w.Add(w.Pc, LessonType.Laborator, 0, 1, null, "I2301-2");
        var plan = w.Planner().ForTeacher(w.T1.Id, new DropTarget(0, 1, w.G1));
        Assert.False(plan.CanDrop);
        Assert.NotEmpty(plan.Hint);
    }

    [Fact]
    public void Room_DroppedOnALesson_SetsRoomAndWarnsIfTooSmall()
    {
        var w = new World();
        var x = w.Add(w.Pc, LessonType.Curs, 0, 1, w.T1, "I2301", "I2302");
        var lab = w.D.Rooms.First(r => r.Name == "401");   // 18 locuri, laborator
        var plan = w.Planner().ForRoom(lab.Id, new DropTarget(0, 1, w.G1, x.Id));
        Assert.Equal(DropState.Warn, plan.State);
        w.Apply(plan);
        Assert.Equal(lab.Id, x.RoomId);
    }

    [Fact]
    public void Lesson_DroppedOnAnotherLessonOfTheSameGroup_SwapsPlaces()
    {
        var w = new World();
        var a = w.Add(w.Pc, LessonType.Seminar, 0, 1, w.T2, "I2301");
        var b = w.Add(w.Alg, LessonType.Curs, 0, 3, w.T1, "I2301");
        var plan = w.Planner().ForLesson(a, false, new DropTarget(0, 3, w.G1, b.Id));
        Assert.Equal(DropState.Ok, plan.State);
        w.Apply(plan);

        Assert.Equal((0, 3), (a.Day, a.Slot));
        Assert.Equal((0, 1), (b.Day, b.Slot));
        Assert.Equal(0, ConflictService.Analyze(w.D, new Lookups(w.D)).Errors);
    }

    [Fact]
    public void Lesson_LockedTarget_IsNotSwapped()
    {
        var w = new World();
        var a = w.Add(w.Pc, LessonType.Seminar, 0, 1, w.T2, "I2301");
        var b = w.Add(w.Alg, LessonType.Curs, 0, 3, w.T1, "I2301");
        b.Locked = true;
        var plan = w.Planner().ForLesson(a, false, new DropTarget(0, 3, w.G1, b.Id));
        Assert.Equal(DropState.Bad, plan.State);         // conflict — lecția blocată nu se mută
    }

    [Fact]
    public void Lesson_DroppedInAnotherGroupColumn_MovesToThatGroupAndRelinksActivity()
    {
        var w = new World();
        var a = w.Add(w.Pc, LessonType.Seminar, 0, 1, w.T2, "I2301");
        a.ActivityId = w.SeminarG1.Id;
        w.Apply(w.Planner().ForLesson(a, false, new DropTarget(1, 2, w.G2)));

        Assert.Equal(new[] { "I2302" }, a.Groups);
        Assert.Equal((1, 2), (a.Day, a.Slot));
        Assert.Equal(w.SeminarG2.Id, a.ActivityId);
    }

    [Fact]
    public void Lesson_SubgroupMovedToAnotherGroup_KeepsTheSubgroupNumber()
    {
        var w = new World();
        var a = w.Add(w.Pc, LessonType.Laborator, 0, 1, w.T2, "I2301-2");
        w.Apply(w.Planner().ForLesson(a, false, new DropTarget(0, 2, w.G2)));
        Assert.Equal(new[] { "I2302-2" }, a.Groups);
    }

    [Fact]
    public void Lesson_CopyWithCtrl_KeepsTheOriginal()
    {
        var w = new World();
        var a = w.Add(w.Pc, LessonType.Seminar, 0, 1, w.T2, "I2301");
        a.Locked = true;
        w.Apply(w.Planner().ForLesson(a, true, new DropTarget(2, 2, w.G1)));

        Assert.Equal(2, w.D.Lessons.Count);
        Assert.Equal((0, 1), (a.Day, a.Slot));
        var copy = w.D.Lessons.Single(l => l.Id != a.Id);
        Assert.Equal((2, 2), (copy.Day, copy.Slot));
        Assert.False(copy.Locked);
    }

    [Fact]
    public void JointLesson_DraggedToAnotherGroupInTheSameSlot_TheGroupJoins()
    {
        var w = new World();
        var c = w.Add(w.Pc, LessonType.Curs, 0, 1, w.T1, "I2301", "I2302");
        w.Apply(w.Planner().ForLesson(c, false, new DropTarget(0, 1, w.G3)));
        Assert.Equal(new[] { "I2301", "I2302", "I2303" }, c.Groups);

        // la altă oră, într-o coloană străină, lecția comună nu se poate muta
        var g4 = new StudentGroup { Code = "I2304", Students = 20 };
        w.D.Groups.Add(g4);
        Assert.False(w.Planner().ForLesson(c, false, new DropTarget(2, 2, g4)).CanDrop);
    }

    [Fact]
    public void Lesson_SamePlace_DoesNothing()
    {
        var w = new World();
        var a = w.Add(w.Pc, LessonType.Seminar, 0, 1, w.T2, "I2301");
        Assert.False(w.Planner().ForLesson(a, false, new DropTarget(0, 1, w.G1, a.Id)).CanDrop);
    }

    [Fact]
    public void Activity_WithOneHourLeft_IsPlacedInOddWeeks()
    {
        var w = new World();
        w.SeminarG1.HoursPerWeek = 1;
        var plan = w.Planner().ForActivity(w.SeminarG1, new DropTarget(0, 2, w.G1));
        w.Apply(plan);
        Assert.Equal(WeekParity.Impara, Assert.Single(w.D.Lessons).Week);
    }

    [Fact]
    public void Activity_InForeignGroupColumn_IsRejected()
    {
        var w = new World();
        Assert.False(w.Planner().ForActivity(w.SeminarG1, new DropTarget(0, 2, w.G2)).CanDrop);
    }

    [Fact]
    public void RemoveGroup_DeletesLessonsLeftWithoutGroups()
    {
        var w = new World();
        var joint = w.Add(w.Pc, LessonType.Curs, 0, 1, w.T1, "I2301", "I2302");
        var lab = w.Add(w.Pc, LessonType.Laborator, 0, 2, w.T2, "I2301-1");
        DropPlanner.RemoveGroup(w.D, new[] { joint.Id, lab.Id }, "I2301");
        Assert.Equal(new[] { "I2302" }, joint.Groups);
        Assert.DoesNotContain(lab, w.D.Lessons);
    }

    [Theory]
    [InlineData("I2301", "2023-2024", 1, "Licență")]
    [InlineData("IA2101", "2023-2024", 3, "Licență")]
    [InlineData("SMTI2301", "2023-2024", 1, "Master")]
    public void NewGroup_DerivesYearAndCycleFromTheCode(string code, string year, int expectedYear, string cycle)
    {
        var g = LoadImporter.NewGroup(code, year);
        Assert.Equal(code, g.Code);
        Assert.Equal(expectedYear, g.Year);
        Assert.Equal(cycle, g.Cycle);
    }
}
