using OrarStudio.Import;

namespace OrarStudio.Services;

/// <summary>
/// Datele reale ale Facultății de Matematică și Informatică, 2023–2024, semestrul I, incluse în aplicație:
/// sarcina didactică a Departamentului Informatică (<c>DI_sem_1/3/5_Date pentru orar_2023-2024.xlsx</c>)
/// și a facultății (<c>Date orar f-tea Mat&amp;Inf … .docx</c>, cu doleanțele profesorilor), plus auditoriile blocului IV.
/// Se importă exact ca la „Importă sarcina”; orarul (lecțiile) rămâne gol — se face în editor sau cu repartizarea automată.
/// </summary>
public static class FacultyData
{
    private const string Prefix = "DateFMI/";

    public const string Title = "FMI 2023–2024, semestrul I";

    /// <summary>Numele fișierelor incluse (în ordinea importului: întâi tabelele departamentului, apoi documentul facultății).</summary>
    public static IReadOnlyList<string> Files =>
        typeof(FacultyData).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
            .Select(n => n[Prefix.Length..])
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

    /// <summary>Proiectul cu toate datele importate (auditorii, discipline, profesori cu doleanțe, grupe, sarcina didactică), fără lecții.</summary>
    public static Dataset Create()
    {
        var d = new Dataset();
        foreach (var r in Rooms()) d.Rooms.Add(r);

        var asm = typeof(FacultyData).Assembly;
        var files = new List<(string, byte[])>();
        foreach (var name in Files)
        {
            using var s = asm.GetManifestResourceStream(Prefix + name)!;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            files.Add((name, ms.ToArray()));
        }
        var preview = LoadImporter.Parse(files, d.Settings);
        LoadImporter.Apply(preview, d, replaceLoad: false, applyWishes: true, updateSettings: true);
        return d;
    }

    /// <summary>Auditoriile blocului IV: amfiteatre, săli de seminar, laboratoare de informatică.</summary>
    public static IEnumerable<Room> Rooms()
    {
        Room R(string name, int floor, int cap, RoomKind kind, bool projector, int pcs, string notes = "")
        {
            var (c, s, l) = Room.DefaultUsage(kind);
            return new Room
            {
                Name = name, Building = "Blocul IV", Floor = floor, Capacity = cap, Kind = kind,
                AllowsCurs = c, AllowsSeminar = s, AllowsLaborator = l,
                HasProjector = projector, HasWhiteboard = true, Computers = pcs, Notes = notes,
            };
        }

        yield return R("101", 1, 120, RoomKind.Amfiteatru, true, 0, "Amfiteatru mare, sistem de sonorizare");
        yield return R("102", 1, 100, RoomKind.Amfiteatru, true, 0);
        yield return R("201", 2, 90, RoomKind.Amfiteatru, true, 0);
        yield return R("301", 3, 64, RoomKind.Amfiteatru, true, 0);
        yield return R("203", 2, 36, RoomKind.SalaSeminar, true, 0);
        yield return R("204", 2, 36, RoomKind.SalaSeminar, false, 0);
        yield return R("205", 2, 32, RoomKind.SalaSeminar, true, 0);
        yield return R("206", 2, 30, RoomKind.SalaSeminar, false, 0, "Tablă interactivă");
        yield return R("302", 3, 32, RoomKind.SalaSeminar, true, 0);
        yield return R("303", 3, 30, RoomKind.SalaSeminar, false, 0);
        yield return R("305", 3, 40, RoomKind.Universala, true, 0, "Sală polivalentă");
        yield return R("401", 4, 18, RoomKind.LaboratorInformatica, true, 16);
        yield return R("402", 4, 18, RoomKind.LaboratorInformatica, true, 16);
        yield return R("403", 4, 20, RoomKind.LaboratorInformatica, true, 18);
        yield return R("404", 4, 20, RoomKind.LaboratorInformatica, true, 18);
        yield return R("405", 4, 24, RoomKind.LaboratorInformatica, true, 22);
        yield return R("406", 4, 18, RoomKind.LaboratorInformatica, false, 16);
        yield return R("407", 4, 20, RoomKind.LaboratorInformatica, true, 18);
        yield return R("408", 4, 24, RoomKind.LaboratorInformatica, true, 22);
        yield return R("410", 4, 24, RoomKind.LaboratorSpecializat, true, 22, "Laborator dezvoltare jocuri (stații grafice)");
        yield return R("411", 4, 20, RoomKind.LaboratorSpecializat, true, 18, "Laborator rețele de calculatoare");
    }
}
