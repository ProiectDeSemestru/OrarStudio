namespace OrarStudio.Tests;

/// <summary>Datele FMI incluse în aplicație: importul automat de la prima pornire și repartizarea automată pe ele.</summary>
public class FacultyDataTests
{
    [Fact]
    public void IncludesAllFourFacultyFiles()
    {
        var files = FacultyData.Files;
        Assert.Equal(4, files.Count);
        Assert.Equal(3, files.Count(f => f.StartsWith("DI_sem_") && f.EndsWith(".xlsx")));
        Assert.Contains(files, f => f.EndsWith(".docx"));
    }

    [Fact]
    public void ImportsEverythingWithAnEmptyTimetable()
    {
        var d = FacultyData.Create();
        Assert.Empty(d.Lessons);
        Assert.Equal(21, d.Rooms.Count);
        Assert.True(d.Activities.Count >= 300, $"activități: {d.Activities.Count}");
        Assert.True(d.Groups.Count >= 30, $"grupe: {d.Groups.Count}");
        Assert.True(d.Teachers.Count >= 60, $"profesori: {d.Teachers.Count}");
        Assert.True(d.Subjects.Count >= 60, $"discipline: {d.Subjects.Count}");
        // doleanțele din documentul facultății sunt aplicate profesorilor
        Assert.True(d.Teachers.Count(t => t.Unavailable.Count > 0) >= 10);
        // anul universitar din documente
        Assert.Equal("2023-2024", d.Settings.AcademicYear);
    }

    [Fact]
    public void AutoDistributionPlacesTheWholeLoadWithoutConflicts()
    {
        var d = FacultyData.Create();
        var result = AutoScheduler.Run(d, new AutoScheduleOptions());
        foreach (var l in result.Added) d.Lessons.Add(l);

        Assert.Empty(result.Unplaced);
        var lk = new Lookups(d);
        Assert.All(d.Activities, a => Assert.True(lk.PlacedHoursOf(a.Id) >= a.HoursPerWeek, a.Id.ToString()));
        Assert.Equal(0, ConflictService.Analyze(d, lk).Errors);
    }

    [Fact]
    public void EachCallIsAFreshCopy()
    {
        var a = FacultyData.Create();
        var b = FacultyData.Create();
        Assert.NotSame(a.Groups[0], b.Groups[0]);
        Assert.Equal(a.Activities.Count, b.Activities.Count);
    }
}
