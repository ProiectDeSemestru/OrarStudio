# Orar Studio — planificator de orar universitar

Aplicație desktop în **C# (.NET 10, WPF, MVVM)** pentru elaborarea, verificarea, exportul și publicarea orarului
unei facultăți: **auditorii, discipline (obiecte), profesori, grupe și sarcina didactică**, editor manual flexibil
(drag & drop, dublu-clic, meniu contextual, Undo/Redo), export **PDF / Excel / CSV / iCalendar / JSON / site static**,
**server API REST** integrat pentru site-ul facultății și **panou informativ** pentru ecranele de pe hol.

![Editorul de orar](docs/screenshots/editor-orar.png)

---

## Cerințele proiectului și cum sunt acoperite

| Cerință | Realizare |
|---|---|
| **Auditorii, obiecte, profesori** | Pagini dedicate (listă + formular): auditorii cu categorie, capacitate, destinație (curs / seminar / laborator), dotări; discipline cu abreviere, culoare, evaluare; profesori cu titlu, departament și **doleanțe** (intervale indisponibile); grupe cu subgrupe. |
| **Informații despre auditorii (unde se fac laboratoare, seminare/cursuri)** | Fiecare sală are bife „Cursuri / Seminare / Laboratoare”, capacitate, nr. de calculatoare, proiector, tablă. Verificarea conflictelor avertizează la sală nepotrivită sau prea mică; generatorul alege sala potrivită automat. |
| **Fișiere-exemplu** | Importul citește direct fișierele departamentelor: `DI_sem_1/3/5_Date pentru orar_2023-2024.xlsx` și `Date orar f-tea Mat&Inf … .docx` (plus CSV). Previzualizare editabilă, avertismente (grupe noi/greșeli de tipar), detectarea doleanțelor din text („Miercuri 13:00–15:00…” → miercuri, perechea IV). Fișierele FMI 2023–2024 sunt **incluse în aplicație** (`src/OrarStudio/Assets/DateFMI`): la prima pornire se importă automat (309 activități, 63 de discipline, 61 de profesori cu doleanțe, 30 de grupe, 21 de auditorii), cu orarul gol; aceleași fișiere sunt datele de test pentru import și generator. |
| **Redactor manual dar flexibil (datele se transferă în tabelul orar)** | Editorul se deschide întotdeauna pe tabelul întreg — **Toate grupele** (zi × pereche × grupe) / **Toți profesorii** / **Toate auditoriile**, nu pe prima grupă — cu o **paletă** alături: discipline (**C** / **S** / **L**), profesori, auditorii și, dacă a fost importată, sarcina didactică — totul se **trage în tabel**. Tabelul creează doar celulele vizibile pe ecran, așa că se deschide și se derulează imediat, iar o lecție trasă apare instantaneu, oricâte grupe ar fi. Disciplina trasă în celula grupei creează lecția (profesorul se ia din sarcina didactică, sala se alege automat; același curs la mai multe grupe în același interval devine curs comun); profesorul sau auditoriul tras peste o lecție i se atribuie. Celulele se colorează în timp real: verde = liber, galben = înlocuiește o lecție / doleanță / fără sală potrivită, roșu = conflict; dacă celulele verzi sunt în afara ecranului (coloana grupei e mai la dreapta), tabelul se derulează singur până la ele la începutul tragerii. Lecțiile se mută, se schimbă între ele (lecție peste lecție), trec la altă grupă (în coloana ei), se copiază (Ctrl), se scot din orar (în paletă sau Del). Grupele, disciplinele, profesorii și auditoriile noi se adaugă direct din editor. Se poate lucra și pe o singură grupă / un profesor / un auditoriu sau pe **toți profesorii / toate auditoriile**. |
| **Orar flexibil, cu posibilitatea schimbării** | Săptămâni **pare / impare** („fracții”), **subgrupe** în paralel, cursuri pe **serii** (mai multe grupe), perechi și zile configurabile, blocarea lecțiilor, **Undo / Redo** (Ctrl+Z / Ctrl+Y, până la 80 de pași), salvare automată, generare automată (completare sau regenerare). |
| **Export (PDF etc.)** | PDF (grupă / profesor / auditoriu / toate / orarul general A3, cu previzualizare), Excel (orar general + foaie pe grupă + liste), CSV, iCalendar (.ics) pentru telefon, JSON, site static. |
| **Publicare pe website prin API** | Server **ASP.NET Core** integrat: API REST JSON (CORS deschis), site public al orarului (responsiv, încorporabil prin iframe), PDF/iCal la cerere, documentație la `/docs`; plus publicare „push” (POST JSON + token) către site-ul facultății. |
| **Date pentru afișare pe panou** | Fereastra **Panou informativ** (ecran complet, F11): ceas, perechea curentă cu progres, „ACUM / URMEAZĂ” pe auditorii, grupe sau profesori, paginare automată; varianta web la `/board`, endpoint `/api/now`. |
| **Dublu-clic, evenimente** | Dublu-clic pe lecție → editare; pe celulă liberă → lecție nouă; pe activitate → plasare automată; pe rând (grupă/profesor/sală) → orarul lui. Drag & drop, meniuri contextuale, tastatură, tooltip-uri, notificări cu „Anulează”, timere (ceas, salvare automată), evenimente de date (`DataStore.Changed`). |

---

## Capturi de ecran

| | |
|---|---|
| ![Panou de control](docs/screenshots/panou-de-control.png) | ![Drag & drop](docs/screenshots/editor-drag-drop.png) |
| Panoul de control | Drag & drop: seminarul unei discipline tras în tabel, celulele verificate în timp real |
| ![Orarul general](docs/screenshots/orar-general.png) | ![Dialog editare](docs/screenshots/dialog-editare.png) |
| Orarul general (seriile unite pe coloane) | Editarea unei lecții (dublu-clic) |
| ![Import](docs/screenshots/import-docx.png) | ![Export PDF](docs/screenshots/export-pdf.png) |
| Importul fișierelor departamentelor | Export cu previzualizare PDF |
| ![Panou informativ](docs/screenshots/panou-informativ.png) | ![Site web](docs/screenshots/site-web.png) |
| Panoul informativ (ecran pe hol) | Site-ul public al orarului (prin API) |
| ![Auditorii](docs/screenshots/auditorii.png) | ![Tema întunecată](docs/screenshots/tema-intunecata.png) |
| Auditoriile și destinația lor | Tema întunecată |
| ![Toate grupele](docs/screenshots/editor-toate-grupele.png) | ![Primii pași](docs/screenshots/primii-pasi.png) |
| Toate grupele: profesorul tras peste lecții (verde = liber, roșu = are deja oră atunci) | Prima pornire: proiect gol și primii pași |

---

## Pornire

### Varianta gata compilată
Descărcați **`OrarStudio-1.3.1-win-x64.zip`** din [Releases](https://github.com/ProiectDeSemestru/OrarStudio/releases/latest),
dezarhivați și porniți `OrarStudio.exe` — un singur fișier, **nu necesită instalarea .NET** (Windows 10/11, x64).
La prima pornire aplicația **importă automat datele FMI 2023–2024, semestrul I** (fișierele `DI_sem_1/3/5 … .xlsx` și `Date orar f-tea Mat&Inf … .docx`):
auditoriile, disciplinele, profesorii cu doleanțe, grupele și sarcina didactică — **orarul rămâne gol**. Panoul de control și editorul oferă
**„Repartizează automat”**: un clic pune toate cele 364 de lecții fără conflicte (sub o secundă), apoi orarul se ajustează prin drag & drop;
sau lecțiile se pun manual, din paleta editorului. Datele se pot reimporta oricând: **Setări → „Importă datele demo”** sau meniul „…” → „Datele FMI 2023–2024 (orar gol)”;
în **Setări → „Ștergerea datelor”** se golește doar orarul, se șterge sarcina didactică sau tot proiectul (cu confirmare; Ctrl+Z anulează);
`OrarStudio.exe --date-fmi <fișier.orar>` scrie același proiect într-un fișier.

### Din codul sursă
Necesar: **.NET SDK 10** (sau Visual Studio 2026 cu componenta *„.NET desktop development”*).

```powershell
dotnet build OrarStudio.slnx
dotnet run --project src\OrarStudio
dotnet test                                   # 61 de teste unitare
dotnet publish src\OrarStudio -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

Opțiuni de linie de comandă: `OrarStudio.exe <fișier.orar>` deschide un proiect;
`OrarStudio.exe <fișier.orar> --snapshot <dosar> [--import <fișier>]` (diagnostic) salvează capturi ale tuturor ecranelor,
pe o copie a proiectului, și testează API-ul, ștergerea datelor și importul demo; cu `--dragtest` în loc de capturi face drag & drop
cu mouse-ul real al sistemului (paletă → tabel, mutarea unei lecții, orarul unei grupe) și verifică lecțiile rezultate;
cu `--demo [--ffmpeg <ffmpeg.exe>]` înregistrează videoclipul de prezentare (1920×1080, MP4 prin ffmpeg; fără ffmpeg — cadre PNG),
direct din aplicație, fără să folosească mouse-ul sau ecranul utilizatorului.

---

## Utilizare rapidă

1. Datele FMI 2023–2024 sunt **importate automat** la prima pornire. Alte date: **Importă** sarcina didactică (`Ctrl+I`) — fișierele .xlsx/.docx ale departamentelor; verificați previzualizarea.
2. Completați **auditoriile** (destinație, capacitate) și **doleanțele** profesorilor.
3. **Repartizează automat** (un clic — în panoul de control sau în editor; `Ctrl+G` deschide generarea cu opțiuni) sau plasați manual în **Editor orar**: trageți din paletă (activitățile sarcinii,
   disciplinele C / S / L, profesorii) în tabelul tuturor grupelor. Fără sarcină didactică, orarul se face la fel, de la zero:
   grupele se adaugă deasupra tabelului, disciplinele și profesorii — scriindu-le numele în paletă (`Enter`).
4. Rezolvați eventualele conflicte (bara de stare → „lecții în conflict”, sau „Probleme” în panoul de control).
5. **Exportă** (PDF/Excel/…) sau porniți **Web & API** pentru site și **Panoul informativ** (F11) pentru ecrane.

### Interacțiuni în editor

| Acțiune | Efect |
|---|---|
| Trageți **C**, **S** sau **L** al unei discipline (fila „Discipline”) în celula unei grupe | Lecție nouă: profesorul din sarcina didactică (sau din lecțiile disciplinei), sala potrivită aleasă automat. Peste o lecție existentă — o înlocuiește; dacă o subgrupă are deja laborator — lecția este pentru subgrupa liberă; cursul aceleiași discipline în același interval → curs comun (serie). În jumătatea „impar” / „par” a celulei → o dată la două săptămâni |
| Trageți un profesor / un auditoriu (filele „Profesori” / „Auditorii”) peste o lecție | I se atribuie (profesorul — și lecțiilor identice încă fără profesor) |
| Trageți o activitate din fila „Sarcina” în tabel | Creează lecția (sala potrivită se alege automat; 1 oră/săpt. → săptămâna impară/pară) |
| Trageți o lecție | Mutare (dacă sala e ocupată, se propune alta) · peste altă lecție a grupei = **schimb de locuri** · în coloana altei grupe = trece la acea grupă · **Ctrl** = copiere · în paletă = scoatere din orar |
| Scrieți în căutarea paletei + `Enter` | Disciplină / profesor / auditoriu nou, dacă nu există încă |
| „Grupă nouă” deasupra tabelului (ex. `I2301, I2302`) + `Enter` | Coloane noi în tabel (anul și ciclul se deduc din cod) |
| Dublu-clic pe lecție / pe celulă liberă | Editare / lecție nouă |
| Dublu-clic pe o activitate / pe un profesor sau auditoriu din paletă | Plasare automată / orarul lui |
| Clic dreapta pe lecție | Tipul lecției, profesor, auditoriu, periodicitate, toată grupa sau o subgrupă, scoaterea grupei dintr-un curs comun, blocare, deschiderea orarului grupei/profesorului/sălii, ștergere |
| Clic dreapta pe celulă (perspectiva Profesor) | Marchează intervalul ca indisponibil (doleanță) |
| „Toate grupele” / „Toți profesorii” / „Toate auditoriile” (implicit — la fiecare deschidere a editorului și la schimbarea perspectivei) | Tot orarul într-o matrice: filtru pe an și pe zi, mărimea celulelor (butoanele lupă, `Ctrl` + rotița, `Ctrl` +/−), `Shift` + rotița = derulare orizontală; la auditorii, mutarea în altă coloană schimbă sala. PDF-ul exportă toate orarele |
| Clic / dublu-clic pe antetul unei coloane (în „Toate …”) | Paleta arată doar sarcina acelei grupe / acelui profesor / orarul doar al acelei coloane |
| Clic dreapta pe antetul unei coloane | **Repartizează automat** doar sarcina acelei grupe / acelui profesor · deschide doar coloana · golește orarul ei |
| „Repartizează” (deasupra tabelului) · mesajul „Orarul este gol” | Toată sarcina încă nealocată a vizualizării se pune automat, fără conflicte (Ctrl+Z anulează) |
| `Del` · `Enter` · `Esc` · `Ctrl+L` · `Alt+←↑→↓` · `PgUp/PgDn` | Ștergere · editare · deselectare · blocare · mutare cu tastatura · entitatea precedentă/următoare |

Comenzi globale: `Ctrl+Z` / `Ctrl+Y` (anulare/refacere), `Ctrl+S` (salvare), `Ctrl+Shift+S` (salvare ca), `Ctrl+O` (deschidere),
`Ctrl+I` (import), `Ctrl+G` (generare), `Ctrl+E` (export), `Ctrl+1…4` (navigare), `F11` (panou informativ).

---

## API REST (Web & API → „Pornește serverul”, implicit `http://localhost:5080`)

| Endpoint | Descriere |
|---|---|
| `GET /` · `/board` · `/docs` | Site-ul public al orarului · panoul informativ web · documentația API |
| `GET /api/info` | Instituția, semestrul, perechile, săptămâna curentă (pară/impară) |
| `GET /api/bundle` | Toate datele (pentru site-uri) |
| `GET /api/groups` · `/api/teachers` · `/api/rooms` · `/api/subjects` | Liste |
| `GET /api/lessons?group=&teacher=&room=&day=&type=&week=` | Lecțiile filtrate |
| `GET /api/schedule/group/{cod}` · `/teacher/{nume}` · `/room/{nume}` | Orarul săptămânal |
| `GET /api/now?mode=rooms\|groups\|teachers&at=` | „Acum / urmează” pentru panou (`at` = moment simulat) |
| `GET /api/pdf/group/{cod}` · `/api/pdf/overview` · `/api/ics/group/{cod}` | PDF / iCalendar generate la cerere |

Încorporare pe un site existent: `<iframe src="http://SERVER:5080/?group=I2301&embed=1" width="100%" height="720"></iframe>`.

---

## Arhitectură

```
src/OrarStudio
├── Models/        entități (Room, Subject, Teacher, StudentGroup, TeachingActivity, Lesson…), Audience (grupe/subgrupe), calendarul semestrului
├── Services/      DataStore (sursa unică de date, Undo/Redo, salvare automată), ConflictService, AutoScheduler, TimetableBuilder
├── Import/        LoadImporter — parsarea fișierelor .xlsx (ClosedXML), .docx (OpenXML), .csv
├── Export/        PDF (QuestPDF), Excel (ClosedXML), CSV, iCalendar
├── Api/           ApiServer (ASP.NET Core Minimal API), BoardLogic, DTO-uri, publicare webhook, site static
├── ViewModels/    MVVM (CommunityToolkit.Mvvm): câte un ViewModel pe pagină + dialoguri
├── Views/         XAML: fereastra principală, pagini, dialoguri, panoul informativ
├── Themes/        sistemul de design (temă luminoasă/întunecată, stiluri pentru toate controalele)
└── Web/           site-ul public, panoul web și documentația API (resurse încorporate)
tests/OrarStudio.Tests   teste xUnit: parsare, conflicte, săptămâni pare/impare, generare, export
                         (TestData: fișierele din src/OrarStudio/Assets/DateFMI — datele reale ale facultății)
```

- **Date:** proiectul se salvează ca JSON (`*.orar`), automat, în `%LOCALAPPDATA%\OrarStudio\orar-curent.orar` (sau în fișierul ales cu „Salvează ca”).
- **Conflicte:** profesor / grupă / auditoriu ocupat (ținând cont de săptămâni pare-impare și de subgrupe), sală nepotrivită sau prea mică, doleanțe.
- **Generator automat:** euristic — cursuri pe serii, apoi laboratoare, apoi seminare; alege intervalul cu „cost” minim (fără ferestre, zile echilibrate, perechi nu prea târzii). Pe datele FMI incluse plasează toate cele 364 de lecții (309 activități, 650 ore/săpt.) fără conflicte, sub o secundă.

## Tehnologii
C# 14 · .NET 10 · WPF · CommunityToolkit.Mvvm · ASP.NET Core (Kestrel) · QuestPDF (licență Community) · ClosedXML / DocumentFormat.OpenXml · xUnit.
