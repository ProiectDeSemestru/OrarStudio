Planificator de orar universitar (C#, .NET 10, WPF) — auditorii, discipline, profesori, grupe și sarcina didactică.

### Noutăți în 1.2
- **Datele FMI 2023–2024 (semestrul I) sunt incluse și se importă automat la prima pornire**: sarcina didactică a Departamentului Informatică (`DI_sem_1/3/5 … .xlsx`) și a facultății (`Date orar f-tea Mat&Inf … .docx`) — 309 activități, 63 de discipline, 61 de profesori (22 cu doleanțe), 30 de grupe, plus 21 de auditorii. **Orarul rămâne gol.**
- **Repartizare automată dintr-un clic** („Repartizează automat” în panoul de control, în editor și în meniul „…”): toate cele 364 de lecții se pun fără conflicte, sub o secundă — profesor, grupă, auditoriul potrivit (curs / seminar / laborator, capacitate) și doleanțele profesorilor. Ctrl+Z anulează.
- **Repartizare pe bucăți**: clic dreapta pe antetul unei grupe sau al unui profesor → „Repartizează automat sarcina” doar pentru ea / el, sau „Golește orarul”. Butonul „Repartizează” de deasupra tabelului pune toată sarcina nealocată a vizualizării.
- Manual, ca înainte: activitatea din paleta „Sarcina” se trage în tabel (dublu-clic = plasare automată), cu celulele colorate în timp real.
- Datele FMI se pot reimporta oricând: meniul „…” → „Datele FMI 2023–2024 (orar gol)”.

### Din 1.1
- Editorul se deschide întotdeauna pe tabelul întreg („Toate grupele” / „Toți profesorii” / „Toate auditoriile”), nu pe prima grupă.
- Drag & drop fără întârzieri: tabelul creează doar celulele vizibile; plasarea și anularea unei lecții durează câteva zeci de milisecunde.

### Descărcare și pornire
1. Descărcați arhiva **`OrarStudio-…-win-x64.zip`** (mai jos, la *Assets*) și dezarhivați-o.
2. Porniți **`OrarStudio.exe`** — nu necesită instalarea .NET (Windows 10/11, 64 de biți).
3. La prima pornire datele FMI sunt deja importate și orarul este gol: apăsați **„Repartizează automat”** sau puneți lecțiile în **Editor orar**, prin drag & drop.

### Ce conține
- **Date**: auditorii (destinație curs / seminar / laborator, capacitate, dotări), discipline, profesori cu doleanțe, grupe cu subgrupe.
- **Import** din fișierele departamentelor (`.xlsx`, `.docx`, `.csv`), cu previzualizare editabilă și detectarea doleanțelor.
- **Editor de orar**: tabelul „Toate grupele / Toți profesorii / Toate auditoriile” sau orarul unei singure grupe, al unui profesor ori al unui auditoriu; paletă cu sarcina didactică, discipline, profesori și auditorii; drag & drop cu verificarea intervalelor în timp real, dublu-clic pentru editare, meniu contextual, Ctrl+Z / Ctrl+Y, săptămâni pare/impare, subgrupe, cursuri pe serii.
- **Repartizare / generare automată** fără conflicte (profesor, grupă, auditoriu, capacitate, doleanțe).
- **Export**: PDF (cu previzualizare), Excel, CSV, iCalendar, JSON, site static.
- **Web & API**: server REST integrat, site public al orarului, panou web (`/board`), documentație (`/docs`).
- **Panou informativ** pentru ecranele de pe hol (F11): ce are loc acum și ce urmează.
- Temă luminoasă / întunecată; 61 de teste unitare.

Arhiva este construită și testată automat de GitHub Actions din codul acestui tag. Detalii în [README](https://github.com/ProiectDeSemestru/OrarStudio#readme).
