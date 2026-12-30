# CLAUDE.md

Hinweise für die Arbeit an diesem Repository. Ausführlich: [README.md](README.md) (Architektur, Bedienung,
Entscheidungen 1–193), Lizenzen: [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md) und Originaltexte in
[licenses/](licenses/README.md), eigener Code MIT ([LICENSE](LICENSE)),
Änderungen je Version: [CHANGELOG.md](CHANGELOG.md).

## Projekt

PDF-Viewer und Seiten-Editor für Windows 11 (Entscheidung 170: Windows 10 wird nicht gesperrt, aber weder getestet noch
unterstützt; Rückfälle für Windows 10 im Code bleiben, ohne Prüfung): WPF, .NET 10 LTS (`net10.0` / `net10.0-windows10.0.19041.0`, Entscheidung
104), C# 12. PDFium über PDFiumCore für Rendern, Text, Seitenimport und Speichern. Windows-OCR (`Windows.Media.Ocr`) liest
gescannte Seiten mit OCR-Textebene neu (`App/Ocr`; Core: `OcrTextMerger`, `OcrGapFinder`, `ParagraphDetector`).
Formulare (AcroForm) werden ausgefüllt, Text-Boxen als FreeText geschrieben (README „Formulare und Textfelder“).
Gedruckt wird der aktuelle Bearbeitungsstand mit Vorschau (README „Drucken“, Entscheidungen 51–56). Mehrere Dokumente
liegen in Tabs, auch in mehreren Fenstern eines Prozesses (README „Mehrere Dokumente“, Entscheidungen 58–65).
Waagerecht scrollt die Hauptansicht mit Touchpad, Kipprad, Umschalt+Rad und Pfeiltasten (Entscheidung 66); gesucht wird
in einem Such-Popup mit Suche beim Tippen (README „Suche“, Entscheidung 67) auf einem Suchindex, der nach dem Öffnen im
Hintergrund entsteht (Entscheidungen 68–75). Links sind anklickbar: nur http/https, nach Rückfrage, interne
Sprünge mit Alt+← zurück (README „Links“, Entscheidungen 76–83). Tabs lassen sich wie in Chrome umsortieren, in ein
eigenes Fenster herausziehen und in andere Fenster ziehen (README „Tabs und Fenster“, Entscheidungen 84–87); ganze
Fenster, an der Titelleiste über die Tab-Leiste eines anderen Fensters gezogen, geben dort alle Tabs ab (Entscheidungen
88–89). Phase L (Entscheidungen 91–97): Suchtreffer werden wie ein Textmarker mit dem Seitenbild multipliziert, ohne
Rahmen (L1–L3); Zoom- und Seitenfeld markieren beim ersten Klick, das Zoomfeld nur die Zahl (L6, Entscheidung 97); passwortgeschützte PDFs öffnen, Schutz entfernen
und mit eigener AES-256-Umsetzung neu setzen (L4, README „Passwortschutz“); Inhaltsverzeichnis in der Seitenleiste
(L5). Phase M (Entscheidung 99): M1–M6 waren mit Phase L schon erledigt; M7 gibt der Oberfläche ein ruhiges
Fluent-Aussehen aus zentralen Design-Tokens (README „Gestaltung“). Phase O (README „Oberfläche“): Dateien und Bilder
lassen sich wieder auf die ganze Seitenleiste ziehen, entschieden vom `DropRouter` (O1, Entscheidung 100); die
Werkzeugleiste zeigt nur Symbole, hat Rückgängig/Wiederherstellen und einen Überlauf „…“, die Seitenleiste reicht von
der Werkzeugleisten-Zeile bis unten (O2, Entscheidung 101). Mehrspaltiger Text (auch Tabellen mit Fließtext in
schmalen Spalten, z. B. Scans) wird Spalte für Spalte gelesen, markiert und kopiert (`ColumnDetector`, Entscheidung 102). Phase P
(Entscheidungen 107–111): Übergroße oder präparierte Dateien beenden nie den Prozess; Bilder und PDFs werden vor dem
Entpacken gegen `ResourceLimits` geprüft und abgelehnt oder nach Rückfrage geöffnet, eine PDF liegt einmal im Speicher
(README „Große und präparierte Dateien“). Phase Q (Entscheidungen 112–117): Geschützter Inhalt gelangt nie ohne
Besitzer-Rechte und bewusste Entscheidung ungeschützt auf die Platte; Speichern, Extrahieren und Ziehen bleiben standardmäßig
geschützt (`ProtectionPolicy`), für geschützte Quellen liegt kein Klartext in `%TEMP%`, das Aufräumen folgt keinen Junctions
(README „Passwortschutz“). Phase R (Entscheidungen 118–124): Das Log (`AppLog`) schreibt im Release nur Warnungen
und Fehler ohne Suchbegriffe, Seitentext, Verzeichnisse und Namen geschützter Dokumente, rotiert bei 1 MiB (drei Dateien)
und blockiert nie; `settings.json` merkt sich offene Dateien nur mit „zuletzt geöffnete Dateien wieder öffnen“, nie
geschützte; Diagnose- und Testcode (`Diagnostics/`, `--uitest`, `--selftest`, `--searchbench`, `--loadprobe`) gibt es nur
im Debug-Build. Phase S (Entscheidungen 125–128): kein Fremdmaterial und keine PDFs im Repository; der Scan mit
OCR-Textebene und Wasserzeichen (`watermark-scan.pdf`) und das Anmeldeformular (`form-registration.pdf`) entstehen in
`New-SamplePdfs.ps1`; Commits nur mit der noreply-Identität. Phase T (Entscheidungen 129–134): Passwortlänge in
UTF-8-Bytes, über 127 Bytes beim Schützen abgelehnt, beim Öffnen nach dem Standard gekürzt (mit Hinweis); die
Verschlüsselung ist gegen Referenzwerte (NIST, pdf.js) und optional qpdf geprüft (`samples/Verify-Encryption.ps1`);
Schlüssel- und Hash-Puffer werden überschrieben; Fehler nicht abgewarteter Tasks stehen im Log (`BackgroundTasks`).
Phase U (Entscheidungen 136–141, README „Wartung“): CI auf GitHub Actions, Dependabot, NuGet-Audit als Fehler in Release,
`global.json` (SDK 10.0.x), Tests ohne ihre Voraussetzung werden mit Grund übersprungen. Releases nur über den Workflow
„Release“ aus `CHANGELOG.md`, mit Auswahl Patch, Minor oder Major (Entscheidungen 142, 155).
Phase V (Entscheidungen 143–152): Installer und Updates mit Velopack, Teil 1
(Einbindung, Paketierung): eigene `Program.Main` startet Velopack vor allem anderen, nur installiert oder für einen Hook
(`InstallLayout`); Setup ohne Admin nach `%LOCALAPPDATA%\PDF-Viewer`, `vpk pack` im Workflow „Release“, nicht signiert.
Teil 2 (Entscheidungen 148, 149): Die Install-Hooks melden die App für `.pdf` an und ab (`FileAssociationPlan`), den Standard
wählt der Benutzer. Teil 3 (Entscheidungen 150–152): Updates aus den GitHub Releases, gesucht im Hintergrund, installiert
beim Beenden oder auf Klick und nie, solange Arbeit in Gefahr ist (`UpdatePolicy`); je Start fragt ein Fenster, nach
„Später erinnern“ wird beim Beenden nichts installiert (Entscheidung 157); das Repository muss dafür öffentlich sein.
Paragrafenzeichen in Scans (Entscheidungen 158, 159): Windows-OCR kennt „§“ nicht; `SectionSignRules` (Core) stellt es aus Verweis und Form der
Tinte wieder her. Erscheinungsbild (Entscheidungen 160–162): Hell, Dunkel, Wie Windows, umschaltbar im Betrieb; hoher Kontrast hat
Vorrang, PDF-Seiten bleiben hell. Phase W, Teil 1 (Entscheidungen 164–169, README „Abschottung“): Dateien des Benutzers liest PDFium in einem
eigenen Prozess je Dokument mit minimalen Rechten (`PdfViewer.Worker.exe`: LPAC, Job Object, eigener Desktop); das Programm prüft jede Antwort und
überlebt jeden Absturz („Neu laden“). Phase X, Teil 2a (Entscheidungen 171–173): Speichern, Extrahieren, Ziehen, und Passwortschutz
laufen in einem eigenen Worker je Vorgang; das Ergebnis wird geprüft, bevor es das Ziel ersetzt. Phase Y, Teil 2b
(Entscheidungen 174–177): Auch gedruckt wird aus einem eigenen Worker je Auftrag; er zeichnet jede Seite in eine EMF, `PageRecording` (Core) prüft sie Satz
für Satz, `RecordingPlayer` ruft die GDI-Funktionen selbst auf. PDFium öffnet im Programm nichts Fremdes mehr. Phase Z (Entscheidungen 178–180):
Textfelder mit glatter Schrift bei jedem Zoom, Miniaturen so breit wie die Seitenleiste erlaubt, neutraler Button in der Startansicht. Phase AA
(Entscheidungen 181–188, README „Kommentare“): Kommentare mit Antworten und Status an markiertem Text oder einem aufgezogenen Bereich, mit Fett, Kursiv, Unterstrichen, Symbol am rechten
Seitenrand, gelesen und geändert in einer Leiste rechts neben der Seite, die auch alle Kommentare auflistet; Kommentare anderer Programme werden angezeigt, und Speichern ändert an fremden Annotationen nur, was der Benutzer geändert hat.
Phase AB (Entscheidungen 189–192, README „PDF/A“): „Als PDF/A speichern“ schreibt PDF/A-2b aus dem Schreib-Worker; `ArchiveConverter` (Core) wandelt um, `ArchivePolicy` entscheidet, was der Benutzer vorher
erfährt, `ArchiveChecker` prüft jede Datei in einem zweiten Worker, bevor sie am Ziel liegt; notfalls Seiten als Bilder, nur mit Zustimmung.

| Projekt | Inhalt | Darf referenzieren |
|---|---|---|
| `src/PdfViewer.Core` | Reine Logik: Layout (`PageTransform`), Caches, Scheduler, Text (Klassifikation, Spalten (`ColumnDetector`), Zeilen, Auswahl, Suche), Seitenliste (`PageRef`, `PageListModel`, `PageMove`), Annotationen (`AnnotationStore`, `InkGeometry`, `StrokeRecorder`, `ToolModeState`, `TextBoxAnnotation`, `TextBoxGeometry`, Änderungen beim Speichern `AnnotationEdit`), Kommentare (`CommentText`, `CommentContent` = Text mit Formaten, `CommentRichText` = `/RC`, `CommentByline` = Name und Zeit, `CommentThread` = Antworten und Status, `CommentPolicy`, `CommentGeometry`, `CommentNavigation`, `CommentList` = alle Kommentare, `ForeignComment`), Formulare (`FormModel`, `FormFieldValueStore`, `FormValueLogic`, `FormNavigator`, `FormFocus`, `FormSavePlanner`), Text-Box-Layout (`TextBoxLayout`, `StyledText`, `StandardFontMetrics`, `TextBoxPaths`), Paragrafenzeichen in Scans (`SectionSignRules`, `SectionSignCorrector`, `UnreadSignFinder`), Erscheinungsbild (`Theming`: `AppearanceMode`, `ThemeResolver`), `HighlightCompositor`, `RenderRevision`, Mausrad und waagerechtes Scrollen (`ScrollSpeedCalculator`, `HorizontalScroll`, `WheelMessage`), Suche (`SearchController`, `SearchService`, `ISearchTextSource`, `SearchablePageText`, `SearchNormalizer`, `SearchResults`, `SearchStatus`, `SearchIndex`, `IndexSearchSource`, `SearchIndexBuilder`, `SearchIndexStore`, `RenderPriorityGate`), Rohtext (`RawPageText`, `KeySort`), Drucken (`PrintRangeParser`, `PrintSelection`, `PrintCopies`, `PrintLayoutCalculator`, `NUpLayout`, `PrintPlanner`, `PrintJobName`, `PrintDuplex`), Links (`PageLink`, `PageLinks`, `IPageLinkProvider`, `PageLinkCache`, `LinkPolicy`/`LinkCheck`, `LinkConfirmation`, `LinkClickTracker`, `LinkNavigation`/`NavigationHistory`, `LinkText`), Sitzungen und Tabs (`DocumentSessionBase`, `SessionTasks`, `ViewState`…, `SessionPath`, `TabManager`, `DocumentTab`, `IDialogService`), Tabs ziehen (`TabDragController`, `TabBarGeometry`, `TabDropWindow`, `TabWindowPlacement`), Fenster andocken (`TabBarHitTest` = gemeinsame Zielsuche, `WindowCovers`, `WindowMoveTracker`, `WindowDockPolicy`, `TabBlock`/`TabTransferResult`, `ViewAnchoring`), Einstellungen (`AppSettings`, `SettingsStore`, `SettingsPageSelection`), `IPdfAssembler`, Datei-I/O-Helfer (`AtomicFileWriter`, `AppTempFolder` mit `Classify`/`MayClean`), Suchmarkierung (`SearchHighlight`), Werkzeugleistenfelder (`ToolbarInput`), Verschlüsselung (`Security`: `PdfParser`/`PdfWriter`, `PdfFileTable`, `AnnotationLink` = Verweise zwischen Annotationen in der fertigen Datei, `PdfObjects` = alle Objekte einer von PDFium geschriebenen Datei, `PdfEncryptor`, `Aes256Encryption`, `PasswordRules`/`PasswordTooLongException`, geschützte Ausgaben `ProtectionPolicy`/`ProtectionState`), Inhaltsverzeichnis (`DocumentOutline`, `OutlineBuilder`), WCAG-Kontrast (`ColorContrast`), Dateien hineinziehen (`DropRouter`), Werkzeugleiste (`ToolbarConfiguration`, `ToolbarOverflow`), Rückgängig-Schaltflächen (`UndoRedoState`), Produktversion (`ProductVersion`), mitgelieferte Lizenztexte (`ThirdPartyLicenses`), Lizenzbedingungen zum Zustimmen (`LicenseAgreement`), Grenzwerte für Dateien (`Limits`: `ResourceLimits`, `ResourceVerdict`, `ResourceConsent`), Log (`Diagnostics`: `AppLog`, `LogFile`, `LogPolicy`, `LogSanitizer`, `LogRotation`, `LogCategory`/`LogLevel`, `ProtectedDocuments`, Hintergrund-Tasks `BackgroundTasks`), Kommandozeile (`StartArguments`), Installation (`Setup`: `InstallLayout` = wann Velopack gerufen wird, `PackageId`, stabiler Pfad; `FileAssociation`/`FileAssociationPlan` mit `RegistryOperation` = Einträge für `.pdf`), Updates (`Updates`: `UpdatePolicy`/`UpdateSituation`, `UpdateSchedule`, `UpdateStatus`), Abschottung (`Sandbox`: Protokoll `WireWriter`/`WireReader`/`WireFrame`, `WorkerRequest`, `WorkerResponse` = Prüfung jeder Antwort, `WireLimits`, `AssemblyMessages`/`OutputGuard` = Schreiben, `PrintMessages`/`RecordingBuffer` = Drucken, `PageRecording` mit `IRecordingTarget` und `DashingTarget` = geprüfte Seite für den Drucker, `PendingWork` = Reihenfolge im Worker, `WorkerWatchdog`, `WorkerRestartPolicy`, `WorkerFailureText`, `WorkerMemory`, `DocumentUnavailableException`; PDF/A (`Archive`: `ArchiveConverter` = Umwandlung, `ArchiveChecker` = Prüfung, `ArchivePolicy` mit `ArchiveIssue`/`ArchiveFinding`, `ContentScanner`, `PdfGraph`, `ArchiveFont` mit `SfntFont`/`CffFont`/`Type1Font`, `ArchiveColors`, `IccProfile`, `XmpPacket`, `PageImageArchive` = Seiten als Bilder), Formularmodell aus Feldern `FormModelBuilder`) | nichts (kein WPF, kein PDFium, kein System.Printing) |
| `src/PdfViewer.Pdfium` | `ISourceDocument` (Sicht des Programms auf ein Quelldokument), `Sandbox/` (`SandboxedDocument` = Datei des Benutzers im Worker, `WorkerConnection`, `WorkerPool`, `WorkerLauncher`, `SandboxedAssembly` = Schreiben in einem eigenen Worker, `SandboxedPrint` = Druckauftrag in einem eigenen Worker (`PrintingFailedException`), `AssemblyInput`, `SandboxedProcess` = Start mit allen Einschränkungen, `AppContainer`, `WorkerFiles`, `SharedMemory`, `BitmapBuffers`, `SandboxSetup`), `PageAssembly` (Seiten zusammensetzen, PDFium-Teil) mit `WritingAccess` (`IAssemblySource`, `ImportSource`, `WorkingCopy`), `WritingFailedException`, `PdfiumDocument` (u. a. `GetRawPageText`, `Profiling`), `SearchBenchmark`, `PdfiumSources` (auch `IPageLinkProvider`), `PdfiumLinks`, `PdfiumAssembler`, `PdfiumPdfBuilder`, `PdfiumAnnotations`, `PdfiumForms`, `PdfiumArchiveHelper` (Schriften und Farben für PDF/A), `PdfiumPagePictures` (Seiten als Bilder), `PdfiumFlattener`, `PdfiumGlyphOutlines`, `TileRenderMode`, `NativeMethods`, `PdfiumOutline` (Lesezeichen), `PdfiumPasswords` (Passwort-Bytes an PDFium), Sicherheitsinfo am `PdfiumDocument` (`SecurityRevision`, `HasOwnerRights`, `VerifyOwnerPassword`, `ReadOutline`) | Core, PDFiumCore (und dieselbe `pdfium.dll` direkt) |
| `src/PdfViewer.Worker` | `PdfViewer.Worker.exe`, ein Prozess je Dokument: `Program`, `WorkerHost` (Pipe lesen, PDFium auf einem Thread, Antworten schreiben), `AssemblyWork` (Schreibvorgang statt Dokument, auch PDF/A und dessen Prüfung), `PrintDocument` mit `MemoryFile` (Druckauftrag, Startargument `print`: PDFium ohne GDI+); kein WPF, kein Log, keine Einstellungen, keine weiteren Pakete | Core, Pdfium |
| `src/PdfViewer.App` | WPF: `MainWindow` (Partials, u. a. `Tabs`, `Windows`, `TabDrag` = Abreißen/Einfügen, `WindowDock` = Andocken ganzer Fenster, `MoveAllTabsTo`, Zieh-Bereich der Kopfzeile, `Search` = Such-Popup), `Tabs/` (`TabStrip` mit `TabStrip.Drag` und `TabStrip.Dock` = Platzhalter/Hinweis, `TabDragOperation` = eine Ziehgeste, `WindowMoveDocking` = Hook auf die Verschiebeschleife, `NativeWindows` = Win32 in physischen Pixeln, `SessionFactory`, `TabDialogService`), `Settings/` (`SettingsService`, `SettingsWindow`), `Links/` (`LinkOpenDialog`, `ShellLinkLauncher`), `MainWindow.Links`, `MainWindow.Password` (Passwort öffnen/entfernen/schützen, `PasswordDialog`, `NewPasswordDialog`; `ResolveProtectionAsync` = Schutz jeder Ausgabe, `ProtectionDialog`, `Documents/OutputSecurity`, `Documents/DragExportCleanup`), `MainWindow.Archive` (Als PDF/A speichern, `ArchiveDialog`, `Documents/ArchiveWriter`), `MainWindow.Outline` (Inhaltsverzeichnis), `MainWindow.Toolbar` (Gruppen, Überlauf „…“, Seitenleisten-Button, Rückgängig/Wiederherstellen), `MainWindow.DragDrop` (Drop-Ziele, `Viewing/DroppedData` mit `DroppedItems`/`RawImageData`), `MainWindow.Limits` (Rückfrage `AskOversized`, `ShowWarning`, `CreateConsent`), `MainWindow.Availability` (Fehleranzeige und „Neu laden“, Sperre beim Schreiben ohne Formularfelder), `MainWindow.CommentPane` (Leiste rechts, Liste, F8), `MainWindow.Comments` (Karte, Strg+M) mit `CommentEditor` (Textfeld) mit `PdfCanvas.Comments` (Zustand, Zeichen, Bereich), `Viewing/FrozenBitmap`, `Theme/` (`DesignTokens`, `ThemePalette` = Farben je Design, `ThemeResources`/`ThemeKeys`, `ThemeService` = Wechsel im Betrieb, `TitleBar`, `Controls.xaml`, `DialogLayout`), `ConfirmDialog`, `MessageDialog`, `Program` (einziger Einstiegspunkt, Velopack-Start), `Setup/` (`AppInstallation`/`IAppInstallation`, `InstallHooks`, `RegistryPlanRunner`, `ShellAssociations`, `VelopackUpdateClient`), `Updates/` (`UpdateService`, `IUpdateClient`, `UpdateCenter` = alle Fenster, Frage, Neustart, Ende, `UpdateDialog`), `MainWindow.Updates` (Hinweis in der Statusleiste), `ProcessLog` (Logdatei des Builds), `AboutDialog` (mit `AppInfo`), `LicensesWindow` (Lizenztexte), `LicenseAgreementDialog` (Zustimmung beim ersten Start), `SelectAllOnFocus`, `Viewing/SearchPatchCache`, `InstanceChannel`, `PdfCanvas` (u. a. `HorizontalScroll`: Hook für `WM_MOUSEHWHEEL`; `Search`: `ISearchTarget`; `Links`: Hit-Test, Cursor, Tooltip, Klick gegen Ziehen, Sprung), `ThumbnailPanel`, `DocumentSession`, `ViewerResources`, `DocumentSaver`, Bild-Import, OCR, Drucken (`Printing/`: `PrintDialogWindow`, `PrintPreviewControl`, `PrinterCatalog`, `PrintJob`, `PrintJobRunner`, `RecordingPlayer`), Diagnose nur im Debug-Build (`Diagnostics/`: `DiagnosticModes` = Startparameter, `UiTest`, `SelfTest`, `InputDiagnostics`, `PDFVIEWER_INPUT_LOG=1`, `DropDiagnostics` = `PDFVIEWER_DROP_LOG=1`, `OleDropSimulator`, `SearchBench` = `--searchbench`, `LoadProbe` = `--loadprobe`, `SandboxBench` = `--sandboxbench`, `FaultInjection` = Strg+Alt+Umschalt+F12) | Core, Pdfium, Worker (nur damit er in die Ausgabe kommt), Velopack (nur `Program.Main` und `Setup/`), Windows-SDK-Projektion, `System.Drawing.Printing`/`System.Printing` (Framework) |
| `tests/PdfViewer.Tests` | xUnit, nur Core, synthetische Daten | Core |
| `tests/PdfViewer.IntegrationTests` | xUnit, `net10.0-windows10.0.19041.0`, echtes PDFium, WIC, Windows-OCR und Spooler („Microsoft Print to PDF“); Beispiele des Skripts über `SampleScript`, Repository-Prüfung `SampleFilesTests`; Skip-Bedingungen `TestRequirements`/`TestMachine`/`RequirementAttributes` | Core, Pdfium, App (InternalsVisibleTo) |

## Befehle (nur dotnet CLI)

```bash
dotnet build
dotnet test
dotnet build -c Release
dotnet test -c Release
dotnet run --project src/PdfViewer.App -- datei.pdf
powershell -ExecutionPolicy Bypass -File samples/New-SamplePdfs.ps1
powershell -ExecutionPolicy Bypass -File samples/Run-UiTest.ps1
powershell -ExecutionPolicy Bypass -File samples/Verify-Encryption.ps1
powershell -ExecutionPolicy Bypass -File samples/Verify-PdfA.ps1
powershell -ExecutionPolicy Bypass -File samples/Check-PdfiumVersion.ps1
powershell -ExecutionPolicy Bypass -File samples/New-VelopackLicenses.ps1
powershell -ExecutionPolicy Bypass -File samples/Test-Package.ps1
```

`Run-UiTest.ps1` baut selbst in Debug (`-NoBuild`: vorhandenen Debug-Build nehmen), braucht die Beispiel-PDFs (erzeugt
fehlende vorher selbst), schreibt Screenshots und `uitest.txt` nach `%TEMP%\PdfViewer-uitest` und verändert keine
Benutzereinstellungen. `New-SamplePdfs.ps1 -OutDir <Ordner> -Only a.pdf,b.pdf` erzeugt nur einzelne Beispiele (so
nutzen die Integrationstests `watermark-scan.pdf`, `section-scan.pdf` und `form-registration.pdf` über `SampleScript`).
`PdfViewer.exe --selftest datei.pdf ausgabe [seiten]` zeichnet erkannte
Textzeilen in PNGs. `PdfViewer.exe --searchbench datei.pdf ausgabe [begriff]` misst Textextraktion, alte Suche und Index
(`searchbench.txt`). `PdfViewer.exe --loadprobe datei bericht.txt` öffnet eine Datei wie die App und schreibt Zeit und
Speicher je Schritt (Entscheidung 107). `PdfViewer.exe --sandboxbench datei.pdf bericht.txt` vergleicht Worker und PDFium im eigenen Prozess
(Entscheidung 169); nur so messen, nie im Testläufer (ihm fehlen die Schattenstapel, PDFium ist dort bis zu 40 % schneller). `New-SamplePdfs.ps1 -Oversized` erzeugt übergroße Dateien in
`samples/oversized` für die manuelle Prüfung, `-Hostile` beschädigte und präparierte in `samples/hostile` (Tests: `SampleScript.Hostile`). Die fünf Startparameter gibt es nur im Debug-Build
(Entscheidung 122). Log: Release `%TEMP%\PdfViewer.log` (nur Warnungen und Fehler), Debug
`%TEMP%\PdfViewer.debug.log` (ausführlich), je höchstens drei Dateien zu 1 MiB (`.1.log`/`.2.log`, Entscheidung 124).
`Test-Package.ps1` packt wie der Release-Workflow mit Velopack (publish, `Pack-Release.ps1`, `Test-ReleasePackage.ps1`, dann
die nächste Patch-Version mit Delta) nach `%TEMP%\PdfViewer-package` und installiert nichts (Entscheidung 146).

## Verbindliche Regeln

- **Lizenzen:** nur kostenlose, permissive Komponenten (MIT, BSD, Apache-2.0). Kein GPL/AGPL (kein iText, kein
  MuPDF), keine Test- oder Community-Editionen mit Grenzen. Jede neue Abhängigkeit mit Version, Lizenz und Link in
  THIRD-PARTY-LICENSES.md. Bei unklarer Lizenz nicht aufnehmen. Einzige freigegebene Ausnahme: die
  Windows-SDK-Projektion (`Microsoft.Windows.SDK.NET.Ref`, Windows-SDK-Lizenz) für `Windows.Media.Ocr`
  (Entscheidung 33).
- **Mitgelieferte Lizenztexte** (Entscheidung 106): nur in `licenses/`, unverändert aus der offiziellen Quelle (PDFium und
  seine Bibliotheken aus dem Release-Archiv von pdfium-binaries zum selben Build wie die `pdfium.dll` im Paket);
  Quelle, Version und SHA-256 je Datei in `licenses/README.md`, die Liste für die App in `ThirdPartyLicenses` (Core).
  Jede neue oder aktualisierte mitgelieferte Abhängigkeit (auch ein PDFium-, SDK- oder Velopack-Update) ändert Texte, Index und
  Liste gemeinsam (`LicenseFileTests`), bei PDFium auch das Jahr im FreeType-Hinweis. Der Ordner ist `-text` in
  `.gitattributes`: nie mit Editor oder Shell umformatieren. Pflichthinweise (FreeType, IJG, vbAccelerator, Windows SDK) zeigt „Über PDF-Viewer“
  immer sichtbar. Linux/macOS-Dateien von PDFium entfernt `Directory.Build.targets` aus jeder Ausgabe; nicht über
  `ExcludeAssets` lösen (wirkt nicht über die Projektreferenz). Auch einkompilierter Fremdcode zählt (Entscheidung 154):
  `velopack/rust-libraries.txt` nur mit `samples/New-VelopackLicenses.ps1` erzeugen (nach jedem Velopack-Update), die
  Windows-SDK-Projektion nur über `WindowsSdkPackageVersion` (`Directory.Build.props`) ändern.
- **Zustimmung zu den Lizenzbedingungen** (Entscheidung 156): Vor dem ersten Fenster fragt `App.OnStartup` über
  `LicenseAgreementDialog`, solange `AppSettings.AcceptedLicenseTerms` unter `LicenseAgreement.CurrentVersion` liegt; ohne
  Zustimmung endet der Prozess. Text nur in `LicenseAgreement` (Core); jede Textänderung und jede neue Windows-SDK-Version mit
  anderen Microsoft-Bedingungen erhöht `CurrentVersion` (Prüfsumme in `LicenseAgreementTests`). Nie vorbelegt zustimmen, nie
  ohne Häkchen starten, nie im Install-Hook fragen.
- **Build ohne Warnungen:** `TreatWarningsAsErrors`, Analyzer `latest-recommended`, `.editorconfig` (private Felder
  `_camelCase`, file-scoped namespaces). Häufige Stolpersteine: CA1861 (konstante Arrays als `static readonly`
  Felder), CA1068 (CancellationToken als letzter Parameter), CA1711 (kein Typname auf „Stream“ oder „Flags“), CA1826,
  CA2026 (ab .NET 10: `JsonElement.Parse` statt `JsonDocument.Parse(…).RootElement`).
- **WinForms** ist nur für `System.Drawing.Printing` eingebunden (`UseWindowsForms`); die globalen Usings
  `System.Windows.Forms` und `System.Drawing` sind entfernt (Typnamen kollidieren sonst mit WPF), WFO0003 (bis .NET 8
  WFAC010, DPI im Manifest) ist für die WPF-App abgeschaltet (Entscheidung 104). Keine WinForms-Controls verwenden.
- **Core bleibt frei von WPF und PDFium.** Neue Logik möglichst in Core und dort testen.
- **Abschottung** (Entscheidungen 164–177): Dateien des Benutzers öffnet zum Lesen nur `SandboxedDocument` (`TryOpen`/`Open`), nie
  `PdfiumDocument` im Programm; `PdfiumDocument` dort nur für selbst erzeugte Daten (Bilder als Seiten), in Tests und in Diagnosemodi; eine
  Ausnahme gibt es nicht (`SandboxWritingTests` durchsucht den Quelltext). Neue lesende PDFium-Funktionen brauchen: Methode in `ISourceDocument`, `WorkerRequest` + `WorkerResponse` (Core, `Write…`
  macht Werte beschädigter Dateien unschädlich, `Read…` prüft gegen das, was das Programm selbst weiß), `WorkerHost`, einen Eintrag in
  `SandboxProtocolTests.Answers` (Abschneiden, Zufallsdaten) und den Vergleich in `SandboxedDocumentTests`; danach `WireLimits.ProtocolVersion` erhöhen.
  Der Worker gilt als übernommen: nie Größen, Indizes oder Texte von ihm ungeprüft verwenden, nie Fehlertexte von ihm loggen oder anzeigen; ins Log nur
  die `WorkerFailure`. Passwörter nur in `OpenRequest`/`VerifyOwnerRequest`/`AddSourceRequest` (`IsSensitive`), nie über Befehlszeile oder Umgebung. Rechte nur in
  `SandboxedProcess` ändern und in `SandboxRightsTests` prüfen (mit Gegenprobe); nie ein Weg ohne Sandbox, auch nicht als Rückfall. Im Worker
  kein `Process.GetCurrentProcess()` (die Zugriffsliste verbietet es) und keine Ausgabe auf der Konsole: Die Fehlerausgabe ist die Antwort-Pipe, Text
  darauf gilt als Absturz. Priorität (`WorkPriority`) mitgeben: `Background` wartet bei einem Ausfall auf „Neu laden“, alles andere scheitert mit
  `DocumentUnavailableException` (kein Seitenfehler: nichts über die Seite merken). Schreibende Wege fragen vorher `MainWindow.MayWriteAsync`.
- **Schreiben im Worker** (Entscheidungen 171–173): Seiten setzt nur `PdfiumAssembler` zusammen; er entscheidet (Formulare, ganze Datei) und gibt an
  `SandboxedAssembly` (eigener Worker je Vorgang, alle Quellen nur lesbar). Der PDFium-Teil ist `PageAssembly`, im Worker aufgerufen von `AssemblyWork`,
  im Programm nur, wenn jede Seite aus eigenen Bildern stammt. PDFium-Fehler dort als `PdfAssemblyException` mit `WorkerError` werfen, nie als
  `IOException` (die heißt im Worker: Pipe zu). Neue Angaben zum Schreiben gehören in `AssemblyMessages` (Core) mit Test in `SandboxAssemblyTests`. Was
  zurückkommt, geht durch `OutputGuard`, und vor dem Ersetzen des Ziels prüft `SandboxedDocument.OpenWritten` (`check` von `AtomicFileWriter.Write`). Fehler
  sind `WritingFailedException`: kein zweiter Versuch von selbst, kein anderer Weg, Dokument und Ziel unverändert. Verschlüsselt wird nur im
  Programm (`DocumentSaver.Protect`); `PdfEncryptor`/`PdfParser` lesen dabei unvertraute Bytes: nur `PdfSyntaxException`, Speicher und Zeit im
  Verhältnis zur Dateigröße.
- **PDFium-Threading:** jeder PDFium-Aufruf unter `PdfiumLibrary.Sync` (eine Sperre je Prozess: Programm und jeder Worker haben ihre eigene). Native Handles
  (`FPDF_PAGE`, `FPDF_TEXTPAGE`, `FPDF_BITMAP`, `FPDF_ANNOTATION`, `FPDF_FORMHANDLE`, Dokumente) immer in
  `finally`/`Dispose` schließen; vor `FPDF_ClosePage` einer Seite mit Seitenansicht `FORM_OnBeforeClosePage`, vor dem
  Dokument `FPDFDOC_ExitFormFillEnvironment`.
- **UI-Thread:** in Render-Pfaden nichts über 16 ms; PDFium, Textlayout und Dateien nur im Hintergrund. Bitmaps
  werden im Worker erzeugt und eingefroren. Renderpuffer kommen aus dem `ArrayPool` (`PixelBuffer.Dispose`).
- **Caches sind über `PageRef` (SourceId, SourcePageIndex, Rotation) gekeyt**, nie über die angezeigte Seitenzahl;
  Seitentexte nur über die Quellseite (`PageTextCache.Key`, Drehung 0). Seitenkoordinaten ↔ Ansicht nur über
  `PageTransform` (`DocumentLayout.GetPageTransform`), sie allein kennt die Zusatzdrehung.
  Änderungen an der Seitenliste nur über `PageListModel` (Undo, Dirty-Flag, unveränderliche Schnappschüsse).
- **Quelldokumente** werden aus dem Speicher geöffnet (keine Dateisperre): `SharedMemory`, im Worker nur lesbar. Speichern nur über `AtomicFileWriter`.
- **Große und präparierte Dateien** (Entscheidungen 107–111): Grenzwerte nur in `ResourceLimits` (Core, `long`/`checked`,
  dort testen); Ergebnis erlaubt/nachfragen/abgelehnt mit deutschem Grund. Jeder Weg, auf dem der Benutzer eine Datei
  öffnet oder einfügt, übergibt eine `ResourceConsent` (`MainWindow.CreateConsent(dateiname)`: Worker wartet, das
  Fenster fragt über `AskOversized`, Fragen eines Fensters nacheinander): PDFs über `SandboxedDocument.TryOpen(pfad,
  passwort, consent)` (`SessionFactory` eine Consent für den ganzen Vorgang samt Passwort-Wiederholung, `SourceLoader`
  eine je Datei), Bilder über `ImageImporter.ConvertToPdf(pfad, consent)`. Ohne Consent nur eigene oder schon geprüfte
  Daten (Neuladen nach dem Speichern, Prüfung nach dem Schützen, aus Bildern erzeugte PDFs, Diagnose). Prüfen immer vor
  dem Entpacken: Bilder mit `BitmapCacheOption.None` (nie `OnLoad`), erst Frame-Zahl und Maße, dann Frame für Frame
  dekodieren; PDFs Dateigröße vor dem Lesen, Seitenzahl vor den Seitenmaßen, Seitenmaße vor dem `PdfiumDocument`. Nie
  unter der PDFium-Sperre fragen; bei Ablehnung oder „Nein“ Dokument schließen und Puffer freigeben (`OpenBuffer`,
  `NativeDocumentCount`, `SandboxedDocument.WorkerCount`). Eine PDF liegt einmal im Speicher: Datei direkt in den gemeinsamen Speicher lesen (kein
  `byte[]`, keine `MemoryMappedFile` auf der Datei, Entscheidung 110). Zwischenablage und Drop-Bilddaten auf dem UI-Thread nur kopieren
  (`RawImageData.Read`), Maße und Schreiben im Hintergrund (`DroppedItems.Resolve`). Gerätekoordinaten für PDFium nur
  über `PdfiumDocument.ToDevicePixels`. Gescheiterte oder abgelehnte Importe ändern weder Tabs noch Seitenliste noch
  Undo-Stack. Meldungen über `ShowWarning` (UI-Test ersetzt sie). Zahlen aus Dateien (Einstellungen, Suchindex) vor der
  Verwendung als Arraygröße begrenzen.
- **Annotationen** nur über `PageListModel` ändern (`AddAnnotations`, `RemoveAnnotations`, `SetAnnotationColor`):
  gemeinsamer Undo-Stack mit den Seitenoperationen, Dirty-Flag, `AnnotationsChanged`. Gekeyt über die Quellseite
  (`AnnotationStore.Key`), Koordinaten immer Seitenkoordinaten. Textmarker werden in Kacheln multipliziert:
  `DocumentSession.TileRevision` (`RenderRevision`: Textmarker, Formularwerte, Feldhervorhebung) gehört in jeden
  `TileKey`/`ThumbnailKey`; Striche und Text-Boxen sind Vektor-Overlays (keine Kachel-Invalidierung). Änderungen an
  einer Annotation über `ReplaceAnnotation`. Highlight/Ink/einfache FreeText einer Datei übernimmt `PdfiumDocument`
  beim ersten `GetPage` und entfernt sie aus der Speicherkopie. `IsReadOnly` (gesperrt oder fremde Art) lehnt das Modell ab.
- **Fremde Annotationen** (Entscheidung 183): Geschrieben wird nur, was `AnnotationEdit.ForSaving` nennt (Core, dort testen), nie eine eigene Fassung
  einer unveränderten Annotation. Neue Eigenschaften einer Annotation brauchen: Lesen in `ReadAndRemove`, `WriteAnnotation`/`ReadAnnotation` im Protokoll, einen
  Vergleich in `AnnotationEdit` und das Setzen in `PdfiumAnnotations.Update` (vorhandene) und `Write…` (neue). `Annotation.FileIndex` zählt ohne Formularfelder und
  Popup-Fenster (`Positions`); beim Lesen und Schreiben immer dieselbe Zählung, sonst trifft eine Änderung die falsche. PDFium ergänzt beim Rendern Aussehen: fremde vorher
  ausblenden (`GenerateAppearances`). Maßstab ist `CommentSaveTests` mit `AnnotationDump` (liest die Datei ohne PDFium). Gedruckt wird mit `ForPrinting`.
- **Kommentare** (Entscheidungen 181, 182, 184–188): `Annotation.Comment`, kein eigener Typ. Wann einer entsteht, geändert oder verworfen wird, entscheidet nur `CommentPolicy`, wo
  Zeichen und Karte liegen, nur `CommentGeometry` (Core, dort testen). Der Zustand gehört dem Canvas (`OpenComment`), die Karte in `MainWindow.Comments` meldet jede
  Texteingabe dorthin; ein neuer Kommentar steht bis zum Übernehmen nicht im Modell. Neue Wege, die ein Dokument verlassen oder schreiben, rufen vorher
  `CommitPendingEdits` (Tabs schließen: `CloseTabs`). Texte immer über `CommentText`/`CommentContent.Create` und nie ins Log; `Annotation.ToString` nennt keinen. Geschrieben wird
  nur über `CommentPolicy.Write`/`Clear` (Formate, Name, Datum). Kann der `CommentEditor` ein neues Format, braucht es `CommentStyle`, `CommentRichText` (beide Richtungen) und das Protokoll; was nicht
  gespeichert wird, darf er nicht anbieten. Der Name kommt nur aus `AppSettings.CommentAuthor`, nie vom Windows-Konto.
  Antworten und Status nur über `Annotation.Thread` ändern (auch an schreibgeschützten erlaubt, sonst nichts). Verweise zwischen Annotationen schreibt nur `AnnotationLink`: längengleich, im
  Worker, und jede Abweichung ist ein Fehler, nie ein stillschweigend fehlender Verweis. Nichts von
  einem Kommentar über die Seite legen: Karte und Liste gehören in die Leiste (`SetCommentPane`). Alle Seiten liest nur `DocumentSession.ReadAnnotationsAsync` (nachrangig, abbrechbar).
- **Formulare:** Werte nur über `PageListModel.SetFormValue(s)` (`FormFieldValueStore`, gemeinsamer Undo-Stack). PDFium
  bekommt keine UI-Ereignisse; Werte setzt `PdfiumForms.SetValue` unter der Sperre (Anzeige: vor dem Rendern einer
  Kachel; Speichern: Arbeitskopie). Widgets zeichnet nur `FPDF_FFLDraw`. Nur das fokussierte Feld bekommt ein WPF-Control.
- **Text-Boxen:** genau eine Umbruchlogik (`TextBoxLayout`) für Editor, Anzeige und Appearance-Stream; Zeichen nur aus
  `StandardFontMetrics`.
- **Speichern/Export** immer mit `DocumentSession.ExportOptions(…)` (Annotationen, Formularwerte, Formularmodelle als
  Schnappschuss) und vorher `WhenFormModelsLoadedAsync()`; `FormSavePlanner` entscheidet „ausfüllbar lassen“ oder
  „einbrennen“ (Entscheidung 43).
- **Drucken** (Entscheidungen 51–56, 174–177): Jede Seite kommt aus dem Druck-Worker des Auftrags (`PdfiumAssembler.PreparePrint` → `SandboxedPrint`):
  Schnappschuss wie beim Speichern (`PrintAssembly.OptionsFor`), Formulare immer eingebrannt, nur die gewählten Seiten, nie eine Datei auf der Platte. Vektoren als
  `PageRecording`, „Als Bild“ in Bändern ≤ 8 MB, deren Größe das Programm bestimmt. Eine EMF nie an Windows geben (`PlayEnhMetaFile`, `SetEnhMetaFileBits`),
  sondern nur über `PageRecording.Read` prüfen und mit `RecordingPlayer` zeichnen. Die Positivliste nur erweitern, wenn PDFium den Satz
  nachweislich braucht, mit Test in `PageRecordingTests` (angenommen, jede Zahl verfälscht); Gestricheltes löst `DashingTarget` auf (Treiber
  verlieren sonst Teile des Musters). `RecordPage` gibt null zurück, wenn eine Seite nur als Bild geht. Der Druck-Worker startet PDFium ohne GDI+
  (`PdfiumLibrary.InitializeWithoutGdiPlus`). Fehler sind `PrintingFailedException`: ganzer Auftrag zurück, kein zweiter Versuch von selbst, kein anderer Weg.
  Vorschau und Auftrag nutzen denselben `PrintPlan`; die Vorschau rendert über `DocumentSession.RenderPrintPreview` (nie mit Feld-Hervorhebung). Fehler
  und Abbruch im `PrintPage`-Handler nie durchreichen, sondern `Cancel` setzen (sonst druckt `EndDoc` die bisherigen Seiten). `PrintJob.Dispose` beendet
  den Worker immer. Druckerzugriffe (`PrinterCatalog`, Treiber, Spooler) nur im Hintergrund. Tests drucken nur auf „Microsoft Print to PDF“ in eine
  Datei, nie auf einen echten Drucker. Maßstab für jede Änderung ist der alte Weg im Testprojekt (`DirectPrintDocument`,
  `PrintJobTests.The_paper_is_the_same_as_before`): byte-gleich außer bei Transparenz und Strichmustern. Nach einem PDFium-Update dessen Quelltext
  (`core/fxge/win32`) auf neue GDI-Aufrufe ansehen.
- **Mehrere Dokumente:** Zustand eines Dokuments gehört in seine Sitzung (`DocumentSessionBase`/`DocumentSession`), nie
  ins Fenster; das Fenster arbeitet nur mit der aktiven Sitzung (`_session`, gesetzt allein in
  `OnActiveSessionChanged`). Ein Canvas pro Fenster: vor dem Wechsel `CaptureState`, danach stellt `SetSession` wieder
  her. Kachel-, Miniatur- und Textcache sind gemeinsam (`ViewerResources.Shared`, ein Limit), SourceIds prozessweit
  eindeutig; eine entsorgte Sitzung entfernt ihre Einträge. Tabs öffnen, aktivieren und schließen nur über `TabManager`
  (Rückfragen über `IDialogService`, jede Sitzung genau einmal entsorgt). Lange Vorgänge eines Dokuments (Speichern,
  Export, Druck) mit `session.Tasks.Begin(…)` registrieren und `IsSaving` der Sitzung setzen; sie arbeiten mit ihrer
  Sitzung, nicht mit der aktiven. Ereignisse statischer Dienste (`SettingsService.Changed`) beim Schließen des Fensters
  abmelden.
- **Tabs ziehen:** Entscheidungen (Mindestdistanz, Zielindex, Abreißen, Hysterese, Ziel unter dem Zeiger, Abbruch)
  nur im `TabDragController` (Core) und dort testen; die App liefert Geometrie und führt aus (`TabDragOperation`).
  Alle Koordinaten der Geste sind physische Bildschirmpixel (`GetCursorPos`, `PointToScreen`, `NativeWindows`),
  Schwellen DIP mal Skalierung der jeweiligen Leiste; Fenster werden beim Ziehen nur mit `SetWindowPos` in Pixeln
  bewegt, nie über WPF-`Left`/`Top`. Eine Sitzung wechselt das Fenster nur über `TabManager.Detach` (dort) und
  `TabManager.Attach` (hier), vorher `CanDetach` (nicht beim Laden, Speichern, Export, Druck); das ist für beide Fenster
  ein Tabwechsel, nichts wird geöffnet, gespeichert oder entsorgt. Das Modell der Tab-Leiste ändert sich beim
  Umsortieren erst beim Loslassen (`MoveRequested`), während des Ziehens nur `RenderTransform`s. Ein Fenster, das
  seinen letzten Tab abgibt, schließt mit `CloseAfterLastTabLeft` (ohne Rückfrage, ohne Fensterlage zu merken). Esc der
  Geste über `InputManager.PreProcessInput` (vor dem Esc des Such-Popups). Das Such-Popup eines abgerissenen Fensters
  erst nach dem Loslassen einblenden (`ShowAdoptedSearchPopup`, Entscheidung 85).
- **Fenster andocken** (Entscheidung 88): Welche Leiste unter dem Zeiger ein Ziel ist, entscheidet für Tab-Ziehen und
  Fensterverschieben nur `TabBarHitTest` (Core; Zeiger zählt, nicht die Überdeckung; 8 DIP hinein, 12 DIP hinaus;
  Fenster aus `MainWindow.TabDropWindowsAt`). Ob angedockt wird, entscheidet `WindowDockPolicy` (nur Mausverschiebung
  laut `WindowMoveTracker`, Strg, Busy, Hysterese, Klick-Schutz über `WindowDockState.Moved`) und dort testen; die
  App (`WindowMoveDocking`, Hook der Fensterprozedur) liefert Zeiger, Tasten und Nachrichten und zeigt nur an. Fremde
  Fenster verdecken beim Fensterverschieben nur, wenn sie schon beim Beginn mit demselben Rahmen da waren
  (`VisibleWindowsSnapshot` → `WindowDockPolicy.StableWindows`; die Shell zeigt während der Verschiebung eigene Fenster
  wie die Snap-Leiste). Ob ein Fenster überhaupt verdeckt, entscheidet `WindowCovers.IsCover` (Core; geschichtete, nicht
  aktivierbare Fenster des eigenen Prozesses wie die Ebene der VS-XAML-Diagnose nie, Entscheidung 98). UI-Tests mit Fenstern außerhalb des Bildschirms sehen keine fremden Fenster: Zielsuche-Logik
  immer auch gegen echte Fenster-Konstellationen prüfen (Abdeckungsfenster im UI-Test, `tabs: windows at the release point` im Log).
  Losgelassen vs. Esc nur über den physischen Zustand der primären Maustaste bei `WM_EXITSIZEMOVE`. Alle Tabs wechseln
  nur über `MainWindow.MoveAllTabsTo` → `TabManager.TransferAllTo` (`DetachAll`/`AttachRange`, atomar, Rückfall,
  danach `CloseRequested`); auch das Einfügen eines gezogenen Einzel-Tab-Fensters geht darüber. Rückmeldung nur als
  Overlay-Elemente der Leisten (`TabStrip.Dock`, kein Popup: eigenes Fensterhandle kostet ~40 ms), Transparenz nur über
  `NativeWindows.SetOpacity` und den Hook `KeepLayeredStyle` (WPF entfernt `WS_EX_LAYERED` sonst wieder). Die
  Scrollposition einer Sitzung zwischen verschieden großen Ansichten nur über `ViewAnchoring` (Seitenkoordinaten).
- **Einstellungen** nur über `SettingsService.Current` (eine Instanz für alle Fenster); nach einer Änderung
  `SettingsService.NotifyChanged()`, geschrieben wird mit `SettingsService.Save()` (atomar über `SettingsStore`). Neue
  Schlüssel brauchen einen Standardwert, eine Korrektur in `AppSettings.Normalize` und einen Test in `SettingsTests`.
  Zuletzt geöffnete Dateien nur über `AppSettings.RememberOpenFiles` (nur mit `RestoreOpenFiles`, nie geschützte);
  `SettingsStore.Save` ruft vorher `AppSettings.PrepareForSave` (Option aus: keine Pfade; Entscheidung 121).
- **Ebenen der Hauptansicht** (Entscheidung 178): `EdgeMode.Aliased` nie am `PdfCanvas` setzen, Kinder erben es und können es nicht zurücknehmen. Kacheln,
  Striche und Überlagerungen liegen in `AliasedVisual`-Ebenen (ohne harte Kanten entstehen Nähte zwischen Kacheln), Text aus Vektoren in `_textBoxLayer`.
  `RenderOptions.SetEdgeMode` wirkt nicht auf ein `DrawingVisual`, dort nur `VisualEdgeMode`.
- **Miniaturgröße** (Entscheidung 179): Die Breite bestimmt nur `ThumbnailLayout.FitWidth` (Core, dort testen), nie die des sichtbaren Bereichs (hängt von der
  Bildlaufleiste ab). `ThumbnailKey` nimmt immer die gewählte Größe, nicht die gezeichnete. Scrollpositionen über Breiten hinweg nur als `ThumbnailAnchor`.
- **Scrollen:** Offsets der Hauptansicht nur über `SetOffset`/`ApplyOffset` (stoppt bzw. respektiert die
  Rad-Animationen `_wheel`/`_wheelX`); waagerechter Bereich, Zentrierung und Zoom-Anker über `HorizontalScroll`. WPF hat
  kein Ereignis für `WM_MOUSEHWHEEL`: Der Canvas hängt sich in die Fensterprozedur seines Fensters
  (`PdfCanvas.HorizontalScroll`) und verarbeitet nur, was per `InputHitTest` über der Ansicht liegt.
- **Suche:** Logik nur im Core (`SearchController` pro Fenster, `SearchService` im Hintergrund, Seitenmeldungen
  gebündelt per Dispatcher mit `Background`-Priorität). Die Textquelle ist der Suchindex der Sitzung
  (`session.CreateSearchSource` → `IndexSearchSource`); Normalisierung für Begriff und Text gemeinsam in
  `SearchNormalizer`. Der Canvas zeigt nur (`ISearchTarget`), Treffer einer verlassenen Sitzung kommen über `Detach` in
  `session.Search`. Esc des Popups ist der erste `PreviewKeyDown`-Handler des Fensters (`InitializeSearch` zuerst
  aufrufen).
- **Suchindex:** `SearchIndex` pro Sitzung, gekeyt über die Quellseite (`SearchIndex.Key`, Drehung 0), ohne LRU, mit der
  Sitzung freigegeben. Einträge nur aus `RawPageText.ToSearchText` oder `SearchablePageText.Build(PageText)` (beide
  bitgleich; jede Änderung an Normalisierung oder Layout muss das erhalten und `SearchIndexStore.TextVersion` erhöhen).
  `SearchIndexBuilder` läuft auf eigenen Threads unter Normalpriorität, wartet vor jeder Seite am
  `ViewerResources.RenderGate` und pausiert in inaktiven Tabs. PDFium ist nicht threadsicher, auch nicht über
  Dokumentinstanzen hinweg (Stresstest, Entscheidung 71): mehrere Index-Worker nur für das Layout außerhalb der Sperre.
  Seiten für den Index ohne `keepPageOpen` laden (die offenen Seiten gehören dem Rendern). Index auf der Platte nur mit
  `CacheSearchIndex` (Standard aus), im UI-Test nur in einem eigenen Ordner (`DocumentSession.IndexStoreFolder`).
  Scan-Seiten sind zuerst vorläufig (Textebene der Datei), der zweite Durchgang ersetzt sie durch den OCR-Text
  (Entscheidung 75); Treffer vorläufiger Seiten beziehen sich auf `LayerTextCache`, nicht auf `session.Text`. Nur
  endgültige Einträge auf die Platte schreiben oder nach dem Speichern übernehmen. Index-Fortschritt nur in der
  Statusleiste (`IndexStatusText`, Prozent), nicht im Popup.
- **Spalten** (Entscheidung 102): Welche Zeichen eine Spalte bilden, entscheidet nur `ColumnDetector` (Core, im
  Leserahmen, vor der Zeilenbildung) und dort testen (`ColumnLayoutTests`, Seiten aus `ColumnPage`). Ein Strom ohne
  Spalten ist genau ein Block und muss bitgleich zum Layout ohne Erkennung bleiben (`ColumnMinChars = 0`). Zeilen
  wissen ihren Block (`TextLine.Block`); Absätze und Zeilenteile (Tabulator) nie über Blockgrenzen. Der Hit-Test sucht
  erst den Block (`TextFlow.Blocks`), dann die Zeile; `LineCenters` sind nur innerhalb eines Blocks sortiert. Jede
  Änderung an der Spaltenlogik ändert die Leseordnung und damit den Suchtext: `SearchIndexStore.TextVersion` erhöhen.
- **Links:** Geöffnet wird nur, was `LinkPolicy` erlaubt (ausschließlich http/https), und nur `LinkCheck.Address`
  (`Uri.AbsoluteUri`), nie der Rohstring; Öffnen nur über `ILinkLauncher` (`ShellLinkLauncher`, prüft erneut). Ob vorher
  gefragt wird, entscheidet `LinkConfirmation` (Einstellung `ConfirmBeforeOpeningLinks`; Adressen mit Warnung oder aus
  „www.“ ergänzt immer); „Nicht mehr fragen“ zählt nur nach „Öffnen“. Links werden pro Quellseite im Hintergrund gelesen
  (`DocumentSession.Links`, `PageLinkCache`, Seitenkoordinaten, Drehung 0) und auf dem UI-Thread nur über
  `PageLinks.HitTest` mit der `PageTransform` getroffen, nie mit PDFium. Nur im Auswahl-Modus; Priorität Formularfeld >
  Text-Box > Textmarker/Strich > Link > Text. Interne Ziele über die Quellseite suchen (`LinkNavigation`), der Verlauf
  gehört der Sitzung (`Navigation`). Ganze Dokumente ohne Formular speichert `PdfiumAssembler` aus der Arbeitskopie
  (interne Links bleiben), sonst Import in absteigender Seitenfolge (Entscheidung 81).
- **Suchmarkierung** (Entscheidung 91): Treffer nie als halbtransparente Fläche oder mit Stift zeichnen und nie in die
  gecachten Kacheln rendern. Sie werden beim Zeichnen jeder Kachel multipliziert (`SearchHighlight` im Core,
  `SearchPatchCache` + `PdfCanvas.DrawSearchPatches`): kopierter Ausschnitt der Kachel, Geometrie im Pixelraster der
  Kachel, außerhalb des Trefferrechtecks bleibt jedes Pixel unverändert. Treffer-Rechtecke nur aus
  `PageText.GetRangeRects` (dieselbe Zuordnung für Index und Ansicht).
- **Passwörter nie loggen** (Entscheidungen 93, 94): weder in Trace/Log, Meldungen (`PdfOpenException`), Einstellungen,
  zuletzt geöffneten Dateien noch UI-Test-Berichten. Dialoge geben das Passwort einmal zurück und leeren ihre Felder;
  Abfragen nur über `MainWindow.AskPassword`/`AskNewPassword` (der UI-Test ersetzt sie). Für verschlüsselte Dateien nie
  einen Suchindex auf die Platte schreiben. Besitzer-Rechte nur über `PdfiumDocument.HasOwnerRights`/
  `VerifyOwnerPassword` (PDFium meldet nach dem Besitzer-Passwort alle Rechte-Bits, nicht 0xFFFFFFFF). Verschlüsselung
  schreiben nur mit `PdfEncryptor` (AES-256, Revision 6) auf einer Datei, die PDFium gerade nicht-inkrementell
  geschrieben hat, und das Ergebnis immer mit `SandboxedDocument.OpenWritten` prüfen, bevor es gilt; was der Parser nicht kennt, wird abgelehnt. MD5
  und RC4 nur in Testhilfen (`LegacyEncryption`). Keine Funktion zum Erraten oder Umgehen von Passwörtern. Verschlüsselte
  Test-PDFs werden im Test erzeugt, nie eingecheckt.
  Erwartete Fehler beim Öffnen (Passwort nötig/falsch, beschädigt) im Hintergrund nie werfen, sondern
  `TryOpen` → `SandboxOpenResult`/`PdfOpenResult` (Entscheidung 96: eine in `Task.Run` geworfene Ausnahme hält den
  VS-Debugger an). Reste der Originaldatei, die PDFium mitkopiert (`/XRef`, `/ObjStm`, `/Linearized`), lässt
  `PdfEncryptor` nur weg, solange nichts darauf verweist; neue PDF-Formen immer an echten Dateien prüfen.
  Passwortlänge (Entscheidung 131) nur über `PasswordRules` (UTF-8-Bytes der vorbereiteten Form, `Prepare`, höchstens
  127): beim Verschlüsseln nie kürzen (`PasswordTooLongException`), ein zu langes Öffnungspasswort nie wiederverwenden
  (`PdfiumDocument.OpenPasswordTooLong`). Passwörter an PDFium nur über `PdfiumPasswords` (Fassungen aus
  `PasswordRules.OpenEncodings`: eingetippt, vorbereitet, nach Byte 127 gekürzt; PDFium selbst macht weder SASLprep noch
  Kürzung), nie als String an `fpdfview.FPDF_LoadMemDocument64`. Geheime Byte-Arrays (Passwort-Bytes, Schlüssel,
  Hash-Puffer) nach Gebrauch in `finally` mit `CryptographicOperations.ZeroMemory` überschreiben (Entscheidung 133);
  `Aes256Encryption` ist `IDisposable` (Dateischlüssel) und wird mit `using` benutzt. Änderungen an der Verschlüsselung
  gegen `EncryptionReferenceTests` (NIST, pdf.js, Normtext) prüfen, mit qpdf über `samples/Verify-Encryption.ps1`.
- **Inhaltsverzeichnis** (Entscheidung 95): Lesezeichen nur im Hintergrund über `PdfiumDocument.ReadOutline` mit den
  Grenzen von `OutlineBuilder` (Zyklen, 32 Ebenen, 10.000 Einträge), pro Sitzung (`DocumentSession.GetOutlineAsync`).
  Sprünge nur über `PdfCanvas.JumpToDestinationAsync` (gemeinsam mit internen Links, Zielseite über die Quellseite).
  Was die Leiste zeigt, entscheidet allein `MainWindow.RefreshSidebarView` aus `AppSettings.SidebarView` und dem
  geladenen Inhaltsverzeichnis.
- **Geschützte Ausgaben** (Entscheidungen 112–117): Wie ein Dokument geschrieben wird, entscheidet nur `ProtectionPolicy`
  (Core, dort testen); die Sitzung liefert `session.Protection` (`ProtectionState.Of`: geschützt, sobald irgendeine Quelle
  verschlüsselt ist) und `ProtectionPassword`. Jeder Weg, der Seiten oder Text eines Dokuments schreibt (Speichern, Speichern
  unter, Schließen mit „Speichern“, Extrahieren, Ziehen, Zeichentabelle, neue Wege), holt seine `OutputSecurity` über
  `MainWindow.ResolveProtectionAsync` (Ziehen: `CanExportDraggedPages`/`CreateDragExportFile`, ohne Frage); `OutputSecurity`
  entsteht nur aus einem Urteil (`OutputSecurity.For`), Schreiber prüfen zuletzt `EnsureFits`. Ungeschützt ohne
  Besitzer-Rechte nie; das Besitzer-Passwort nur über `EnsureOwnerRightsAsync` (dieselbe Prüfung wie „Passwortschutz
  entfernen“). Abbruch vor dem Schreiben: Dokument, Dirty-Flag und Undo unverändert. Das Öffnungspasswort nur über
  `PdfiumDocument.OpenPassword` (intern), nie loggen, speichern oder anzeigen (`OutputSecurity.ToString` ohne Passwort).
  Verschlüsselte Ausgaben im Speicher zusammensetzen und erst verschlüsselt schreiben (`DocumentSaver.Assemble`).
- **Temp-Dateien** nur unter `AppTempFolder` (`%TEMP%\PdfViewer\Work`), aufgeräumt bei Start und Ende, einzelne Ordner
  über `AppTempFolder.TryDeleteFolder`. Für geschützte Quellen nie Klartext dorthin (Drag-Export mit dem Öffnungspasswort;
  Drucken schreibt gar nichts). Drag-Exporte löscht `DragExportCleanup` nach dem Ziehen bzw. beim
  Schließen der Sitzung. Aufräumen nie durch Reparse Points (`AppTempFolder.Classify`: Junctions und Links überspringen,
  `MayClean`: ist der Ordner oder ein App-Ordner darüber ein Link, nichts löschen); kein `Directory.Delete(…, recursive)`
  und kein rekursives Aufzählen zum Löschen in Temp-Ordnern.
- **PDF/A** (Entscheidungen 189–192): Umgewandelt wird nur im Schreib-Worker (`PdfiumAssembler.AssembleArchive`), geschrieben nur über `ArchiveWriter.WriteAsync` (`AtomicFileWriter`, `OpenWritten`,
  `CheckArchive` in einem eigenen Worker). Nie eine Datei als PDF/A kennzeichnen, die `ArchiveChecker` nicht ohne Befund lässt; was er nicht beurteilen kann, ist ein Verstoß, keine Annahme. Neue Regeln
  brauchen beide Seiten (Umwandlung und Prüfung), einen `ArchiveIssue` mit Satz und Wirkung in `ArchivePolicy`, einen Test je Seite (`ArchiveConverterTests`, `ArchiveCheckerTests`) und einen Lauf mit veraPDF
  (`samples/Verify-PdfA.ps1`): Umwandler und Prüfer teilen sich die Leser für Schriften und Inhalte, ein Irrtum darin fällt nur dort auf. Zahlen von `ArchiveIssue` sind Protokoll. Seiteninhalte bleiben Byte für Byte,
  Namen vergleicht nur `PdfGraph` in einer Schreibweise (`/Java#53cript`). Schriften nie mitliefern oder raten: eingebettet wird, was PDFium zeichnet, und nur bei gleichen Breiten. Farbprofile nur aus `IccProfile`.
  Bis zur Zustimmung nichts auf die Platte; die Sitzung bleibt unverändert (Datei, Dirty-Flag, Undo). Seiten als Bilder nie ohne eigenen Klick. Schutz über `ProtectionOperation.Archive`.
- **Paragrafenzeichen** (Entscheidungen 158, 159): Was zu „§“ wird, entscheidet nur `SectionSignRules` (Core) und dort testen
  (`SectionSignTests`, immer mit Gegenbeispielen; im Zweifel nicht ersetzen). Angewendet wird es nur über `SectionSignCorrector`: auf die Ebene von
  Scans in `PdfiumDocument.GetRawPageText`, auf OCR-Wörter in `OcrTextMerger`, nie auf sichtbaren Text und nie in die Datei. Jede Änderung
  der Regeln ändert den Suchtext: `SearchIndexStore.TextVersion` erhöhen. Trefferquote messen mit `PDFVIEWER_OCR_MEASURE`.
- **Gestaltung** (Entscheidung 99): Schrift, Schriftgrößen, Abstände, Radien und Rahmen nur aus `Theme/DesignTokens.cs`, Farben der
  Oberfläche nur aus `Theme/ThemePalette.cs` (jede neue in Hell, Dunkel und hohem Kontrast); in XAML und `SetResourceReference` über die
  Schlüssel von `ThemeKeys`, selbst gezeichnete Bereiche über die eingefrorenen Pinsel der Tokens.
- **Erscheinungsbild** (Entscheidungen 160–162): Welches Design gilt, entscheidet nur `ThemeResolver` (Core). Farben nie einmalig lesen: in XAML
  `DynamicResource`, im Code `SetResourceReference`, Pinsel und Stifte der Tokens beim Zeichnen lesen (nie in `static readonly` oder einem
  Feld) und mit `ThemeResources.Follow` neu zeichnen. Statische Ereignisse zum Design (`SystemEvents`) abonniert nur `ThemeService`. Neue Fenster
  über `ThemeResources.ApplyWindow`/`DialogLayout` (XAML-Fenster: `FollowTitleBar`), Meldungen über `MessageDialog`/`ConfirmDialog`, nie
  `MessageBox`. Was zur Seite gehört (Papier, Editoren, Auswahl, Druck, Export), ist in jedem Design gleich. Neue Bereiche in
  `UiTest.Design` aufnehmen: Das Szenario prüft hell und dunkel den Kontrast jedes sichtbaren Texts. Keine Farbliterale
  in Steuerelementen (`DesignTokenTests` sucht danach; erlaubt nur Dokumentinhalt und Diagnose-Overlays), neue
  Text/Hintergrund-Paare dort auf WCAG AA prüfen. Steuerelemente bekommen ihr Aussehen aus `Theme/Controls.xaml`
  (implizite Stile, `ToolBar`-Stilschlüssel, `SubtleButton`, `AccentButton`, `ToggleSwitch`, `Card`); feste Größen als
  `Height`, nicht `MinHeight`. Dialoge über `DialogLayout` (Primärschaltfläche = `IsDefault`, Akzentfarbe; Fehler am Feld
  mit `FieldError`). Editoren auf der Seite behalten das WPF-Aussehen (`UsePlainControls`). Markerfarben der Suche
  (`SearchHit`, `SearchCurrentHit`) gibt die App an `SearchHighlight.Apply`.
- **Dateien hineinziehen** (Entscheidung 100): Was mit gezogenen Dateien passiert, entscheidet nur `DropRouter` (Core:
  Zielbereich Seitenleiste/Hauptansicht/Tab-Leiste, Dateiliste, Einstellung, Dokumentzustand) und dort testen. Die
  ganze Seitenleiste (Kopf, Miniaturen, Inhaltsverzeichnis) behandelt ihre Drag-Ereignisse selbst; nichts davon darf zum
  Fenster aufsteigen (dessen Regel öffnet Dokumente). Neue Bereiche mit eigener Drop-Bedeutung immer mit
  `OleDropSimulator` (WPFs echtes OLE-Drop-Ziel) prüfen, nicht nur über `EvaluateDrop`; gelesen wird nur über
  `DroppedData` (nie `FileDrop` einer Seiten-Ziehgeste vor dem Loslassen). Der Effekt an die Quelle ist „Kopieren“.
- **Werkzeugleiste** (Entscheidung 101): nur Symbole; Reihenfolge, Prioritäten, Namen und Tooltips stehen in
  `ToolbarConfiguration` (Core, getestet), die App setzt sie daraus. Neue Elemente dort eintragen (Gruppe, x:Name, Name,
  Kürzel) und das Symbol in beiden Icon-Schriften prüfen (`IconGlyphTests`). Kein WPF-`ToolBar`: Gruppen sind Panels,
  in „…“ verschiebt `MainWindow.UpdateToolbarOverflow` die Elemente selbst nach `ToolbarOverflow` (Core); verfügbare
  Breite ist die Innenbreite von `ToolbarBar`. Der Seitenleisten-Button ist ein Element, das nur
  `PlaceSidebarToggle` umhängt. Rückgängig/Wiederherstellen nur über die aktive Sitzung (`UndoRedoState`,
  `PageListModel.HistoryChanged`), nie über `ApplicationCommands.Undo` der Schaltfläche (sonst wirkt sie auf ein
  fokussiertes Textfeld).
- **Log** (Entscheidungen 119, 120): nur über `AppLog` (Core) mit Stufe und `LogCategory`, nie `Trace`, `Debug.Write`
  oder `Console`. Die Kategorie sagt, welche Inhalte der Text tragen darf: Suchbegriffe nur `SearchTerm`, Seitentext nur
  `PageText`, Eingabe-/Drop-Protokolle nur `InputTrace` (alle drei schreibt Release nie); Dateinamen/Pfade `Document`,
  Ausnahmen `Exception`, sonst `General`. Release schreibt nur `Warning`/`Error` und entfernt Verzeichnisse aus jeder
  Zeile (`LogSanitizer`), also Leistungsmeldungen als `Info`, nicht als Warnung. Teure Texte (F4-Tabelle) nur nach
  `AppLog.IsEnabled`; Ausnahmen mit Stacktrace über `AppLog.Error(message, ex)` (formatiert im Hintergrund). Passwörter nie.
  Eine Datei, die ein Passwort braucht, sofort in `ProtectedDocuments.Shared` registrieren, bevor etwas über sie geloggt
  wird (Log und Einstellungen nennen sie dann nie). Geschrieben wird nur von `LogFile` (Hintergrund-Thread, Mutex je
  Pfad, Rotation über `LogRotation`); `Enqueue` darf nie blockieren oder werfen. Jeder Build hat seine eigene Datei
  (`LogFile.DefaultPathFor`, Entscheidung 124); beim Start löscht `RemoveForeignFiles` Dateien mit Zeilen, die die
  Regel des Builds nie schreiben würde (`LogPolicy.CouldHaveWritten`). Tests, die das Log lesen, über
  `LogCapture` in `AppLogTestGroup` (nicht parallel); Regeln in `LogSanitizerTests`, Schreiber in `LogFileTests`.
- **Hintergrund-Tasks** (Entscheidung 134): Kein `_ = task` und kein `_ = Task.Run(…)`: Ein Task, auf den niemand
  wartet, bekommt `task.Forget("label")` bzw. `BackgroundTasks.Run(…, "label")` (Core); das Label ist ein fester
  englischer Text ohne Dateinamen oder Eingaben. Fehler gehen über `AppLog.Unhandled` ins Log (Debug ganz, Release nur
  Typ und bereinigte Meldung, `LogPolicy.FullUnhandledExceptions`), Abbrüche nie. Unbehandelte Fehler
  (`DispatcherUnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` →
  `BackgroundTasks.OnUnobservedTaskException`) ebenso über `AppLog.Unhandled`. Tests dazu: `BackgroundTasksTests`
  (Core, `AppLogTestGroup`), `BackgroundTaskLogTests` (Integration), UI-Test „privacy“ mit `FaultInjection.Trigger`.
- **Diagnose- und Testcode** (Entscheidung 122) nur in `src/PdfViewer.App/Diagnostics` und nur mit
  `PDFVIEWER_DIAGNOSTICS` (Debug, `Directory.Build.targets`; das App-Projekt nimmt den Ordner sonst aus `Compile`).
  Aufrufe von außerhalb und Integrationstests, die ihn brauchen, stehen in `#if PDFVIEWER_DIAGNOSTICS`. Neue
  Startparameter nur in `DiagnosticModes`; die Kommandozeile eines normalen Starts liest nur `StartArguments`
  (beginnt sie mit einer Option, wird nichts geöffnet). `ReleaseBuildTests` prüft beide Konfigurationen.
- **Sprache:** Oberfläche, Meldungen und README auf Deutsch; Code und Kommentare auf Englisch.
- **Icon-Zeichen** (Segoe Fluent Icons / MDL2, U+E000–U+F8FF) im C#-Code nur als Escape (`""`), in XAML als
  `&#xE711;`, nie als rohes Zeichen: Beim Umschreiben einer Datei gingen sie schon einmal unbemerkt verloren (leeres ×
  der Tabs, Entscheidung 90). Nach Änderungen prüfen: keine rohen Zeichen in `.cs`-Dateien (`grep -P` auf die
  UTF-8-Bytes `\xEE[\x80-\xBF]{2}`).
- **Keine Fremdinhalte, keine PDFs in `samples/`** (Entscheidungen 125, 126): Beispiel-PDFs entstehen nur mit
  `samples/New-SamplePdfs.ps1` aus selbst geschriebenem Text (reines ASCII im Skript, neutrale Metadaten, kein
  Copyright-Vermerk) oder im Test (`FormPdf`, `LinkPdf`, `ColumnPdf` …). Nie fremde oder echte Dateien (Scans,
  Formulare, Lehrmaterial), Auszüge daraus oder Screenshots davon einchecken, auch nicht über die GitHub-Weboberfläche
  (die kennt `.gitignore` nicht). Neue Beispiele bekommen eine Erzeugung mit `Test-Wanted` im Skript, einen Eintrag in
  der Liste von `Run-UiTest.ps1` und fallen unter `samples/*.pdf` in `.gitignore`; `SampleFilesTests` prüft, dass
  unter `samples/` nichts versioniert ist (Ausnahmen nur über `AllowedCheckedInPdfs`, Standard leer). Echte Dateien
  zum Nachstellen eines Fehlers nur lokal und nach Rückfrage benutzen, ihren Inhalt nicht in README, Tests oder
  Kommentare übernehmen.
- **Commit-Identität** (Entscheidung 127): Commits nur als `mori9ge <320282890+mori9ge@users.noreply.github.com>`,
  gesetzt mit `git config --local` (nie global ändern); vor dem ersten Commit `git config --show-origin --show-scope
  user.email` prüfen. Kein Klarname, keine private Domain, kein Konto- oder Rechnername in Commits, `Authors`/Copyright,
  `LICENSE` oder Dokumenten. Die Historie nicht umschreiben (kein rebase/filter-repo/Force-Push), außer der Besitzer
  verlangt es ausdrücklich (Entscheidung 126). Das Repository ist öffentlich und hat eine neue Historie; aus dem privaten
  Archiv nie hierher pushen oder mergen (Entscheidung 153).
- **CI und Abhängigkeiten** (Entscheidungen 138–141): Vor dem Merge muss der Check „CI“ (`.github/workflows/ci.yml`) grün
  sein; ein roter Lauf wird behoben, nicht wiederholt, bis er grün ist. Workflows: `permissions: contents: read`, keine
  Secrets (Ausnahme `release.yml`: Schreibrecht im Job, `RELEASE_DEPLOY_KEY`), nur `actions/…` mit gepinnter Hauptversion, kein `Run-UiTest.ps1`. Braucht ein Test mehr als ein beliebiges
  Windows, bekommt er eine Skip-Bedingung: `[RequiresFact(TestRequirement.…)]`/`[RequiresTheory(…)]` (Drucker, OCR-Sprache,
  deutsche OCR, Fenster über `WpfHost.Run`, Git, symbolische Links, PDF-Worker `Sandbox`), `[SampleFact("datei.pdf")]`/`[SampleData(…)]` (Beispiele),
  `[OnRequestFact(…)]` (Umgebungsvariable); neue Voraussetzungen in `TestRequirement` mit Grund und Unit-Test. Nie mit
  `return` aussteigen, das zählt als bestanden. Keine knappen Zeitgrenzen in Tests (Entscheidung 137). NU1901–NU1904 nie
  pauschal abschalten. Die `pdfium.dll` kommt aus der direkten Referenz auf `bblanchon.PDFium.Win32` (Entscheidung 193), der Wrapper PDFiumCore darf älter sein, nie
  neuer. Updates von beiden immer als eigener PR mit neuen Lizenztexten, Vergleich der Header und der Handprüfung aus README „Wartung“; Dependabot-PRs nie automatisch mergen.
- **Dokumentation:** Annahmen und Entscheidungen in README.md unter „Entscheidungen“ nummeriert ergänzen.
- **Changelog:** Jede Änderung, die für den Benutzer relevant ist (neue oder geänderte Funktion, Bedienung, Meldung,
  behobener Fehler, Dateiformat, Voraussetzung), kommt im selben Commit oder PR unter „Unreleased“ in `CHANGELOG.md`
  (Keep a Changelog, Deutsch), aus Sicht des Benutzers und ohne Klassennamen: Der Text wird unverändert zur Beschreibung des
  Release. Reine Interna (Refactoring, Tests) nicht.
- **Release** (Entscheidungen 142, 155): `<Version>` in `Directory.Build.props` ist die zuletzt veröffentlichte Version und wird
  **nur von der CI** geändert (`.github/workflows/release.yml`), nie von Hand oder in einem PR. Tags `vX.Y.Z` und GitHub-Releases
  ebenso nur über den Workflow, den der Besitzer startet. Auch Versionsüberschriften `## [X.Y.Z] - JJJJ-MM-TT` und
  die Links am Ende des Changelogs legt nur der Workflow an: Der Besitzer wählt beim Start Patch, Minor oder Major, und alles
  unter „Unreleased“ wird zur neuen Version. Im Changelog also nur unter „Unreleased“ schreiben (Vorschau mit
  `.github/scripts/Prepare-Release.ps1 -Bump minor`, Regeln in `ReleaseScriptTests`).
- **Installer und Updates** (Entscheidungen 143–152, Velopack): Velopack nur im App-Projekt und dort nur in `Program.Main`
  und `Setup/` (`VelopackStartTests`); Core und Pdfium nie. `Program.Main` ist der einzige Einstiegspunkt (`App.xaml` ist eine
  Page): `VelopackApp.Build()…Run()` steht direkt darin (das prüft `vpk pack`) und vor allem anderen (Log, Pipe,
  Einstellungen, Theme, Fenster), aber nur, wenn `InstallLayout.ShouldRunVelopack` es sagt (installiert oder Hook), denn
  `Run()` schreibt sonst ein Log nach `%LOCALAPPDATA%\velopack`. Nie `SetAutoApplyOnStartup(true)`: `Update.exe` beendet
  beim Anwenden laufende Instanzen samt ungespeicherter Tabs; Updates installiert nur `UpdateCenter.Finish`. Install-Hooks
  (`InstallHooks`) laufen in Kurzprozessen (nach einem Update höchstens 15 s): kein Fenster, keine Pipe, keine
  Einstellungen; nie werfen, nur über `RunInstalled` (ohne echte Installation passiert nichts), Log erst bei einem Fehler. Der Rest der App fragt nur `AppInstallation.Current` (`IAppInstallation`). Die
  Paket-ID `PDF-Viewer` (`InstallLayout.PackageId`, in den Skripten gleich) nie ändern. `vpk` ist ein lokales Tool
  (`.config/dotnet-tools.json`) in derselben Version wie das Paket `Velopack` (`VelopackVersionTests`, Dependabot-Gruppe
  „velopack“); seine Argumente stehen nur in `.github/scripts/Pack-Release.ps1`, geprüft wird mit
  `Test-ReleasePackage.ps1`, lokal beides über `samples/Test-Package.ps1`. Ein Skript, dessen `$LASTEXITCODE` ein
  Workflow prüft, endet mit `exit 0`. Daten der App nie in den Installationsordner (Update und Deinstallation ersetzen bzw.
  löschen ihn).
- **Dateizuordnung** (Entscheidungen 148, 149): Was unter `HKCU` eingetragen und gelöscht wird, steht nur in
  `FileAssociationPlan` (Core, ohne `Microsoft.Win32`, dort testen); `RegistryPlanRunner` führt es nur aus. Jeder neue Eintrag
  bekommt sein Gegenstück in `Unregister`. In gemeinsamen Schlüsseln nur den eigenen Wert anfassen, nie `UserChoice`, nie
  den Standardwert von `.pdf`. ProgID `PdfViewer.Document.1` und App-Schlüssel nie ändern (die Wahl des Benutzers hängt
  daran). Eingetragen wird nur der Pfad in `current`. Log nur mit Schrittnummer, Art und Ausnahmetyp. Tests nie gegen echte
  Schlüssel, sondern in `RegistrySandbox` mit `[RequiresFact(TestRequirement.UserRegistry)]`.
- **Updates** (Entscheidungen 150–152, 157): Ob gesucht, gefragt und installiert wird, entscheidet nur `UpdatePolicy`, den Takt
  `UpdateSchedule` (Core, dort testen). Neue Arbeit, die ein Neustart gefährden kann, muss in `UpdateCenter.CurrentWork`
  zählen: am einfachsten als `session.Tasks`, Dirty-Flag oder modaler Dialog (die zählen schon). Installiert wird nur als
  letzter Schritt in `App.OnExit`, nach allen Schließen-Rückfragen, nie beim Abmelden von Windows; nie `ApplyUpdatesAndRestart`
  oder `ApplyUpdatesAndExit` (beenden den Prozess sofort). Suche, Download und Paketzugriffe nie auf dem UI-Thread. Fehler
  still: Log nur mit Schritt, Ausnahmetyp und HTTP-Status. Nichts mitsenden: kein Token, keine Header, keine Kennung
  (`UpdateRequestTests` zeichnet die Anfragen auf). Tests nie gegen GitHub: `UpdateService` mit Fake, Fenster über
  `UpdateCenter.Use`; zum Ansehen im Debug-Build `PDFVIEWER_FAKE_UPDATE`.
  Das Update-Fenster erscheint nur über `UpdateCenter.TryOffer` (Tests ersetzen `OfferOwner`/`AskUpdate`) und updatet nie auf
  Eingabetaste, Leertaste oder Esc. Nach einem Velopack-Update die in den Entscheidungen
  148–152 genannten Annahmen am Quelltext der neuen Version prüfen.
- **Version** (Entscheidung 105): nur `<Version>` in `Directory.Build.props` (Major.Minor.Patch); Assembly-, Datei- und
  Produktversion (ohne Git-Commit) und die Version im eingebetteten `app.manifest` (dort nur Platzhalter `0.0.0.0`, Ziel
  `StampManifestVersion`) leiten sich davon ab. Name, Version und Copyright in der App nur über `AppInfo` (Assembly-Attribute).

## Arbeitsweise

- Nach jedem Schritt `dotnet build` (0 Warnungen) und `dotnet test` (beide Projekte); bei UI-Änderungen zusätzlich
  `Run-UiTest.ps1` und Screenshots ansehen. Vor dem Commit auch `dotnet build -c Release` und `dotnet test -c Release`
  (ohne Diagnosecode, Entscheidung 122). Läuft gerade ein PDF-Viewer aus dem Release-Ordner, mit
  `--artifacts-path artifacts/release` bauen und die Test-DLLs von dort starten. CI prüft nur Release und ohne UI-Test; Debug und `Run-UiTest.ps1` bleiben lokal.
- Persönliche Ordner (Downloads, Dokumente, OneDrive, Desktop) nur nach Rückfrage durchsuchen oder lesen, auch nur
  lesend für Tests; sonst `samples/` und im Test erzeugte PDFs. Angaben zu lokalen Dateien (Ordner, Namen, Anzahl) nie
  in README, Commits oder Code.
- Neue UI-Szenarien als Partial von `UiTest` (`src/PdfViewer.App/Diagnostics`). Mausgesten und OLE-Drag lassen sich
  nicht skripten: Logik über interne Methoden (`EvaluateDrop`, `CompleteDrop`, `ActivatePage`) testen und die
  Geste in der manuellen Checkliste der README ergänzen. Werkzeuge und Mausrad ebenso über `ToolPress`/`ToolMove`/
  `ToolRelease`, `DrawStrokeForTest`, `CreateTextBoxForTest`, `FormPressForTest` und echte Wheel-Ereignispaare
  (`UiTest.Scrolling`). Formular-Szenarien brauchen `samples/form.pdf` (New-SamplePdfs.ps1); die Formulare der
  Integrationstests baut `FormPdf` (gleicher Inhalt). Der Druckdialog läuft im UI-Test nicht modal
  (`OpenPrintDialogForTest`, `SetOptionsForTest`), Aufträge über `PrintForTest` nur an „Microsoft Print to PDF“.
  Dokumente öffnet der UI-Test mit `OpenFileForTestAsync` (schließt alle Tabs ohne Rückfrage); Tabs über
  `HandleTabShortcut`, `TabStrip.DragTabForTest`, `OpenFilesHereAsync`/`OpenFilesAsync`; Einstellungen nur im Speicher
  ändern (`PersistSettings = false` schaltet das Schreiben prozessweit ab). Die Einzelinstanz-Pipe testen die
  Integrationstests mit eigenem Namen (`InstanceChannel.PipeNameForTest`), nie gegen eine laufende App.
  Suchindex über `UiTest.SearchIndex` (Index-Fortschritt `SearchIndexStatusForTest`, `session.Indexer`,
  `session.IndexElapsed`); die Suchgeschwindigkeit misst `SearchBenchmark` (auch ohne WPF lauffähig). Waagerechtes Rad über echte `WM_MOUSEHWHEEL`-Nachrichten an das Fenster (`UiTest.HorizontalScroll`, Fenster dafür
  bei x = −10000, weil Bildschirmkoordinaten 16 Bit haben), Umschalt+Rad über `HandleWheel`. Suche über
  `SearchForTestAsync`/`SearchForTest` (der Controller) und `WhenIdleAsync`; vor einem Esc-Test für andere Funktionen
  das Popup schließen (`CloseSearchForTest`), sonst nimmt es das Esc. Links (`UiTest.Links`, braucht `samples/links.pdf`)
  über `LinkAtForTest`, `CursorAtForTest`, `ClickForTest` und `FollowInternalLinkAsync`; Dialog und Browser werden durch
  `MainWindow.AskLink` (aufgezeichnete Antwort) und `MainWindow.LinkLauncher` ersetzt: Tests öffnen nie einen echten
  Browser und nie den modalen Dialog. Die PDFium-Teile testen `LinkProviderTests`/`LinkSaveTests` mit `LinkPdf`.
  Tabs ziehen (`UiTest.TabDrag`) über `TabStrip.PressForTest` und die zurückgegebene `TabDragOperation`
  (`Move`/`Release`/`Cancel` mit synthetischen Bildschirmpixeln, z. B. `SlotCenterForTest`, `ScrollEndForTest`): kein
  Mausfang, kein Tastatur-Hook, keine Aktivierung; der UI-Test setzt `TabDragOperation.KeepWindowsOnScreen = false`,
  damit gezogene Fenster außerhalb des Bildschirms bleiben. Abgerissene Fenster am Ende des Szenarios schließen.
  Sitzungen zwischen zwei Fenstern ohne WPF prüft `TabTransferTests` (zwei `TabManager`, deren Tabwechsel wie das
  Fenster `Deactivate`/`Activate` aufrufen). Fenster andocken (`UiTest.WindowDock`, braucht `notext.pdf`) über
  `window.MoveDock.Input` (synthetischer Zeiger, Strg, Loslassen) und `MoveDock.OnMessage` mit der Nachrichtenfolge der
  Verschiebeschleife (`WindowMoveTracker.WmSysCommand` 0xF012, `WmEnterSizeMove`, `WmMoving`, `WmExitSizeMove`); nie
  `WM_SYSCOMMAND` an ein echtes Fenster senden (startet die modale Schleife). Danach `Input` auf `MoveInput.Native`
  zurücksetzen; die Übernahme läuft per Dispatcher (`RenderFrameAsync` abwarten, `MoveDock.LastTransfer`).
- Phase-O-Szenarien: Dateien hineinziehen (`UiTest.SidebarDrop`, „sidebardrop“) über `OleDropSimulator` mit echten
  `DataObject`s auf Bildschirmpunkte von Miniaturen, Leistenkopf, Inhaltsverzeichnis und Hauptansicht, Drop-Protokoll
  im Bericht; Werkzeugleiste (`UiTest.Toolbar`, „toolbar“) über `ToolbarOrderForTest` (Automation-Namen),
  `HistoryButtonsForTest`, `ToolbarLeftEdgeForTest`, `ToolbarOverflowForTest`, `ToolbarClippedElementsForTest`,
  `ToolbarTabOrderForTest`. Integrationstests mit echtem Fenster über `WpfHost.Run` (STA, Dispatcher, App-Ressourcen;
  `SidebarDropTests`).
- Große Dateien (`UiTest.Limits`, „limits“, erzeugt seine Dateien selbst): `AskOversized`/`ShowWarning` durch
  Aufzeichnungen ersetzen, Drop über `SimulateDropAsync`, Zwischenablage über `PasteImageAsync(DataObject)` (nie die
  echte Zwischenablage), Einfügen über `InsertFilesAsync`, Öffnen über `OpenFilesHereAsync` (`LastOpenError`); danach
  Tabs, Seiten, Undo und `PdfiumDocument.LiveCount` vergleichen. Integrationstests: `ImageLimitTests`/`PdfLimitTests`
  (Sammlung `TimingTestGroup`, weil sie Zuweisungen und Handles zählen) mit den Dateien aus `OversizedFiles`; normale
  Dateien öffnen dort mit `TestConsent.NoQuestions()` (jede Frage lässt den Test scheitern). Dateien über 512 MB
  dünn belegt (`SetLength`), nie größer im Test erzeugen; manuell `New-SamplePdfs.ps1 -Oversized`.
- Erscheinungsbild (`UiTest.Theme`, „theme“): Umschalten mit `SetAppearance` (Einstellung im Speicher, `NotifyChanged`), Windows über
  `ThemeService.ReadSystem` ersetzen, nie den App-Modus des Benutzers ändern. Der UI-Test startet immer hell. `ThemeSwitchTests` schickt die
  Windows-Nachricht nur an die eigenen versteckten Fenster und stellt danach das helle Design wieder her.
- PDF-Worker (`UiTest.Worker`, „worker“): Den Prozess über `SandboxedDocument.WorkerProcessId` beenden, neu laden mit `ReloadDocumentAsync`. In
  Integrationstests (`SandboxTestGroup`, `[RequiresFact(TestRequirement.Sandbox)]`) anhalten mit `NtSuspendProcess`, Zeitlimit über
  `WorkerConnection.TimeLimitForTests`, Speichergrenze über `WorkerLauncher.AdjustForTests`, den Schreib-Worker über `SandboxedAssembly.StartedForTests`, den Druck-Worker über `SandboxedPrint.StartedForTests` und `ForgeForTests` (gefälschte Antworten). Offene Dokumente zählen mit `OpenDocuments.Count`.
- Die Zwischenablage auf dem UI-Thread nie öffnen, nur um nachzusehen (`CanExecute` läuft bei jeder Neuabfrage der Befehle), sondern
  `Viewing/ClipboardProbe` fragen: WPFs `Clipboard.Contains…` wartet bei gesperrter Zwischenablage (Windows gesperrt, ein anderes Programm
  hält sie) bis zu einer Sekunde je Aufruf; der vollständige UI-Test dauerte so über eine Stunde statt fünf Minuten.
- Mehrere UI-Test-Prozesse nebeneinander (Szenarien aufgeteilt, je eigener Ausgabeordner) gehen, aber nie mit `tabdrag` oder `windock`: Die Testfenster
  liegen an derselben Stelle, fremde verdecken die Tab-Leiste. Im Akkubetrieb drosselt Windows die Timer: Der Lauf dauert ein
  Vielfaches (`-TimeoutSeconds` erhöhen), und Szenarien mit kurzen Fristen (`sidebardrop`, Umschalten nach 400 ms) melden „False“.
- Spalten (`UiTest.Columns`, „columns“, braucht `samples/columns.pdf`): Strg+A über `Canvas.SelectAll` und
  `SelectedTextAsync` (alle Absätze am Stück, Spaltenfolge), Ziehen von Spalte 1 nach 2 mit `DragAsync` auf Zeilen, die
  über die Spaltenköpfe gefunden werden. Dieselbe Seite baut `ColumnPdf` der Integrationstests (`ColumnTextTests`).
- Darstellung (`UiTest.Display`, „display“): zählt Zwischentöne roter Textfeld-Schrift je Zoom (deshalb rot und neben dem Seitentext), prüft harte Seitenkanten,
  Miniaturen über `ImageViewRectForTest` bei gesetzter `SidebarColumn.Width` und den Button der Startansicht in allen Designs.
- Kommentare (`UiTest.Comments`, „comments“, braucht `toc.pdf`, `notext.pdf`, `comments.pdf`): Text über `CommentInputForTest` (Formate über `CommentFormatButtonsForTest`), Knöpfe über ihr Click-Ereignis, „…“ über `OpenCommentMenuForTest`/`OpenReplyMenuForTest`, Antworten über `CommentReplyInputForTest`, die Liste über `CommentListForTest`/`OpenListedCommentForTest`, Tasten der Karte als
  `PreviewKeyDown`, Klick auf das Zeichen über `CommentGeometry.Signs` und `ClickForTest`, Bereich über `DrawStrokeForTest`; die Rückfrage beim Schließen ersetzt `MainWindow.AskUnsaved`.
  Fremde Kommentare in Integrationstests aus `SampleScript.Comments`.
- PDF/A (`UiTest.Archive`, „archive“, braucht `pdfa.pdf` und `pdfa-blocked.pdf`): `SaveAsArchiveAsync(ziel)` mit `MainWindow.AskArchive` (aufgezeichnete Zustimmung), `Confirm` und `ShowWarning`; das Ergebnis über `ArchiveChecker.CheckFile`.
- Phase-L-Szenarien: Suchmarkierung (`UiTest.SearchMark`) misst Pixel des echten Canvas (`SearchHitViewRectsForTest`,
  `ResetSearchPatchesForTest` für die Zeit des ersten Frames); Zoom-/Seitenfeld (`UiTest.InputSelect`) über die
  Routed Events eines echten Klicks (`ZoomBoxForTest`, `PageBoxForTest`, aktiviert dafür das Fenster); Passwort
  (`UiTest.Password`) ersetzt `AskPassword`, `AskNewPassword`, `Confirm` und `AskProtection` durch aufgezeichnete Antworten und zeigt den
  Passwortdialog und den Schutz-Dialog nur nicht modal für einen Screenshot (`TypeForTest`, `StateForTest`; Phase Q:
  `ExtractPagesToAsync`, `CanExportDraggedPages`, `CreateDragExportFile`, `DragExportCleanup.DragEnded`, lesbare PDFs im
  Temp-Ordner); geschützte Dateien in Integrationstests über `PasswordOpenTests.Encrypt` (`ProtectedSaveTests`,
  `ProtectedTempTests`), Junctions über `mklink /J` (`TempCleanupTests`); Inhaltsverzeichnis
  (`UiTest.Toc`, braucht `samples/toc.pdf`) über `ShowOutlineCommand`, `ActivateOutlineItemAsync`,
  `SelectOutlineItemForTest`. Einzeln, z. B. in PowerShell:
  `$env:PDFVIEWER_UITEST_ONLY = "password"; powershell -ExecutionPolicy Bypass -File samples/Run-UiTest.ps1; Remove-Item Env:PDFVIEWER_UITEST_ONLY`
- Schneller UI-Test einzelner Szenarien: Umgebungsvariable `PDFVIEWER_UITEST_ONLY=scroll,rotation,highlighter,pen,annotations,rotatedink,forms,formfill,textbox,formsave,print,tabs,tabdrag,windock,windows,hscroll,search,searchindex,links,searchmark,inputselect,password,privacy,toc,design,sidebardrop,limits,worker,toolbar,columns,theme,designdark,display,comments,archive`
  (ohne Variable läuft alles). Vor dem Commit immer den vollständigen Lauf.
  Gestaltung über `UiTest.Design` („design“): Aufnahmen aller Bereiche (auch 150/200 %) nach `design/` im Ausgabeordner,
  Prüfung der Werkzeugleisten-Maße; für Vergleiche nach `docs/screenshots/vorher|nachher` kopieren.
- Der erste Testlauf nach einem Build kann wegen des Virenscans der neuen `pdfium.dll` deutlich länger dauern.
