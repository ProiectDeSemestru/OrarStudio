Planificator de orar universitar (C#, .NET 10, WPF) — auditorii, discipline, profesori, grupe și sarcina didactică.

### Noutăți în 1.1
- **Editorul se deschide întotdeauna pe tabelul întreg**: „Toate grupele” / „Toți profesorii” / „Toate auditoriile” (la deschidere și la schimbarea perspectivei), nu pe prima grupă sau pe primul profesor.
- **Orarul se face direct în tabel, prin drag & drop**: din paletă se trag disciplinele (C / S / L) în celula grupei, apoi profesorul și auditoriul peste lecție; celulele se colorează în timp real (liber / atenție / conflict).
- **Fără întârzieri la drag & drop**: tabelul creează doar celulele vizibile pe ecran, iar după o mutare se actualizează doar celulele schimbate. Plasarea și anularea unei lecții durează câteva zeci de milisecunde, iar tabelul tuturor grupelor sau al tuturor profesorilor se deschide în mai puțin de o secundă.
- Fila „Sarcina” din paletă apare doar când a fost importată sarcina didactică; fără ea, orarul se face din discipline, profesori și auditorii.
- Un proiect cu grupe, profesori, discipline și auditorii, dar fără orar, arată în panoul de control cum se face orarul în editor.

### Descărcare și pornire
1. Descărcați arhiva **`OrarStudio-…-win-x64.zip`** (mai jos, la *Assets*) și dezarhivați-o.
2. Porniți **`OrarStudio.exe`** — nu necesită instalarea .NET (Windows 10/11, 64 de biți).
3. La prima pornire se deschide un proiect gol, iar panoul de control arată primii pași: importați sarcina didactică (Ctrl+I), adăugați auditoriile și generați orarul (Ctrl+G) — sau construiți orarul manual, în editor.

### Ce conține
- **Date**: auditorii (destinație curs / seminar / laborator, capacitate, dotări), discipline, profesori cu doleanțe, grupe cu subgrupe.
- **Import** din fișierele departamentelor (`.xlsx`, `.docx`, `.csv`), cu previzualizare editabilă și detectarea doleanțelor.
- **Editor de orar**: tabelul „Toate grupele / Toți profesorii / Toate auditoriile” sau orarul unei singure grupe, al unui profesor ori al unui auditoriu; paletă cu discipline, profesori, auditorii și sarcina didactică; drag & drop cu verificarea intervalelor în timp real, dublu-clic pentru editare, meniu contextual, Ctrl+Z / Ctrl+Y, săptămâni pare/impare, subgrupe, cursuri pe serii.
- **Generare automată** fără conflicte (profesor, grupă, auditoriu, capacitate, doleanțe).
- **Export**: PDF (cu previzualizare), Excel, CSV, iCalendar, JSON, site static.
- **Web & API**: server REST integrat, site public al orarului, panou web (`/board`), documentație (`/docs`).
- **Panou informativ** pentru ecranele de pe hol (F11): ce are loc acum și ce urmează.
- Temă luminoasă / întunecată; 57 de teste unitare.

Arhiva este construită și testată automat de GitHub Actions din codul acestui tag. Detalii în [README](https://github.com/ProiectDeSemestru/OrarStudio#readme).
