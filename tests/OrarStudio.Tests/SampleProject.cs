using OrarStudio.Import;

namespace OrarStudio.Tests;

/// <summary>
/// Proiect de test: sarcina didactică reală a Departamentului Informatică (fișierele din Assets/DateFMI, copiate în TestData,
/// semestrele I, III, V) + auditoriile blocului IV + (opțional) orarul generat automat.
/// </summary>
internal static class SampleProject
{
    public static string DataDir => Path.Combine(AppContext.BaseDirectory, "TestData");

    public static Dataset Create(bool schedule = true)
    {
        var d = new Dataset();
        foreach (var r in Rooms()) d.Rooms.Add(r);

        var files = Directory.GetFiles(DataDir, "*.xlsx").OrderBy(f => f, StringComparer.Ordinal).ToList();
        var preview = LoadImporter.Parse(files, d.Settings);
        LoadImporter.Apply(preview, d, replaceLoad: false, applyWishes: false, updateSettings: true);

        if (schedule)
        {
            var result = AutoScheduler.Run(d, new AutoScheduleOptions());
            foreach (var l in result.Added) d.Lessons.Add(l);
        }
        return d;
    }

    /// <summary>Auditoriile blocului IV (aceleași ca în datele incluse în aplicație).</summary>
    public static IEnumerable<Room> Rooms() => FacultyData.Rooms();
}
