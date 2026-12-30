# Third-Party-Lizenzen

Alle Abhängigkeiten sind kostenlos und permissiv lizenziert (MIT, BSD, Apache-2.0 oder vergleichbar).
Es gibt keine kommerziellen Komponenten, keine Testversionen und nichts unter GPL/AGPL. **Einzige, ausdrücklich
freigegebene Ausnahme:** die Windows-SDK-Projektion für die Windows-OCR (Abschnitt unten).

Stand der Prüfung: 2026-11-18. Die Angaben stammen aus den `.nuspec`-Dateien der heruntergeladenen
Pakete und aus den LICENSE-Dateien der Quell-Repositories.

Nachprüfung 2026-11-19 (Phasen E1–E6: Mausrad, Drehen, Textmarker, Freihandzeichnen): **keine neue Abhängigkeit.**
- Symbole der Toolbar stammen aus den Systemschriften Segoe Fluent Icons (Windows 11) bzw. Segoe MDL2 Assets
  (Windows 10). Sie gehören zu Windows und werden nicht mitgeliefert. Der Radiergummi-Cursor wird zur Laufzeit
  gezeichnet; es gibt kein Icon-Paket.
- Annotationen werden mit dem vorhandenen PDFium geschrieben und gelesen. Drei Funktionen werden direkt aus derselben
  `pdfium.dll` aufgerufen (`PdfViewer.Pdfium/NativeMethods.cs`), weil ihre PDFiumCore-Wrapper kein Punkt-Array bzw.
  kein `null` annehmen. Das ist dieselbe Bibliothek und dieselbe Lizenz (BSD-3-Clause/Apache-2.0).
- `System.Collections.Immutable` (Annotations-Store) ist Teil der .NET-Laufzeit (MIT) und kein zusätzliches Paket.

Nachprüfung 2026-11-20 (Phasen G1–G5: Formulare und Text-Boxen): **keine neue Abhängigkeit, keine Schrift.**
- Formulare laufen über die Form-Fill-API derselben `pdfium.dll` (ohne V8/JavaScript, ohne XFA).
- Text-Boxen benutzen die Base-14-Schrift Helvetica **ohne Einbettung**. Die Zeichenbreiten (WinAnsi, 218 Zeichen) in
  `StandardFontMetrics` und die Glyphenumrisse des Aussehens stammen aus den eingebauten Standardschriften von PDFium
  (`FPDFText_LoadStandardFont`, Foxit-Schriften im PDFium-Quellbaum, BSD-3-Clause/Apache-2.0 wie PDFium). Die Breiten
  sind identisch mit den Adobe-AFM-Werten der Core-14-Schriften; es werden keine AFM-Dateien mitgeliefert. In
  gespeicherte PDFs wird keine Schrift eingebettet: Das Aussehen der Text-Boxen besteht aus Pfaden, /DA nennt Helvetica.
- Neue Toolbar-Symbole (Felder, Zurücksetzen, Textfeld, Ausrichtung, Info) stammen wie bisher aus den Systemschriften
  Segoe Fluent Icons bzw. Segoe MDL2 Assets und werden nicht mitgeliefert.

Nachprüfung 2026-11-20 (Phasen H1–H5: Drucken): **keine neue Abhängigkeit.**
- Gedruckt wird mit `System.Drawing.Printing` (`PrintDocument`, `PrinterSettings`, `PageSettings`) und
  `System.Printing` (Druckerstatus). Beide sind Teil der Windows-Desktop-Laufzeit von .NET
  (`Microsoft.WindowsDesktop.App`, MIT, https://github.com/dotnet/winforms und https://github.com/dotnet/wpf). Eingebunden
  über `UseWindowsForms` bzw. `UseWPF` im Projekt, es wird kein NuGet-Paket geladen und nichts zusätzlich mitgeliefert.
- PDFium rendert auf den Drucker-Gerätekontext mit `FPDF_RenderPage`/`FPDF_SetPrintMode` und liest die Druckdatei mit
  `FPDF_LoadCustomDocument`, direkt aus derselben `pdfium.dll` (`NativeMethods`), da PDFiumCore diese Windows-Funktionen
  nicht kapselt. GDI- und Spooler-Funktionen (`gdi32.dll`, `winspool.drv`) gehören zu Windows.
- Das Drucker-Symbol der Toolbar stammt wie bisher aus Segoe Fluent Icons bzw. Segoe MDL2 Assets.

Nachprüfung 2026-11-25 (Phase J4: Hyperlinks): **keine neue Abhängigkeit.**
- Links werden mit dem vorhandenen PDFium gelesen (`FPDFAnnot_GetLink`, `FPDFLink_GetAction`, `FPDFAction_GetURIPath`,
  `FPDFLink_GetDest`, `FPDFDest_*`, `FPDFLink_LoadWebLinks` …), über die vorhandenen PDFiumCore-Wrapper, ohne neue
  direkte Importe.
- Prüfung der Adressen mit `System.Uri` und `System.Globalization.IdnMapping` (Punycode), geöffnet mit
  `System.Diagnostics.Process` (Shell). Alles Teil der .NET-Laufzeit (MIT), kein zusätzliches Paket.
- Das Warnsymbol im Link-Dialog stammt wie bisher aus Segoe Fluent Icons bzw. Segoe MDL2 Assets (Windows, nicht
  mitgeliefert).

Nachprüfung 2026-11-26 (Phase L: Suchmarkierung, Passwortschutz, Inhaltsverzeichnis): **keine neue Abhängigkeit.**
- Verschlüsselung mit AES-256 (ISO 32000-2, Revision 6) ist eigener Code (`PdfViewer.Core/Security`) auf Basis von
  `System.Security.Cryptography` (AES, SHA-256/384/512, Zufallszahlen) aus der .NET-Laufzeit (MIT). Geprüfte und
  verworfene Kandidaten: **PDFsharp** 6.5.0 (2026-10-14) steht unter **AGPL-3.0** (Doppellizenz mit kommerzieller
  Lizenz; 6.2.4 vom 2026-01-06 war die letzte MIT-Version, ohne gepflegten MIT-Zweig), damit ausgeschlossen. **QPDF**
  12.4.2 (Apache-2.0, https://github.com/qpdf/qpdf) wäre lizenzrechtlich möglich, hat aber kein offizielles NuGet-Paket;
  mitzuliefern wären `qpdf30.dll` und die MSVC-Laufzeit, die Lizenzen der gebündelten Bibliotheken sind ungeklärt.
  QPDF bleibt Rückfall, falls die eigene Umsetzung nicht trägt (Entscheidung 94). Ein lokal installiertes qpdf diente
  nur zur unabhängigen Prüfung der erzeugten Dateien und wird weder eingebunden noch mitgeliefert.
- Passwortgeschützte Dateien öffnet PDFium (vorhandene Funktionen `FPDF_GetSecurityHandlerRevision`,
  `FPDF_GetDocPermissions`, `FPDF_SaveAsCopy` mit `FPDF_REMOVE_SECURITY`).
- MD5 und RC4 (alte PDF-Verschlüsselungen) stehen nur in einer Testhilfe der Integrationstests, nicht im Produkt.
- Lesezeichen/Inhaltsverzeichnis werden mit den vorhandenen PDFium-Funktionen gelesen (`FPDFBookmark_*`, `FPDFDest_*`,
  `FPDFAction_*` über PDFiumCore). Neue Menü-Symbole stammen wie bisher aus Segoe Fluent Icons bzw. Segoe MDL2 Assets.

Nachprüfung 2026-12-01 (Umstellung auf .NET 10 LTS, README Entscheidung 104): **keine neue Abhängigkeit, keine
Lizenzänderung.** Die Lizenzen wurden in den `.nuspec`-Dateien der neuen Versionen geprüft.
- PDFiumCore 157.0.8100 ist weiterhin die neueste Version; das Paket enthält `lib/net8.0`, das `net10.0` unverändert
  nutzt. bblanchon.PDFium.* und `pdfium.dll` bleiben gleich.
- Die Windows-SDK-Projektion wählt das SDK für `net10.0-windows10.0.19041.0` selbst: 10.0.19041.87 statt
  10.0.19041.57 (mit SDK 11.0.100), darin `WinRT.Runtime.dll` 2.3.1 statt 2.2.0. Lizenz unverändert
  (Windows-SDK-Lizenz bzw. C#/WinRT MIT).
- Test-Pakete: Microsoft.NET.Test.Sdk 17.12.0 → 18.12.0 (MIT), xunit.runner.visualstudio 2.8.2 → 4.0.1 (Apache-2.0).
  xunit bleibt 2.9.3 (neueste 2.x). Newtonsoft.Json und System.Reflection.Metadata kommen nicht mehr transitiv mit.

Nachprüfung 2026-12-02 (Lizenztexte mitliefern, README Entscheidung 106): **keine neue Abhängigkeit.**
- Die vollständigen Originaltexte liegen jetzt im Ordner [`licenses/`](licenses/README.md) des Repositorys; Build und
  Veröffentlichung kopieren ihn neben `PdfViewer.exe`, „Über PDF-Viewer“ zeigt die Texte und die Pflichthinweise von
  FreeType und IJG an. Quelle, Version und SHA-256 jeder Datei stehen in `licenses/README.md`.
- Quelle der PDFium-Texte ist der Ordner `licenses/` im offiziellen Release-Archiv von pdfium-binaries zum Tag
  `chromium/8100`, dessen `pdfium.dll` byte-gleich mit der aus dem NuGet-Paket ist. Er nennt **mehr Bibliotheken** als
  die bisherige Tabelle: zusätzlich Anti-Grain Geometry, Dragonbox, fast_float, HarfBuzz, ICU, LLVM libc und simdutf
  (alle permissiv, Tabelle unten ergänzt).
- NOTICE-Dateien: Abseil, PDFium, PDFiumCore und C#/WinRT haben keine (Repository-Wurzel zum jeweiligen Stand
  geprüft); Apache-2.0 Abschnitt 4(d) verlangt deshalb nichts Zusätzliches.
- bblanchon.PDFium.Linux und bblanchon.PDFium.macOS bleiben Abhängigkeiten von PDFiumCore, ihre Dateien werden aber aus
  Build und Veröffentlichung entfernt (`Directory.Build.targets`): Mitgeliefert wird nur noch der Windows-Build.
- Weitergabe der Windows-SDK-Projektion geprüft (Abschnitt „Weitergabe von Microsoft.Windows.SDK.NET.dll“ unten):
  erlaubt, mit Bedingungen.

Nachprüfung 2026-12-18 (Phase V: Installer und Updates, README Entscheidungen 143–147): **eine neue Abhängigkeit,
Velopack**, und ein Werkzeug für den Release-Workflow.
- **Velopack 1.2.161** (NuGet `Velopack`, https://github.com/velopack/velopack): `.nuspec` `<license
  type="expression">MIT</license>`, Repository-LICENSE MIT („Copyright © 2021 Caelan Sayler, Copyright © 2024 Velopack
  Ltd.“), kein NOTICE. Kostenlos, ohne Grenzen; die kostenpflichtigen Dienste von Velopack („Flow“) werden nicht
  benutzt. Für `net10.0` hat das Paket keine Abhängigkeiten (Newtonsoft.Json und Microsoft.Win32.Registry nur für
  .NET Framework bzw. .NET Standard). Nur im App-Projekt, Core und Pdfium bleiben ohne Velopack. Der Text liegt
  unverändert in [`licenses/velopack/LICENSE.txt`](licenses/velopack/LICENSE.txt), „Über PDF-Viewer“ listet ihn.
- **vpk 1.2.161** (dotnet-Tool, MIT, gleiches Repository) packt das Release im Workflow und lokal
  (`.config/dotnet-tools.json`). vpk selbst wird nicht ausgeliefert, wohl aber drei Programme aus seinem Paket:
  `Update.exe` (auch als `Squirrel.exe`), der Stub `PDF-Viewer_ExecutionStub.exe` und das Setup. Sie sind in Rust
  geschrieben und unter derselben MIT-Lizenz.
- **Rust-Abhängigkeiten dieser Programme:** Velopack beschränkt sie mit `cargo-deny` (`deny.toml` zum Commit
  `92d6a1c91716`) auf MIT, Apache-2.0, BSD-2/3-Clause, ISC, Unicode-3.0, Zlib, MPL-2.0, 0BSD, Unlicense,
  CDLA-Permissive-2.0 und Apache-2.0 mit LLVM-Ausnahme, also nichts unter GPL/AGPL. MPL-2.0 ist ein schwaches Copyleft
  auf Dateiebene (Quelltext geänderter MPL-Dateien offenlegen), kein GPL; in `Cargo.lock` hat nur `cbindgen` diese
  Lizenz, ein Werkzeug zum Erzeugen von C-Headern beim Bauen, nicht Teil der Programme. Velopack liefert keine Sammlung
  der Lizenztexte dieser Bibliotheken mit; seit der Nachprüfung 2026-12-19 (unten) liegt sie der App bei.
- **Dateizuordnung** (V5, V6): keine neue Abhängigkeit; `Microsoft.Win32.Registry` ist Teil der .NET-Laufzeit,
  `SHChangeNotify` (`shell32.dll`) gehört zu Windows.
- **Update-Prüfung** (V7–V9): keine neue Abhängigkeit; `UpdateManager` und `GithubSource` gehören zum selben Paket
  Velopack. Dessen kostenpflichtiger Dienst („Flow“) wird nicht benutzt.
- **Prüfwerkzeug** (nicht im Repository, nicht ausgeliefert): `actionlint` 1.7.12 (MIT,
  https://github.com/rhysd/actionlint), einmal lokal zur Prüfung der Workflows.

Nachprüfung 2026-12-19 (alle Dateien eines Release, README Entscheidung 154): **keine neue Abhängigkeit, aber fehlende
Hinweise ergänzt.** Geprüft wurde jede Datei im ZIP, im Vollpaket und im Setup, auch Fremdcode *innerhalb* der Dateien.
- **.NET in `PdfViewer.exe` und `PdfViewer.Worker.exe`:** Das .NET SDK erzeugt beide EXE aus seinem Startprogramm (apphost, MIT). Auch ohne
  mitgelieferte Laufzeit wird damit .NET-Code weitergegeben. Neu: `licenses/dotnet/`.
- **CppSharp in `PDFiumCore.dll`** (MIT): sieben Quelldateien der CppSharp-Laufzeit sind einkompiliert. Neu: `licenses/cppsharp/`.
- **Rust-Bibliotheken in Velopacks `Update.exe`, Setup und Stub:** 222 Bibliotheken samt Standardbibliothek, alle permissiv.
  Neu: `licenses/velopack/rust-libraries.txt`, erzeugt mit `samples/New-VelopackLicenses.ps1`; jede Bibliothek, deren Name in
  den Programmen steht, ist darin enthalten (prüft das Skript).
- **WebView2 Loader** (Microsoft, BSD-3-Clause), einkompiliert in `Update.exe` und Setup. Neu: Lizenz und NOTICE.
- **In `Velopack.dll`:** die Klasse `ShellLink` von vbAccelerator (verlangt einen sichtbaren Hinweis, jetzt in „Über
  PDF-Viewer“) und Hilfsmethoden aus den Reactive Extensions (Apache-2.0). Velopack weist beides nicht aus.
- **MPL-2.0:** Velopacks `src/bins/src/windows/shortcuts.rs` nennt eine Datei von PWAsForFirefox (MPL-2.0) als Vorlage. Ob
  daraus geschützter Code übernommen ist, ist nicht geklärt. Vorsorglich: Der Quelltext dieser Datei steht unter
  https://github.com/velopack/velopack/blob/92d6a1c91716729d449034df5c50307dcce39493/src/bins/src/windows/shortcuts.rs.
  Die MPL verlangt für ein Programm, den Empfängern zu sagen, wo dieser Quelltext steht (Abschnitt 3.2); sie wirkt nur auf
  diese Datei, der eigene Code bleibt MIT.
- **Windows-SDK-Projektion:** Ausgeliefert wird 10.0.19041.57 mit `WinRT.Runtime.dll` 2.2.0, nicht wie bisher angegeben .87 mit
  2.3.1 (seit `global.json` baut das SDK 10.0). Lizenz gleich. Die Version ist jetzt festgelegt (`WindowsSdkPackageVersion`
  in `Directory.Build.props`), und `LicenseFileTests` vergleicht die genannten mit den ausgelieferten Versionen.

Nachprüfung 2026-12-30 (PDFium 157.0.8100 → 162.0.8244, README Entscheidung 193): **drei neue Bibliotheken in `pdfium.dll`, alle permissiv.**
- `bblanchon.PDFium.Win32` ist jetzt direkt eingebunden (vorher nur über PDFiumCore), Lizenz unverändert Apache-2.0. PDFiumCore bleibt bei 157.0.8100.
- **Neu:** Brotli (MIT), Highway (Apache-2.0, kein NOTICE) und libyuv (BSD-3-Clause). **Entfallen:** libpng.
- **Kein Rust-Code:** PDFium braucht Rust jetzt zum Bauen, und das Release-Archiv enthält dafür `rust-library.html`. In diesem Build sind die Teile in Rust
  (PNG für XFA, Skia, Fontations, BMP, JPEG) abgeschaltet, und in den DLLs für x64, x86 und arm64 findet sich keine Spur davon. Die Datei wird
  deshalb nicht mitgeliefert. Sie nennt auch Pakete unter LGPL und MPL, die zu Werkzeugen der Rust-Standardbibliothek gehören und nicht in `pdfium.dll` stehen. Nach jedem Update erneut prüfen.

## Laufzeit-Abhängigkeiten (PdfViewer.App)

| Paket | Version | Lizenz | Link | Art |
|---|---|---|---|---|
| PDFiumCore | 157.0.8100 | Apache-2.0 | https://github.com/Dtronix/PDFiumCore | direkt, .NET-P/Invoke-Wrapper |
| bblanchon.PDFium.Win32 | 162.0.8244 | Apache-2.0 (Paket) | https://github.com/bblanchon/pdfium-binaries | direkt (Entscheidung 193), native `pdfium.dll` (win-x86/x64/arm64) |
| bblanchon.PDFium.Linux | 157.0.8100 | Apache-2.0 | https://github.com/bblanchon/pdfium-binaries | transitiv über PDFiumCore; Dateien werden nicht mitgeliefert (`Directory.Build.targets`, Entscheidung 106) |
| bblanchon.PDFium.macOS | 157.0.8100 | Apache-2.0 | https://github.com/bblanchon/pdfium-binaries | transitiv über PDFiumCore; Dateien werden nicht mitgeliefert (`Directory.Build.targets`, Entscheidung 106) |
| PDFium (in `pdfium.dll`) | 162.0.8244.0 (`chromium/8244`) | BSD-3-Clause (Teile Apache-2.0) | https://pdfium.googlesource.com/pdfium/+/refs/heads/chromium/8244/LICENSE | nativ |
| Velopack | 1.2.161 | MIT | https://github.com/velopack/velopack | direkt, nur App-Projekt (`Velopack.dll`, Installer und Updates); für `net10.0` ohne weitere Pakete; enthält Code von vbAccelerator und aus den Reactive Extensions (Apache-2.0) |
| .NET-Startprogramm (apphost in `PdfViewer.exe` und `PdfViewer.Worker.exe`) | 10.0 | MIT | https://github.com/dotnet/runtime | kommt mit dem .NET SDK; die Laufzeit selbst wird nicht mitgeliefert |
| CppSharp-Laufzeit (Teile in `PDFiumCore.dll`) | Commit `87dd4352d11c` | MIT | https://github.com/mono/CppSharp | einkompiliert |
| Velopack `Update.exe`, Setup, Stub (aus vpk 1.2.161) | 1.2.161 | MIT (Rust-Bibliotheken: `licenses/velopack/rust-libraries.txt`; WebView2 Loader: BSD-3-Clause) | https://github.com/velopack/velopack | nativ, nur in der Installation und im Setup, nicht im ZIP |

Die Build-Skripte im Repository `bblanchon/pdfium-binaries` stehen unter MIT. Die NuGet-Pakete selbst sind als
Apache-2.0 deklariert. Mitgeliefert werden die Texte aller Komponenten in `licenses/` (siehe
[`licenses/README.md`](licenses/README.md)): PDFium und seine Bibliotheken, pdfium-binaries (MIT), PDFiumCore
(Apache-2.0), CppSharp (MIT), C#/WinRT (MIT), .NET (MIT), Velopack (MIT) mit seinen Bibliotheken und die Windows-SDK-Lizenz
samt REDIST-Liste.

### Ausnahme: Windows-SDK-Projektion (Windows-OCR)

| Paket | Version | Lizenz | Link | Art |
|---|---|---|---|---|
| Microsoft.Windows.SDK.NET.Ref | 10.0.19041.57 | Microsoft Windows SDK License Terms (kostenlos, nicht OSI; `requireLicenseAcceptance`) | https://aka.ms/WinSDKLicenseURL | implizit über `net10.0-windows10.0.19041.0` (Version festgelegt in `Directory.Build.props`); liefert `Microsoft.Windows.SDK.NET.dll` und `WinRT.Runtime.dll` 2.2.0 (C#/WinRT, MIT, https://github.com/microsoft/CsWinRT) in die Ausgabe |
| Windows.Media.Ocr | Teil von Windows 10/11 | Windows-Lizenz | https://learn.microsoft.com/uwp/api/windows.media.ocr | Betriebssystem, wird nicht mitgeliefert |

Die Projektion ist der offizielle Weg, Windows-Laufzeit-APIs aus .NET aufzurufen. Sie steht nicht unter MIT, BSD
oder Apache-2.0. Der Nutzer hat sie am 2026-11-18 ausdrücklich als Ausnahme freigegeben, um Lücken in OCR-Textebenen
gescannter Seiten zu füllen (README, Entscheidung 33). Geprüfte lizenzreine Alternativen: Tesseract (Apache-2.0,
rund 30 MB native Dateien und Sprachmodelle) und eigene COM/WinRT-Interop ohne Paket.

#### Weitergabe von Microsoft.Windows.SDK.NET.dll

Geprüft am 2026-12-02 anhand der Lizenz, auf die das Paket verweist (`licenseUrl` https://aka.ms/WinSDKLicenseURL →
`sdk_license.rtf`, „Microsoft Software License Terms – Microsoft Windows Software Development Kit (SDK) for Windows 10“,
`EULAID:WIN10SDK.RTM.AUG_2018_en-US`), und der REDIST.TXT-Liste, auf die deren Abschnitt 2.a verweist
(https://learn.microsoft.com/en-us/legal/windows-sdk/redist, Stand „UPDATED 10/21/2024“). Beide liegen unverändert bzw.
als Auszug in `licenses/windows-sdk/`.

**Ergebnis: Die Weitergabe ist erlaubt.** Abschnitt 2.a(i) erklärt die in REDIST.TXT genannten Dateien zu
„Distributable Code“. Die Liste hat einen eigenen Abschnitt „Microsoft.Windows.SDK.NET.Ref“: Die Dateien des Pakets
dürfen unverändert „as part of your program in order to enable your application to call WinRT Apis“ weitergegeben
werden; genannt sind ausdrücklich `Microsoft.Windows.SDK.NET.dll` und `WinRT.Runtime.dll`. Die Dateiliste nennt die
Ordner `lib/net6.0` und `lib/net8.0`; aus `lib/net8.0` des Pakets 10.0.19041.57 stammen die ausgelieferten Dateien. Der Satz
der Liste gilt für „the files included in the Microsoft.Windows.SDK.NET.Ref Nuget package“,
also für das Paket als Ganzes. `WinRT.Runtime.dll` steht zusätzlich unter
MIT (C#/WinRT).

Bedingungen (Abschnitt 2.a(ii) und (iii)) und wie die App sie erfüllt:

| Bedingung | Stand |
|---|---|
| nur unverändert, als Teil des eigenen Programms | erfüllt: das .NET SDK kopiert die Dateien aus dem Paket, nichts wird verändert |
| das Programm fügt wesentliche eigene Funktionalität hinzu | erfüllt: PDF-Viewer und Editor; die Projektion dient nur der Texterkennung |
| eigener gültiger Copyright-Hinweis im Programm | erfüllt: „Copyright © 2026 mori9ge“ in „Über PDF-Viewer“ und in den Dateieigenschaften (Entscheidungen 105, 127) |
| Copyright-, Marken- und Patenthinweise der Dateien nicht ändern | erfüllt |
| nur auf Windows ausführen | erfüllt: die App ist eine Windows-Anwendung |
| keine Microsoft-Marken im Programmnamen, kein Anschein einer Microsoft-Herkunft | erfüllt |
| nicht in schädlichen, täuschenden oder rechtswidrigen Programmen | erfüllt |
| kein Teil des Distributable Code unter eine „Excluded License“ (Copyleft) bringen | erfüllt: eigener Code MIT, keine GPL-Komponente |
| Microsoft von Ansprüchen aus der Weitergabe freistellen | Pflicht des Weitergebenden, im Code nicht abbildbar |
| Weitergeber und Endnutzer müssen Bedingungen zustimmen, die den Distributable Code mindestens so schützen wie diese Lizenz | umgesetzt durch Zustimmung (Entscheidung 156): Beim ersten Start (und nach geänderten Bedingungen) zeigt das Programm vor jedem Fenster seine Lizenzbedingungen; sie übernehmen für die Datei Umfang, Weitergabe-Beschränkungen, Ausfuhr, Gewährleistung und Haftung der SDK-Lizenz, verlangen von Weitergebenden, sie mitzugeben, und verweisen auf Microsofts Text. Gestartet wird erst nach Häkchen und „Zustimmen und starten“, Ablehnen beendet das Programm. So erreicht die Frage jeden Nutzer, ob Setup, ZIP oder weitergegebene Kopie (Velopacks Setup hat keine Lizenzseite). Dazu weiter die Hinweise in „Über PDF-Viewer“, `licenses/README.md` und README „Lizenz“ (Entscheidung 154). Ob die Bedingungen rechtlich genügen, wird hier nicht entschieden. |

Nicht betroffen: Die Lizenz regelt Fonts, Utilities, Bing Maps usw., die die App nicht nutzt. Die Datei
`Microsoft.Windows.UI.Xaml.dll` des Pakets landet nicht in der Ausgabe (nur `Microsoft.Windows.SDK.NET.dll` und
`WinRT.Runtime.dll`, geprüft in der Veröffentlichung mit `-r win-x64`).

### In PDFium enthaltene Fremdbibliotheken

`pdfium.dll` linkt statisch die Fremdbibliotheken aus dem PDFium-Quellbaum (`third_party/`). Die
NuGet-Pakete enthalten den Build **ohne V8 und ohne XFA**. Maßgeblich ist der Ordner `licenses/` des Release-Archivs
zum selben Build (Abschnitt oben); alle enthaltenen Bibliotheken sind permissiv lizenziert:

| Bibliothek | Version / Revision (PDFium `chromium/8244`) | Lizenz |
|---|---|---|
| FreeType | 2.15.0 | FreeType License (FTL, BSD-artig; FreeType ist dual lizenziert FTL/GPLv2, genutzt wird FTL) |
| libjpeg-turbo | `640f254ad0fa` | IJG License, BSD-3-Clause, zlib |
| zlib | `02826dbec8ef` | zlib License |
| Little-CMS (lcms2) | 2.19.1 | MIT |
| OpenJPEG | 2.5.4 | BSD-2-Clause |
| Abseil | `2ff965e713ee` | Apache-2.0 (kein NOTICE) |
| Anti-Grain Geometry | 2.3 | AGG-Lizenz (permissiv, Hinweis behalten) |
| Brotli (Entpacken) | `c4af64aa2d6d` | MIT |
| Dragonbox | `beeeef91cf6f` | Apache-2.0 mit LLVM-Ausnahme oder Boost 1.0 |
| fast_float | `dd25733fc731` | MIT |
| HarfBuzz | `c8f3caa93552` | „Old MIT“ |
| Highway | `2607d3b5b011` | Apache-2.0 (kein NOTICE) |
| ICU | `d3c612f44146` | Unicode License v3 |
| libyuv | 1993 (`8fde69a19036`) | BSD-3-Clause |
| LLVM libc | `a2c6266803b7` | Apache-2.0 mit LLVM-Ausnahme |
| simdutf | `f7356eed293f` | MIT (oder Apache-2.0) |

Bei Weitergabe der Anwendung müssen die Lizenztexte von PDFium und dieser Bibliotheken mitgeliefert werden: Sie liegen
in `licenses/pdfium/` und neben jeder gebauten oder veröffentlichten EXE. Die Hinweise, die FreeType („Portions of this
software are copyright © 2026 The FreeType Project (www.freetype.org). All rights reserved.“) und die IJG-Lizenz („This
software is based in part on the work of the Independent JPEG Group.“) in der Dokumentation verlangen, stehen in
„Über PDF-Viewer“ und in `licenses/README.md`.

## Test-Abhängigkeiten (nur PdfViewer.Tests und PdfViewer.IntegrationTests, werden nicht ausgeliefert)

Stand 2026-12-18 (Dependabot, Gruppe „xunit-testing“): Microsoft.NET.Test.Sdk und die übrigen vstest-Pakete 18.12.0 → 18.13.0,
xunit.runner.visualstudio 4.0.1 → 4.0.2. Lizenzen in den `.nuspec`-Dateien geprüft, unverändert (MIT bzw. Apache-2.0).

| Paket | Version | Lizenz | Link |
|---|---|---|---|
| xunit | 2.9.3 | Apache-2.0 | https://github.com/xunit/xunit |
| xunit.runner.visualstudio | 4.0.2 | Apache-2.0 | https://github.com/xunit/visualstudio.xunit |
| xunit.abstractions | 2.0.3 | Apache-2.0 | https://github.com/xunit/abstractions.xunit |
| xunit.analyzers | 1.18.0 | Apache-2.0 | https://github.com/xunit/xunit.analyzers |
| xunit.assert / xunit.core / xunit.extensibility.* | 2.9.3 | Apache-2.0 | https://github.com/xunit/xunit |
| Microsoft.NET.Test.Sdk | 18.13.0 | MIT | https://github.com/microsoft/vstest |
| Microsoft.TestPlatform.TestHost / ObjectModel | 18.13.0 | MIT | https://github.com/microsoft/vstest |
| Microsoft.CodeCoverage | 18.13.0 | MIT | https://github.com/microsoft/vstest |

`xunit.runner.visualstudio` ist der Test-Adapter, den `dotnet test` braucht. Visual Studio wird dafür nicht benötigt.

## GitHub Actions (nur CI, werden nicht ausgeliefert)

Prüfung 2026-12-17 (Phase U, Entscheidungen 136–141): kein neues NuGet-Paket; `Xunit.SkippableFact` (Ms-PL) wurde
nicht aufgenommen. Die Workflows in `.github/workflows` benutzen:

| Action | Version | Lizenz | Link |
|---|---|---|---|
| actions/checkout | v7 | MIT | https://github.com/actions/checkout |
| actions/setup-dotnet | v6 | MIT | https://github.com/actions/setup-dotnet |
| actions/cache | v6 | MIT | https://github.com/actions/cache |
| actions/upload-artifact | v7 | MIT | https://github.com/actions/upload-artifact |

Dazu im Workflow „Release“ (Phase V, Entscheidung 146) das dotnet-Tool **vpk 1.2.161** (MIT,
https://github.com/velopack/velopack, `.config/dotnet-tools.json`). Ausgeliefert werden davon nur `Update.exe`, Stub und
Setup (Tabelle „Laufzeit-Abhängigkeiten“).

### Testdaten und Prüfwerkzeuge (keine Abhängigkeit, werden nicht ausgeliefert)

Referenzwerte für die Verschlüsselungstests (Entscheidung 132). Übernommen sind nur einzelne Bytewerte, kein Code.

| Quelle | Was | Lizenz | Link |
|---|---|---|---|
| NIST FIPS 180-2 (SHA-256/384/512), FIPS 197 (AES), SP 800-38A (AES-CBC) | Beispielwerte in `EncryptionReferenceTests` | Werke der US-Regierung, in den USA nicht urheberrechtlich geschützt | https://csrc.nist.gov/publications |
| pdf.js, `test/unit/crypto_spec.js` (Stand Dezember 2026, Branch `master`) | Werte von `PDF20Algorithm` und den AES-256-Wörterbüchern von `CipherTransformFactory` (/U, /O, /UE, /OE, /Perms, Dateischlüssel) in `EncryptionReferenceTests` | Apache-2.0, Copyright 2017 Mozilla Foundation (Hinweis im Test) | https://github.com/mozilla/pdf.js |
| qpdf | optionales Prüfwerkzeug für `samples/Verify-Encryption.ps1`; wird weder mitgeliefert noch ins Repository kopiert, die App braucht es nicht | Apache-2.0 | https://github.com/qpdf/qpdf |
| veraPDF | optionales Prüfwerkzeug für `samples/Verify-PdfA.ps1`; wird weder mitgeliefert noch ins Repository kopiert, die App braucht es nicht | GPL-3.0 oder MPL-2.0 (nur als eigenständiges Programm aufgerufen) | https://github.com/veraPDF |

## PDF/A (Entscheidungen 189–192)

Keine neue Abhängigkeit und kein neuer Lizenztext:

- **Farbprofile** (sRGB, CMYK) berechnet `IccProfile` selbst aus Zahlen der Norm und aus den Farben, die PDFium zeigt; eigener Code, MIT.
- **Schriften** werden nicht mitgeliefert. In die Datei des Benutzers kommt die Schrift, mit der PDFium den Text auf seinem Rechner zeichnet, nur mit den benutzten Zeichen und nur, wenn ihr
  Einbettungsrecht (`fsType`) es erlaubt.

## Prüfung der PDFium-Bibliothek

**Ausgewählt: PDFiumCore 157.0.8100** (Dtronix). Ein Paket `Dtronix.PdfiumCore` existiert auf NuGet nicht;
`PDFiumCore` ist das Paket aus dem Repository `Dtronix/PDFiumCore`.

Lizenzprüfung:

- `PDFiumCore.nuspec`: `<license type="expression">Apache-2.0</license>`, Repository-LICENSE: Apache-2.0
- `bblanchon.PDFium.Win32.nuspec`: `<license type="expression">Apache-2.0</license>`
- PDFium `LICENSE`: BSD-3-Clause („Copyright 2014 The PDFium Authors“)

API-Prüfung im echten Paket (`lib/net8.0/PDFiumCore.dll` und `PDFiumCore.xml`; dieselbe Datei nutzt das Projekt seit
der Umstellung auf `net10.0`). Die C#-Namen
lassen den Unterstrich nach dem Präfix weg; sie rufen die gleichnamigen nativen Funktionen auf:

| Benötigte PDFium-Funktion | Methode in PDFiumCore |
|---|---|
| `FPDFText_LoadPage` | `fpdf_text.FPDFTextLoadPage(FpdfPageT)` |
| `FPDFText_ClosePage` | `fpdf_text.FPDFTextClosePage(FpdfTextpageT)` |
| `FPDFText_CountChars` | `fpdf_text.FPDFTextCountChars(FpdfTextpageT)` |
| `FPDFText_GetUnicode` | `fpdf_text.FPDFTextGetUnicode(FpdfTextpageT, int)` |
| `FPDFText_GetCharBox` | `fpdf_text.FPDFTextGetCharBox(FpdfTextpageT, int, ref double ×4)` |
| `FPDFText_GetLooseCharBox` | `fpdf_text.FPDFTextGetLooseCharBox(FpdfTextpageT, int, FS_RECTF_)` |
| `FPDFText_GetCharIndexAtPos` | `fpdf_text.FPDFTextGetCharIndexAtPos(FpdfTextpageT, double, double, double, double)` |
| `FPDFText_GetText` | `fpdf_text.FPDFTextGetText(FpdfTextpageT, int, int, ref ushort)` |
| `FPDFText_IsGenerated` | `fpdf_text.FPDFTextIsGenerated(FpdfTextpageT, int)` |
| `FPDF_RenderPageBitmap` | `fpdfview.FPDF_RenderPageBitmap(...)` |
| `FPDFBitmap_CreateEx` | `fpdfview.FPDFBitmapCreateEx(int, int, int, IntPtr, int)` |
| `FPDF_PageToDevice` | `fpdfview.FPDF_PageToDevice(...)` |
| `FPDF_LoadMemDocument64` | `fpdfview.FPDF_LoadMemDocument64(IntPtr, ulong, string)` |

Ergebnis: Die Text-API ist vollständig vorhanden. Die Lizenzen von Wrapper, Paket und nativer Bibliothek sind permissiv.

## Prüfung der Schreib-Bibliothek (Seiten zusammensetzen und speichern)

**Ausgewählt: PDFium selbst über PDFiumCore 157.0.8100**, also keine neue Abhängigkeit. Benutzte Funktionen, im
echten Paket geprüft:

| PDFium-Funktion | Methode in PDFiumCore |
|---|---|
| `FPDF_CreateNewDocument` | `fpdf_edit.FPDF_CreateNewDocument()` |
| `FPDF_ImportPagesByIndex` | `fpdf_ppo.FPDF_ImportPagesByIndex(FpdfDocumentT, FpdfDocumentT, ref int, ulong, int)` |
| `FPDF_MovePages` | `fpdf_edit.FPDF_MovePages(FpdfDocumentT, ref int, ulong, int)` |
| `FPDFPage_SetRotation` / `GetRotation` | `fpdf_edit.FPDFPageSetRotation(FpdfPageT, int)` / `FPDFPageGetRotation` |
| `FPDF_SaveAsCopy` | `fpdf_save.FPDF_SaveAsCopy(FpdfDocumentT, FPDF_FILEWRITE_, ulong)` |
| `FPDFPage_New`, `FPDFPageObj_CreateTextObj`, `FPDFText_SetText` | Bild-zu-PDF und Test-PDFs |
| `FPDFImageObj_SetBitmap`, `FPDFImageObj_LoadJpegFileInline` | Bild-zu-PDF |
| `FPDFText_GetCharAngle`, `FPDFText_GetFontSize` | Textklassifikation (Phase A) |

Geprüft, nicht aufgenommen: **PDFsharp 6.1.1** (MIT, https://github.com/empira/PDFsharp). Lizenz geeignet. In einem
Wegwerf-Test außerhalb des Repositorys funktionierten Seitenimport, Drehung und eine Quelle mit komprimierten
Objektströmen ebenfalls. Begründung für PDFium: siehe README, Entscheidung 29.

Bilddekodierung (PNG, JPEG, BMP, TIFF, GIF, WebP über den Windows-Codec) nutzt WIC über WPF und damit
Bestandteile von .NET bzw. Windows. Es gibt keine zusätzliche Bibliothek.

Ausgeschlossen: `Windows.Data.Pdf` (keine Textauswahl), MuPDF (AGPL) und alle kommerziellen Bibliotheken
(Syncfusion, Telerik, DevExpress, IronPDF, Aspose, Apryse/PDFTron).
