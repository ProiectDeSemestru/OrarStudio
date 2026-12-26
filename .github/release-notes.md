Planificator de orar universitar (C#, .NET 10, WPF) — auditorii, discipline, profesori, grupe și sarcina didactică.

### Noutăți în 1.3.1
- **Tabelul nu mai „sare” după mutarea unei lecții**: când o lecție pe serie (un curs comun pentru mai multe grupe) este pusă sau mutată prin drag & drop în tabelul „Toate grupele”, tabelul rămâne pe loc dacă lecția se vede; se derulează doar dacă niciuna dintre celulele ei nu este pe ecran, și atunci la cea mai apropiată. Înainte sărea la prima grupă a seriei.

### Din 1.3
- **Drag & drop în tabelul „Toate grupele”, mai ușor**: mesajul „Orarul este gol” nu mai acoperă tabelul — este o bară îngustă deasupra lui, așa că activitățile se pot trage în orice celulă. La începutul tragerii, dacă celulele verzi nu se văd (coloana grupei este mai la dreapta), tabelul se derulează singur până la ele.
- **Setări → „Datele demo”**: butonul „Importă datele demo” încarcă din nou datele FMI 2023–2024 incluse (auditorii, discipline, profesori cu doleanțe, grupe, sarcina didactică; orarul gol). La prima pornire se încarcă automat, ca până acum.
- **Setări → „Ștergerea datelor”**: „Golește orarul” (doar lecțiile), „Șterge sarcina didactică” (activitățile și orarul) sau „Șterge toate datele” (rămân doar setările) — fiecare cu confirmare și cu anulare (Ctrl+Z sau „Anulează” din notificare).
- Verificat cu mouse-ul real al sistemului: activitate din paletă → celula grupei (și când coloana este în afara ecranului), mutarea unei lecții, seminarul unei discipline, orarul unei singure grupe.

### Din 1.2
- **Datele FMI 2023–2024 (semestrul I) sunt incluse și se importă automat la prima pornire**: sarcina didactică a Departamentului Informatică (`DI_sem_1/3/5 … .xlsx`) și a facultății (`Date orar f-tea Mat&Inf … .docx`) — 309 activități, 63 de discipline, 61 de profesori (22 cu doleanțe), 30 de grupe, plus 21 de auditorii. **Orarul rămâne gol.**
- **Repartizare automată dintr-un clic** („Repartizează automat” în panoul de control, în editor și în meniul „…”): toate cele 364 de lecții se pun fără conflicte, sub o secundă — profesor, grupă, auditoriul potrivit (curs / seminar / laborator, capacitate) și doleanțele profesorilor. Ctrl+Z anulează.
- **Repartizare pe bucăți**: clic dreapta pe antetul unei grupe sau al unui profesor → „Repartizează automat sarcina” doar pentru ea / el, sau „Golește orarul”. Butonul „Repartizează” de deasupra tabelului pune toată sarcina nealocată a vizualizării.

### Din 1.1
- Editorul se deschide întotdeauna pe tabelul întreg („Toate grupele” / „Toți profesorii” / „Toate auditoriile”), nu pe prima grupă.
- Drag & drop fără întârzieri: tabelul creează doar celulele vizibile; plasarea și anularea unei lecții durează câteva zeci de milisecunde.

### Descărcare și pornire
1. Descărcați arhiva **`OrarStudio-…-win-x64.zip`** (mai jos, la *Assets*) și dezarhivați-o.
2. Porniți **`OrarStudio.exe`** — nu necesită instalarea .NET (Windows 10/11, 64 de biți).
3. La prima pornire datele FMI sunt deja importate și orarul este gol: apăsați **„Repartizează automat”** sau puneți lecțiile în **Editor orar**, prin drag & drop. Datele se reimportă sau se șterg din **Setări**.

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
