# Changelog

Alle nennenswerten Änderungen an PDF-Viewer stehen in dieser Datei.

Das Format folgt [Keep a Changelog](https://keepachangelog.com/de/1.1.0/), die Versionsnummern folgen
[Semantic Versioning](https://semver.org/lang/de/). Neue Einträge stehen unter „Unreleased“; der Release-Workflow macht daraus
die nächste Version und den Text des Release (README, „Release veröffentlichen“).

## [Unreleased]

## [1.2.0] - 2026-12-30

### Hinzugefügt

- **Als PDF/A speichern:** Menü → „Als PDF/A speichern …“ schreibt das Dokument mit allen, auch ungespeicherten Änderungen als neue Datei im Format PDF/A-2b, etwa für Behörden
  oder das Archiv. Fehlende Schriften werden eingebettet. Was wegfällt oder sich ändert (Formularfelder, Anhänge, JavaScript …), steht vorher in einer Liste, und Sie können abbrechen.
  Geht es nicht verlustfrei, nennt das Programm den Grund und bietet an, die Seiten als Bilder zu speichern. Jede Datei wird geprüft, bevor sie entsteht; das geöffnete Dokument bleibt unverändert.
- **Kommentare:** Text markieren oder in Scans und Abbildungen einen Bereich aufziehen und mit Strg+M, Rechtsklick oder dem neuen Symbol in der
  Werkzeugleiste einen Kommentar schreiben. Der Text kann fett, kursiv und unterstrichen sein. Ein Symbol am rechten Seitenrand zeigt, wo Kommentare stehen; ein Klick darauf oder
  auf die Stelle öffnet ihn in einer Leiste rechts neben der Seite, mit Name und Zeit, dort lässt er sich ändern und löschen. Ihr Name steht nur dabei, wenn Sie ihn unter Einstellungen → Allgemein eintragen.
  Strg+Umschalt+M springt zum nächsten. Gespeichert wird er so, dass auch Adobe Reader, Edge und andere Programme Markierung und Text zeigen; gedruckt wird
  nur die Markierung.
- **Alle Kommentare auf einen Blick:** F8 oder das Symbol ganz rechts in der Werkzeugleiste zeigt neben der Seite die Liste aller Kommentare des Dokuments. Ein Klick springt
  hin und öffnet den Kommentar. Die Seite wird dafür so weit verkleinert, dass sie ganz zu sehen bleibt.
- **Antworten und Status:** Kommentare lassen sich in der Karte beantworten und als gelöst markieren, auch die aus anderen Programmen. Beides steht in der PDF, wie es das
  Format vorsieht; gelöste Kommentare haben ein graues Symbol mit Haken.
- **Kommentare aus anderen Programmen** werden angezeigt, mit Autor und Datum, auch an Notizen, Unterstrichenem, Formen und Stempeln.
- **Dunkles Design:** Einstellungen → Anzeige → „Erscheinungsbild“ mit „Wie Windows“ (Standard), „Hell“ und „Dunkel“. Der Wechsel wirkt sofort in
  allen Fenstern und Tabs, auch wenn sich der App-Modus von Windows ändert. PDF-Seiten, Miniaturen, Druck und gespeicherte Dateien
  bleiben unverändert. Steht Windows auf „Dunkel“, startet das Programm nach dem Update dunkel.
- **Kontrastdesigns:** Ist in Windows ein Kontrastdesign eingeschaltet, nimmt das Programm dessen Farben an.
- **PDF-Dateien werden abgeschottet gelesen:** Jedes Dokument öffnet ein eigener Leseprozess (`PdfViewer.Worker.exe`), der weder ins Netz noch an
  Ihre Dateien kommt. Nutzt eine präparierte PDF eine Lücke aus, erreicht sie nur diesen Prozess. Das gilt auch beim Speichern, Extrahieren, Einfügen, Ziehen in
  den Explorer, beim Passwortschutz und beim Drucken.
- **Geprüftes Speichern:** Bevor eine gespeicherte Datei die alte ersetzt, wird sie zur Probe geöffnet. Geht beim Schreiben etwas schief, bleibt die alte
  Datei unverändert, Ihre Änderungen bleiben im Tab, und Sie können es erneut versuchen.
- **„Neu laden“ statt Absturz:** Bringt eine beschädigte PDF den Leseprozess zum Absturz, läuft das Programm weiter. Der Tab zeigt die Ursache und
  „Neu laden“; Ihre Änderungen und alle anderen Tabs bleiben erhalten.

### Geändert

- **Voraussetzung ist jetzt Windows 11.** Unter Windows 10 startet das Programm weiterhin, wird dort aber nicht mehr getestet;
  Fehler, die nur unter Windows 10 auftreten, werden nicht mehr behoben. Microsoft unterstützt Windows 10 seit Oktober 2025 nicht mehr.
- **PDFium aktualisiert** (Version 162.0.8244): Die Bibliothek, die PDF-Dateien liest und darstellt, enthält damit die Sicherheitskorrekturen vom Dezember 2026.
- Meldungen und Rückfragen erscheinen im Aussehen des Programms statt als Meldungsfenster von Windows.
- Im Task-Manager erscheint je offenem Dokument ein „PDF-Viewer Leseprozess“. Er endet mit dem Schließen des Tabs; beim Speichern und Drucken läuft kurz ein weiterer.
  Öffnen und Speichern dauern dadurch rund eine Zehntelsekunde länger.
- **Drucken schreibt keine Zwischendatei mehr** in den Temp-Ordner. Geht beim Drucken etwas schief, wird der ganze Auftrag zurückgenommen, eine Meldung nennt die
  Ursache, und Sie können es sofort erneut versuchen.
- Textmarker und andere transparente Bereiche werden in voller Auflösung des Druckers gedruckt statt mit höchstens 300 dpi.
- Ausgewählte Eingabefelder haben keinen blauen Balken mehr, die Seitenvorschau in der Seitenleiste keinen gestrichelten Rahmen.
- „Datei öffnen“ im leeren Fenster ist nicht mehr blau, sondern neutral wie die anderen Schaltflächen.

### Behoben

- **Markierungen aus anderen Programmen bleiben beim Speichern, wie sie sind.** Bisher verloren sie auf jeder angezeigten Seite Kommentar, Autor, Datum und
  Deckkraft. Versteckte Markierungen werden nicht mehr sichtbar, gesperrte lassen sich nicht mehr ändern.
- Strg+W und das × eines Tabs verwerfen ein gerade begonnenes Textfeld nicht mehr ohne Rückfrage.
- **Paragrafenzeichen in Scans:** „§“ und „§§“ erscheinen in gescannten Seiten mit Textebene nicht mehr als „S“, „SS“, „5“ oder
  Lücke. Markieren, Kopieren und Suchen liefern das richtige Zeichen, die Suche nach „§ 433“ findet die Stelle. Angaben wie
  „SS 2026“ und „S. 12“ bleiben, wie sie sind; im Zweifel ändert das Programm nichts. Die PDF-Datei wird nicht verändert.
- Eine ungültige Internetadresse in einer PDF macht nicht mehr alle Links ihrer Seite unbrauchbar.
- Das Programm reagiert wieder, wenn ein anderes Programm die Zwischenablage gerade belegt oder Windows gesperrt ist. Vorher konnte
  das Fenster so lange stehen bleiben.
- **Schrift in Textfeldern:** Sie sieht in der Ansicht jetzt bei jedem Zoom glatt und gleichmäßig aus, auch während der Eingabe. Vorher war sie ausgefranst,
  vor allem herausgezoomt. Umbruch, gespeicherte Dateien und Ausdrucke sind unverändert.
- **Miniaturen in einer schmalen Seitenleiste** werden kleiner statt abgeschnitten, mit passender Seitenzahl und passendem Rahmen. Beim Ziehen der Trennlinie bleibt
  dieselbe Seite oben, nach dem Verbreitern sind sie wieder so groß wie eingestellt.

## [1.1.3] - 2026-12-21

### Hinzugefügt

- **Fenster bei neuen Updates:** Ist ein Update heruntergeladen, fragt ein Fenster „Beenden und jetzt updaten“ oder
  „Später erinnern“. Es wartet, bis nichts ungespeichert ist und gerade niemand tippt. „Beenden und jetzt updaten“ schließt
  PDF-Viewer, installiert das Update und startet neu.

### Geändert

- Nach „Später erinnern“ wird das Update nicht mehr von selbst beim Beenden installiert. Es bleibt unten rechts in der
  Statusleiste („Jetzt neu starten“), und beim nächsten Start erscheint das Fenster wieder.

## [1.1.2] - 2026-12-21

### Hinzugefügt

- **Lizenzbedingungen beim ersten Start:** PDF-Viewer zeigt beim ersten Start die Lizenzbedingungen, auch für die enthaltene
  Microsoft-Datei (Windows SDK, für die Texterkennung). Das Programm startet erst, wenn Sie das Häkchen setzen und
  „Zustimmen und starten“ wählen; „Ablehnen und beenden“ beendet es. Die Frage kommt einmal je Windows-Benutzer und erneut
  nur, wenn sich die Bedingungen ändern.

## [1.1.1] - 2026-12-20

### Geändert

- „Über PDF-Viewer“ und „Lizenzen von Drittanbietern“ nennen jetzt alle enthaltenen Komponenten mit ihren Lizenztexten,
  auch .NET und die Bibliotheken im Installer. Neu ist der Hinweis, dass für eine enthaltene Microsoft-Datei
  (Windows SDK, für die Texterkennung) die Lizenzbedingungen von Microsoft gelten.

## [1.1.0] - 2026-12-18

### Hinzugefügt

- **Installer:** Jedes Release hat jetzt `PDF-Viewer-win-Setup.exe`. Das Setup installiert PDF-Viewer ohne
  Administratorrechte für den angemeldeten Benutzer nach `%LOCALAPPDATA%\PDF-Viewer`, legt einen Eintrag im Startmenü an
  und trägt das Programm unter Windows-Einstellungen → Apps ein, wo es sich wieder deinstallieren lässt. Fehlt die
  .NET 10 Desktop Runtime, installiert das Setup sie mit (dafür fragt Windows einmal nach Administratorrechten).
  Einstellungen, Suchindex und Log bleiben bei Update und Deinstallation erhalten. Das Setup ist nicht signiert: Windows
  SmartScreen warnt beim ersten Start („Weitere Informationen“ → „Trotzdem ausführen“).
- **PDF-Viewer als Standard-App:** Nach der Installation erscheint PDF-Viewer unter Windows-Einstellungen → Apps →
  Standard-Apps für `.pdf` und im Explorer unter „Öffnen mit“. Als Standard gewählt, öffnet ein Doppelklick PDFs direkt, bei
  laufendem Programm im vorhandenen Fenster. Der bisherige Standard ändert sich nicht von selbst. Bei der Deinstallation
  verschwinden die Einträge wieder. Das ZIP meldet sich nicht bei Windows an.
- **Automatische Updates:** Die installierte Version sucht im Hintergrund bei GitHub nach neuen Versionen und lädt sie
  herunter. Installiert wird beim Beenden, nach der gewohnten Rückfrage zu ungespeicherten Dokumenten. Die Statusleiste
  zeigt „Update wird heruntergeladen“ und „Update bereit, wird beim Beenden installiert“; solange nichts ungespeichert ist
  oder läuft, auch „Jetzt neu starten“. Übertragen wird nur die Anfrage selbst, ohne Kennung.
- **Einstellung „Automatisch nach Updates suchen“** (Allgemein, Standard an) und die Schaltfläche „Jetzt nach Updates
  suchen“, die auch bei ausgeschalteter Automatik funktioniert.
- Das ZIP zum Entpacken ohne Installation gibt es weiterhin; es verhält sich wie bisher.
- **Lizenzen in der App:** „Über PDF-Viewer“ zeigt die Pflichthinweise von FreeType und der Independent JPEG Group und
  öffnet unter „Lizenzen von Drittanbietern“ die Originaltexte aller mitgelieferten Komponenten (PDFium und seine
  Bibliotheken, PDFiumCore, pdfium-binaries, C#/WinRT, Windows-SDK-Lizenz) mit „Lizenzordner öffnen“.
- **Ordner `licenses`** mit diesen Texten neben der Programmdatei, bei jedem Build und jeder Veröffentlichung.
- **Schutz vor übergroßen Bildern:** Bilder über 100 Megapixel und mehrseitige TIFFs mit mehr als 500 Seiten werden
  vor dem Dekodieren mit einer verständlichen Meldung abgelehnt, statt den Speicher zu füllen und das Programm mit allen
  Tabs zu beenden. Sehr große Importe (mehr als 250 Megapixel zusammen) fragen vorher und nennen den Speicherbedarf.
  Gilt für Öffnen, Einfügen, Drag & Drop und die Zwischenablage.
- **Schutz vor übergroßen PDFs:** PDFs über 4 GB, mit mehr als einer Million Seiten oder mit Seiten über 200.000 pt
  (rund 70 m) werden abgelehnt. Vor PDFs ab 512 MB, mit mehr als 100.000 Seiten oder mit Seiten außerhalb des
  PDF-Formats (über 14.400 pt oder unter 1 pt) fragt das Programm; „Nein“ lässt alle Tabs unverändert.

### Geändert

- **Schlüssel nach Gebrauch überschrieben:** Beim Verschlüsseln und Öffnen geschützter PDFs werden Dateischlüssel,
  Zwischenschlüssel, Rechenpuffer und Passwort-Bytes nach Gebrauch mit Nullen überschrieben, auch wenn ein Fehler
  auftritt (Grenzen: README, Entscheidung 133).
- **Geschützte PDFs bleiben geschützt:** Strg+S speichert eine passwortgeschützte Datei wieder mit Passwortschutz
  (AES-256, mit dem Passwort, mit dem sie geöffnet wurde), statt den Schutz nach einer Rückfrage zu entfernen.
  „Speichern unter“ und „Seiten extrahieren“ bieten bei geschützten Dokumenten die Wahl „Mit Passwort geschützt
  speichern“ (Vorgabe) oder „Ohne Passwortschutz speichern“. Ohne Passwortschutz geht nur mit Besitzer-Rechten; wurde
  die Datei nur mit dem Benutzer-Passwort geöffnet, wird vorher das Besitzer-Passwort verlangt, wie bei
  „Passwortschutz entfernen“.
- Seiten eines geschützten Dokuments, die in den Explorer gezogen werden, sind ebenfalls mit dem Passwort geschützt.
  Ohne Besitzer-Rechte lassen sie sich nicht herausziehen (Hinweis auf „Seiten extrahieren“).
- Die Zeichentabelle (Umschalt+F4) eines geschützten Dokuments wird nur mit Besitzer-Rechten und nach Rückfrage
  gespeichert.
- Für geschützte Dokumente liegt nichts Lesbares mehr im Temp-Ordner: Die Druckdatei ist verschlüsselt (zufälliges
  Einmal-Passwort, nur im Speicher). In den Explorer gezogene Seiten werden nach dem Ziehen gelöscht, spätestens beim
  Schließen des Dokuments, statt erst beim Programmende.
- **Log ohne Inhalte** (`%TEMP%\PdfViewer.log`): Die veröffentlichte Version schreibt nur noch Warnungen und Fehler, ohne
  Suchbegriffe, ohne Seitentext (auch nicht mit F4) und Pfade nur als Dateiname; passwortgeschützte Dokumente erscheinen
  nur als „protected document #N“. Das Log wird ab 1 MB gedreht (höchstens drei Dateien), schreibt im Hintergrund und
  bremst die Oberfläche nicht mehr; mehrere gleichzeitig laufende Programme teilen sich die Datei. Logs älterer
  Versionen und deren Nebendateien `<GUID>PdfViewer.log` werden beim ersten Start einmal gelöscht. Der Debug-Build
  schreibt in eine eigene Datei `PdfViewer.debug.log`; Log-Dateien, in die ein Debug-Build geschrieben hat, löscht die
  veröffentlichte Version beim Start.
- **Zuletzt geöffnete Dateien:** `settings.json` merkt sich offene Dateien nur noch, wenn „Beim Start die zuletzt
  geöffneten Dateien wieder öffnen“ eingeschaltet ist; ist die Option aus, verschwinden früher gespeicherte Pfade beim
  nächsten Speichern. Passwortgeschützte Dateien werden nie gespeichert.
- **Diagnose nur im Debug-Build:** Die veröffentlichte Version enthält keinen Test- und Diagnosecode mehr und ignoriert
  `--uitest`, `--selftest`, `--searchbench` und `--loadprobe` (normaler Start); `PDFVIEWER_INPUT_LOG` und `PDFVIEWER_DROP_LOG`
  wirken nur noch im Debug-Build.
- Build und Veröffentlichung enthalten nur noch die Windows-Fassungen von PDFium; die Linux- und macOS-Bibliotheken
  (rund 107 MB) entfallen.
- Bilder aus der Zwischenablage und aus anderen Programmen hineingezogene Bilddaten werden im Hintergrund verarbeitet;
  die Oberfläche hängt dabei nicht mehr.
- Eine geöffnete PDF liegt nur noch einmal im Arbeitsspeicher (vorher kurzzeitig doppelt); eine 600-MB-Datei braucht
  rund 600 statt 1200 MB.
- Copyright-Inhaber in „Über PDF-Viewer“, den Dateieigenschaften und `LICENSE` ist jetzt der GitHub-Benutzername
  „mori9ge“ (MIT-Lizenz unverändert).

### Behoben

- **Fehler im Hintergrund gehen nicht mehr verloren:** Scheitert eine Arbeit, auf die niemand wartet (Öffnen,
  Speichern über Befehle, Suchindex laden und speichern, Tabs schließen, Aufräumen u. a.), steht der Fehler jetzt im
  Log, statt spurlos zu verschwinden; Abbrüche schreiben nichts. Das Programm läuft weiter wie bisher. Das
  Release-Log nennt dabei nur Fehlerart und bereinigte Meldung (ohne Verzeichnisse, ohne Stacktrace).
- **„Passwort anzeigen“ beim Schützen:** Beide Passwortzeilen bleiben stehen und behalten ihre Eingabe. Vorher
  verschwand die Zeile „Passwort bestätigen“, ihre Eingabe ging beim Ausblenden verloren, und das Passwortfeld zeigte
  danach weiter Klartext.
- **Lange Passwörter werden nicht mehr still gekürzt:** Beim Schützen zählt die Länge in Bytes (UTF-8; Umlaute und ß
  2, € 3, Emoji 4). Über 127 Bytes meldet „Mit Passwort schützen“ „Das Passwort ist zu lang …“ mit der Grenze und
  speichert nichts; vorher wurde auf 127 Bytes gekürzt. Wurde eine Datei mit einem längeren Passwort geöffnet, fragt
  geschütztes Speichern nach einem neuen Passwort. Beim Öffnen sagt der Passwortdialog, dass nach dem PDF-Standard
  nur die ersten 127 Bytes zählen.
- Dateien, die andere Programme nach dem PDF-Standard mit einem Passwort über 127 Bytes geschützt haben, öffnen jetzt
  mit dem ganzen Passwort; ebenso Passwörter, die der Standard vereinheitlicht (z. B. mit weichem Trennzeichen oder
  zerlegtem Umlaut). Solche Passwörter ließen sich vorher auch beim Schützen nicht verwenden (die Prüfung nach dem
  Verschlüsseln schlug fehl).
- Ein mit dem Benutzer-Passwort geöffnetes Dokument ließ sich über Strg+S und „Ja“ ohne Besitzer-Passwort ungeschützt
  speichern; „Seiten extrahieren“ und Ziehen schrieben geschützte Seiten ohne Warnung ungeschützt.
- In ein anderes Fenster gezogene Seiten eines geschützten Dokuments wurden dort zu einer ungeschützten Quelle.
- Das Aufräumen des Temp-Ordners folgte Junctions und löschte dabei Dateien im Ziel der Junction (auch
  schreibgeschützte). Junctions und symbolische Links werden jetzt übersprungen; ist der Temp-Ordner selbst ein Link,
  wird nichts gelöscht.
- Seiten mit riesiger MediaBox führten zu Überläufen beim Rendern (leere Kacheln) und zu falschen Textpositionen.
- Eine beschädigte oder übergroße Einstellungsdatei bzw. ein beschädigter gespeicherter Suchindex konnten beim Start bzw.
  beim Öffnen sehr viel Speicher anfordern; sie werden jetzt verworfen. Beim Start werden höchstens 100 zuletzt
  geöffnete Dateien wiederhergestellt.

## [1.0.0] - 2026-12-01

Erste Version mit Versionsnummer. Sie fasst alles zusammen, was bis hierhin entstanden ist (README, Entscheidungen
1–105).

### Hinzugefügt

- **Anzeige:** virtualisierte, kachelbasierte Rendering-Pipeline mit PDFium, flüssig auch bei 1000+ Seiten; sofortiger
  Zoom (Strg+Mausrad, Pinch, Werkzeugleiste) ohne weiße Flächen; scharf bei jeder Anzeigeskalierung (PerMonitorV2);
  weiches Scrollen mit einstellbarer Geschwindigkeit, Präzisions-Touchpads, waagerechtes Scrollen (Touchpad, Kipprad,
  Umschalt+Rad, Pfeiltasten).
- **Text:** Auswahl per Maus, Tastatur und Kontextmenü, seitenübergreifend, auf gedrehten Seiten und mit CropBox;
  robuste Auswahl bei Wasserzeichen, Logos und Randtext; Absätze beim Kopieren; mehrspaltiger Text wird Spalte für
  Spalte gelesen, markiert und kopiert.
- **OCR:** Gescannte Seiten mit OCR-Textebene werden mit der eingebauten Windows-OCR neu gelesen und lassen sich ohne
  Lücken markieren, kopieren und durchsuchen.
- **Suche:** schwebendes Such-Panel (Strg+F) mit Suche beim Tippen, Zähler, Groß-/Kleinschreibung und normalisierten
  Ligaturen und Zeilenumbrüchen; Suchindex im Hintergrund; Treffer wie ein Textmarker, der Text bleibt scharf.
- **Seitenleiste:** Miniaturen in drei Größen mit Mehrfachauswahl oder das Inhaltsverzeichnis der PDF als Baum.
- **Seiten bearbeiten** ohne Änderung der Quelldateien: umsortieren (auch per Drag & Drop), einfügen (PDF und Bilder,
  auch aus dem Explorer und der Zwischenablage), löschen, drehen, extrahieren; Rückgängig/Wiederherstellen.
- **Speichern:** Speichern (atomar) und Speichern unter; markierte Seiten auf Desktop oder Explorer ziehen erzeugt dort
  ein neues PDF.
- **Annotationen:** Textmarker in sechs Farben, Freihandzeichnen mit Stift und Radierer, Text-Boxen (FreeText);
  gespeichert als echte PDF-Annotationen, sichtbar in Edge, Chrome und Acrobat, vorhandene weiter bearbeitbar.
- **Formulare** (AcroForm) ausfüllen mit Tab-Reihenfolge, Rückgängig und „Formular zurücksetzen“; beim Speichern
  ausfüllbar lassen oder einbrennen.
- **Drucken** des aktuellen, auch ungespeicherten Stands mit Vorschau: Bereiche, Kopien, Papier, Duplex, Graustufen,
  Skalierung, mehrere Seiten pro Blatt, Anmerkungen an/aus; im Hintergrund und abbrechbar.
- **Mehrere Dokumente** in Tabs und Fenstern: Tabs umsortieren, herausziehen und in andere Fenster ziehen, ganze
  Fenster an eine andere Tab-Leiste andocken; Einzelinstanz, zuletzt geöffnete Dateien beim Start.
- **Links:** http/https nach Rückfrage im Standardbrowser, andere Linktypen nie; interne Sprünge mit Alt+← zurück; Links
  bleiben beim Speichern erhalten.
- **Passwortschutz:** passwortgeschützte PDFs öffnen (RC4, AES-128, AES-256), Schutz entfernen, mit Passwort schützen
  (AES-256).
- **Oberfläche:** ruhiges Fluent-Aussehen aus zentralen Design-Tokens, Kontrast nach WCAG AA, Werkzeugleiste mit
  Symbolen und Überlauf, Einstellungsfenster, eigenes Programmsymbol.
- **Über PDF-Viewer** im Menü: Name, Version, Copyright, Lizenz.
- **Lizenz:** eigener Code unter der MIT-Lizenz (`LICENSE`); Abhängigkeiten in `THIRD-PARTY-LICENSES.md`.
- **Plattform:** .NET 10 LTS, Windows 10 (ab 1809) und Windows 11.

[Unreleased]: https://github.com/mori9ge/PDF-Viewer/compare/v1.2.0...HEAD
[1.2.0]: https://github.com/mori9ge/PDF-Viewer/releases/tag/v1.2.0
[1.1.3]: https://github.com/mori9ge/PDF-Viewer/releases/tag/v1.1.3
[1.1.2]: https://github.com/mori9ge/PDF-Viewer/releases/tag/v1.1.2
[1.1.1]: https://github.com/mori9ge/PDF-Viewer/releases/tag/v1.1.1
[1.1.0]: https://github.com/mori9ge/PDF-Viewer/releases/tag/v1.1.0
[1.0.0]: https://github.com/mori9ge/PDF-Viewer/releases/tag/v1.0.0
