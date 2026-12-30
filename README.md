# PDF-Viewer

Performanter PDF-Viewer für Windows 11 (WPF, .NET 10 LTS) mit einer selbst entwickelten, kachelbasierten
Rendering-Pipeline und Textauswahl. Gerendert und Text extrahiert wird mit PDFium (BSD-3/Apache-2.0)
über den Wrapper PDFiumCore (Apache-2.0). Alle Abhängigkeiten sind kostenlos und permissiv lizenziert. Einzige
dokumentierte Ausnahme ist die Windows-SDK-Projektion für die eingebaute Windows-OCR (Entscheidung 33), siehe
[THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md). Die Originaltexte aller mitgelieferten Lizenzen liegen in
[licenses/](licenses/README.md) und werden mit dem Programm ausgeliefert (Entscheidung 106).

Voraussetzung ist Windows 11 (x64) mit der .NET 10 Desktop Runtime; das Setup installiert sie bei Bedarf mit (Entscheidung 170).
Änderungen je Version stehen in [CHANGELOG.md](CHANGELOG.md). Der eigene Code steht unter der
[MIT-Lizenz](LICENSE).

## Funktionen

- Virtualisierte Ansicht: Gezeichnet werden nur die sichtbaren Kacheln (256–512 px). Auch Dokumente mit 1000+ Seiten
  bleiben flüssig.
- Sofortiger Zoom (Strg+Mausrad, Pinch, Toolbar): Die nächste Darstellung zeigt bereits skalierte Kacheln, scharfe
  Kacheln werden im Hintergrund nachgeladen. Es blitzen nie weiße Flächen auf (Vorschaukacheln + Fallback).
- Textauswahl per Maus mit I-Beam-Cursor, Ziehen mit Autoscroll, Umschalt+Klick, Doppelklick (Wort),
  Dreifachklick (Zeile), Strg+A (ganzes Dokument), Strg+C, Kontextmenü, Esc. Die Auswahl funktioniert
  seitenübergreifend, auf gedrehten Seiten und auf Seiten mit CropBox.
- Volltextsuche im schwebenden Such-Panel (Strg+F oder Lupe rechts in der Werkzeugleiste): Suche beim Tippen ohne Enter, Zähler
  „3 / 27“, Groß-/Kleinschreibung („Aa“, Alt+G), Ligaturen und Zeilenumbrüche normalisiert, Enter/F3 und Umschalt+Enter/Umschalt+F3,
  Esc (Abschnitt „Suche“).
- DPI-Awareness (PerMonitorV2): Beim Monitorwechsel wird scharf neu gerendert.
- Schutz vor übergroßen und präparierten Dateien: Pixelmaße, Seitenzahl, Seitenmaße und Dateigröße werden vor dem
  Entpacken geprüft; zu große Dateien werden mit Meldung abgelehnt, ungewöhnlich große erst nach Rückfrage geöffnet
  (Abschnitt „Große und präparierte Dateien“).
- Passwortgeschützte PDFs (RC4, AES-128, AES-256): Passwortdialog beim Öffnen, Passwortschutz entfernen, mit Passwort
  schützen (AES-256, Abschnitt „Passwortschutz“); Speichern, Extrahieren und Ziehen bleiben standardmäßig geschützt,
  ungeschützt nur mit Besitzer-Rechten. Fehlerbehandlung für defekte und nicht lesbare Dateien. Seiten ohne
  Textebene (Scans) funktionieren, bieten aber keine Auswahl.
- Robuste Textauswahl auf Seiten mit Wasserzeichen, Logos, gedrehtem Randtext und doppelt gezeichneten Zeichen
  (Klassifikation pro Zeichen, eigene Textströme je Orientierung, Entscheidungen 23/24).
- Gescannte Seiten mit OCR-Textebene: Die eingebaute Windows-OCR liest die Seite neu und ersetzt die meist
  lückenhafte und fehlerhafte Textebene der Datei. Die ganze Seite lässt sich ohne Lücken markieren und kopieren
  (Entscheidung 33). Paragrafenzeichen, die Texterkennungen als „S“, „SS“ oder „5“ lesen oder auslassen, stellt die App wieder her
  (Entscheidungen 158, 159).
- Mehrspaltiger Text (Zeitungsspalten, Tabellen mit Fließtext in schmalen Spalten): Auswahl und Kopieren folgen den
  Spalten, Spalte für Spalte von oben nach unten (Entscheidung 102).
- Seitenleiste (F9) mit virtualisierten Miniaturen in drei Größen oder dem Inhaltsverzeichnis der PDF (Umschalter oben in
  der Leiste oder Menü → „Anzeige“,
  aufklappbarer Baum, Klick springt), Hervorhebung der aktuellen Seite und
  Mehrfachauswahl (Klick, Strg, Umschalt, Strg+A).
- Bearbeiten ohne Änderung der Quelldateien: Seiten umsortieren (auch per Drag & Drop), einfügen (PDF und Bilder),
  löschen, drehen; Rückgängig/Wiederholen.
- Speichern (Strg+S, atomarer Austausch) und Speichern unter; Seiten extrahieren; markierte Seiten auf Desktop oder
  Explorer ziehen erzeugt dort ein neues PDF.
- Seiten drehen per Split-Button, Tasten und Kontextmenü (einzeln, Auswahl, alle, 180°), ohne Rastern; die gelesene
  Seite bleibt an ihrer Stelle.
- Textmarker in sechs Farben (Multiplikation: schwarzer Text bleibt scharf und schwarz) und Freihandzeichnen mit Stift
  und Radierer. Gespeichert als echte PDF-Annotationen, die auch Edge, Chrome und Acrobat zeigen; vorhandene Markierungen
  und Striche einer Datei lassen sich bearbeiten.
- Kommentare an markiertem Text oder an einem aufgezogenen Bereich (Scans, Abbildungen): schreiben, lesen, ändern, löschen in einer
  Karte neben der Stelle. Gespeichert als normale PDF-Annotation; Kommentare anderer Programme werden angezeigt und bleiben erhalten
  (Abschnitt „Kommentare“).
- Formulare ausfüllen (Text, mehrzeilig, Kamm, Passwort, Checkbox, Optionsfelder, Combobox, Listbox) mit Tab-Reihenfolge,
  Rückgängig und „Formular zurücksetzen“; beim Speichern bleibt das Formular ausfüllbar, wo das zuverlässig geht,
  sonst werden die Werte eingebrannt.
- Text-Boxen (FreeText) aufziehen, schreiben, verschieben, in Größe, Farbe, Schnitt und Ausrichtung ändern; sichtbar in
  Edge, Chrome und Acrobat und nach dem Neuladen weiter bearbeitbar.
- „Als PDF/A speichern“ (PDF/A-2b) zum Einreichen und Archivieren: zeigt vorher, was entfernt oder geändert wird, prüft das Ergebnis und bietet
  notfalls Seiten als Bilder an (Abschnitt „PDF/A“).
- Einstellbare Mausrad-Geschwindigkeit für Hauptansicht und Leiste, weiches Scrollen, Präzisions-Touchpads.
- Drucken (Strg+P) des aktuellen, auch ungespeicherten Bearbeitungsstands mit Vorschau: Bereiche, ungerade/gerade,
  umgekehrt, Kopien, Sortieren, Papier, Ausrichtung pro Seite, Duplex, Graustufen, Skalierung, mehrere Seiten pro Blatt,
  Anmerkungen an/aus. Scharfe Vektorausgabe über PDFium, Textmarker bleiben auf Papier Hintergrund; der Druck läuft im
  Hintergrund und lässt sich abbrechen.
- Mehrere Dokumente gleichzeitig in Tabs (eigene Tab-Leiste mit Dirty-Marker, Ziehen, Überlauf, Strg+Tab, Strg+W),
  auch in mehreren Fenstern; jeder Tab behält Ansicht, Auswahl, Suche, Undo, Annotationen, Formularwerte und
  Seitenliste getrennt. Tabs lassen sich wie in Chrome umsortieren, in ein eigenes Fenster herausziehen und in andere
  Fenster ziehen, mit allem, was sie enthalten; ein ganzes Fenster, an der Titelleiste auf die Tab-Leiste eines anderen
  gezogen, gibt dort alle Tabs ab (Strg verhindert es; Abschnitt „Tabs und Fenster“). Kopfzeile mit Menü (Datei öffnen, Drucken, Speichern, Speichern unter, Einstellungen, Über PDF-Viewer),
  Einstellungsfenster mit den Kategorien „Allgemein“, „Anzeige“, „Suche“ und „Links“, „Neuem Tab“ oder „Neuem Fenster“, zuletzt
  geöffnete Dateien beim Start, Einzelinstanz (Abschnitt „Mehrere Dokumente“).
- Anklickbare Links (Abschnitt „Links“): http/https nach Rückfrage im Standardbrowser, alle anderen Linktypen werden aus
  Sicherheitsgründen nie geöffnet; Inhaltsverzeichnisse und Querverweise springen innerhalb des Dokuments (Alt+←
  zurück); Links bleiben beim Speichern, Umsortieren und Drehen erhalten.
- Ruhige, einheitliche Oberfläche nach Windows 11 (Fluent): zentrale Design-Tokens für Farben, Schrift, Abstände und
  Radien, gleicher Aufbau aller Dialoge, Kontrast nach WCAG AA, scharf bei jeder Skalierung (Abschnitt „Gestaltung“).
- Helles und dunkles Design, umschaltbar im Betrieb oder wie Windows; Kontrastdesigns von Windows haben Vorrang (Entscheidungen 160–162).
- „Über PDF-Viewer“ mit Version, Copyright, den Pflichthinweisen (FreeType, IJG, vbAccelerator, Windows SDK) und den Originaltexten aller
  Lizenzen von Drittanbietern in der App (Entscheidung 106).
- Installer ohne Administratorrechte (`PDF-Viewer-win-Setup.exe` an jedem Release, Velopack): Installation für den
  Benutzer, Eintrag im Startmenü, wählbar als Standard-App für PDF-Dateien, Deinstallation über die
  Windows-Einstellungen (Entscheidungen 143–149, „Release veröffentlichen“). Das ZIP läuft weiter ohne Installation.
- Automatische Updates der installierten Version (Entscheidungen 150–152, „Updates“): Suche und Download im Hintergrund,
  dann ein Fenster „Beenden und jetzt updaten“ oder „Später erinnern“ (Entscheidung 157), nie während ungespeicherter
  Arbeit; abschaltbar.
- Debug-Overlay (F12), Textdiagnose (F4) und Performance-Log.

## Architektur

```
┌──────────────────────────────── PdfViewer.App (WPF) ──────────────────────────────────────┐
│ App: SettingsService (eine AppSettings-Instanz) · InstanceChannel (Einzelinstanz, Named Pipe)│
│ Theme: DesignTokens (Farben, Schrift, Abstände, Radien) · ThemeResources (Schlüssel) ·       │
│   Controls.xaml (Stile) · DialogLayout (gemeinsamer Dialogaufbau) · ConfirmDialog (Ja/Nein) │
│ MainWindow 1..n (+ Partials Tabs · Windows · Sidebar · Editing · Rotation · Annotations · Pen│
│   · Insert · Saving · DragDrop · ContextMenu · Settings · Forms · TextBoxes · Printing · PrintJob│
│   · Search: Such-Popup mit SearchController aus dem Core · Links: Rückfrage, Öffnen, Alt+←)    │
│   Links: LinkOpenDialog (Rückfrage) · ShellLinkLauncher (Process.Start, nur geprüfte Uri)     │
│   Kopfzeile (Menü-Button, TabStrip), Toolbar, Statusleiste mit Speicher-Fortschritt, Dialoge  │
│   (Passwort, ungespeicherte Änderungen mit Liste), SettingsWindow, ColorSwatches             │
│   ProtectionDialog (geschützt/ohne Schutz) · OutputSecurity · DragExportCleanup (Q3/Q4)      │
│   AboutDialog (AppInfo, Pflichthinweise) · LicensesWindow (Texte aus licenses/ neben der EXE) │
│   TabManager<DocumentSession> (Core) · SessionFactory · TabDialogService                     │
│   Tabs ziehen: TabStrip.Drag · TabDragOperation (eine Geste) · MainWindow.TabDrag (Abreißen, │
│     Einfügen) · NativeWindows (GetCursorPos, SetWindowPos, EnumWindows, DPI pro Fenster)      │
│   Fenster andocken: WindowMoveDocking (Hook auf die Verschiebeschleife) · TabStrip.Dock      │
│     (Platzhalter, Hinweis) · MainWindow.WindowDock (MoveAllTabsTo, auch für J5.2-Einfügen)  │
│   ├─ ThumbnailPanel : FrameworkElement, IScrollInfo (Seitenleiste, virtualisiert)            │
│   │     Partials: Rendering · Interaction · Selection · DragDrop; PageDragData, DragPreview   │
│   └─ PdfCanvas : FrameworkElement, IScrollInfo (Hauptansicht)                                │
│         Partials: Selection · Search · Input · HorizontalScroll (WM_MOUSEHWHEEL) · Annotations │
│         · Links (Hit-Test, Hand, Tooltip, Klick gegen Ziehen, Kontextmenü, Sprung)            │
│         · Forms · TextBoxes · Debug (F12)                                                     │
│         · TextDebug (F4); WheelScroller · AnnotationVisuals · TextBoxVisuals (Glyphenpfade)    │
│ DocumentSession : DocumentSessionBase (pro Dokument, wird als Ganzes verworfen)              │
│   PdfiumSources · TileScheduler · ThumbnailScheduler · PageTextCache · PerfCounters          │
│ ViewerResources.Shared: TileCache · ThumbnailCache · Text-Speicher (ein Limit für alle Tabs)  │
│ Documents: ImageImporter (WIC → PDF) · SourceLoader · DragExport · DocumentSaver             │
│ Große Dateien: MainWindow.Limits (Rückfrage, Meldung) · RawImageData/DroppedItems (Zwischen-  │
│   ablage, Drop: Bytes kopieren, Maße im Hintergrund) · LoadProbe (--loadprobe)              │
│ Ocr: OcrTextProvider (Lücken in Scan-Textebenen füllen) · WindowsOcr (Windows.Media.Ocr)     │
│ Printing: PrintDialogWindow · PrintPreviewControl · PrintPreviewRenderer · PrinterCatalog       │
│   · PrintDevMode · PrintJob · PrintJobRunner (STA, PrintDocument) · PrintProgressWindow         │
│   · RecordingPlayer (geprüfte Seite auf den Drucker) · PrintErrors · GdiNative                  │
└────────────────────────────────────────────────────────────────────────────────────────────┘
┌──────────────────── PdfViewer.Worker (eigener Prozess je Dokument, ohne WPF) ───────────────┐
│ WorkerHost: liest Aufträge aus einer Pipe, PDFium auf einem Thread, Antworten in die andere │
│   LPAC ohne Fähigkeiten · Job Object · eigener Desktop · keine Kindprozesse (Entscheidung 166) │
│ AssemblyWork (Seiten zusammensetzen) · PrintDocument (Seiten eines Druckauftrags zeichnen)   │
└────────────────────────────────────────────────────────────────────────────────────────────┘
      ▲ zwei anonyme Pipes, gemeinsamer Speicher (Datei nur lesbar, Kacheln)
┌──────────────────────────── PdfViewer.Pdfium (ohne WPF) ───────────────────────────────────┐
│ ISourceDocument: SandboxedDocument (Dateien des Benutzers) oder PdfiumDocument (hier)       │
│ Sandbox: SandboxedDocument · WorkerConnection · WorkerPool · WorkerLauncher · SandboxedProcess │
│   · AppContainer · WorkerFiles (Leserecht oder Kopie) · SharedMemory · BitmapBuffers          │
│ PdfiumDocument (Rendern + FFLDraw, Text, Drehung, Annotationen übernehmen, Formular-Umgebung)│
│ PdfiumSources : IPageSource, IAnnotationSource · PdfiumAnnotations (Highlight/Ink/FreeText)  │
│ PdfiumForms (Felder lesen, Werte setzen) · PdfiumGlyphOutlines · PdfiumFlattener             │
│ PdfiumLinks (Link-Annotationen, Text-URLs, Ziele) · PdfiumSources : IPageLinkProvider        │
│ NativeMethods (direkte pdfium.dll-Aufrufe: Ink/AP, FPDF_RenderPage auf HDC, CustomDocument)   │
│ SandboxedAssembly (Schreiben) · SandboxedPrint (Drucken): je Vorgang ein Worker · TileRenderMode │
│ GetRawPageText (Zeichen ohne Layout) · SearchBenchmark / ProfilePageText (Suchmessung)        │
│ PdfiumAssembler : IPdfAssembler (auch aus Arbeitskopie) · PdfiumPdfBuilder · PdfiumStreamWriter│
│   └─ PdfiumLibrary.Sync (eine globale Sperre) ─ PDFiumCore ─ pdfium.dll                      │
└────────────────────────────────────────────────────────────────────────────────────────────┘
┌──────────────────────────── PdfViewer.Core (ohne WPF, ohne PDFium) ─────────────────────────┐
│ Documents   PageRef · PageListModel · PageMove · IPdfAssembler · InsertableFiles             │
│             PageRangeFormatter                                                              │
│ Layout      DocumentLayout · PageTransform (Seite ↔ Ansicht, Drehung) · ThumbnailLayout        │
│             ZoomLevels · TileGrid · ViewportCalculator                                      │
│ Caching     LruCache · TileCache · ThumbnailCache                                           │
│ Scheduling  JobScheduler · TileScheduler · ThumbnailScheduler · RenderPriorityGate          │
│ Text        PageText · RawPageText · TextClassifier · TextLayoutBuilder · KeySort · TextFlow │
│             TextLayoutOptions                                                               │
│             ReadingFrame · PageTextCache · PageTextDiagnostics · OcrTextMerger · OcrWord     │
│             OcrGapFinder (zweiter OCR-Durchgang) · ParagraphDetector (Absätze beim Kopieren) │
│             SectionSignRules · SectionSignCorrector · UnreadSignFinder („§“ in Scans)        │
│ Theming     AppearanceMode · ThemeResolver (Einstellung, Windows, hoher Kontrast)           │
│ Selection   SelectionModel · SelectionText · TextPosition · PageSelection                   │
│ Search      SearchController (Popup-Logik) · SearchService · ISearchTextSource              │
│             PageTextSearchSource · SearchablePageText · SearchNormalizer · SearchResults    │
│             SearchStatus · TextSearch · SearchIndex · IndexSearchSource · SearchIndexBuilder │
│             SearchIndexStore (Index auf der Platte)                                         │
│ IO          AtomicFileWriter · AppTempFolder (Classify, MayClean: nie durch Links)          │
│ Limits      ResourceLimits (Grenzwerte) · ResourceVerdict · ResourceConsent (Rückfrage)     │
│ Sandbox     WireWriter/WireReader · WireFrame · WorkerRequest · WorkerResponse (Prüfung)     │
│             PendingWork · WorkerWatchdog · WorkerRestartPolicy · WorkerMemory · WireLimits  │
│ Security    PdfParser · PdfWriter · PdfEncryptor · Aes256Encryption · PasswordRules (L4c)  │
│             ProtectionPolicy · ProtectionState (geschützte Ausgaben, Q2)                   │
│ Scrolling   ScrollSpeedCalculator · ScrollAnimation (Mausrad, Easing) · HorizontalScroll    │
│             WheelMessage (Hook-Parameter)                                                   │
│ Annotations Annotation (Highlight, Ink, TextBox) · PageAnnotations · AnnotationStore         │
│             InkGeometry · StrokeRecorder · ToolModeState · AnnotationPalette · TextBoxGeometry│
│ Forms       FormField · FormValue · FormModel · FormFieldValueStore · FormValueLogic         │
│             FormNavigator · FormFocus · FormSavePlanner · FormRenderState                    │
│ Text (neu)  StandardFontMetrics · TextBoxLayout · GlyphOutlines/TextBoxPaths                 │
│ Rendering   HighlightCompositor · RenderRevision     Diagnostics PerfCounters               │
│ Printing    PrintRangeParser · PrintSelection · PrintCopies · PrintLayoutCalculator · NUpLayout│
│             PrintPlanner (Druckseiten für Vorschau und Auftrag) · PrintJobName · PrintDuplex   │
│ Sessions    DocumentSessionBase · SessionTasks · ViewState/SidebarState/SearchState · SessionPath│
│             TabManager · DocumentTab · ITabSession · IDialogService · ITabSessionFactory      │
│             TabDragController (Zustandsautomat) · TabBarGeometry · TabDropWindow           │
│             TabWindowPlacement (Fensterlage beim Ziehen)                                    │
│             TabBarHitTest (Ziel-Leiste, gemeinsam) · WindowMoveTracker · WindowDockPolicy   │
│             TabBlock/TabTransferResult · ViewAnchoring (Scrollposition in Seitenkoordinaten)│
│ Settings    AppSettings · SettingsStore (JSON, Migration, atomar) · SettingsPageSelection    │
│ Links       PageLink · PageLinks (Hit-Test) · IPageLinkProvider · PageLinkCache · LinkPolicy  │
│             LinkCheck · LinkConfirmation · LinkClickTracker · LinkNavigation · NavigationHistory│
│             LinkText                                                                        │
│ About       ProductVersion · ThirdPartyLicenses (Lizenzdateien, Pflichthinweise, Kodierung)  │
└────────────────────────────────────────────────────────────────────────────────────────────┘
PdfViewer.Tests (xUnit, nur Core): 2549 Tests
PdfViewer.IntegrationTests (xUnit, net10.0-windows10.0.19041.0): 478 Tests gegen echtes PDFium, WIC, Windows-OCR
  und den Windows-Spooler („Microsoft Print to PDF“)
```

Ablauf beim Bearbeiten:

```
Klick/Taste/Drop ─▶ PageListModel.Move/Insert/Delete/Rotate (neuer unveränderlicher Schnappschuss, Undo-Eintrag)
     └─▶ Changed ─▶ DocumentSession: PageSizes neu ─▶ PdfCanvas/ThumbnailPanel: nur Layout neu
                    (Kacheln, Miniaturen, Texte bleiben im Cache, weil über PageRef gekeyt)
Speichern ─▶ PdfiumAssembler (Hintergrund) ─▶ AtomicFileWriter (Temp + Replace) ─▶ gespeicherte Datei als neue
             Quelle, Caches auf neue PageRefs übertragen, Historie neu
```

Ablauf beim Scrollen:

```
Scroll/Zoom ─▶ PdfCanvas.InvalidateVisual ─▶ OnRender: zeichnet Kacheln aus dem Cache, fehlende per Fallback
     │
     └─(gedrosselt, 30 ms)─▶ ViewportCalculator (sichtbar + Vorlauf, nach Priorität)
                              ─▶ TileScheduler.Update (bricht nicht mehr Benötigtes ab, dedupliziert)
                                  ─▶ SandboxedDocument.RenderTile ─▶ PDF-Worker (eigener Prozess) ─▶ BGRA im gemeinsamen Speicher
                                      ─▶ BitmapSource.Create + Freeze (Worker) ─▶ TileCache.Add
                                          ─▶ Dispatcher: ein gebündeltes InvalidateVisual pro Frame
```

Textauswahl: `PageTextCache` lädt den Text sichtbarer Seiten im Hintergrund. `PageText` gruppiert die Zeichen
einmalig zu Zeilen. Danach braucht ein Hit-Test zwei Binärsuchen (Zeile, Zeichen), gemessen ca. 0,3–10 µs.
Die Auswahlrechtecke liegen in Seitenkoordinaten (Punkt) vor und werden beim Zeichnen nur mit dem Zoom skaliert.

## Annotationen und Drehen

**Koordinaten.** Text, Auswahl, Suchtreffer, Textmarker und Striche liegen in *Seitenkoordinaten*: Punkte, Ursprung
oben links, eigenes /Rotate und CropBox angewendet, die Drehung des Benutzers **nicht**. Nur `PageTransform` (Core,
über `DocumentLayout.GetPageTransform`) bildet sie auf die Ansicht ab und kennt die Zusatzdrehung. Kacheln werden von
PDFium gedreht gerendert und liegen in *Anzeigepunkten* der gedrehten Seite. Drehen lädt deshalb keinen Text neu und
verschiebt keine Annotation (Entscheidungen 37, 38).

```
Auswahl ─▶ Strg+H / Kontextmenü / Textmarker-Modus ─▶ HighlightAnnotation (ein Quad pro Zeile, Seitenkoordinaten)
Stift   ─▶ StrokeRecorder (Seitenkoordinaten, am Seitenrand abgeschnitten, RDP) ─▶ InkAnnotation
              └─▶ PageListModel.AddAnnotations: neuer AnnotationStore, gemeinsamer Undo-Stack, Dirty-Flag
                    └─▶ AnnotationsChanged ─▶ Hauptansicht und Leiste:
                          Textmarker: HighlightRevision im Kachel-Key ─▶ Worker: PDFium-Kachel × Markerfarbe
                          Striche:    Vektorzeichnung pro Seite, mit der Seitenmatrix gezeichnet
Datei öffnen ─▶ erstes Laden einer Seite: Highlight/Ink lesen, aus der Speicherkopie entfernen (Basisebene)
Speichern    ─▶ PdfiumAssembler: Seiten importieren, ordnen, drehen; nur Geändertes schreiben (AnnotationEdit), Appearance dafür erzeugen
```

**Darstellung: Variante B.** Textmarker werden im Render-Worker auf die Kachel multipliziert. Weißes Papier nimmt
die Markerfarbe an, schwarzer Text bleibt unverändert schwarz und scharf (Pixeltest). Striche sind Vektorgeometrie über
der Kachel. Beides ist bei jedem Zoom und jeder Drehung scharf. Begründung und verworfene Variante A: Entscheidung 38.

**Tastenkürzel**

| Taste | Wirkung |
|---|---|
| Strg+H | Textauswahl mit der aktiven Farbe markieren |
| Esc | Werkzeug (Textmarker, Stift, Radierer) beenden, Strich abbrechen, Annotations- oder Textauswahl aufheben |
| Entf | Ausgewählte Markierung bzw. ausgewählten Strich löschen (in der Leiste: Seiten löschen) |
| Strg+Z / Strg+Y | Rückgängig / Wiederholen für Seiten- und Annotationsschritte gemeinsam |
| Strg+R / Strg+Umschalt+R, Strg+L | Rechts drehen / links drehen |
| Umschalt+Mausrad | Hauptansicht waagerecht scrollen (Leiste: dreifach schnell) |
| Strg+Mausrad | Zoomen |
| Strg+S / Strg+Umschalt+S | Speichern / Speichern unter (mit Drehung und Annotationen) |
| Strg+C, Strg+A, Strg+F, F3, F9, F12, F4 | wie bisher (Kopieren, alles auswählen, Suche, Leiste, Diagnose) |

**Bekannte Einschränkungen der Annotationen**

- Bearbeitet werden Highlight-, Ink- und einfache FreeText-Annotationen (Text-Boxen) sowie Formularfelder (Abschnitt
  „Formulare und Textfelder“). Links, Notizen, Stempel und FreeText mit Rich-Text oder Callout werden angezeigt und beim
  Speichern übernommen, aber nicht bearbeitet. Unterstreichen, Durchstreichen und Formen gibt es nicht. Was die Datei selbst sperrt
  (ReadOnly, Locked), ist auch hier nicht änderbar.
- Übernommene Markierungen aus anderen Programmen werden mit den eigenen Mitteln dargestellt: ohne abweichende Deckkraft, schräge
  Quads als achsenparallele Rechtecke; so werden sie auch gedruckt. In der Datei bleiben sie, wie sie sind; geschrieben wird nur, was
  der Benutzer ändert (Entscheidung 183). Eine neue Farbe ersetzt das Aussehen durch das eigene.
- Entfernt wird immer die ganze Annotation, Teilentfernung gibt es nicht. Ein Radierer-Zug entfernt jeden getroffenen
  Strich als eigenen Undo-Schritt.
- Der Stift zeichnet mit Druckstufe 1: Stiftdruck und -neigung werden nicht ausgewertet.
- Wird eine Datei gespeichert, deren Seiten nie geladen wurden, bleiben deren Annotationen unverändert (sie werden
  mit der Seite kopiert). Erst beim ersten Anzeigen werden sie übernommen und bearbeitbar.

## Kommentare

Ein Kommentar ist der Text einer Markierung (PDF: `/Contents` der Highlight-Annotation), keine eigene Annotationsart. Das ist die übliche
Form, die Acrobat, Edge und andere Programme anzeigen (Entscheidungen 181–188).

| Aktion | Eingabe |
|---|---|
| Text kommentieren | Text markieren, Strg+M, Rechtsklick → „Kommentar hinzufügen …“ oder das Sprechblasen-Symbol der Werkzeugleiste |
| Bereich kommentieren | ohne Auswahl Strg+M, Rechtsklick → „Bereich kommentieren …“ oder das Symbol, dann ein Rechteck aufziehen (Esc bricht ab) |
| Schreiben | Name und „Entwurf“, Text mit Fett (Strg+B), Kursiv (Strg+I) und Unterstrichen (Strg+U); „Kommentar speichern“ oder Strg+Enter übernimmt, „Abbrechen“ oder Esc verwirft |
| Alle Kommentare | F8, das Symbol ganz rechts in der Werkzeugleiste oder Menü → Anzeige: Liste rechts neben der Seite; Klick oder Enter springt hin und öffnet, „← Alle Kommentare“ führt zurück |
| Lesen | Klick auf die Stelle oder auf ihr Symbol am rechten Seitenrand, der Kommentar öffnet sich rechts neben der Seite; Enter bei ausgewählter Markierung öffnet gleich zum Bearbeiten |
| Nächster Kommentar | Strg+Umschalt+M, von der ausgewählten Stelle oder der aktuellen Seite an, am Ende wieder von vorn |
| Ändern | „…“ → „Bearbeiten“, Doppelklick auf den Text oder Enter in der Karte; ein Klick daneben übernimmt das Geschriebene |
| Antworten | in „Antworten …“ schreiben, Senden-Symbol oder Strg+Enter; Strg+B/I/U formatieren; „…“ an einer Antwort bearbeitet oder löscht sie |
| Als gelöst markieren | Schaltfläche in der Karte; „Wieder öffnen“ nimmt es zurück. Das Symbol am Seitenrand wird grau mit Haken |
| Löschen | „…“ → „Kommentar und Markierung löschen“ (bei einer Zeichnung nur der Kommentar), jeweils mit allen Antworten, Entf bei ausgewählter Markierung |
| Eigener Name | Einstellungen → Allgemein → „Name in Kommentaren“ (Standard: leer) |

- **Nichts bleibt zurück:** Ein neuer Kommentar steht erst mit „Kommentar speichern“ im Dokument. Abgebrochen oder leer hinterlässt er weder Markierung noch
  Undo-Schritt. Wird der Text eines vorhandenen Kommentars geleert, verschwindet nur der Kommentar, die Markierung bleibt.
- **Angefangenes geht nicht verloren:** Speichern, Tabwechsel, Schließen, Drehen und Umsortieren übernehmen vorher, was in der Karte steht, auch eine noch nicht gesendete Antwort.
- **Fremde Kommentare:** Kommentare an Markierungen und Zeichnungen lassen sich ändern; Autor, Datum der Anlage und alles Übrige bleiben. Notizen,
  Unterstrichenes, Formen und Stempel sind lesbar, aber schreibgeschützt, ebenso alles, was die Datei sperrt. Antworten und als gelöst markieren geht bei allen.
- **Drucken:** Die Markierung wird wie jede andere gedruckt, das Symbol und der Text nie.

**Bekannte Einschränkungen der Kommentare**

- Über eine Seitengrenze hinweg entsteht je Seite eine Markierung; der Kommentar gehört zur ersten.
- Ein Bereich lässt sich nur mit Maus, Stift oder Finger aufziehen, nicht mit der Tastatur.
- Reaktionen, Erwähnungen und Anhänge gibt es nicht. Antworten auf Antworten stehen in einer Liste, ohne weitere Einrückung; gezeigt werden die neuesten 100.
- Als „Gelöst“ gilt nur der Status „Abgeschlossen“ (Completed) anderer Programme; „Akzeptiert“, „Abgelehnt“ und „Abgebrochen“ erscheinen als „Offen“ und bleiben in der Datei.
- Antworten auf ein Textfeld oder auf einen versteckten Kommentar erscheinen als einzelne Kommentare.
- Die Kommentarleiste nimmt der Seite Platz weg. Damit die Seite ganz zu sehen bleibt, wird sie kleiner (nicht unter 50 %) und bekommt beim Schließen ihren Zoom zurück. In einem schmalen
  Fenster hilft es, die Seitenleiste mit F9 auszublenden.
- Die Liste zeigt den Text ohne Formatierung und lässt sich weder filtern noch durchsuchen.
- Eine fremde Formatierung zeigt die Karte nur, soweit es Fett, Kursiv oder Unterstrichen ist. Erst wenn der Kommentar geändert wird, gehen andere Formate (Farbe, Schriftgröße) verloren.
- Kommentare über 32.000 Zeichen werden gekürzt angezeigt und sind schreibgeschützt; in der Datei bleiben sie vollständig.
- Werden Seiten neu zusammengestellt (gelöscht, dupliziert, extrahiert, aus mehreren Dateien), fallen die Popup-Fenster fremder Kommentare
  weg. Sie enthalten nur eine Fensterposition; der Text bleibt, andere Programme öffnen ein eigenes Fenster.

## Formulare und Textfelder

**Architektur** (Entscheidungen 42–49):

```
Formular öffnen ─▶ PdfiumDocument: Form-Fill-Umgebung (ohne JavaScript, ohne UI-Ereignisse)
               ─▶ Hintergrund: ReadFormModel ─▶ FormModel pro Quelle (Felder, Widgets in Seitenkoordinaten)
Klick/Tab ─▶ FormFocus (Core) ─▶ ein Editor-Control nur für das fokussierte Feld (über PageTransform platziert)
         ─▶ Übernehmen: PageListModel.SetFormValue (FormFieldValueStore, gemeinsamer Undo-Stack, Dirty-Flag)
              └─▶ Kachel-Revision der Seiten mit diesem Feld ─▶ Worker: Werte unter der PDFium-Sperre setzen,
                    PDFium erzeugt das Aussehen ─▶ FPDF_RenderPageBitmap + FPDF_FFLDraw
Text-Box ─▶ TextBoxAnnotation im AnnotationStore ─▶ TextBoxLayout (eine Umbruchlogik)
              ├─▶ Editor (unsichtbare TextBox + eigene Zeichnung) und Anzeige (Vektor, Glyphenpfade)
              └─▶ Speichern: FreeText mit Aussehen aus denselben Glyphenpfaden
Speichern ─▶ FormSavePlanner: Formular erhalten (Arbeitskopie der Formulardatei) oder Widgets einbrennen
         ─▶ Seiten, Drehung, Annotationen, Text-Boxen, Feldwerte in einem Durchgang ─▶ AtomicFileWriter
```

**Formulare.** PDFium dient nur als Backend für Werte und Aussehen: Die App verwaltet Felder, Werte, Fokus und
Undo selbst (Core), gibt die Werte an PDFium weiter, und PDFium erzeugt echte Appearance-Streams, die Edge, Chrome
und Acrobat ohne Neuberechnung anzeigen. Gezeichnet werden die Felder in den Kacheln (`FPDF_FFLDraw`); eine
Feldänderung rendert nur die Seiten mit diesem Feld neu. Hunderte Felder kosten kein einziges WPF-Control, nur das
fokussierte Feld bekommt einen Editor.

**Wann bleibt ein Formular ausfüllbar?** (Entscheidung 43, gilt für Speichern, Speichern unter, Extrahieren und das
Hinausziehen von Seiten)

| Seitenliste | Ergebnis |
|---|---|
| Keine Seite mit Formularfeldern | wie bisher |
| Genau ein Formular, jede seiner Seiten mit Feldern genau einmal (umsortiert, gedreht, Seiten ohne Felder gelöscht, andere PDFs oder Bilder eingefügt) | Formular bleibt ausfüllbar, Werte gespeichert |
| Seiten aus zwei Formularen | eingebrannt (Feldnamen könnten kollidieren) |
| Eine Formularseite doppelt | eingebrannt (doppelte Feldnamen) |
| Eine Seite mit Feldern gelöscht bzw. nicht exportiert | eingebrannt (ihre Felder blieben unsichtbar in der Datei) |
| Einstellung „Formular beim Speichern flachklopfen“ (Einstellungen, Standard aus) | eingebrannt |

Eingebrannt heißt: Die Felder werden mit ihrem aktuellen Aussehen Teil des Seiteninhalts und verschwinden als Felder;
Links, Notizen und Markierungen der Seite bleiben Annotationen, der Text bleibt markierbar. Die Statusleiste nennt nach
dem Speichern, was mit dem Formular geschah; wurde es durch die Regeln (nicht durch die Einstellung) eingebrannt,
erscheint einmal pro Dokument ein kurzer Hinweis mit dem Grund.

**Textfelder (Text-Boxen).** Echte FreeText-Annotationen in Helvetica (Base-14, nicht eingebettet). Das Aussehen
besteht aus Glyphenpfaden derselben Schrift (PDFium kann einem eigenen Aussehen keine Schrift mitgeben), daher sieht
die Box in jedem Viewer gleich aus. Editor, Anzeige und Datei nutzen dieselbe Umbruchlogik (`TextBoxLayout`).

**Tastenkürzel (Formulare und Text-Boxen)**

| Taste | Wirkung |
|---|---|
| Klick auf ein Feld | Fokus (Textfeld: Editor; Checkbox/Optionsfeld: umschalten; Combobox: Liste öffnen) |
| Tab / Umschalt+Tab | Wert übernehmen, nächstes/voriges Feld (auch über Seitengrenzen, ins Bild gescrollt) |
| Enter | einzeiliges Feld: übernehmen; mehrzeiliges Feld und Text-Box: Zeilenumbruch; gewählte Text-Box: bearbeiten |
| Leertaste | fokussierte Checkbox bzw. Optionsfeld umschalten |
| Esc | Feld: Eingabe verwerfen, Fokus beenden; Text-Box: Text bestätigen; danach Textfeld-Modus beenden |
| Strg+Z / Strg+Y | während der Eingabe: im Editor; sonst zentral (Werte, Boxen, Seiten, Annotationen gemeinsam) |
| Entf | gewählte Text-Box löschen |
| Doppelklick auf Text-Box | bearbeiten (Wort markieren, wenn schon in Bearbeitung) |
| Pfeil auf/ab, Pos1/Ende in der Text-Box | entlang der umbrochenen Zeilen, mit Umschalt markierend |
| Strg+B bzw. Strg+Umschalt+F, Strg+I bzw. Strg+Umschalt+K | in der Text-Box: markierte Passage (ohne Markierung: das Weitergetippte) fett bzw. kursiv |
| Strg+Z / Strg+Y in der Text-Box | Text und Formate dieser Bearbeitung zurück / vor |

**Bekannte Einschränkungen**

- Kein JavaScript: Berechnungen, Formatierungen (z. B. Datum, Währung) und Prüfungen eines Formulars laufen nicht; die
  Hinweisleiste nennt das, wenn ein Formular solche Aktionen hat.
- Kein XFA: XFA-Formulare werden erkannt und nur angezeigt (das Build von PDFium enthält kein XFA).
- Keine Signaturen: Signaturfelder und Knöpfe werden gezeichnet, aber nicht bedient. Eine vorhandene Signatur wird
  beim Speichern ungültig (die Datei ändert sich), beim Einbrennen verschwindet das Feld.
- Flachklopf-Regel siehe Tabelle oben; ein Feld behält beim Einbrennen genau das Aussehen, das PDFium erzeugt hat.
- Optionsfelder kann PDFium nicht abwählen. Die App setzt dafür /AS /Off an den Widgets; /V des Feldes bleibt dann
  formal auf dem alten Wert (Anzeige und Auslesen in PDFium, Edge und Acrobat sind „aus“).
- /DV (Standardwert für „Zurücksetzen“) liest PDFium nur am Widget; Felder mit Kind-Widgets setzen auf leer bzw. aus.
- Der Feldeditor zeigt Arial (metrisch wie Helvetica); das endgültige Aussehen mit der Schrift des Formulars erzeugt
  PDFium nach dem Übernehmen. Kamm-Felder zeigen im Editor keine Zellen.
- `/MK /R` (eigene Drehung eines Widgets) wird für den Editor nicht ausgewertet; er folgt der Seitendrehung.
- Text-Boxen: nur Zeichen der WinAnsi-Kodierung (Umlaute, ß, €, typografische Zeichen); andere Zeichen werden bei der
  Eingabe abgewiesen. Rahmen und Füllung gibt es nicht. Formate (Größe, fett, kursiv, Farbe) gelten pro Passage, die
  Ausrichtung für die ganze Box. Rich-Text (/RC) anderer Programme wird nicht übernommen, die Box bleibt dann
  unverändert und nur angezeigt. Das Aussehen sind Pfade: In anderen Viewern ist der Text der
  Box nicht als Seitentext markierbar (der Kommentartext /Contents ist vollständig). Ausrichtung und Drehung stehen
  zusätzlich in einem eigenen Schlüssel; wer die Box in Acrobat bearbeitet, verliert die Ausrichtung.
- Wird eine Datei gespeichert, während ihr Formular noch eingelesen wird, wartet das Speichern darauf. Das
  Hinausziehen von Seiten wartet nicht: Ist das Formular in diesem Moment noch nicht gelesen, werden die Widgets ohne
  Feldbaum kopiert.

**Manuelle Prüfung**

1. `samples/New-SamplePdfs.ps1` ausführen, `samples/form.pdf` öffnen: Hinweisleiste „Dieses Dokument enthält
   Formularfelder“, Felder hellblau; „Felder“ in der Toolbar und das Häkchen in der Leiste schalten das um.
2. Alle Felder ausfüllen, auch mit Umlauten, ß und € (Name, Bemerkungen mit Enter, PLZ im Kamm nur 5 Zeichen, Code
   nur 4, Passwort verdeckt). Checkbox, Farbe (lässt sich nicht abwählen), Größe (lässt sich abwählen), Land aus der
   Liste, Stadt frei eingeben, zwei Sprachen mit Strg. „Nur lesen“ lässt sich nicht ändern, Unterschrift und Knopf
   reagieren nicht. Tab läuft durch die Felder bis auf Seite 2 (gedreht), dort steht der Editor aufrecht auf dem Feld.
   Esc verwirft eine laufende Eingabe, Strg+Z/Strg+Y gehen die Werte zurück und vor. Mit IME (z. B. Japanisch) tippen
   und Text einfügen.
3. Speichern, die Datei in **Edge, Chrome und Adobe Reader** öffnen: alle Werte stehen genauso da (Umlaute, ß, €,
   Haken, gewählte Optionen), das Formular ist dort weiter ausfüllbar. Datei in dieser App erneut öffnen: Werte sind
   da, nichts ist doppelt.
4. Seite 2 löschen und speichern: Die Statusleiste und ein Hinweis melden das Einbrennen; in Edge sind die Werte
   sichtbar, Felder gibt es keine mehr.
5. Text-Box: „Textfeld“ wählen, Rechteck aufziehen (auch von rechts unten nach links oben), sofort tippen, Zeilen
   brechen in der Box um; ein „ő“ wird abgewiesen. Klick daneben bestätigt. Box wählen, verschieben, über die Anfasser
   verkleinern (Text wird abgeschnitten, nicht gelöscht) und wieder vergrößern; Größe 18, Rot, fett, zentriert.
   Leerzeichen tippen (die Ansicht scrollt nicht). Ein Wort markieren und „F“ wählen: nur dieses Wort wird fett;
   ohne Markierung „K“ wählen und weitertippen: nur das Neue ist kursiv. Strg+Z in der Box nimmt das zurück.
   Auf einer gedrehten Seite eine Box aufziehen: Der Text steht aufrecht.
6. Speichern und die Datei in **Edge und Chrome** (und Adobe Reader) öffnen: Die Boxen stehen an derselben Stelle, mit
   denselben Zeilenumbrüchen, in Rot und fett. In dieser App erneut öffnen: Die Boxen lassen sich wieder anklicken,
   bearbeiten und löschen; erneutes Speichern erzeugt keine doppelten Boxen.
7. `samples/form-registration.pdf` (Anmeldeformular aus `New-SamplePdfs.ps1`) und ein eigenes Formular mit
   eingebetteter Schrift (z. B. aus einem Office-Programm als PDF exportiert) ausfüllen, speichern, in
   Edge/Chrome/Adobe prüfen.

## Drucken

Gedruckt wird immer der **aktuelle Bearbeitungsstand** (Reihenfolge, Drehung, Textmarker, Striche, Text-Boxen,
Formularwerte), auch ungespeichert; die Datei auf der Platte wird dabei nie verändert. PDFium läuft dabei nur im abgeschotteten Druck-Worker.
Entscheidungen 51–56 und 174–177.

**Architektur und Datenfluss**

```
Strg+P / „Drucken“ / Kontextmenü
  └─▶ PrintDialogWindow (öffnet sofort)
        ├─ Hintergrund: PrinterCatalog (Drucker, Fähigkeiten, Status, bedruckbarer Bereich je Papier/Ausrichtung)
        ├─ Core: PrintSelection (+PrintRangeParser) ─▶ PrintPlanner (PrintLayoutCalculator, NUpLayout, PrintCopies)
        │        ─▶ PrintPlan: Druckseiten (Papier, Ausrichtung, Platzierung) + „X Seiten auf Y Blatt“
        └─ Vorschau: PrintPreviewControl ─▶ JobScheduler/LruCache ─▶ DocumentSession.RenderPrintPreview
                     (Live-Pipeline wie Kacheln, FPDF_PRINTING, ohne Feld-Hervorhebung) + Striche/Text-Boxen als Vektor
„Drucken“ ─▶ PrintJob.Create: Schnappschuss (Seiten, Annotationen, Formularwerte), Auftragsname
  ─▶ Zusammensetzen (Hintergrund, Bearbeiten kurz gesperrt): PdfiumAssembler ─▶ Druck-Worker (abgeschottet, einer je Auftrag)
       (nur die gewählten Seiten, Formulare eingebrannt; bleiben in seinem Speicher, keine Datei; Entsch. 175)
  ─▶ PrintJobRunner (eigener STA-Thread): PrintDocument + StandardPrintController
       QueryPageSettings: Papier/Ausrichtung/Farbe pro Druckseite
       PrintPage: Worker zeichnet die Seite (FPDF_RenderPage in eine EMF, Einheiten = Druckerpixel)
                  ─▶ PageRecording prüft jeden Satz ─▶ RecordingPlayer: ein GDI-Aufruf je Satz auf den Drucker-HDC (Vektor)
                  bzw. „Als Bild“: Worker rendert Bänder ≤ 8 MB in gemeinsamen Speicher ─▶ StretchDIBits
  ─▶ Spooler ─▶ Drucker;  danach/Abbruch/Fehler: AbortDoc bzw. EndDoc, Worker beendet
```

**Bedienung**

| Aktion | Eingabe |
|---|---|
| Dialog öffnen | Strg+P, Menü → „Drucken …“, Rechtsklick in Hauptansicht oder Leiste → „Drucken …“ (ohne Dokument deaktiviert) |
| Drucken / Abbrechen | Enter / Esc (Enter im Seitenzahlfeld der Vorschau springt nur) |
| Vorschau blättern | Pfeil-Schaltflächen, Seitenzahl + Enter, Bild↑/Bild↓ |
| Bereich | Alle, Aktuelle Seite, Ausgewählte Seiten der Leiste (nur mit Auswahl), Seiten: `1-3, 5, 8-`, `-4`, `2;4` |
| Laufender Druck | Fortschrittsdialog mit „Abbrechen“ (auch Esc oder Schließen); die App bleibt bedienbar |
| Treiberoptionen | „Druckereinstellungen …“ (Dialog des Druckertreibers) |

Optionen: Drucker mit Status, Bereich mit sofortiger Prüfung (Fehlertext mit Position), Teilmenge (alle/ungerade/gerade
nach Seitenzahl), umgekehrte Reihenfolge, Kopien (1–999), Sortieren, Papierformat (des Druckers), Ausrichtung
(Automatisch pro Seite/Hochformat/Querformat), Beidseitig (lange/kurze Kante, nur wenn unterstützt), Farbe/Graustufen
(nur wenn unterstützt), Seiten pro Blatt (1, 2, 4, 6, 9; Reihenfolge zeilen- oder spaltenweise, Rahmen), Skalierung
(An Druckbereich anpassen, Nur verkleinern, Tatsächliche Größe, Eigener Faktor 10–400 %), Zentrieren, Anmerkungen
mitdrucken, Als Bild drucken mit Qualität (150/300/600 dpi). Unten steht die Zusammenfassung „X Seiten auf Y Blatt“
und, wo nötig, ein Hinweis (Formularfelder werden in der Druckkopie eingebrannt, Inhalt wird abgeschnitten, Drucker
offline, Kopien durch die App).

**Einstellungen** (`settings.json`): `PrintPrinter`, `PrintScale`, `PrintCustomScalePercent`, `PrintCenter`,
`PrintOrientation`, `PrintAnnotations`, `PrintAsImage`, `PrintQualityDpi`, `PrintPagesPerSheet`, `PrintNUpColumns`,
`PrintNUpFrames`, pro Drucker `PrinterPreferences` (`Paper`, `Duplex`, `Color`; nur übernommen, wenn der Drucker es noch
anbietet). Bereich und Kopien beginnen bei jedem Druck neu (alle Seiten, 1 Kopie).

**Bekannte Einschränkungen beim Drucken**

- Text erreicht den Drucker als Vektorpfade (PDFiums EMF-Druckmodus), nicht als Druckerschrift: scharf bei jeder
  Auflösung, aber in „Microsoft Print to PDF“ nicht als Text markierbar. PostScript-Durchreichung wird nicht genutzt.
- Transparente Bereiche (Textmarker, halbtransparente Striche, PDF-Transparenzen) gibt PDFium als Bitmap in
  Geräteauflösung aus; das vergrößert den Spool-Auftrag nur um diese Bereiche. Bei Druckern mit 1200 dpi kann eine Seite voller
  Transparenz die Speichergrenze des Druck-Workers erreichen; dann hilft „Als Bild drucken“.
- Gestrichelte Linien beginnen ihr Muster immer am Anfang der Linie. Eine Seite, auf der ein Muster mehr als 16 Strich- und Lückenlängen hat,
  wird als Bild gedruckt (Entscheidung 174).
- Ein Papierformat gilt für den ganzen Auftrag; die Ausrichtung wechselt bei „Automatisch“ pro Seite. Seiten anderer
  Größe werden auf das gewählte Papier skaliert, ein eigenes Papier pro Seite gibt es nicht.
- Formularfelder werden in der Druckkopie immer eingebrannt (mit dem Aussehen, das PDFium erzeugt); JavaScript-Formate
  laufen nicht (wie in der Ansicht).
- Es läuft höchstens ein Druckauftrag gleichzeitig. Während des Zusammensetzens (meist unter einer Sekunde) ist
  Bearbeiten gesperrt.
- Bereits an den Drucker übertragene Seiten kann kein Programm zurückholen; „Abbrechen“ löscht den Auftrag aus der
  Windows-Warteschlange.
- Treiber, die Kopien oder Sortieren nicht melden, bekommen die Kopien als wiederholte Seiten (größerer Auftrag).
- Nicht im Umfang: Broschürendruck, Kopf- und Fußzeilen, Wasserzeichen beim Drucken, Druckerverwaltung, Direktdruck
  ohne Windows-Treiber.

**Manuelle Prüfung** (Druckertreiber und Papier lassen sich nicht automatisieren; die Tests decken „Microsoft Print to
PDF“ als Datei ab)

1. **Microsoft Print to PDF:** `samples/form.pdf` öffnen, eine Zeile markieren (Textmarker), mit dem Stift zeichnen, eine
   Text-Box schreiben, ein Feld ausfüllen, eine Seite drehen; **nicht speichern**. Strg+P: Die Vorschau zeigt alles, ohne
   hellblaue Feldhervorhebung. Auf „Microsoft Print to PDF“ drucken, Dateinamen wählen. Ergebnis öffnen: Seitenzahl,
   gedrehte Seite im Querformat, Skalierung (Fit), Markierung als Hintergrund mit schwarzem Text, Strich, Text-Box,
   Formularwert; bei 800 % hineinzoomen: Kanten des Texts scharf, keine Treppen. Die Originaldatei ist unverändert
   (Änderungsdatum), die Titelleiste zeigt weiter „*“.
2. **Echter Drucker:** Beidseitig (lange und kurze Kante), 2 Kopien sortiert und nicht sortiert (Reihenfolge der Blätter),
   „Nur ungerade“ und danach „Nur gerade“ mit „Umgekehrte Reihenfolge“ (manuelles Duplex), Graustufen auf einem
   Farbdrucker, „Druckereinstellungen …“ (z. B. Fach) – die Wahl muss im Ausdruck ankommen.
3. **Gemischte Formate:** `samples/rotated.pdf` und eine eingefügte Querformatseite: „Automatisch“ druckt jede Seite in
   ihrer Ausrichtung, „Hochformat“ alle hochkant (Querformat verkleinert), „Tatsächliche Größe“ auf A4 meldet, was
   abgeschnitten wird.
4. **Abbruch:** `samples/sample-500.pdf` drucken und nach einigen Seiten „Abbrechen“: Die Windows-Warteschlange ist leer,
   im Task-Manager läuft nur noch der Leseprozess des Dokuments. Während des Drucks scrollen und bearbeiten: flüssig.
5. **Fehlerfälle:** Drucker offline schalten (Warteschlange → „Drucker offline verwenden“): Status „Offline“, Rückfrage beim
   Drucken. Dienst „Druckwarteschlange“ beenden und Strg+P: verständliche Meldung, die App bleibt stabil.
6. **Mehrere Seiten pro Blatt:** 4 und 6 Seiten pro Blatt, zeilen- und spaltenweise, mit Rahmen: Vorschau und Ausdruck
   stimmen überein.
7. **Druckbild auf echtem Drucker** (Windows 11): eine Zeichnung mit Strich-Punkt-Linien, ein Prospekt mit Verläufen und Transparenz und eine PDF ohne
   eingebettete Schriften drucken: Linienmuster, Farben und Schrift wie in der Vorschau; bei 600 dpi keine Treppen am Text.
8. **Druck-Worker beenden:** `samples/sample-500.pdf` drucken und währenddessen im Task-Manager den zuletzt gestarteten Leseprozess beenden: Der Auftrag
   verschwindet aus der Warteschlange, eine Meldung nennt die Ursache, der Tab arbeitet weiter, erneutes Drucken klappt.

## Mehrere Dokumente

Jedes Fenster zeigt beliebig viele Dokumente als Tabs; es kann mehrere Fenster geben (gleicher Prozess).
Entscheidungen 58–65.

**Architektur**

```
App ─ SettingsService (eine AppSettings-Instanz, Changed → alle Fenster)  ─ InstanceChannel (Named Pipe, Einzelinstanz)
 ├─ ViewerResources.Shared: TileCache · ThumbnailCache · Text-Speicher (EIN Limit für alle Tabs/Fenster, Keys mit SourceId)
 └─ MainWindow (1..n)
      ├─ Kopfzeile: Menü-Button · TabStrip (eigenes Control: Köpfe, Ziehen/Herausziehen, Überlauf, Drop)
      ├─ TabManager<DocumentSession> (Core): Tabs, aktiver Tab, Öffnen/Schließen/Rückfragen
      │     ├─ SessionFactory (öffnet im Hintergrund) · TabDialogService (Rückfragen, Fehlermeldungen)
      │     └─ DocumentTab ─ DocumentSession (pro Dokument)
      │            ├─ DocumentSessionBase (Core): Pfad, PageListModel (Annotationen, Formularwerte, Undo, Dirty),
      │            │     IsSaving, SessionTasks (Speichern/Export/Druck mit CTS), ViewState · SidebarState ·
      │            │     SearchState · SelectionSnapshot
      │            └─ PdfiumSources (SourceIds prozessweit eindeutig) · Formularmodelle · Kachel-/Miniatur-/Text-Scheduler
      └─ EIN PdfCanvas + EIN ThumbnailPanel, beim Tabwechsel an die aktive Sitzung gebunden
```

| Gemeinsam (Prozess) | Pro Fenster | Pro Dokument |
|---|---|---|
| Kachel-, Miniatur- und Textcache mit je einem Limit; PDFium-Initialisierung und Sperre; Einstellungen; Temp-Ordner; Einzelinstanz-Pipe | TabManager, Canvas, Seitenleiste, Werkzeugmodus, Druckauftrag (höchstens einer), Statusleiste, Such-Popup mit Suchbegriff | Quelldokumente, Seitenliste, Annotationen, Formularwerte, Undo/Redo, Dirty-Flag, laufende Vorgänge, Scheduler, Ansichtszustand (Zoom, Scrollposition, Seite, Auswahl, Suchtreffer, Leistenauswahl und -position), Hinweisleisten-Zustand |

**Tabwechsel:** Zustand des verlassenen Dokuments sichern, seine Aufträge abbrechen und offene PDFium-Seiten
freigeben, Werkzeug zurück auf „Auswahl“, Canvas und Leiste an das neue Dokument binden und dessen Zustand herstellen
(0,5–2 ms UI-Zeit, erstes Bild aus dem Cache). **Schließen:** Rückfragen über den `TabManager`, danach gibt die Sitzung
Handles, Cache-Einträge und Aufträge frei.

**Fenster:** „Neuem Tab“ (Standard) oder „Neuem Fenster“ (Einstellungen → „Anzeige“) gilt, sobald das Fenster ein
Dokument zeigt; mehrere gewählte Dateien landen in **einem** neuen Fenster. Auf die Tab-Leiste gezogene Dateien werden
immer Tabs, auf die Seitenleiste gezogene immer Seiten. Ein zweiter Programmstart übergibt seine Dateien an die
laufende Instanz. Position und Größe der Fenster werden gemerkt; auf Wunsch öffnet der Start die Dateien des zuletzt
geschlossenen Fensters wieder.

**Tastenkürzel**

| Taste | Wirkung |
|---|---|
| F10 | Menü öffnen (Pfeiltasten, Enter, Esc) |
| Strg+O / Strg+P / Strg+S / Strg+Umschalt+S | Datei öffnen / Drucken / Speichern / Speichern unter |
| Strg+Tab / Strg+Umschalt+Tab | nächster / vorheriger Tab (zyklisch) |
| Strg+W | aktiven Tab schließen |
| Strg+1 … Strg+8 / Strg+9 | Tab 1 … 8 / letzter Tab |
| Tab-Kopf mit Fokus: Enter, Entf, Pfeil links/rechts | aktivieren, schließen, Fokus zum Nachbarn |
| Esc beim Ziehen eines Tabs | Tab zurück an die alte Stelle (auch aus einem herausgezogenen Fenster, Abschnitt „Tabs und Fenster“) |
| Strg beim Loslassen eines an der Titelleiste verschobenen Fensters | kein Andocken an die Tab-Leiste darunter, nur verschieben |
| Esc beim Verschieben eines Fensters | Verschieben abbrechen (Windows legt das Fenster zurück), kein Andocken |

**Manuelle Prüfung** (Mausgesten, echte Dialoge, Hochkontrast und DPI lassen sich im UI-Test nicht vollständig
nachstellen)

1. **Menü:** Mit der Maus öffnen, jeden Eintrag einmal benutzen; Klick daneben und Esc schließen. F10 öffnet es mit
   markiertem erstem Eintrag, Pfeiltasten und Enter funktionieren, Zugriffstasten (z. B. „S“ für Speichern). Ohne
   Dokument sind Drucken, Speichern und Speichern unter grau.
2. **Tabs öffnen:** Drei PDFs über Strg+O (Mehrfachauswahl) öffnen: Die Tabs erscheinen sofort mit drehendem
   Ladeindikator, der letzte ist aktiv. `sample-500.pdf` ein zweites Mal öffnen (auch als anders geschriebener Pfad):
   Der vorhandene Tab wird aktiv. `broken.pdf` öffnen: Meldung, kein Tab, der vorher aktive Tab bleibt aktiv. Ein
   passwortgeschütztes PDF: Passwortdialog; Abbrechen lässt keinen Tab zurück.
3. **Ziehen und Schließen:** Ziehen, Herausziehen und Einfügen prüft die Liste im Abschnitt „Tabs und Fenster“.
   × beim aktiven Tab und bei Hover, Mittelklick, Strg+W; den mittleren aktiven Tab schließen: der
   rechte Nachbar wird aktiv, den letzten: der linke. Kontextmenü: Andere schließen, Tabs rechts schließen, Alle
   schließen (Leerzustand mit „Datei öffnen“), Pfad kopieren (Zwischenablage), Im Explorer anzeigen (Datei markiert).
4. **Überlauf:** 25+ Dateien öffnen: Tabs werden bis 100 DIP schmaler, dann erscheinen Pfeile und „Alle Tabs“; das
   Mausrad über der Leiste scrollt; der aktive Tab ist nach Strg+9, Strg+1 und Auswahl in „Alle Tabs“ immer sichtbar.
5. **Strg+Tab und Zustand:** In Tab A zoomen, scrollen, Text markieren, suchen (Treffer 3 von n), Seiten in der Leiste
   markieren, eine Seite drehen; in Tab B etwas anderes tun; zurück zu A: alles steht wie verlassen, Strg+Z nimmt die
   Drehung zurück, B ist unverändert. Stift in A aktivieren, Strg+Tab: B ist im Auswahl-Modus.
6. **Dirty-Marker:** Nach einer Änderung erscheint „●“ im Tab und „*“ hinter dem Namen in der Titelleiste; nach dem
   Speichern verschwinden beide. Speichern eines großen Dokuments in Tab A, sofort Strg+Tab zu B und dort bearbeiten:
   A wird gespeichert, B bleibt geändert.
7. **Schließen mit ungespeicherten Änderungen:** einzeln (Speichern / Nicht speichern / Abbrechen), „Alle schließen“
   mit Abbrechen beim zweiten geänderten Tab (die Tabs ab dort bleiben offen), Fenster schließen mit drei geänderten
   Dokumenten (eine Frage mit Liste: Alle speichern / Nichts speichern / Abbrechen; ein Dokument ohne Datei fragt beim
   Speichern nach dem Namen; Abbrechen dort lässt das Fenster offen). Tab während eines Drucks schließen: Rückfrage.
8. **Neuer Tab / neues Fenster:** Einstellung „Neuem Fenster“: Eine Datei öffnen (neues Fenster, versetzt), drei
   Dateien öffnen (EIN neues Fenster mit drei Tabs), eine Datei auf die Tab-Leiste ziehen (Tab im selben Fenster).
   Zurück auf „Neuem Tab“: Einzel- und Mehrfachauswahl öffnen Tabs im aktuellen Fenster.
9. **Drag & Drop:** PDF aus dem Explorer auf die Ansicht (Regel aus 8), auf die Tab-Leiste (Einfügemarke zwischen
   Tabs, Tab an dieser Stelle), auf die Seitenleiste (Seiten werden eingefügt, kein neuer Tab); eine `.txt` wird
   gemeldet und ignoriert.
10. **Einstellungsfenster:** beide Reiter mit Maus und Pfeiltasten, jede Einstellung ändern (wirkt sofort, auch in
    einem zweiten Fenster), „Auf Standard zurücksetzen“ je Reiter, Esc schließt. App beenden und neu starten: Werte und
    zuletzt gewählter Reiter sind erhalten. „Beim Start die zuletzt geöffneten Dateien wieder öffnen“: drei Tabs offen
    lassen, eine der Dateien umbenennen, beenden, starten: die beiden anderen öffnen sich, der aktive Tab ist wieder aktiv.
11. **Einzelinstanz:** Bei laufender App im Explorer „Öffnen mit“ auf ein PDF: kein zweites Programmfenster, die Datei
    erscheint als Tab (bzw. in einem neuen Fenster) und das Fenster kommt nach vorne.
12. **Hochkontrast und DPI:** Windows-Kontrastdesign einschalten: Kopfzeile, Tabs (aktiver Tab, Fokusrahmen,
    Dirty-Punkt), Menü und Einstellungsfenster sind lesbar. Anzeige auf 150 % und 200 % skalieren (auch das Fenster
    zwischen Monitoren unterschiedlicher DPI ziehen): Kopfzeile 34 DIP, Tabtexte, ×-Knöpfe und Pfeile sind scharf und
    nicht abgeschnitten.

## Tabs und Fenster

Tabs lassen sich wie in Chrome ziehen (Entscheidungen 84–87): in der Leiste umsortieren, aus dem Fenster herausziehen
(es entsteht ein eigenes Fenster, das unter dem Mauszeiger mitkommt) und auf die Leiste eines anderen Fensters ziehen.
Ganze Fenster lassen sich an eine andere Tab-Leiste andocken (Entscheidungen 88–89): an der Titelleiste verschieben und
über der Tab-Leiste eines anderen Fensters loslassen.

**Bedienung**

- **Umsortieren:** Tab fassen und waagerecht ziehen. Nach wenigen Pixeln folgt er der Maus, die anderen Tabs gleiten
  zur Seite; Loslassen setzt ihn ein, Esc lässt alles zurückgleiten. Der aktive Tab bleibt aktiv. In einer
  scrollenden Leiste (viele Tabs) scrollt die Leiste am linken und rechten Ende mit.
- **Herausziehen:** den Tab mehr als 32 DIP über oder unter die Leiste oder seitlich aus dem Fenster ziehen. Ein neues
  Fenster in der Größe des alten (bei maximiertem Fenster in der wiederhergestellten Größe) übernimmt das Dokument und
  hängt mit dem Tab-Kopf unter dem Mauszeiger, solange die Taste gedrückt ist. Loslassen außerhalb jeder Tab-Leiste
  lässt es dort stehen. Hat das Fenster nur diesen einen Tab, wird das Fenster selbst verschoben (ein maximiertes
  vorher wiederhergestellt).
- **Einfügen:** über die Tab-Leiste eines anderen Fensters der App (oder zurück über die eigene) ziehen: Eine
  Einfügemarke zeigt die Stelle, Loslassen fügt den Tab dort ein und aktiviert das Fenster; das Fenster, das den Tab
  trug, schließt sich, wenn es leer ist. Ist dieselbe Datei dort schon offen, wird trotzdem eingefügt (zwei
  unabhängige Tabs).
- **Esc** während des Ziehens bricht ab: Der Tab kehrt an seine ursprüngliche Stelle zurück, ein mitgezogenes
  Einzel-Tab-Fenster an seinen ursprünglichen Platz.
- Was der Tab mitnimmt: Ansicht (Zoom, Scrollposition, Seite), Textauswahl, Seitenauswahl der Leiste, Annotationen,
  Formularwerte, Undo-Stapel, Dirty-Marker und Suchtreffer; nichts wird neu geöffnet oder gespeichert. Während das
  Dokument gespeichert, exportiert oder gedruckt wird, lässt sich der Tab nur umsortieren (Hinweis in der
  Statusleiste, wenn man ihn herauszieht).
- **Fenster andocken:** Ein Fenster an seiner Titelleiste oder am leeren Teil der Kopfzeile neben den Tabs verschieben
  (die normale Fensterverschiebung von Windows, auch ein maximiertes, das Windows dabei wiederherstellt; Doppelklick
  auf den leeren Teil maximiert wie die Titelleiste) und loslassen, während der **Mauszeiger** über der Tab-Leiste
  eines anderen Fensters der App steht (oder bis 8 DIP daneben): Alle Tabs des Fensters wandern als zusammenhängender
  Block in ihrer Reihenfolge an die Einfügemarke, der dort aktive Tab bleibt aktiv, das Zielfenster kommt nach vorne,
  das verschobene Fenster verschwindet ohne Rückfrage. Während des Verschiebens zeigt die Zielleiste die Einfügemarke
  mit einem Platzhalter („3 Tabs“, bei einem Tab dessen Name), und das verschobene Fenster wird halbtransparent (60 %).
  Entscheidend ist nur der Zeiger, nicht wie weit sich die Fenster überdecken. Ein bloßer Klick auf die Titelleiste
  dockt nie an, auch wenn sie über einer fremden Tab-Leiste liegt; erst wenn das Fenster wirklich bewegt wird.
  **Strg** beim Loslassen (oder gedrückt gehalten: keine Marke, das Fenster bleibt deckend) verhindert das Andocken,
  **Esc** bricht das Verschieben ab. Größe ändern an den Rändern und Verschieben mit der Tastatur (Alt+Leertaste)
  docken nie an. Wird ein Dokument des Fensters gerade gespeichert, exportiert, gedruckt oder geöffnet, ist Andocken
  gesperrt: keine Marke, stattdessen direkt unter dem Zeiger der Hinweis „Speichern läuft, Andocken derzeit nicht
  möglich“ (bzw. Drucken, Export, Öffnen), solange der Zeiger über einer Ziel-Leiste steht. Mitgenommen wird alles wie
  beim Tab-Ziehen; die Scrollposition gilt in Seitenkoordinaten, damit sie in einem anders großen Fenster oder auf einem
  Monitor mit anderer Skalierung dieselbe Stelle zeigt. Dieselbe Datei darf im Ziel schon offen sein (zwei unabhängige
  Tabs).

**Drag-Controller.** Die Entscheidungen trifft `TabDragController` im Core (Zustände `Idle`, `Pressed`, `Reordering`,
`Detached`, `Merging`, `Cancelled`; Übergangstabelle in Entscheidung 86) aus Zeigerposition und Geometrie in
physischen Bildschirmpixeln; die App (`TabDragOperation` pro Geste, `TabStrip.Drag`, `MainWindow.TabDrag`,
`NativeWindows`) liefert die Eingaben und führt aus:

```
Maus (Leiste mit Mausfang) ─▶ TabDragOperation ─▶ TabDragController (Core): Zustand, Ziel, Versatz
   │ GetCursorPos (px)          │  Geometrie: TabStrip.GetGeometry (PointToScreen, px), Fenster unter dem Zeiger
   │                            │  (EnumWindows, Z-Reihenfolge, gezogenes Fenster ausgeschlossen)
   ▼                            ▼
 Esc (InputManager.PreProcessInput)    Reordering ─▶ TabStrip: RenderTransforms, Animation; Loslassen: TabManager.Move
                                       Detached   ─▶ MainWindow.TearOffTab (neues Fenster, TabManager.Detach/Attach)
                                                     oder das Einzel-Tab-Fenster selbst; SetWindowPos unter den Zeiger
                                       Merging    ─▶ Einfügemarke der Zielleiste; Loslassen: MoveAllTabsTo (wie unten)

Titelleiste (Verschiebeschleife von Windows) ─▶ WindowMoveDocking (Hook der Fensterprozedur)
   │ WM_SYSCOMMAND SC_MOVE / WM_ENTERSIZEMOVE / WM_MOVING / WM_EXITSIZEMOVE ─▶ WindowMoveTracker (Core): Move? Maus?
   │ GetCursorPos, Strg (GetAsyncKeyState), alle 25 ms auch ohne Bewegung
   ▼
 WindowDockPolicy (Core) ─▶ TabBarHitTest (Core, dieselbe Zielsuche wie beim Tab-Ziehen, Fenster aus TabDropWindowsAt)
   │  Dock      ─▶ Zielleiste: Marke + Platzhalter (TabStrip.Dock), eigenes Fenster 60 % (WS_EX_LAYERED)
   │  Blocked   ─▶ Hinweis in der eigenen Leiste unter dem Zeiger, keine Marke
   │  Suppressed/None ─▶ nichts
   ▼ WM_EXITSIZEMOVE: Maustaste oben und kein Esc = losgelassen
 MainWindow.MoveAllTabsTo ─▶ TabManager.TransferAllTo (DetachAll hier, AttachRange dort, Rückfall bei Fehlern)
                          ─▶ CloseRequested ─▶ CloseAfterLastTabLeft (ohne Rückfrage), Zielfenster.Activate
```

| Schwelle (DIP, mit der Skalierung der Leiste umgerechnet) | Wert | Zweck |
|---|---|---|
| Mindestdistanz | System (`MinimumHorizontalDragDistance`, meist 4) | Klick vs. Ziehen |
| `ReorderHysteresis` | 4 | Ziel wechselt erst 4 DIP nach der Halb-Überdeckung (kein Hin- und Hergleiten) |
| `DetachDistance` | 32 | Abreißen über/unter der Leiste; zurück erst, wenn der Zeiger wieder in einer Leiste ist |
| `MergeLeaveMargin` = `TabBarHitTest.LeaveTolerance` | 12 | Einfügemarke verschwindet erst 12 DIP außerhalb der Zielleiste (Tab und Fenster) |
| `MergeEnterMargin` = `TabBarHitTest.EnterTolerance` | 8 | Zielleiste gilt schon 8 DIP vor ihrem Rand (Tab und Fenster) |
| `WindowDockPolicy.TranslucentOpacity` | 0,6 | Deckkraft des verschobenen Fensters über einer Zielleiste |
| Zeitgeber beim Fensterverschieben | 25 ms | Strg-Wechsel und Fenster darunter auch bei ruhendem Zeiger |
| Randzone der scrollenden Leiste | 24 | Mitscrollen beim Ziehen (alle 40 ms 10 DIP) |
| `TabWindowPlacement.MinVisible` | 120 | so viel eines losgelassenen Fensters bleibt im Arbeitsbereich |

**Fenstermodell.** Ein Prozess, beliebig viele `MainWindow`s; jedes hat seinen eigenen `TabManager`, Canvas und
Seitenleiste. Gemeinsam (global) bleiben die Caches mit ihrem einen Limit, der Render-Vorrang, die Einstellungen
(`SettingsService`), die PDFium-Sperre und die Einzelinstanz-Pipe. Eine Sitzung gehört immer genau einem Fenster und
wechselt es nur über `TabManager.Detach` (dort) und `TabManager.Attach` (hier); das ist für beide Fenster ein
gewöhnlicher Tabwechsel (Ansicht sichern bzw. wiederherstellen, Aufträge abbrechen bzw. neu anfordern, Index pausieren
bzw. fortsetzen). Alle Tabs eines Fensters auf einmal wechseln über `TabManager.TransferAllTo` (`DetachAll` dort,
`AttachRange` hier, atomar mit Rückfall); das nutzen das Andocken eines Fensters und das Einfügen eines gezogenen
Einzel-Tab-Fensters gleichermaßen (`MainWindow.MoveAllTabsTo`). Die Anwendung endet mit dem letzten Fenster
(`ShutdownMode.OnLastWindowClose`); ein Fenster, das seinen letzten Tab abgibt, schließt sich ohne Rückfrage.

**Manuelle Prüfliste** (Mausgesten, echte Monitore und DPI lassen sich im UI-Test nicht nachstellen; der UI-Test
„tabdrag“ fährt dieselben Wege mit synthetischen Zeigerpositionen)

1. **Umsortieren:** In einem Fenster mit fünf Tabs den zweiten nach rechts ziehen: Er folgt der Maus ohne Verzögerung,
   die Nachbarn gleiten zur Seite, ab halber Überdeckung tauscht er; Zittern an dieser Stelle lässt den Nachbarn nicht
   hin- und herspringen. Loslassen: Tab an der neuen Stelle, ohne Sprung, weiterhin aktiv. Dasselbe nach links und
   bis an beide Enden (der Tab bleibt in der Leiste). Während des Ziehens Esc: alles gleitet zurück, die Reihenfolge
   ist unverändert, auch wenn das Such-Popup offen ist (es bleibt offen). Mit 25+ Tabs am rechten Ende verweilen: Die
   Leiste scrollt mit.
2. **Abreißen:** Einen Tab langsam nach unten ziehen: bis knapp 32 DIP bleibt er in der Leiste (an der Schwelle
   zittern: kein Flackern), darüber erscheint ein neues Fenster gleicher Größe mit dem Tab-Kopf unter dem Zeiger und
   folgt ihm ruckelfrei. Im alten Fenster ist der rechte Nachbar aktiv. Loslassen: Das neue Fenster bleibt dort und ist
   aktiv; Zoom, Scrollposition, Seite, Textauswahl, Seitenauswahl, Markierungen, Formularwerte und Suchtreffer stehen
   wie vorher, das Such-Popup erscheint nach dem Loslassen.
3. **Einfügen in ein anderes Fenster:** Den Tab aus Schritt 2 (oder eines dritten Fensters) über die Leiste eines
   anderen Fensters ziehen: Einfügemarke zwischen den Tabs, sie folgt dem Zeiger und verschwindet erst ein Stück
   unterhalb der Leiste. Loslassen: Der Tab sitzt an der Marke, ist aktiv, das Zielfenster ist vorne, das leere Fenster
   ist weg. Liegt ein fremdes Fenster über der Zielleiste, erscheint dort keine Marke.
4. **Einzel-Tab-Fenster verschieben:** Den einzigen Tab eines Fensters ziehen: Das Fenster selbst folgt (kein zweites
   Fenster, kein leeres bleibt zurück); über einer anderen Leiste loslassen: Einfügen, das Fenster schließt sich.
5. **Zurückziehen in die eigene Leiste:** Einen Tab abreißen und ohne Loslassen zurück über die eigene Leiste ziehen:
   Marke, Loslassen setzt ihn dort ein, das temporäre Fenster verschwindet.
6. **Esc beim Herausziehen:** Abreißen, weit wegziehen (auch über eine fremde Leiste), Esc: Der Tab steht wieder an
   seiner alten Stelle im Quellfenster, das temporäre Fenster ist weg. Beim Einzel-Tab-Fenster: Esc legt das Fenster an
   seinen alten Platz zurück (ein vorher maximiertes ist wieder maximiert).
7. **Mehrere Monitore mit unterschiedlicher Skalierung** (z. B. 100 % und 150 %): Einen Tab abreißen und über die
   Monitorgrenze ziehen: Das Fenster wird beim Wechsel umskaliert, der Tab-Kopf bleibt unter dem Zeiger (kein Springen,
   kein Pendeln an der Grenze). Auf dem zweiten Monitor in die Leiste eines dortigen Fensters einfügen. Ein Fenster an
   den oberen Rand ziehen: Die Titelleiste bleibt im Bild; nach dem Loslassen am Rand bleibt das Fenster erreichbar.
8. **Maximiertes Fenster:** Aus einem maximierten Fenster mit mehreren Tabs einen Tab abreißen: Das neue Fenster hat
   die wiederhergestellte Größe. Ein maximiertes Fenster mit einem Tab am Tab ziehen: Es wird wiederhergestellt und
   folgt; Esc maximiert es wieder. In ein maximiertes Fenster einfügen.
9. **Ungespeicherte Änderungen bleiben erhalten:** Seite drehen, markieren, Formularfeld füllen (Dirty-Punkt), Tab in
   ein anderes Fenster ziehen: Dirty-Punkt und „*“ im Titel des neuen Fensters, Strg+Z nimmt die letzte Änderung zurück,
   Strg+S speichert. Während eines laufenden Speicherns oder Drucks den Tab herausziehen: geht nicht, einmal ein
   Hinweis in der Statusleiste; Umsortieren geht.
10. **Letztes Fenster:** Alle Tabs in ein Fenster ziehen (die anderen schließen sich), dann dieses schließen: Die App
    beendet sich (Prozess weg), offene Änderungen werden vorher abgefragt.

**Manuelle Prüfliste: Fenster andocken** (die Verschiebeschleife von Windows lässt sich nicht skripten; der UI-Test
„windock“ speist dieselbe Nachrichtenfolge mit synthetischen Zeigerpositionen ein, Leisten und Transparenz sind echt)

11. **Fenster mit einem Tab:** Fenster B (ein Tab) an der Titelleiste über die Leiste von Fenster A ziehen: Marke mit dem
    Namen des Tabs an der Zeigerposition, B halbtransparent, A bleibt hinten und wird nicht aktiviert. Loslassen: Der Tab
    steht in A an der Marke und ist aktiv, A ist vorne und aktiv, B ist weg (keine Rückfrage, auch wenn der Tab
    ungespeicherte Änderungen hat).
12. **Fenster mit mehreren Tabs:** B mit drei Tabs (der mittlere aktiv) andocken: Platzhalter „3 Tabs“; danach stehen
    die drei zusammenhängend in ihrer Reihenfolge in A, der vorher aktive ist aktiv.
13. **Einfügeposition:** jeweils loslassen links vom ersten Tab (vorn), zwischen zwei Tabs (Mitte) und rechts vom letzten
    bzw. im leeren Teil der Leiste (hinten); mit 25+ Tabs in A (scrollende Leiste) an beiden sichtbaren Enden.
14. **Strg beim Loslassen:** über der Leiste Strg drücken: Marke weg, B wieder deckend; mit gedrückter Strg-Taste
    loslassen: B bleibt als eigenes Fenster an der neuen Stelle, nichts wird zusammengeführt. Strg wieder loslassen,
    während B noch gezogen wird: Marke und Transparenz kommen zurück.
15. **Esc während des Ziehens:** über der Leiste Esc drücken (Maustaste noch unten): B springt an seinen Ausgangsplatz,
    Marke und Transparenz verschwinden, kein Andocken; erst danach die Maustaste loslassen.
16. **Zeiger knapp neben der Leiste:** B so ziehen, dass der Zeiger etwa 5 DIP über oder unter der Leiste von A steht:
    Marke erscheint; zittern an der Kante lässt sie nicht flackern; ab etwa 12 DIP verschwindet sie. B mit großer
    Überdeckung über A ziehen, Zeiger aber über A's Dokument: keine Marke (nur der Zeiger zählt).
17. **Überlappende Fenster:** B so über A legen, dass B's Titelleiste genau über A's Tab-Leiste liegt (z. B. einen Tab
    knapp unter die Leiste abreißen): B's Titelleiste nur anklicken: nichts. B dort anfassen und ein Stück waagerecht
    verschieben: Marke sofort, Loslassen dockt an (mit Strg nicht). A maximiert, B oben in der Bildschirmmitte über A's
    Leiste ziehen, sodass die Snap-Leiste von Windows erscheint: Die Marke bleibt, Andocken funktioniert.
18. **Zielfenster teilweise verdeckt:** ein fremdes Fenster (z. B. Editor) über einen Teil von A's Leiste legen: Über dem
    fremden Fenster keine Marke, über dem freien Teil der Leiste schon.
19. **Zwei Monitore mit unterschiedlicher Skalierung** (z. B. 100 % und 150 %): B vom einen auf den anderen Monitor auf
    A's Leiste ziehen: Marke an der richtigen Stelle, die 8-DIP-Toleranz ist auf beiden Monitoren gleich groß;
    Andocken; Zoom, Seite und sichtbare Stelle des Dokuments stimmen im anderen Fenster (Seitenkoordinaten).
20. **Maximiertes Quell- und Zielfenster:** B maximiert an der Titelleiste ziehen: Windows stellt es wieder her, danach
    gilt dieselbe Regel (Marke über A's Leiste, Andocken). A maximiert als Ziel: Andocken, A bleibt maximiert.
    Größe von B an Rändern und Ecken über A's Leiste ändern: nie Marke, nie Andocken. Alt+Leertaste → Verschieben mit
    den Pfeiltasten und Enter über A's Leiste: kein Andocken.
21. **Laufendes Speichern:** in B ein großes Dokument speichern (oder drucken) und B sofort über A's Leiste ziehen: keine
    Marke, B bleibt deckend, unter dem Zeiger „Speichern läuft, Andocken derzeit nicht möglich“ (beim Drucken „Drucken
    läuft …“), der Hinweis verschwindet außerhalb der Leiste; Loslassen: nichts wird zusammengeführt. Nach dem Speichern
    geht es.
22. **Ungespeicherte Änderungen bleiben erhalten:** in B Seiten drehen, markieren, ein Formularfeld füllen, zoomen und
    scrollen, dann andocken: Dirty-Punkte und „*“ im Titel von A, Strg+Z nimmt die letzte Änderung zurück, Zoom und
    Stelle im Dokument wie vorher, Strg+S speichert; dieselbe Datei in A und B bleibt als zwei Tabs bestehen.
23. **Fensterlage:** B nur verschieben (nicht über einer Leiste loslassen), B schließen, App neu starten: das Fenster
    öffnet an der neuen Stelle. Nach dem Andocken wird die Lage des verschwundenen Fensters nicht gemerkt.
24. **Unter dem Debugger:** die App aus Visual Studio mit F5 starten (XAML-Diagnose und In-App-Werkzeugleiste an), zwei
    Fenster öffnen, B an der Titelleiste über A's Leiste ziehen: Marke, Loslassen dockt an. Ebenso einen Tab aus B auf
    A's Leiste ziehen (Entscheidung 98).

## Suche

Gesucht wird in einem **Such-Popup** (Entscheidung 67), einem schwebenden Panel mit abgerundeten Ecken und leichtem Schatten
(Entscheidung 99). Die Lupe ganz rechts in der Werkzeugleiste (Tooltip „Suchen
(Strg+F)“) oder Strg+F öffnet es oben rechts unter der Werkzeugleiste, über dem Dokument und links neben der
Scrollleiste; es verschiebt keinen Inhalt. Im Popup: Suchfeld mit Lupe (sofort fokussiert), Zähler „3 / 27“, vorheriger und
nächster Treffer, „Groß-/Kleinschreibung beachten“ als Umschalter „Aa“ (Alt+G, Standard aus) und Schließen.

- **Suche beim Tippen:** Ohne Enter startet die Suche 200 ms nach dem letzten Tastendruck. Jede neue Eingabe bricht die
  laufende Suche sofort ab. Gesucht wird ab 2 Zeichen (bei 1 Zeichen „Mindestens 2 Zeichen“), höchstens 10.000
  Treffer („10.000+“). Treffer erscheinen Seite für Seite; der erste Treffer ab der aktuellen Scrollposition (nicht ab
  Dokumentanfang) wird sofort angesprungen und stärker hervorgehoben (orange, die übrigen gelb; nur die Farbe unterscheidet sie). Am
  Dokumentende geht es zyklisch weiter. Ohne Treffer: „Keine Treffer“, das Feld wird rot.
- **Normalisierung:** Ligaturen (ﬁ, ﬂ, ﬀ, ﬃ, ﬄ, ﬅ, ﬆ, Ĳ) gelten als ihre Buchstaben, geschützte und mehrfache
  Leerzeichen, Tabulatoren und Zeilenumbrüche als ein Leerzeichen; Phrasen über Zeilenumbrüche werden also gefunden.
  Unsichtbare Zeichen (Nullbreiten-Leerzeichen) zählen nicht. Wasserzeichen, Logos und doppelt gezeichnete Zeichen
  werden nicht gefunden. Die Markierung nutzt dieselben Zeilenrechtecke wie die Textauswahl und wirkt wie ein
  Textmarker: Sie wird mit dem Seitenbild multipliziert, der Text bleibt scharf und schwarz, nur das Papier färbt sich
  (Entscheidung 91).
- **Esc** schließt das Popup, auch wenn der Fokus in der Hauptansicht liegt, und hat Vorrang vor allen anderen
  Esc-Aktionen (Auswahl aufheben, Werkzeug beenden …). Die Treffer verschwinden. Beim erneuten Öffnen steht der zuletzt
  benutzte Begriff vollständig markiert im Feld (Lostippen ersetzt ihn), und die Suche läuft sofort wieder.
- **Tabs und Fenster:** Der Suchbegriff gehört zum Fenster, die Treffer zum Dokument. Wechselt man bei offenem Popup den
  Tab, wird das neue Dokument mit demselben Begriff durchsucht; eine dort schon vollständige Suche nach demselben
  Begriff erscheint sofort mit ihrem aktuellen Treffer. Nach dem Umsortieren, Einfügen, Löschen oder Drehen von Seiten
  läuft eine offene Suche neu.

| Taste | Wirkung |
|---|---|
| Strg+F | Such-Popup öffnen; ist es offen: Fokus ins Feld, Text markiert |
| Tippen | sucht nach 200 ms Pause (ab 2 Zeichen) |
| Enter / Umschalt+Enter | nächster / vorheriger Treffer (zyklisch) |
| F3 / Umschalt+F3 | nächster / vorheriger Treffer; bei geschlossenem Popup öffnet F3 es mit dem letzten Begriff |
| Esc | Popup schließen, Treffer ausblenden |
| Alt+G (im Popup) | „Groß-/Kleinschreibung beachten“ umschalten |

**Geschwindigkeit: Suchindex** (Phase J3, Entscheidungen 68–73). Gesucht wird nicht mehr in den Seitentexten der
Ansicht, sondern in einem Suchindex: pro Seite nur der normalisierte Text in Lesereihenfolge und die Position jedes
Zeichens, ohne Zeichenboxen (ca. 30 KB pro Lehrbuchseite). Er wird gleich nach dem Öffnen im Hintergrund gebaut,
sobald die erste Seite zu sehen ist, ab der Seite im Blick nach beiden Seiten. Rendern, Scrollen und Zoomen haben
Vorrang: Solange Kacheln anstehen oder in den letzten 250 ms gescrollt oder gezoomt wurde, wartet der Index; ein Tab im
Hintergrund pausiert seinen Index. Ist der Index fertig, dauert eine Suche Millisekunden. Sucht man, während er noch
entsteht, erscheinen die Treffer der fertigen Seiten sofort und die übrigen live; der Zähler zeigt dann „3 / 27+“.
Rechts in der Statusleiste steht dabei klein „Index wird erstellt 37 %“. Gescannte Seiten mit Textebene werden zuerst
aus dieser Textebene durchsuchbar und danach mit der eigenen Texterkennung neu gelesen. Bis dahin sind ihre Treffer
vorläufig: Der Zähler zeigt „3 / 27 (vorläufig)“, und Treffer können sich noch ändern (Entscheidung 75). Die Treffer
und ihre Markierungen sind dieselben wie vorher (geprüft an allen Beispieldateien). Die Markierungsrechtecke entstehen
erst für Seiten, die angezeigt oder angesprungen werden.

| Gemessen (450 Seiten Lehrbuch, Entscheidung 72) | vorher | nachher |
|---|---|---|
| erste Suche | 2,1 s (3,8 s beim Scrollen) | Index 1 s im Hintergrund nach dem Öffnen, dann 5–13 ms |
| jede weitere Suche | 90–145 ms | 5–13 ms |
| Speicher | Seitentexte im gemeinsamen Cache (ca. 75 Byte/Zeichen, verdrängbar) | Index 13,7 MB, bleibt bis zum Schließen |

Optional (Einstellungen → „Suche“ → „Suchindex auf der Festplatte zwischenspeichern“, **Standard aus**) wird der
fertige Index unter `%LOCALAPPDATA%\PdfViewer\SearchIndex` gespeichert und beim nächsten Öffnen der unveränderten Datei
in Sekundenbruchteilen geladen; bei gescannten Dokumenten mit Texterkennung spart das die OCR aller Seiten. Die Dateien
enthalten den Text der Dokumente lesbar; Ausschalten löscht sie.

Nicht im Umfang: Treffer über Seitengrenzen, Regex- und Wortsuche, Suche in Annotationen.

## Links

Links in PDFs lassen sich anklicken (Entscheidungen 76–83). Erkannt werden Link-Annotationen der Datei (URI-Aktionen,
interne Sprungziele) und Adressen, die nur als Text auf der Seite stehen (`https://…`, `www.…`).

```
Seite sichtbar ─▶ PageLinkCache (pro Dokument, 64 Quellseiten, ein Hintergrund-Worker)
                    └─▶ PdfiumSources : IPageLinkProvider ─▶ PdfiumLinks (unter PdfiumLibrary.Sync)
                          Link-Annotationen (FPDFAnnot_GetLink, FPDFLink_GetAction, FPDFAction_GetURIPath, …)
                          + Text-URLs (FPDFLink_LoadWebLinks) ─▶ PageLink (Rechtecke in Seitenkoordinaten)
                                                                   └─▶ LinkPolicy.Evaluate (einmal, im Worker)
Mausbewegung ─▶ PageTransform.ToPage ─▶ PageLinks.HitTest (nur Rechtecke, kein PDFium) ─▶ Hand + Tooltip
Klick ohne Ziehen ─▶ interner Link: Sprung (Alt+← zurück)
                  ─▶ http/https: LinkConfirmation ─▶ Dialog (wenn nötig) ─▶ Process.Start(Uri.AbsoluteUri)
                  ─▶ alles andere: Statusmeldung, nichts wird geöffnet
```

**Bedienung** (nur im Auswahl-Modus; im Textmarker-, Stift-, Radierer- und Textfeld-Modus sind Links aus): Über einem
Link, der geöffnet werden darf, wird der Mauszeiger zur Hand, nach kurzer Ruhe zeigt ein Tooltip die Zieladresse (lange
Adressen in der Mitte gekürzt) bzw. „Seite n“. Ein Klick ohne Ziehen folgt dem Link; wer vom Link aus zieht, markiert
wie gewohnt Text (ab der System-Mindestdistanz). Formularfelder, Text-Boxen, Textmarker und Striche haben Vorrang vor
Links, Links vor Text. Rechtsklick auf einen Link: „Link öffnen …“ (gleicher Ablauf wie der Klick) und
„Link-Adresse kopieren“ (die geprüfte Adresse), bei internen Links „Zu Seite n springen“.

**Was geöffnet wird (Policy, Entscheidung 77):** ausschließlich `http` und `https`, Groß-/Kleinschreibung egal. Alles
andere (`javascript:`, `file:`, UNC-Pfade und Backslashes, `ftp:`, `mailto:`, `data:`, `ms-…:`, eigene Schemata,
relative Ziele, Programmstarts und andere PDF-Aktionen) wird weder geöffnet noch nachgefragt; ein Klick zeigt kurz
„Dieser Linktyp wird aus Sicherheitsgründen nicht geöffnet“, solche Links bekommen weder Hand noch Tooltip. Vor der
Prüfung werden Leer- und Steuerzeichen am Anfang und Ende entfernt, im Inneren führen sie zur Ablehnung
(„java\tscript:“); höchstens 2048 Zeichen; es muss ein Host vorhanden sein. Geöffnet wird immer die normalisierte,
geprüfte Adresse (`Uri.AbsoluteUri`), nie der Rohtext. Im Text stehende Adressen ohne Schema, die mit „www.“ beginnen,
werden zu `https://www.…` ergänzt.

**Rückfrage (Entscheidung 79):** Standardmäßig fragt ein Dialog „Möchten Sie diesen Link öffnen?“ mit der vollständigen,
markierbaren Adresse (Host fett hervorgehoben), Warnungen bei Benutzerangaben („user@host“: der echte Host wird
genannt) und bei internationalen Hostnamen (zusätzlich in Punycode, Verwechslungsgefahr), einem Hinweis bei ergänztem
„https://“, der Checkbox „Nicht mehr fragen“ und den Buttons „Öffnen“ (Enter) und „Abbrechen“ (Esc). Die Checkbox wirkt
nur zusammen mit „Öffnen“; Abbrechen mit gesetzter Checkbox ändert nichts. Adressen mit Warnung und ergänzte
„www.“-Adressen werden **immer** nachgefragt, auch nach „Nicht mehr fragen“. Geöffnet wird im Standardbrowser; fehlt
er, erscheint eine kurze Meldung.

**Einstellung (Entscheidung 80):** Einstellungen → „Links“ → „Vor dem Öffnen von Links nachfragen“ (Standard an). Wieder
eingeschaltet erscheint die Rückfrage beim nächsten Klick, in allen Fenstern. Gespeichert in `settings.json`
(`ConfirmBeforeOpeningLinks`, Dateiversion 3; ältere Dateien beginnen mit „an“). Die Policy gilt unabhängig davon immer.

**Interne Links (Entscheidung 82):** Inhaltsverzeichnisse und Querverweise springen ohne Rückfrage zur Zielseite und
-position, auch nach Umsortieren, Drehen und Einfügen (das Ziel wird über die Quellseite gefunden). **Alt+←** springt
zurück, **Alt+→** wieder vor (ebenso die Maustasten „Zurück“/„Vorwärts“); jeder Tab hat seinen eigenen Verlauf.

**Speichern (Entscheidung 81):** Link-Annotationen bleiben beim Speichern, Umsortieren, Drehen, Extrahieren und
Hinausziehen erhalten. Interne Links bleiben beim Speichern eines vollständigen Dokuments vollständig erhalten; beim
Zusammensetzen (Seiten gelöscht, extrahiert, dupliziert, andere Dateien eingefügt) nur die Verweise auf spätere Seiten.

**Bekannte Einschränkungen der Links**

- Links werden nicht hervorgehoben (kein Rahmen, keine Unterstreichung); sichtbar ist nur, was die Datei selbst zeichnet.
- Links einer Seite werden erst geladen, wenn sie sichtbar wird (einige Millisekunden im Hintergrund); bis dahin gibt es
  dort keine Hand.
- Text-URLs erkennt PDFium: eine über einen Zeilenumbruch mit Trennstrich geteilte Adresse wird nicht oder nur teilweise
  erkannt; E-Mail-Adressen werden als `mailto:` erkannt und nicht geöffnet.
- Schräge Link-Flächen (/QuadPoints) werden als achsenparallele Rechtecke behandelt.
- Interne Links: Das Zoom-Feld eines Ziels wird ignoriert (der Zoom bleibt); Ziele in anderen PDF-Dateien (GoToR) und
  eingebettete Ziele werden nicht verfolgt. Zum Verlust interner Links beim Zusammensetzen siehe Entscheidung 81.
- Nicht im Umfang: Freigabelisten pro Domain, Link-Vorschau, Öffnen von `mailto:` und anderen Schemata.

**Manuelle Prüfung** (echter Browser, echte Dialoge und Mausgesten lassen sich im UI-Test nicht nachstellen; der UI-Test
ersetzt Dialog und Browser):

1. `samples/New-SamplePdfs.ps1` ausführen, `samples/links.pdf` öffnen. Über „1. HTTP-Link“, „2. HTTPS-Link“, der Text-URL
   in Zeile 5 und „www.example.net/start“ in Zeile 6: Hand, nach kurzer Ruhe Tooltip mit der Adresse (Zeile 6 zeigt
   `https://www.example.net/start`). Über „3. Skript-Link“, „4. Datei-Link“ und „8. Programmstart“: kein Cursorwechsel,
   kein Tooltip; ein Klick zeigt kurz „Dieser Linktyp wird aus Sicherheitsgründen nicht geöffnet“, sonst passiert nichts.
2. **Rückfrage:** Klick auf „1. HTTP-Link“: Dialog mit `http://example.com/http-link`, „example.com“ fett, Adresse
   markierbar und mit Strg+C kopierbar. Esc und „Abbrechen“: nichts öffnet sich. „Nicht mehr fragen“ ankreuzen und
   **Abbrechen**: beim nächsten Klick kommt der Dialog wieder. „Öffnen“: Der Standardbrowser öffnet genau
   `http://example.com/http-link`. „2. HTTPS-Link“: der Browser zeigt `https://example.com/Secure?x=1&y=2` (Schema und
   Host klein).
3. **Nicht mehr fragen:** Checkbox ankreuzen und „Öffnen“: Der nächste Klick auf einen http(s)-Link öffnet ohne Dialog;
   Zeile 6 (`www.`) fragt trotzdem, mit dem Hinweis auf das ergänzte „https://“ und ohne Checkbox.
4. **Wiederaktivieren:** Einstellungen → „Links“ → „Vor dem Öffnen von Links nachfragen“ einschalten (in einem
   zweiten Fenster ebenso wirksam), Fenster schließen: Der nächste Klick fragt wieder. App neu starten: Einstellung bleibt.
5. **Ziehen und Markieren:** Auf „1. HTTP-Link“ drücken und nach rechts ziehen: Es wird Text markiert, kein Dialog.
   Im Textmarker-, Stift-, Radierer- und Textfeld-Modus
   reagieren Links nicht (keine Hand, Klick markiert bzw. zeichnet). Einen Textmarker über „1. HTTP-Link“ legen: Ein
   Klick wählt jetzt die Markierung, nicht den Link.
6. **Rechtsklick** auf „2. HTTPS-Link“: „Link öffnen …“ (mit Rückfrage) und „Link-Adresse kopieren“ (Zwischenablage:
   `https://example.com/Secure?x=1&y=2`). Rechtsklick auf „3. Skript-Link“: nur das normale Menü.
7. **Interne Links:** „7. Interner Link zu Seite 2“: Sprung ohne Dialog zu Seite 2, „Seite 2: Sprungziel“ oben in der
   Ansicht; Alt+← zurück zu Seite 1 an die alte Stelle, Alt+→ wieder vor. „Zurueck zu Seite 1“ auf Seite 2 führt zum
   Seitenanfang von Seite 1. Seite 2 löschen: Der Link auf Seite 1 reagiert nicht mehr, ein Klick meldet die fehlende
   Zielseite. Rückgängig.
8. **Gedrehte Seite:** Seite 3 (gedreht, mit CropBox) – die Hand erscheint genau über „Link auf der gedrehten Seite“.
   Die Seite mit Strg+R weiter drehen, zoomen (50 %, 200 %, 400 %), Seiten in der Leiste umsortieren, die Datei in einem
   zweiten Tab öffnen: Hand und Link liegen immer auf dem Text.
9. **Speichern:** Seiten umsortieren und drehen, speichern, neu öffnen (und in Edge/Chrome/Acrobat): alle Links an
   ihrer Stelle, „7. Interner Link“ springt zur richtigen (verschobenen) Seite.
10. **Eigene echte PDF** mit Fußnoten- oder Quellenlinks (z. B. ein wissenschaftlicher Artikel mit DOI-Links und
    Literaturverweisen): Quellenlinks öffnen nach Rückfrage die richtige Adresse im Browser, Fußnoten- und
    Literaturverweise springen innerhalb des Dokuments, Alt+← führt zurück. Eine Adresse mit „@“ im Host-Teil oder
    Umlauten im Hostnamen zeigt die Warnung (mit Punycode).

## Passwortschutz

Passwortgeschützte PDFs (Entscheidungen 93, 94) öffnen sich wie alle anderen (Menü, Drag & Drop, Doppelklick,
Kommandozeile, zuletzt geöffnete Dateien). Ist ein Passwort nötig, fragt ein Dialog danach: maskiertes Feld, „Passwort
anzeigen“, „Öffnen“ und „Abbrechen“. Nach einem falschen Passwort steht dort rot „Das Passwort ist falsch“, und man kann es
erneut versuchen; Abbrechen öffnet nichts. Beschädigte Dateien und nicht unterstützte Verschlüsselungen melden das als
eigenen Fehler, ohne nach einem Passwort zu fragen. Danach funktioniert alles wie bei ungeschützten Dateien (Ansicht,
Seitenleiste, Suche, Links, Drucken). Gelesen werden RC4 (40/128 Bit), AES-128 und AES-256.

- **Menü → „Passwortschutz entfernen …“** (nur bei einer geschützten Datei): speichert den aktuellen Stand ohne Schutz,
  vorgeschlagen als neue Datei `Name_ohne_Passwort.pdf`. Hat die Datei ein Besitzer-Passwort, das vom Öffnen-Passwort
  abweicht, wird zuerst das Besitzer-Passwort verlangt.
- **Menü → „Mit Passwort schützen …“**: Passwort und Bestätigung, gespeichert als neue Datei `Name_geschützt.pdf`,
  verschlüsselt mit AES-256 (Revision 6, liest jeder aktuelle Reader). Keine Rechteverwaltung (Drucken/Kopieren): Wer das
  Passwort kennt, darf alles. Ein vergessenes Passwort lässt sich nicht wiederherstellen.
- **Länge** (Entscheidung 131): höchstens 127 Bytes, gezählt in UTF-8 (Buchstaben ohne Umlaute 1 Byte, Umlaute und ß
  2, € 3, Emoji 4); ein längeres Passwort lehnt der Dialog mit dieser Grenze ab, gekürzt wird nie. Beim Öffnen wird ein
  längeres Passwort nicht abgelehnt: Nach dem PDF-Standard zählen nur die ersten 127 Bytes, das sagt der Dialog beim
  Tippen. Eine so geöffnete Datei wird beim geschützten Speichern mit einem neuen Passwort geschützt.
- Wählt man im „Speichern unter“ die geöffnete Originaldatei, fragt die App ausdrücklich nach („Original überschreiben?“).
  Geschrieben wird immer erst in eine temporäre Datei, die dann das Ziel ersetzt; bei Fehlern bleibt das Original unverändert.
- **Geschützt bleibt geschützt** (Entscheidungen 112–116): Was aus einer geschützten Datei gespeichert wird, ist
  standardmäßig wieder mit Passwort geschützt (AES-256), und zwar mit dem Passwort, mit dem sie geöffnet wurde.
  - **Strg+S** speichert geschützt, ohne Rückfrage; die Statusleiste meldet „passwortgeschützt (AES-256)“. Wurde die
    Datei nur mit dem Benutzer-Passwort geöffnet (ohne Besitzer-Rechte) oder ohne Passwort, erscheint vorher die Auswahl.
  - **Speichern unter** und **Seiten extrahieren** fragen „Geschütztes Dokument speichern“: „Mit Passwort geschützt
    speichern (empfohlen)“ ist vorgewählt (Enter), „Ohne Passwortschutz speichern“ sagt deutlich, dass jeder die Datei
    öffnen kann. Ohne Besitzer-Rechte wird dafür zuerst das Besitzer-Passwort verlangt, genau wie bei „Passwortschutz
    entfernen“; ohne Besitzer-Passwort gibt es keinen Weg zur ungeschützten Datei. Geschützt speichern ohne
    Besitzer-Rechte warnt, dass Einschränkungen der Originaldatei (Drucken, Kopieren, Ändern) verloren gehen.
  - **Seiten in den Explorer ziehen:** Die Datei ist mit demselben Passwort geschützt. Ohne Besitzer-Rechte (oder ohne
    bekanntes Passwort) bietet das Ziehen keine Datei an; die Statusleiste verweist auf „Seiten extrahieren“. Die
    Datei im Temp-Ordner verschwindet nach dem Ziehen, spätestens beim Schließen des Dokuments.
  - **Drucken** legt nichts in den Temp-Ordner: Die Seiten bleiben im Speicher des Druck-Workers (Entscheidung 175).
  - Abbrechen in einem dieser Schritte lässt Datei, Seiten, Änderungsstand und Rückgängig-Verlauf unverändert.
  - Enthält ein Dokument Seiten aus mehreren Dateien, gilt es als geschützt, sobald eine davon geschützt ist.
- Passwörter werden nirgends gespeichert oder protokolliert (Log, Einstellungen, zuletzt geöffnete Dateien, UI-Test,
  Temp-Ordner). Der Suchindex wird für geschützte Dateien nie auf die Festplatte geschrieben.

**Prüfung:** Automatische Tests, Testdateien (mit Passwörtern) und die vollständige Handprüfung stehen im Abschnitt
[„Prüfung: Geschützte Dokumente (Phase Q)“](#prüfung-geschützte-dokumente-phase-q). Die Verschlüsselung selbst prüfen
Referenzwerte aus Normen und pdf.js, `samples/Verify-Encryption.ps1` mit qpdf und Firefox/Acrobat von Hand
(Entscheidung 132, [„Manuelle Prüfung: Verschlüsselung, Passwörter und
Hintergrundfehler“](#manuelle-prüfung-verschlüsselung-passwörter-und-hintergrundfehler)).

## PDF/A

**Menü → „Als PDF/A speichern …“** (Entscheidungen 189–192) schreibt den aktuellen Stand, auch ungespeicherte Änderungen, als neue Datei
`Name_PDF-A.pdf` im Format PDF/A-2b (ISO 19005-2). Das geöffnete Dokument bleibt, wie es ist: Datei, Änderungen und Rückgängig-Verlauf.

1. **Geschütztes Dokument:** PDF/A erlaubt keine Verschlüsselung. Die App sagt das vorher und fragt; ohne Besitzer-Rechte verlangt sie
   zuerst das Besitzer-Passwort, wie bei jeder ungeschützten Ausgabe.
2. **Umwandeln** im Arbeitsspeicher, in einem eigenen Worker. Bis zur Zustimmung liegt nichts auf der Platte.
3. **Verluste:** Wird etwas entfernt oder geändert, listet ein Dialog es auf. Ist nichts betroffen, fragt niemand.
4. **Keine verlustfreie Umwandlung:** Der Dialog nennt den Grund und bietet als Ausweg jede Seite als Bild an (300 dpi, verlustfrei gepackt). Er sagt, dass
   Textauswahl, Suche und Links dabei verloren gehen; die Eingabetaste bricht ab, Bilder gibt es nur auf ausdrücklichen Klick.
5. **Prüfen:** Ein weiterer Worker prüft die geschriebene Datei, bevor sie ihr Ziel ersetzt. Findet er etwas, gibt es keine Datei.

### Was mit welchem Inhalt geschieht

| Inhalt | Wird umgewandelt, ohne Verlust | Wird entfernt oder geändert, mit Hinweis | Verhindert die verlustfreie Umwandlung |
|---|---|---|---|
| Schriften | nicht eingebettete: die Schrift, mit der dieses Programm sie anzeigt, nur die benutzten Zeichen; widersprüchliche Angaben zu TrueType-Schriften (Breiten, Kodierung) | – | keine passende Schrift auf dem Rechner oder Einbetten vom Hersteller verboten; nicht eingebettete ostasiatische Schriften; fehlende Zeichen, falsche Breiten in anderen Schriftarten; beschädigte oder nicht prüfbare Schriften |
| Farben | RGB und Grau über das sRGB-Ausgabeprofil; CMYK über ein Profil, das der Anzeige in diesem Programm entspricht | beschädigte Farbprofile (Standardfarben), überdruckendes CMYK, Raster und Druckkennlinien | ungültige Farbräume; dieselbe Sonderfarbe mit verschiedener Bedeutung |
| Metadaten | Titel, Verfasser, Thema, Stichwörter, Programme, Daten, neu als XMP geschrieben | alle übrigen XMP-Angaben | – |
| Kommentare, Text-Boxen, Markierungen | bleiben mit Text, Autor, Antworten und Aussehen | nur am Bildschirm sichtbare werden mitgedruckt; ausgeblendete bleiben unsichtbar; solche ohne gespeichertes Aussehen (z. B. fremde Linien) behalten nur ihren Text; Video, Ton, 3D: es bleibt das Standbild | – |
| Links, Lesezeichen | bleiben | Aktionen, die Programme starten, Ebenen umschalten usw. | – |
| Formulare | – | werden zu festem Inhalt der Seite; Signaturen gehen verloren, ihr Bild bleibt | dynamische XFA-Formulare (auch als Bild nicht möglich) |
| Transparenz | bleibt | Mischen in CMYK (wird RGB, wie in der Anzeige) | unbekannte Mischarten |
| Anhänge, JavaScript | – | werden entfernt | – |
| Bilder | bleiben Byte für Byte; LZW wird umgepackt | alternative Fassungen, Glättung beim Vergrößern | unzulässige JPEG-2000-Formen |
| Ebenen | bleiben | schalten nicht mehr von selbst um | – |
| Seiteninhalt | bleibt Byte für Byte (außer eingebrannten Feldern) | – | unbekannte Befehle, fehlende Ressourcen, mehr als 28 Ebenen `q`/`Q`, Seiten unter 1 mm oder über 5 m |
| Aus mehreren Dateien oder Teilen zusammengestellt | Seiten | Lesezeichen, Anhänge und Angaben der Ursprungsdateien, wie bei jedem Speichern | – |

**Was die vorhandenen Speicherwege dafür mitbringen** (geprüft, bevor etwas gebaut wurde): Kein Speicherweg liefert von sich aus PDF/A. Die geprüften Beispiele scheiterten in
veraPDF an Ausgabeprofil, XMP und Datei-ID, je nach Datei auch an nicht eingebetteten Schriften, fehlendem Aussehen oder falschen Merkmalen von Annotationen. Ein ganzes Dokument
aus der Arbeitskopie (Entscheidung 81) behält Schriften, Annotationen, Formular, Lesezeichen, Metadaten, Anhänge und JavaScript unverändert, also auch das Verbotene. Der
Seitenimport (Entscheidung 29) verliert alles, was zum Dokument statt zur Seite gehört.

### Was die Prüfung abdeckt

`ArchiveChecker` (Core) prüft die fertige Datei nach ISO 19005-2, Abschnitt für Abschnitt. Was er nicht beurteilen kann, gilt als Verstoß.

| Geprüft | Nicht geprüft |
|---|---|
| Kopf, Ende, Datei-ID, Querverweise, keine Verschlüsselung (6.1.2–6.1.4) | ob komprimierte Bilddaten (JPEG, JPEG 2000, JBIG2, CCITT) in sich fehlerfrei sind |
| Filter, Längen, keine externen Daten, Grenzwerte (6.1.6–6.1.13) | der Inhalt eines Farbprofils über Kopf, Art, Version und Anzahl der Farben hinaus |
| nur bekannte Befehle, eigene Ressourcen je Inhalt (6.2.2) | ob die Umrisse einer Schrift das richtige Zeichen zeigen |
| Ausgabeprofil, Farbräume, Sonderfarben, Überdrucken (6.2.3, 6.2.4) | die Zuordnung von Zeichen zu Unicode (verlangt erst Stufe u) und die Dokumentstruktur (Stufe a) |
| Grafikzustand, Bilder, JPEG-2000-Kopf, Transparenz (6.2.5–6.2.10) | Barrierefreiheit (PDF/UA) |
| je benutztem Zeichen: Schrift eingebettet, Zeichen vorhanden, Breite passt (6.2.11) | wie andere Programme die Datei darstellen |
| Annotationen, Aktionen, Ebenen, keine Formulare, Skripte und Anhänge (6.3–6.5, 6.8–6.11) | |
| XMP mit Kennzeichnung, nur bekannte Eigenschaften (6.6) | |

Die Prüfung ist strenger als die Norm: Formularfelder, Anhänge und ein anderes Ausgabeprofil als sRGB wären unter Bedingungen erlaubt, die App schreibt sie nie. Einen unabhängigen
Beleg gibt nur ein fremdes Werkzeug: `samples/Verify-PdfA.ps1` wandelt die Beispiele mit dem echten Worker um und lässt sie von veraPDF prüfen (optional, nicht Teil des
Projekts). Stand 2026-12-29 mit veraPDF 1.30.4: alle Ausgaben gültig (Entscheidung 192).

## Große und präparierte Dateien

Keine Datei darf das Programm beenden und damit alle Tabs und ungespeicherten Änderungen mitnehmen. PDFs liest deshalb ein
eigener, abgeschotteter Prozess (Abschnitt „Abschottung“). Bilder und PDFs
werden deshalb vor dem Entpacken an ihren Metadaten gemessen (`ResourceLimits` im Core, Entscheidungen 107–110):

| | ohne Rückfrage | mit Rückfrage „Große Datei öffnen?“ | abgelehnt mit Meldung |
|---|---|---|---|
| Dateigröße (PDF und Bild) | unter 512 MB | 512 MB bis 4 GB | über 4 GB |
| Bild bzw. TIFF-Seite | bis 100 Megapixel | – | über 100 Megapixel |
| Seiten einer TIFF | bis 500 | – | über 500 |
| Pixel aller Seiten eines Bilds | bis 250 Megapixel | bis 1000 Megapixel | darüber |
| PDF-Seiten | bis 100.000 | bis 1.000.000 | darüber |
| PDF-Seitenmaß | 1–14.400 pt | unter 1 pt oder bis 200.000 pt | darüber |

Die Rückfrage nennt Größe und erwarteten Speicherbedarf, „Nein“ ist die Vorgabe. Gilt für alle Wege: Öffnen-Dialog,
Ziehen aus dem Explorer oder einem Browser, Einfügen (Strg+I, Strg+V), Befehlszeile und eine zweite Programminstanz,
zuletzt geöffnete Dateien. Bei „Nein“ oder einer Ablehnung bleiben Tabs, Seiten und Rückgängig-Verlauf unverändert; bei
mehreren Dateien werden die übrigen trotzdem geöffnet bzw. eingefügt. Bilder aus der Zwischenablage werden im Hintergrund
geprüft und dekodiert. Eine geöffnete PDF liegt einmal im Arbeitsspeicher (ihre Dateigröße) und bleibt auf der Platte
ungesperrt.

## Abschottung (PDF-Worker)

PDF-Dateien liest nicht das Programm selbst, sondern ein eigener Prozess je Dokument, `PdfViewer.Worker.exe` („PDF-Viewer
Leseprozess“ im Task-Manager; Entscheidungen 164–177). Eine präparierte Datei, die einen Fehler in PDFium ausnutzt, erreicht damit
nur diesen Prozess: kein Netz, keine Dateien und keine Registry des Benutzers, keine weiteren Programme, keine Fenster, begrenzter
Speicher. Das Programm prüft jede seiner Antworten.

- **Öffnen, Anzeigen, Suchen, Markieren, Links, Inhaltsverzeichnis, Formulare ausfüllen** laufen abgeschottet, ebenso **Speichern, Extrahieren,
  Einfügen, Ziehen in den Explorer und der Passwortschutz**: Jeder Schreibvorgang bekommt für seine Dauer einen eigenen Prozess, der die
  Dateien nur lesen kann und das Ergebnis dem Programm schickt (Entscheidungen 171–173).
- **Drucken** ebenso: Ein eigener Prozess je Auftrag setzt die Seiten zusammen und zeichnet sie. Das Programm prüft jede Seite vollständig, bevor
  etwas davon den Drucker erreicht, und gibt sie dann selbst aus; Druckertreiber und Warteschlange bleiben im Programm (Entscheidungen 174–177).
  Endet dieser Prozess, wird der ganze Auftrag zurückgenommen.
- **Bevor eine gespeicherte Datei die alte ersetzt,** öffnet sie ein weiterer Prozess zur Probe. Geht dabei oder beim Schreiben etwas schief,
  bleibt die alte Datei, wie sie war, die Änderungen bleiben im Tab, und Speichern lässt sich wiederholen.
- **Stürzt der Leseprozess ab,** hängt er oder braucht er zu viel Speicher, läuft das Programm weiter. Beim ersten Mal übernimmt ein neuer
  Prozess unbemerkt, danach zeigt der Tab die Ursache und „Neu laden“. Änderungen bleiben erhalten, andere Tabs sind nicht betroffen.
- **Lässt sich der Leseprozess nicht starten** (Virenschutz, fehlende Datei), erscheint eine Meldung, und die Datei wird nicht geöffnet.
- **Spuren auf dem Rechner:** ein Leserecht für den Leseprozess an seinen eigenen Programmdateien, sein leerer Ordner unter
  `%LOCALAPPDATA%\Packages\pdfviewer.worker` und, nur wenn sich das Leserecht dort nicht setzen lässt, eine Kopie seiner Dateien unter
  `%LOCALAPPDATA%\PdfViewer\Worker`. Die Deinstallation entfernt sie; beim ZIP von Hand löschen.

## Oberfläche

Aufbau des Fensters (Phase O, Entscheidungen 100 und 101):

```
┌──────────────────────────────────────────────────────────────────────────────────────────┐
│ [≡ Menü]  [Tab 1 ×] [Tab 2 ×] …                                               Kopfzeile │
├────────────────────┬─────────────────────────────────────────────────────────────────────┤
│ [▯] │ [▦] [≣]      │ [⟳▾] │ [−] [100 %] [+] │ [↶] [↷] │ [4] von 500 … [✎▾][▭▾][💬][⌫][A]│[🔍] │
├────────────────────┼─────────────────────────────────────────────────────────────────────┤
│  Miniaturen oder   │  (Hinweisleiste für Formulare)                                      │
│  Inhaltsverzeichnis│  Hauptansicht                                  ┌── Such-Popup ──┐   │
│                    │                                                └────────────────┘   │
│  Seitenleiste      │                                                                     │
│  (bis unten)       ├─────────────────────────────────────────────────────────────────────┤
│                    │ Statusleiste                                                        │
└────────────────────┴─────────────────────────────────────────────────────────────────────┘
```

- **Seitenleiste** (F9): reicht von der Zeile der Werkzeugleiste bis zum unteren Fensterrand; ihr Kopf liegt auf
  Höhe der Werkzeugleiste. Werkzeugleiste, Hinweisleiste, Hauptansicht und Statusleiste beginnen an ihrem rechten Rand.
  Ausgeblendet nimmt die Werkzeugleiste die volle Breite ein. Breite und Sichtbarkeit bleiben gemerkt; die Trennlinie
  reicht über die ganze Höhe. Beim Umschalten bleiben Zoom und Scrollposition, gecachte Kacheln werden weiterverwendet.
- **Symbol „Seitenleiste ein-/ausblenden“:** ein einziger Button (ein Befehl, ein Zustand). Bei ausgeblendeter Leiste
  steht er ganz links in der Werkzeugleiste, bei eingeblendeter ganz links im Kopf der Leiste, vor den Umschaltern
  Miniaturen/Inhaltsverzeichnis.
- **Werkzeugleiste, von links nach rechts** (nur Symbole; Name und Tastenkürzel im Tooltip und für Screenreader):
  1. Seitenleiste ein-/ausblenden (nur bei ausgeblendeter Leiste)
  2. Drehen (Split-Button: Klick dreht rechts, Pfeil öffnet links, 180°, alle Seiten)
  3. Verkleinern, Zoomfeld, Vergrößern
  4. Rückgängig, Wiederherstellen
  5. Seitenzahlfeld mit „von N“
  6. nur bei Bedarf: Format der Text-Box (Schriftgröße, größer/kleiner, Farbe, Fett, Kursiv, Ausrichtung), danach
     Formulare (Felder hervorheben, Formular zurücksetzen)
  7. „…“ (nur wenn Gruppen nicht passen)
  8. rechtsbündig: Stift (mit Farbbalken, Pfeil: Farbe/Stärke/Deckkraft), Textmarker (mit Farbbalken, Pfeil: Farbe),
     Kommentar, Radieren, Textfeld
  9. ganz rechts: Suchen, Alle Kommentare (Kommentarleiste)

  Zwischen den Gruppen steht eine feine Linie. Ein Zahnrad gibt es nicht mehr: Einstellungen über Menü → „Einstellungen“.
  Die Reihenfolge steht als Daten in `ToolbarConfiguration` (Core) und wird getestet.
- **Symbole** (Segoe Fluent Icons, Rückfall Segoe MDL2 Assets; `IconGlyphTests` prüft jedes verwendete Zeichen in
  beiden Schriften):

  | Element | Zeichen | | Element | Zeichen |
  |---|---|---|---|---|
  | Seitenleiste | U+E8A0 | | Stift | U+E70F |
  | Drehen | U+E7AD | | Textmarker | U+E7E6 |
  | Pfeil eines Split-Buttons | U+E70D | | Radieren | U+E75C |
  | Verkleinern / Vergrößern | U+E71F / U+E8A3 | | Textfeld | U+E8D2 |
  | Rückgängig / Wiederherstellen | U+E7A7 / U+E7A6 | | Suchen | U+E721 |
  | Kommentar | U+E90A | | Alle Kommentare | U+E8F2 |
  | Formularfelder hervorheben | U+E73A | | Formular zurücksetzen | U+E72C |
  | Ausrichtung links/Mitte/rechts | U+E8E4 / U+E8E3 / U+E8E2 | | „…“ (weitere Werkzeuge) | U+E712 |
  | Miniaturen / Inhaltsverzeichnis | U+E8A9 / U+E8FD | | Menü | U+E700 |

- **Schmales Fenster:** Passen nicht alle Gruppen, wandern Gruppen mit niedriger Priorität in das Menü „…“ am rechten
  Ende des linken Teils, zuerst Drehen, dann Rückgängig/Wiederherstellen, Zoom, Formulare, Text-Format, zuletzt die
  Werkzeuge; Seitenzahl, Suche und der Seitenleisten-Button bleiben immer sichtbar (`ToolbarOverflow`, Core). Im Menü
  arbeiten die Gruppen unverändert (es sind dieselben Elemente). Mindestbreite des Fensters 640 DIP.
- **Tastatur:** Tab geht von links nach rechts durch die Werkzeugleiste; Rückgängig/Wiederherstellen nur, wenn möglich.

**Dateien hineinziehen (`DropRouter`, Core):**

| Ziel | PDFs | Bilder (PNG, JPG/JPEG, BMP, TIFF/TIF, GIF; Groß-/Kleinschreibung egal) | gemischt | nicht unterstützt |
|---|---|---|---|---|
| Seitenleiste (Miniaturen, Kopf, Inhaltsverzeichnis) | als Seiten an der Einfügemarke | als Seiten an der Einfügemarke | alle als Seiten, Dateinamen natürlich sortiert | ignoriert, in der Statusleiste genannt |
| Hauptansicht | als Tabs (oder ein neues Fenster laut Einstellung, wenn schon ein Dokument offen ist) | zusammen ein neues, ungespeichertes Dokument | PDFs als Tabs, Bilder als ein neues Dokument | ignoriert, genannt |
| Tab-Leiste | immer als Tabs dieses Fensters an der Marke | ein neues Dokument | wie Hauptansicht, immer hier | ignoriert, genannt |

Seitenleiste: Ein Einfügen ist ein Rückgängig-Schritt und setzt die Änderungsmarke. Über dem Inhaltsverzeichnis wechselt
die Leiste nach 400 ms auf „Miniaturen“ und bleibt dort. Ohne Dokument oder während Speichern/Export/Druck zeigt der
Cursor „nicht erlaubt“, die Statusleiste nennt den Grund. Ein aus dem Browser gezogenes Bild ohne Datei wird wie eine
PNG-Datei behandelt. Diagnose: `PDFVIEWER_DROP_LOG=1`, Zeilen `drop:` im Log.

**Manuelle Prüfung** (das Ziehen aus dem Explorer selbst lässt sich nicht skripten)

1. Ein PNG und ein JPG aus dem Explorer auf die Miniaturen ziehen, vor die erste Seite, zwischen zwei Seiten und hinter
   die letzte: Einfügemarke an der Stelle, danach zwei Seiten mehr; Strg+Z oder das Rückgängig-Symbol entfernt beide.
2. Mehrere PDFs und Bilder gemischt, dazu eine .txt-Datei: alle PDFs und Bilder als Seiten, die .txt in der Statusleiste.
3. Dasselbe auf den Kopf der Seitenleiste ziehen (Marke am ersten sichtbaren Platz, die Leiste rollt nach oben).
4. Ein Dokument mit Inhaltsverzeichnis, Leiste auf „Inhaltsverzeichnis“: Bilder darüber halten – nach knapp einer halben
   Sekunde erscheinen die Miniaturen mit Einfügemarke; loslassen fügt ein. Sofort loslassen fügt nach der aktuellen
   Seite ein.
5. Alle Tabs schließen und ein Bild auf die (leere) Seitenleiste ziehen: Cursor „nicht erlaubt“, Hinweis in der
   Statusleiste. Auf die Hauptansicht gezogen öffnet es als neues Dokument.
6. Ein Bild aus dem Browser auf die Seitenleiste ziehen: eine Seite mehr.
7. F9 mehrmals: Die Werkzeugleiste springt nach rechts und zurück, ohne Flackern der Seiten; Zoom und Position bleiben;
   der Seitenleisten-Button wechselt zwischen Werkzeugleiste und Leistenkopf.
8. Seite drehen, Textmarker setzen, Formularfeld ändern: Rückgängig wird aktiv, der Tooltip nennt die Aktion; Klick macht
   es rückgängig, Wiederherstellen wird aktiv. Tab wechseln: die Symbole zeigen den Stand des anderen Dokuments. Im
   Zoomfeld Strg+Z: nur das Feld wird zurückgesetzt.
9. Fenster bis auf die Mindestbreite verkleinern (mit und ohne Seitenleiste): „…“ erscheint, nichts ist abgeschnitten,
   die Gruppen im Menü funktionieren (Drehen-Pfeil, Zoom, Rückgängig).
10. Anzeigeskalierung 150 und 200 %: Symbole scharf, Klickflächen mindestens 32 × 32 DIP, Tooltips lesbar.
11. Stift-, Textmarker- und Drehen-Menü bei ein- und ausgeblendeter Seitenleiste öffnen: Sie erscheinen unter ihrem
    Button; Strg+F: das Such-Popup steht rechts unter der Werkzeugleiste.

## Gestaltung

Die Oberfläche rund um das Dokument folgt Windows 11 (Fluent), hell oder dunkel, ruhig und einheitlich (Phase M7, Entscheidung 99).
Alle Farben, Schriften, Schriftgrößen, Abstände (4/8-px-Raster), Eckenradien und Rahmen stehen an **einer** Stelle:
`src/PdfViewer.App/Theme/DesignTokens.cs`. `ThemeResources` legt sie unter festen Schlüsseln (`ThemeKeys`, z. B.
`Brush.Accent`) als Ressourcen an, `Theme/Controls.xaml` gestaltet daraus Schaltflächen, Felder, Umschalter, Listen,
Baum, Menüs, Tooltips und Scrollleisten. Selbst gezeichnete Bereiche (Hauptansicht, Miniaturen, Druckvorschau) nehmen
die eingefrorenen Pinsel der Tokens. Die Farben der Oberfläche stehen je Design in `Theme/ThemePalette.cs` (Hell, Dunkel, hoher
Kontrast); die Steuerelemente beziehen alles dynamisch.

**Erscheinungsbild** (Einstellungen → Anzeige, Entscheidungen 160–162): „Wie Windows“ (Standard) folgt dem App-Modus von Windows, auch wenn
er sich bei offener App ändert; „Hell“ und „Dunkel“ gelten fest. Die Änderung wirkt sofort in allen Fenstern und Tabs, ohne den
Zustand der Dokumente zu berühren. PDF-Seiten, Miniaturen, Druck und Export bleiben unverändert. Ein Kontrastdesign von
Windows hat immer Vorrang. Die Werte unten gelten für das helle Design.

- **Farben:** neutrale Flächen (Kopfzeile `#F3F3F3`, Werkzeugleiste/Seitenleiste `#F9F9F9`, Karten und Dialoge weiß,
  hinter den Seiten `#E4E5E7`), eine Akzentfarbe (`#005FB8`) für Primärschaltflächen, Fokus, aktuelle Seite und Auswahl,
  Suchmarkierung gelb `#FFE45C` und aktueller Treffer orange `#FFA040` (multipliziert, der Text bleibt scharf und schwarz).
- **Schrift:** Segoe UI Variable, Rückfall Segoe UI; 14 pt Text, 12 pt Beschriftungen, 20/28 pt Titel. Symbole aus
  Segoe Fluent Icons (Windows 11), Rückfall Segoe MDL2 Assets (Windows 10); Systemschriften werden nicht mitgeliefert.
- **Kontrast:** Jede Text/Hintergrund-Kombination der Tokens erreicht WCAG AA (4,5:1), Rahmen von Kontrollkästchen,
  Umschaltern und Feldern sowie der Fokusring 3:1 (`DesignTokenTests`). Tastaturfokus zeigt ein 2-px-Ring,
  in Eingabefeldern die Schreibmarke, in den Miniaturen die Auswahl (Entscheidung 163).
- **Werkzeugleiste:** nur Symbole (Phase O2, Abschnitt „Oberfläche“), Gruppen mit feinen Trennlinien, Zoom- und
  Seitenfeld so hoch wie die Schaltflächen (32 DIP), Seitenfeld mit „von N“; „…“ erscheint nur, wenn Gruppen nicht passen.
- **Seitenleiste:** Umschalter Miniaturen/Inhaltsverzeichnis oben in der Leiste (zusätzlich zu Menü → „Anzeige“),
  aktive Seite mit Akzentrand, Inhaltsverzeichnis mit Pfeilen und 16 DIP Einrückung je Ebene.
- **Dialoge:** gleicher Aufbau (Titel, Text, Felder, Fußleiste mit den Schaltflächen rechts, Primärschaltfläche in der
  Akzentfarbe); Fehler stehen direkt am Feld (roter Rahmen, Symbol, Text), nicht in einer zusätzlichen Meldung.
- **Einstellungen:** Kategorien links („Allgemein“, „Anzeige“, „Suche“, „Links“), rechts Karten mit Umschaltern und
  einer kurzen Beschreibung unter jeder Option. „Vor dem Öffnen von Links nachfragen“ (nimmt „Nicht mehr fragen“
  zurück) steht unter „Links“.
- **Drucken:** große Vorschau links mit Seitennavigation darunter, Optionen als schmale Spalte rechts (Drucker,
  Exemplare, Seiten, Ausrichtung und Papier, Skalierung, weitere Optionen), „Drucken“ in der Akzentfarbe.
- **Programmsymbol:** rotes Dokument mit Lupe (`src/PdfViewer.App/Assets/AppIcon.png`), als `AppIcon.ico` in die EXE
  eingebettet: Titelleiste, Taskleiste, Alt+Tab, Task-Manager und Explorer (Entscheidung 103). Nach einer Änderung am
  PNG `Assets/New-AppIcon.ps1` ausführen und neu bauen.

Bilder vorher/nachher (gleiche Fenstergröße, Seite und Zoomstufe; UI-Szenario „design“): `docs/screenshots/vorher/`
und `docs/screenshots/nachher/`; dazu für die Suchmarkierung `docs/screenshots/L1-L3-…`.

**Manuelle Prüfung**

1. App bei 100 %, 150 % und 200 % Anzeigeskalierung starten (Windows-Einstellungen → Anzeige), auch beim Verschieben des
   Fensters auf einen anderen Monitor: Symbole, Text und Rahmen scharf, nichts abgeschnitten.
2. Mit Tab durch Werkzeugleiste, Such-Panel und einen Dialog gehen: jedes Element zeigt einen deutlichen Fokusrahmen.
3. Ins Zoom- und Seitenfeld klicken: gleich hoch wie die Schaltflächen daneben; „von N“ neben der Seitenzahl.
4. Strg+F, ein Wort mitten in der Zeile suchen: Panel oben rechts mit Zähler „3 / 27“; Markierung gelb, aktueller Treffer
   orange, Text darunter scharf und schwarz, kein Rahmen, nichts vom Buchstaben davor markiert.
5. Einstellungen öffnen: bisherige Werte sind erhalten; jede Kategorie anklicken; „Vor dem Öffnen von Links nachfragen“
   unter „Links“ umschalten.
6. Druckdialog öffnen, Seitenbereich ändern: die Vorschau aktualisiert sich ohne Einfrieren; „1-3, x“ zeigt den Fehler
   direkt am Feld.

## Build und Start (nur dotnet CLI)

Voraussetzung: .NET SDK 10.0 unter Windows 11 (Entscheidung 170; Zielplattform `net10.0` bzw.
`net10.0-windows10.0.19041.0`, Entscheidung 104). `global.json` legt das neueste installierte SDK 10.0.x fest, auch wenn
ein neueres SDK daneben liegt (Entscheidung 140). Zur Laufzeit wird die .NET 10 Desktop
Runtime (`Microsoft.WindowsDesktop.App` 10.0) benötigt; .NET 10 ist eine LTS-Version.

```bash
dotnet build
```

```bash
dotnet test
```

`dotnet test` führt beide Testprojekte aus. Tests, deren Voraussetzung auf dem Rechner fehlt (Drucker, OCR-Sprache,
erzeugte Beispiele …), werden mit Grund übersprungen (Entscheidung 138). Der allererste Lauf nach einem Build kann einige Sekunden länger
dauern, weil der Virenscanner die frisch kopierte `pdfium.dll` prüft.

**Debug und Release** (Entscheidung 122): Der Debug-Build (Standard) enthält den Diagnose- und Testcode (`--uitest`,
`--selftest`, `--searchbench`, `--loadprobe`, `--sandboxbench`, UI-Test, `OleDropSimulator`, Eingabe- und Drop-Diagnose) und schreibt ein ausführliches
Log; der Release-Build enthält nichts davon, ignoriert diese Startparameter und loggt nur Warnungen und Fehler ohne
Inhalte (Entscheidungen 119–120). Vor einem Commit beide Konfigurationen bauen und testen:

```bash
dotnet build -c Release
dotnet test -c Release
```

Visual Studio: Für `net10.0` ist eine Version mit .NET-10-Unterstützung nötig (Visual Studio 2026). Nach einem Pull,
der das Zielframework ändert (z. B. auf `net10.0-windows10.0.19041.0`, Entscheidung 104), kann der Build mit
„project.assets.json weist kein Ziel für … auf“ scheitern. Visual Studio startet dann die alte, zuletzt erfolgreich
gebaute Version. Abhilfe: Projektmappe → „NuGet-Pakete wiederherstellen“ (oder im Repository-Ordner `dotnet restore`)
und neu erstellen.

```bash
dotnet run --project src/PdfViewer.App -- pfad/zur/datei.pdf
```

**Version** (Entscheidung 105): nur in `Directory.Build.props` (`<Version>`, Major.Minor.Patch). Daraus entstehen
Assembly- und Dateiversion (`1.0.0.0`), die Produktversion (`1.0.0`, ohne Git-Commit, zu sehen in den Dateieigenschaften
der EXE und in „Über PDF-Viewer“) und die Version im eingebetteten `app.manifest`. Dort steht die
zuletzt veröffentlichte Version; geändert wird sie nur vom Release-Workflow (Abschnitt „Release veröffentlichen“).
`LICENSE`, `THIRD-PARTY-LICENSES.md` und der Ordner `licenses/` (Originaltexte aller mitgelieferten Komponenten,
Entscheidung 106) landen beim Bauen und Veröffentlichen neben der EXE.

Veröffentlichen (framework-abhängig, x64):

```bash
dotnet publish src/PdfViewer.App -c Release -r win-x64 --self-contained false
```

Die Ausgabe enthält dann `PdfViewer.exe`, die eigenen DLLs, `PDFiumCore.dll`, `pdfium.dll` (x64), die
Windows-SDK-Projektion (`Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll`), `LICENSE`, `THIRD-PARTY-LICENSES.md` und
`licenses/`; keine Linux- oder macOS-Bibliotheken. Ohne `-r` (und beim normalen Build) liegen die `pdfium.dll` für
win-x86, win-x64 und win-arm64 unter `runtimes/`, ebenfalls ohne Linux/macOS (Entscheidung 106).

Installer und Update-Pakete wie im Release-Workflow lokal bauen und prüfen (Velopack, Entscheidungen 143–146; installiert
nichts, Ergebnis in `%TEMP%\PdfViewer-package`, Netz nur beim ersten `dotnet tool restore`):

```bash
powershell -ExecutionPolicy Bypass -File samples/Test-Package.ps1
```

Zum Programm gehört der Leseprozess: `PdfViewer.Worker.exe`, `.dll`, `.deps.json` und `.runtimeconfig.json` liegen nach jedem Build und jeder
Veröffentlichung neben `PdfViewer.exe` (Projektverweis, Entscheidung 169). Ohne sie öffnet das Programm keine Datei.

Läuft gerade ein PDF-Viewer aus dem Ausgabeordner, sind dessen DLLs gesperrt. Dann in einen eigenen, von Git ignorierten Ordner bauen; die
Tests finden Beispiele und Skripte auch dort:

```bash
dotnet build -c Release --artifacts-path artifacts/release
```

Ein Start ohne Installation (Debug, `dotnet run`, ZIP) ruft Velopack nicht auf und verhält sich wie bisher.

Test-PDFs erzeugen (500 Seiten, gedrehte Seiten, CropBox, ohne Text, defekt, Wasserzeichen, Formulare, Links,
Inhaltsverzeichnis `toc.pdf`, ein
lehrbuchartiges Dokument mit 450 Seiten für die Suchmessung, ein Scan mit OCR-Textebene und Wasserzeichen
`watermark-scan.pdf`, ein Scan mit Paragrafenzeichen `section-scan.pdf`, ein Anmeldeformular `form-registration.pdf`). Unter `samples/` ist keine PDF-Datei eingecheckt,
alle entstehen mit diesem Skript aus selbst geschriebenem Text (Entscheidung 126). Passwortgeschützte Test-PDFs legt das
Skript nicht an: Die Integrationstests und das UI-Szenario „password“ erzeugen sie zur Laufzeit mit dem
Verschlüsselungscode der App (Entscheidung 94), es werden keine Binärdateien eingecheckt:

```bash
powershell -ExecutionPolicy Bypass -File samples/New-SamplePdfs.ps1
```

Übergroße Dateien für die manuelle Prüfung der Grenzwerte (Abschnitt „Große und präparierte Dateien“) erzeugt
`-Oversized` in `samples/oversized/` (nicht im Repository; darunter eine 600 MB große PDF). `-ClipboardImage` legt danach
das Bild mit 30.000 × 30.000 Pixeln im Format „PNG“ in die Zwischenablage:

```bash
powershell -ExecutionPolicy Bypass -File samples/New-SamplePdfs.ps1 -Oversized -ClipboardImage
```

Einzelne Dateien in einen anderen Ordner (so erzeugen die Integrationstests den Scan und das Formular selbst,
`SampleScript`): `-OutDir <Ordner> -Only watermark-scan.pdf,form-registration.pdf`. `Run-UiTest.ps1` erzeugt fehlende
Beispiele vor dem Start.

## Entwicklung

**Commit-Identität** (Entscheidung 127): Commits in diesem Repository tragen nur den GitHub-Benutzernamen und die
noreply-Adresse, nie Klarname, private Domain oder Konto- und Rechnername. Nach dem Klonen einmal repo-lokal setzen
(nicht global):

```bash
git config --local user.name mori9ge
git config --local user.email 320282890+mori9ge@users.noreply.github.com
```

Prüfen, welche Identität wirkt und woher sie kommt (erwartet: `local`, `.git/config`), und was die letzten Commits
tragen:

```bash
git config --show-origin --show-scope user.name
git config --show-origin --show-scope user.email
git log -n 5 --format="%an <%ae>"
```

In den GitHub-Einstellungen („Emails“) sollten „Keep my email addresses private“ und „Block command line pushes that
expose my email“ eingeschaltet sein; dann nutzen auch Merges und Änderungen im Browser die noreply-Adresse.

## Wartung

Jeder Pull Request und jeder Push auf `main` wird von GitHub Actions gebaut und getestet (Check „CI“, Entscheidung 140).
Dependabot öffnet montags Update-PRs, der Lauf „PDFium-Version“ zeigt, wie alt die mitgelieferte PDFium-Bibliothek ist
(Entscheidung 139). Gemergt wird immer von Hand.

### Dependabot-PRs

1. **Lesen:** Versionssprung, Changelog bzw. Release Notes im PR-Text, „Breaking Changes“, geänderte Lizenz. Erlaubt
   bleiben nur MIT, BSD und Apache-2.0.
2. **CI muss grün sein.** In der Zusammenfassung des Laufs stehen die Zahlen je Testprojekt und jeder übersprungene Test
   mit Grund; es dürfen nicht plötzlich mehr werden.
3. **Nachziehen:** Versionen in [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md) im selben PR aktualisieren.
4. **Velopack** (Gruppe „velopack“, Entscheidung 154): Lizenztexte der Rust-Bibliotheken neu erzeugen und die ausgegebene
   SHA-256 in `licenses/README.md` eintragen, Version in `ThirdPartyLicenses` (Core) und beiden Übersichten nachziehen; vorher ist
   CI rot (`LicenseFileTests`). Dabei prüfen, ob `webview2-com-sys` eine neue WebView2-Version mitbringt.

   ```bash
   dotnet tool restore
   powershell -ExecutionPolicy Bypass -File samples/New-VelopackLicenses.ps1
   ```

| PR | Wann mergen |
|---|---|
| Gruppe „xunit-testing“ | in der Regel nach grüner CI. Bei einem Sprung der Hauptversion vorher die Release Notes lesen |
| `github-actions` | nach grüner CI und einem Blick in die Release Notes (bei einer neuen Hauptversion auf geänderte Eingaben achten) |
| PDFium (`bblanchon.PDFium.Win32`, Label „pdfium“) | nach der Prüfung unten, bei Sicherheitskorrekturen innerhalb weniger Tage |
| PDFiumCore (Label „pdfium“) | ebenso nach der Prüfung unten; eilt nicht, es ist nur der Wrapper |
| Sicherheitsupdate | zeitnah, sobald CI grün ist |

### PDFium aktualisieren

PDFium liest fremde Dateien nur im abgeschotteten Leseprozess (Entscheidungen 164–177). Eine Lücke in PDFium erreicht damit nicht das ganze
Benutzerkonto, aber weiterhin das geöffnete Dokument. Updates mit Sicherheitskorrekturen sollen deshalb trotzdem innerhalb weniger Tage auf `main`
sein. Den Abstand zeigt jederzeit:

```bash
powershell -ExecutionPolicy Bypass -File samples/Check-PdfiumVersion.ps1
```

Die `pdfium.dll` kommt aus dem direkt eingebundenen Paket `bblanchon.PDFium.Win32`, der Wrapper PDFiumCore darf älter sein (Entscheidung 193). Für beide
öffnet Dependabot PRs; eilt es, die Version in `PdfViewer.Pdfium.csproj` von Hand ändern. Dann:

1. **Release Notes** lesen: [pdfium-binaries](https://github.com/bblanchon/pdfium-binaries/releases) (alle Builds zwischen alt
   und neu) und, solange der Wrapper älter ist, die Header im Ordner `include/` beider Release-Archive vergleichen: Neue Funktionen stören nicht, eine geänderte
   Signatur oder Struktur verlangt ein passendes [PDFiumCore](https://github.com/Dtronix/PDFiumCore/releases).
2. **PR auschecken und Lizenztexte erneuern** (Entscheidung 106): Texte aus dem Release-Archiv desselben Builds nach
   `licenses/`, Index `licenses/README.md`, Liste `ThirdPartyLicenses` (Core), Jahr im FreeType-Hinweis,
   THIRD-PARTY-LICENSES.md. CI ist rot, bis die genannte Version stimmt (`LicenseFileTests`), **prüft aber nicht, ob die Texte zur neuen Version gehören**.
   Neue Bibliotheken auf ihre Lizenz prüfen und nachsehen, ob inzwischen Rust-Code in der DLL steckt (Entscheidung 193). Hat sich die Texterkennung von
   PDFium geändert, `SearchIndexStore.TextVersion` erhöhen.
3. **Lokal unter Windows:** `dotnet test` in Debug und Release und der UI-Test:

   ```bash
   powershell -ExecutionPolicy Bypass -File samples/Run-UiTest.ps1
   ```

4. **Von Hand prüfen**, mit den Beispielen aus `samples/` und einigen eigenen PDFs:
   - **Rendern:** `sample-500.pdf`, `rotated.pdf`, `watermark.pdf` bei 50, 100 und 400 %: scharf, keine leeren Kacheln,
     schnelles Scrollen flüssig.
   - **Text:** in `columns.pdf` und `watermark.pdf` markieren, kopieren und suchen; die Markierung sitzt auf den Zeichen.
   - **Formulare:** `form.pdf` ausfüllen, speichern, neu öffnen; Werte auch in Edge oder Acrobat sichtbar.
   - **Drucken:** Vorschau und „Microsoft Print to PDF“ mit Textmarker, Text-Box und Strich-Punkt-Linie, Vorschau und Ausgabe gleich. Vorher im
     Quelltext von PDFium (`core/fxge/win32`) nach neuen GDI-Aufrufen sehen (Positivliste, Entscheidung 174).
   - **OCR:** `watermark-scan.pdf`: Text unter dem Wasserzeichen ist vollständig markierbar. `section-scan.pdf`: „§“ ist lesbar.
   - **Verschlüsselung:** mit Passwort schützen, neu öffnen, falsches Passwort, Schutz entfernen;
     `samples/Verify-Encryption.ps1`, möglichst mit qpdf. Ebenso `samples/Verify-PdfA.ps1`, möglichst mit veraPDF: Schriften
     und CMYK-Farben für PDF/A kommen von PDFium (Entscheidung 189).
5. CI grün, dann mergen.

### CI ist rot

1. Im Lauf die Zusammenfassung öffnen: Sie nennt gescheiterte Tests. Details stehen im Schritt und im Artefakt
   „testergebnisse“ (trx, in Visual Studio zu öffnen).
2. Lokal nachstellen: `dotnet build -c Release`, dann `dotnet test -c Release`.
3. Nach Ursache:
   - **NU1901 bis NU1904:** Ein Paket hat eine bekannte Lücke, auch ohne Änderung am Code. Paket aktualisieren; bei einem
     transitiven Paket das direkte, das es mitbringt, oder die sichere Version direkt eintragen. Den Hinweis nur
     unterdrücken (`NuGetAuditSuppress`), wenn er nachweislich nicht zutrifft, mit Begründung unter „Entscheidungen“.
   - **Analyzer-Warnung nach neuem SDK:** beheben, nicht abschalten.
   - **Ein Test scheitert nur auf dem Runner:** Fehlt dort etwas (Drucker, OCR-Sprache), gehört eine Skip-Bedingung an den
     Test (Entscheidung 138). Hängt er an Zeit oder Reihenfolge, den Test robust machen. Nicht einfach neu starten, bis er
     grün ist.
   - **Netz- oder GitHub-Störung** (Wiederherstellen, Actions laden): „Re-run failed jobs“.
   - **Dependabot-PR:** Den PR offen lassen und die Anpassung auf seinem Branch ergänzen, oder mit
     `@dependabot ignore this major version` zurückstellen.
4. Ist `main` rot, hat das Vorrang vor neuen PRs.

### Release veröffentlichen

Beim Start des Workflows „Release“ wird gewählt, ob es ein Patch, Minor oder Major wird; den Rest macht der Workflow
(Entscheidungen 142 und 155). Der Text kommt aus [CHANGELOG.md](CHANGELOG.md): Alles unter „Unreleased“ wird zur neuen Version.
`<Version>` in `Directory.Build.props` ist die zuletzt veröffentlichte Version. Sie und die Versionsüberschriften im Changelog
ändert **nur dieser Workflow**, nie von Hand.

1. **Vorschau** von Version und Text (ändert nichts; `patch`, `minor` oder `major`):

   ```bash
   powershell -ExecutionPolicy Bypass -File .github/scripts/Prepare-Release.ps1 -Bump minor
   ```

2. **Actions → „Release“ → „Run workflow“** auf `main` und die Art des Release wählen, hier am Beispiel 1.2.3:

   | Auswahl | Wofür | Neue Version |
   |---|---|---|
   | `patch` (Vorgabe) | nur Fehlerbehebungen | 1.2.4 |
   | `minor` | neue Funktion | 1.3.0 |
   | `major` | unverträgliche Änderung | 2.0.0 |

   Mit „Nur prüfen …“ entsteht nur ein Artefakt zum Ausprobieren (ZIP, Setup und Update-Pakete), nichts wird veröffentlicht,
   auch der Changelog auf `main` bleibt, wie er ist.
3. Ergebnis: Commit „Release vX.Y.Z“ auf `main` (Changelog mit Überschrift, Datum und Links, „Unreleased“ leer, neue
   `<Version>`), Tag `vX.Y.Z`, Release mit dem Text aus dem Changelog,
   `PdfViewer-X.Y.Z-win-x64.zip` (ohne Installation) und den Velopack-Dateien (Entscheidung 146):
   `PDF-Viewer-win-Setup.exe` (Installer, Link für Benutzer: `…/releases/latest/download/PDF-Viewer-win-Setup.exe`),
   `PDF-Viewer-X.Y.Z-full.nupkg`, ab dem zweiten Velopack-Release `PDF-Viewer-X.Y.Z-delta.nupkg`, `releases.win.json`
   und `RELEASES`. Danach lokal `git pull --tags`. Das ältere Vollpaket für das Delta lädt der Workflow selbst vom letzten
   Release; fehlen dort Velopack-Dateien, entsteht nur das Vollpaket (Hinweis am Lauf). Vorab lokal prüfen:
   `samples/Test-Package.ps1`.

**Offene PRs** mit Changelog-Einträgen nach einem Release prüfen: Git kann ihren Eintrag beim Merge ohne Konflikt in den
Abschnitt der gerade veröffentlichten Version einsortieren; er gehört unter „Unreleased“.

Bricht der Lauf ab, steht der Grund in der Fehlermeldung; bis zum Push ist nichts verändert. Scheitert nur der letzte Schritt
(„Veröffentlichen“), gibt es Commit und Tag schon: den Entwurf unter „Releases“ von Hand veröffentlichen.

**Mit Branch-Schutz** (siehe unten) braucht der Workflow einmalig eine Ausnahme, sonst wird sein Push abgelehnt:

1. Schlüsselpaar ohne Passphrase erzeugen: `ssh-keygen -t ed25519 -f release-key -C release`.
2. Settings → Deploy keys: `release-key.pub` mit „Allow write access“ eintragen.
3. Settings → Secrets and variables → Actions: Secret `RELEASE_DEPLOY_KEY` mit dem Inhalt von `release-key`. Danach beide
   Dateien löschen.
4. Im Ruleset für `main` unter „Bypass list“ „Deploy keys“ hinzufügen.

### Einmalig auf GitHub einrichten (von Hand)

1. **Branch-Schutz für `main`:** Settings → Rules → Rulesets → „New branch ruleset“, Ziel „Default branch“, Status „Active“:
   „Require a pull request before merging“ (0 Freigaben, sonst kann ein einzelner Besitzer nicht mergen), „Require status
   checks to pass“ mit dem Check **CI**, „Block force pushes“. Der Check steht erst nach seinem ersten Lauf zur Auswahl.
   In einem privaten Repository braucht das einen bezahlten GitHub-Tarif; ohne ihn gilt die Regel „nur mit grüner CI
   mergen“ auf Vertrauen.
2. **Dependabot:** Settings → Code security (bzw. „Advanced Security“): „Dependency graph“, „Dependabot alerts“ und
   „Dependabot security updates“ einschalten. Die wöchentlichen Versions-Updates laufen über `dependabot.yml`, sobald die
   Datei auf `main` liegt.
3. **Kosten:** In einem privaten Repository verbrauchen Läufe das Freikontingent an Actions-Minuten des Kontos, Windows
   zählt dabei mehrfach. Ist es aufgebraucht, starten keine Läufe mehr (ohne Zahlungsmittel entstehen keine Kosten).
   Verbrauch: Settings des Kontos → Billing. Öffentliche Repositorys sind frei.

## Bedienung

| Aktion | Eingabe |
|---|---|
| Menü | Button „Menü“ links in der Kopfzeile oder F10: Datei öffnen, Drucken, Speichern, Speichern unter, Als PDF/A speichern, Mit Passwort schützen, Passwortschutz entfernen, Anzeige, Einstellungen, Über PDF-Viewer |
| Version, Lizenzen | Menü → „Über PDF-Viewer“: Name, Version, Copyright, Pflichthinweise (FreeType, IJG, vbAccelerator, Windows SDK), Link auf die MIT-Lizenz (öffnet im Editor) und „Lizenzen von Drittanbietern“ (Fenster mit allen Originaltexten, Liste links, Text rechts, „Lizenzordner öffnen“); Esc oder Enter schließt |
| Lizenzbedingungen | beim ersten Start (und nach geänderten Bedingungen): Text lesen, Häkchen setzen, „Zustimmen und starten“; „Ablehnen und beenden“ oder Esc beendet das Programm (Entscheidung 156) |
| Öffnen | Strg+O, Menü → „Datei öffnen …“ (Mehrfachauswahl), Button im Leerzustand, Drag & Drop auf Ansicht oder Tab-Leiste, Kommandozeile |
| Tabs | Klick, Strg+Tab / Strg+Umschalt+Tab, Strg+1–8, Strg+9 (letzter); schließen mit ×, Mittelklick oder Strg+W; waagerecht ziehen zum Umsortieren, aus der Leiste ziehen für ein eigenes Fenster, auf die Leiste eines anderen Fensters ziehen zum Einfügen (Esc bricht jeweils ab); Rechtsklick: Schließen, Andere schließen, Tabs rechts schließen, Alle schließen, Pfad kopieren, Im Explorer anzeigen; Abschnitt „Tabs und Fenster“ |
| Einstellungen | Menü → „Einstellungen“ (kein Symbol in der Werkzeugleiste): Kategorien „Allgemein“, „Anzeige“, „Suche“, „Links“ |
| Zoom | Strg+Mausrad, Pinch, Strg+Plus/Minus, Zoomfeld (Klick oder Tab markiert die Zahl ohne „ %“, Zahl tippen, Enter übernimmt, Esc verwirft; „125“, „125 %“, „87,5“), Strg+0 (100 %) |
| Scrollen | Mausrad, Touchpad mit zwei Fingern (auch waagerecht und diagonal), Kipprad, Umschalt+Mausrad (waagerecht), Scrollbalken, Pfeiltasten (←/→ waagerecht, wenn die Seite breiter als die Ansicht ist), Bild↑/Bild↓, Leertaste, Pos1/Ende (Dokumentanfang/-ende), Touch-Bildschirm (Ziehen in beide Richtungen) |
| Scrollgeschwindigkeit | Einstellungen → „Anzeige“: Hauptansicht und Leiste getrennt 25–300 %, weiches Scrollen ein/aus |
| Seite springen | Seitenfeld in der Toolbar (Klick oder Tab markiert die Zahl), Enter springt, Esc verwirft |
| Auswahl | Ziehen, Umschalt+Klick, Doppelklick (Wort), Dreifachklick (Zeile), Strg+A, Esc |
| Kopieren | Strg+C oder Kontextmenü „Kopieren“ |
| Suchen | Strg+F oder Lupe (rechts in der Werkzeugleiste): Such-Popup; tippen (sucht nach kurzer Pause), Enter/F3 (nächster), Umschalt+Enter/Umschalt+F3 (vorheriger), Esc (schließen); Abschnitt „Suche“ |
| Debug-Overlay | F12 |
| Textdiagnose / Zeichentabelle als CSV | F4 / Umschalt+F4 |
| Seitenleiste ein/aus, Breite | F9 oder Symbol „Seitenleiste ein-/ausblenden“ (ganz links in der Werkzeugleiste, bei eingeblendeter Leiste ganz links in deren Kopf); Breite per Trennlinie ziehen (wird gespeichert) |
| Seite anzeigen | Klick auf Miniatur, Pfeil ↑/↓, Bild↑/Bild↓, Pos1/Ende in der Leiste |
| Inhaltsverzeichnis | Umschalter oben in der Seitenleiste oder Menü → „Anzeige“ → „Inhaltsverzeichnis“ (nur wenn die PDF eines hat; zurück mit „Miniaturen“); Klick oder Enter springt zur Überschrift, Pfeile bewegen, ←/→ klappen zu/auf, Alt+← zurück; graue Einträge haben kein gültiges Ziel |
| Seiten auswählen (Leiste) | Klick, Strg+Klick, Umschalt+Klick, Strg+Umschalt+Klick, Umschalt+Pfeil, Strg+A |
| Umsortieren | markierte Seiten in der Leiste ziehen (Einfügemarke), Esc bricht ab |
| Löschen | Entf (Leiste), Kontextmenü der Leiste |
| Drehen | Toolbar „Drehen“ (Klick: 90° rechts; Pfeil: links, rechts, alle Seiten rechts/links, 180°), Strg+R (rechts), Strg+Umschalt+R oder Strg+L (links), Kontextmenü der Leiste; wirkt auf die markierten Seiten der Leiste, sonst auf die angezeigte Seite |
| Einfügen | Dateien aus dem Explorer auf die Leiste ziehen (auch auf ihren Kopf und das Inhaltsverzeichnis, Abschnitt „Oberfläche“), Strg+I (Datei), Strg+V (Zwischenablage) |
| Rückgängig / Wiederherstellen | Strg+Z / Strg+Y oder die Pfeil-Symbole in der Werkzeugleiste (Tooltip nennt die Aktion, z. B. „Rückgängig: Seite 4 nach rechts gedreht“); in Textfeldern gilt Strg+Z für das Feld, die Symbole immer für das Dokument |
| Speichern / Speichern unter | Strg+S / Strg+Umschalt+S |
| Als PDF/A speichern | Menü → „Als PDF/A speichern …“, speichert als neue Datei `Name_PDF-A.pdf`; Abschnitt „PDF/A“ |
| Seiten extrahieren | Strg+Umschalt+E oder Kontextmenü; oder markierte Seiten auf Desktop/Explorer ziehen |
| Miniaturgröße | Kontextmenü der Leiste → Miniaturgröße (klein, mittel, groß); in einer schmalen Leiste entsprechend kleiner |
| Textmarker | Auswahl, dann Strg+H, Rechtsklick → Farbfeld oder Toolbar „Textmarker“; ohne Auswahl schaltet der Button den Textmarker-Modus ein (Esc beendet); Pfeil: Farbe |
| Markierung/Strich bearbeiten | Klick wählt aus (gestrichelter Rahmen), Entf löscht; Rechtsklick → entfernen oder Farbe ändern |
| Kommentar | Text markieren oder nichts auswählen und einen Bereich aufziehen, Strg+M; Klick auf die Stelle liest und ändert; Strg+Umschalt+M springt zum nächsten; Abschnitt „Kommentare“ |
| Zeichnen | Toolbar „Stift“ (Pfeil: Farbe, Stärke, Deckkraft), ziehen mit Maus, Stift oder Finger; Esc beendet |
| Radieren | Toolbar „Radieren“, Strich anklicken oder überfahren |
| Formular ausfüllen | Feld anklicken, Tab/Umschalt+Tab, Esc verwirft; Toolbar-Symbole „Formularfelder hervorheben“ und „Formular zurücksetzen“ |
| Text-Box | Toolbar „Textfeld“, Rechteck aufziehen oder klicken, tippen; Formatbereich (Größe, Farbe, F, K, Ausrichtung); Doppelklick/Enter bearbeitet, Entf löscht |
| Formular einbrennen | Einstellungen → „Allgemein“ → „Formular beim Speichern flachklopfen“ |
| Link öffnen | Klick auf einen Link im Auswahl-Modus (Hand-Cursor, Tooltip mit Adresse); http/https mit Rückfrage, Rechtsklick: „Link öffnen …“, „Link-Adresse kopieren“; Abschnitt „Links“ |
| Interner Link, zurück | Klick springt zur Zielseite; Alt+← zurück, Alt+→ vor (auch Maustasten „Zurück“/„Vorwärts“) |
| Rückfrage vor Links | Einstellungen → „Links“ → „Vor dem Öffnen von Links nachfragen“ |
| Drucken | Strg+P, Menü → „Drucken …“, Kontextmenü; Details im Abschnitt „Drucken“ |
| Passwortgeschützte PDF öffnen | Datei öffnen wie immer; Passwort eingeben („Passwort anzeigen“ zeigt es lesbar), Abbrechen öffnet nichts |
| Passwortschutz entfernen | Menü → „Passwortschutz entfernen …“ (nur bei geschützter Datei; ggf. Besitzer-Passwort), speichert als neue Datei `Name_ohne_Passwort.pdf` |
| Mit Passwort schützen | Menü → „Mit Passwort schützen …“: Passwort zweimal, speichert als neue Datei `Name_geschützt.pdf` (AES-256) |

### PDF-Viewer als Standard für PDF-Dateien

Nur mit dem Setup installiert meldet sich PDF-Viewer bei Windows für `.pdf` an (Entscheidungen 148, 149). Den Standard
legt jeder selbst fest, das Programm ändert ihn nie:

- **Einstellungen:** Windows-Einstellungen → Apps → Standard-Apps, oben `.pdf` eingeben (oder „PDF-Viewer“ in der Liste
  wählen), „PDF-Viewer“ auswählen und mit „Als Standard festlegen“ bestätigen.
- **Explorer:** Rechtsklick auf eine PDF → „Öffnen mit“ → „Andere App auswählen“ → „PDF-Viewer“ → „Immer“.

Danach öffnet ein Doppelklick die Datei; läuft PDF-Viewer schon, erscheint sie dort (als Tab oder in einem neuen Fenster, je
nach Einstellung). Die Wahl bleibt bei Updates erhalten. Nach der Deinstallation fragt Windows beim nächsten Doppelklick,
womit PDFs geöffnet werden sollen. Das ZIP und selbst gebaute Versionen melden sich nicht an; dort geht „Öffnen mit“ →
„App auf dem PC auswählen“.

### Updates

Nur die mit dem Setup installierte Version aktualisiert sich (Entscheidungen 150–152, 157); das ZIP und selbst gebaute Versionen
suchen nie.

- **Automatisch:** 30 Sekunden nach dem Start und danach alle sechs Stunden. Ein gefundenes Update wird im Hintergrund
  geladen; dann erscheint das Fenster „Update verfügbar“. Es wartet, solange etwas ungespeichert ist, läuft oder auf eine
  Antwort wartet, der Cursor in einem Textfeld steht oder ein anderes Programm im Vordergrund ist.
- **„Beenden und jetzt updaten“:** schließt PDF-Viewer, installiert das Update und startet neu.
- **„Später erinnern“** (auch Esc und Schließen): Das Update bleibt rechts in der Statusleiste („Update bereit“, „Jetzt neu
  starten“), beim Beenden wird nichts installiert, und beim nächsten Start fragt das Fenster wieder. „Jetzt neu starten“
  erscheint nur, solange in keinem Fenster etwas ungespeichert ist, läuft oder auf eine Antwort wartet.
- **Ohne Antwort**, weil das Fenster noch nicht erscheinen konnte: „Update bereit, wird beim Beenden installiert“.
- **Von Hand:** Menü → „Einstellungen“ → „Allgemein“ → „Jetzt nach Updates suchen“. Dort lässt sich auch „Automatisch nach
  Updates suchen“ ausschalten.
- **Quelle:** die [GitHub Releases](https://github.com/mori9ge/PDF-Viewer/releases) dieses Repositorys, ohne
  Vorabversionen. Das Repository muss dafür öffentlich bleiben.
- **Was übertragen wird:** die Anfrage an GitHub mit der IP-Adresse, die jede Verbindung hat, und „Velopack/Version“ als
  Programmname. Keine Kennung, keine Angaben zu Person, Gerät, Dokumenten oder installierter Version.
- **SmartScreen:** Setup und Updates sind nicht signiert (Entscheidung 147). Beim ersten Setup warnt Windows
  („Weitere Informationen“ → „Trotzdem ausführen“). Updates prüft Velopack vor dem Installieren an ihrer SHA-256-Summe.
- **Offline** oder bei Störungen passiert nichts Sichtbares; gesucht wird später wieder.

## Konfiguration

Umgebungsvariablen, alle optional, gelesen beim Öffnen eines Dokuments:

| Variable | Standard | Bereich | Bedeutung |
|---|---|---|---|
| `PDFVIEWER_TILE_CACHE_MB` | 384 | 32–4096 | Speicherbudget des Kachel-Caches |
| `PDFVIEWER_TEXT_CACHE_PAGES` | 500 | 10–100000 | Anzahl zwischengespeicherter Seitentexte |
| `PDFVIEWER_RENDER_THREADS` | 2 | 1–8 | Parallele Render-Worker |
| `PDFVIEWER_THUMB_CACHE_MB` | 64 | 8–1024 | Speicherbudget des Miniatur-Caches |
| `PDFVIEWER_DRAG_EAGER_MAX_PAGES` | 0 | 0–10000 | Ziehen auf Explorer: Auswahl bis zu dieser Größe beim Drag-Start exportieren (Fallback), 0 = immer erst bei Bedarf |
| `PDFVIEWER_MULTI_INSTANCE` | – | `1` | Einzelinstanz aus: jeder Start ist ein eigener Prozess (Entscheidung 64) |
| `PDFVIEWER_INPUT_LOG` | – | `1` | nur Debug-Build: Eingabe-Diagnose, Rad-, Touchpad- und Touch-Nachrichten der Hauptansicht ins Log (Entscheidungen 66, 122) |
| `PDFVIEWER_DROP_LOG` | – | `1` | nur Debug-Build: Drop-Diagnose, DragEnter/Over/Leave/Drop des Fensters ins Log (Entscheidungen 100, 122) |
| `PDFVIEWER_FAKE_UPDATE` | – | `ready`, `pending`, `none`, `error` | nur Debug-Build: Update-Fenster und -Hinweis mit einer erfundenen Quelle ausprobieren, lädt und installiert nichts; `pending`: Update schon beim Start bereit (Entscheidungen 151, 157) |
| `PDFVIEWER_INDEX_WORKERS` | Kerne/2, höchstens 4 | 1–8 | Seiten, die der Suchindex gleichzeitig auslegt; PDFium bleibt serialisiert (Entscheidung 71) |
| `PDFVIEWER_PDFIUM_STRESS` | – | `1` | nur Integrationstests: PDFium-Stresstest ohne Sperre (kann den Testprozess beenden, Entscheidung 71) |
| `PDFVIEWER_OCR_MEASURE` | – | Dateipfad | nur Integrationstests: misst, was die Windows-OCR aus „§“ macht, und schreibt die Tabelle in diese Datei (`dotnet test --filter SectionSignOcrMeasurement`, Entscheidung 158) |

Die Cache-Größen gelten **gemeinsam für alle Tabs und Fenster** eines Prozesses (Entscheidung 59).

Einstellungen der Oberfläche stehen in `%APPDATA%\PdfViewer\settings.json` (Format, Migration und Zuordnung zu den
Kategorien des Einstellungsfensters: Entscheidung 63): Öffnen in Tab oder Fenster
`OpenNewDocumentsIn`, automatische Suche nach Updates `CheckForUpdates` (Standard an, Entscheidung 150), zuletzt geöffnete Dateien `RestoreOpenFiles`/`LastOpenFiles` (Pfade nur, solange die Option an ist, nie
passwortgeschützte Dateien, Entscheidung 121), Seitenleiste sichtbar, Breite,
Miniaturgröße, Ansicht der Leiste `SidebarView` (`Thumbnails` oder `Outline`, Entscheidung 95), Suchindex auf der Platte `CacheSearchIndex` (Standard aus, Entscheidung 72), Scrollgeschwindigkeit
`MainScrollSpeedPercent`/`SidebarScrollSpeedPercent`, weiches Scrollen
`SmoothScrolling`, Textmarkerfarbe `HighlightColor`, Stift `PenColor`, `PenWidth`, `PenOpacity`, Formulare
`HighlightFormFields` (Standard an) und `FlattenFormsOnSave` (Standard aus), Links `ConfirmBeforeOpeningLinks`
(„Vor dem Öffnen von Links nachfragen“, Standard an, ab Dateiversion 3, Entscheidung 80), Text-Boxen `TextBoxFontSize`, `TextBoxColor`,
`TextBoxBold`, `TextBoxItalic`, `TextBoxAlignment`, Fensterlage `Window…`, Drucken `Print…` und `PrinterPreferences`
(siehe Abschnitt „Drucken“). Farben der Paletten: `AnnotationPalette` (Core). Schwellen der Textklassifikation:
`TextLayoutOptions` (Entscheidung 24).

Weitere Stellschrauben als Konstanten im Code:

| Konstante | Wert | Ort |
|---|---|---|
| Kachelgröße | 256 px × DPI, begrenzt auf 256–512 | `TileGrid.BaseTileSize`, `MaxTileSize` |
| Zoomstufen | 25, 50, 75, 100, 150, 200, 300, 400, 600, 800 % | `ZoomLevels.Percents` |
| Zoombereich | 10–800 % | `ZoomLevels.MinZoom`, `MaxZoom` |
| Vorlauf | 0,5 Viewport-Höhen ober- und unterhalb | `PdfCanvas.UpdateRequests` |
| Viewport-Drosselung | 30 ms | `PdfCanvas.ViewportUpdateInterval` |
| Offene PDFium-Seiten | 8 | `PdfiumDocument.MaxOpenPages` |
| Seitenabstand / Rand | 12 DIP | `DocumentLayout` |

## Diagnose

- **F12** blendet Kachelgrenzen und Live-Zähler ein: Cache-Belegung und Trefferquote, Jobs (offen, laufend,
  abgebrochen, fehlerhaft), Zeit bis zur ersten Kachel, Renderzeit, Textladezeit, Suchindex (Seiten, MB, läuft,
  pausiert oder „fertig nach … ms“, Worker), Hit-Test-Dauer, Frame-Zeit.
- **F4** Textdiagnose: Zeichenboxen nach Klassifikation (Body grün, Rotated blau, Decorative rot, Duplicate orange) und
  Zeilenbänder. Die Zeichentabelle der Seite unter dem Mauszeiger (Index, Unicode, Box, Winkel, Schriftgröße,
  generiert, Klasse, Strom, Leseindex, Zeile) wird im Debug-Build einmal pro Seite ins Log geschrieben, im Release-Build
  nie (sie enthält den Seitentext, Entscheidung 120). **Umschalt+F4** oder
  Kontextmenü „Zeichentabelle als CSV exportieren …“ speichert sie als CSV (Komma, Dezimalpunkt).
- **Log** `%TEMP%\PdfViewer.log` (Release) bzw. `%TEMP%\PdfViewer.debug.log` (Debug; Entscheidungen 119–120, 124),
  höchstens 1 MiB, danach `PdfViewer.1.log` und `PdfViewer.2.log` (höchstens drei Dateien je Build), Zeilen
  `Zeit STUFE [PID] Text`. **Release:** nur Warnungen und Fehler,
  Pfade nur als Dateiname, passwortgeschützte Dokumente nur als `protected document #N`, keine Suchbegriffe, kein
  Seitentext. **Debug:** zusätzlich Zeit bis zur ersten Kachel, Textladezeit pro Seite, langsame Frames (>16 ms), Dauer
  des Suchindex (`search index datei: N pages in X ms`), jede Suche (`search: "begriff" … first hit after X ms, complete
  after Y ms`), eine Zusammenfassung beim Schließen jedes Dokuments und volle Pfade. Passwörter nie. Logs älterer
  Versionen (und deren `<GUID>PdfViewer.log`-Dateien) löscht der erste Start einmal; der Release-Build löscht außerdem
  jede Datei seines Logs, in die ein Debug-Build geschrieben hat. Unbehandelte Fehler und gescheiterte Hintergrund-Tasks
  (Entscheidung 134) stehen im Release-Log nur als „… failed (…): Typ: Meldung“ ohne Stacktrace, im Debug-Log ganz;
  Abbrüche nie. **Strg+Alt+Umschalt+F12** (nur Debug-Build) löst zur Probe einen solchen Fehler aus.
- **`PdfViewer.exe --selftest datei.pdf ausgabeordner [seiten]`** (nur Debug-Build, wie `--searchbench` und
  `--uitest`, `--loadprobe`; Entscheidung 122) rendert Seiten mit eingezeichneten Textzeilen
  (PNG), vergleicht Kachel- gegen Ganzseiten-Rendering Pixel für Pixel und misst Render-, Text- und Hit-Test-Zeiten.
  Der Text kommt wie in der App aus `OcrTextProvider`; bei Scans mit OCR-Ergänzung zeigt der Bericht `scan=` und
  `ocr words=`. Das Log enthält pro Scan-Seite `ocr …: N words recognized, M used, … lines`.
- **`PdfViewer.exe --searchbench datei.pdf ausgabeordner [begriff]`** misst die Textextraktion jeder Seite Schritt für
  Schritt und die erste Suche ohne und mit gleichzeitigem Rendern (Entscheidung 68) und schreibt `searchbench.txt`.
- **`PdfViewer.exe --loadprobe datei bericht.txt`** (nur Debug-Build, Entscheidung 122) öffnet eine PDF oder ein Bild wie die App, rendert Seite 1 (Kacheln
  bei 100 und 400 %, eingepasst, Miniatur), liest ihren Text und schreibt nach jedem Schritt Zeit und Prozessspeicher in
  den Bericht (Entscheidung 107). Die letzte Zeile zeigt, wie weit ein abgestürzter Prozess kam.
- **`PdfViewer.exe --sandboxbench datei.pdf bericht.txt`** (nur Debug-Build) vergleicht den PDF-Worker mit PDFium im eigenen Prozess: Öffnen
  bis zur ersten Kachel, Kacheln wie in der Ansicht, Seitentexte (Entscheidung 169). Für Zahlen ohne Debug-Aufschlag:
  `dotnet build src/PdfViewer.App -c Release -p:PdfViewerDiagnostics=true --artifacts-path artifacts/bench`.
- **Log und Worker:** Fällt ein Leseprozess aus, steht im Log nur `sandbox: worker lost: <Art>` (Crashed, TimedOut, OutOfMemory,
  InvalidResponse, StartFailed), nie Name oder Inhalt des Dokuments.
- **`samples/Run-UiTest.ps1`** baut die App in Debug (`-NoBuild`: vorhandenen Debug-Build nehmen) und führt einen
  skriptgesteuerten UI-Test aus: Fenster außerhalb des Bildschirms,
  Springen, Zoom, schnelles Scrollen, Mausrad (DIP pro Raste, Touchpad-Deltas, Easing, Faktorgrenzen), waagerechtes
  Scrollen (echte `WM_MOUSEHWHEEL`-Nachrichten, Umschalt+Rad, diagonal, Tasten, Zoom-Anker, schmaler Inhalt, gedrehte
  Seite, Tabwechsel, neues Fenster), Such-Popup (Strg+F, Tippen mit Pause, Abbruch, „Keine Treffer“, Enter, Esc vor
  der Auswahl, Wiederöffnen, Tabwechsel, Fenstergrößen, 10.000+, Scrollen während der Suche), Suchindex (Hintergrund-Index,
  Suche während der Indexierung, Scrollen, Bearbeiten, Tab schließen, zwei Tabs, Index auf der Platte), Auswahl,
  Autoscroll, DPI-Wechsel, Suche, Seitenleiste (Navigation,
  Synchronisierung, schnelles Scrollen, Auswahl, Größen), Bearbeiten (Umsortieren ohne Neurendern, Löschen, Drehen,
  Undo/Redo), Drehen (Anker, gedrehter Fallback, Text-Cache, Auswahl, Menü), Speichern (Abbruch, Speichern, Speichern unter), Drag & Drop über die Drop-Logik mit echten
  Datenobjekten, Kontextmenü, Extrahieren, Drucken (Dialog öffnet sofort, Bereichsprüfung, Vorschau, 12 Seiten an
  „Microsoft Print to PDF“ während gescrollt wird, Abbruch ohne Temp-Reste), 5× Öffnen/Einfügen/Exportieren/Speichern (Leck-Prüfung), 10× Öffnen,
  Tabs (Leerzustand, Menü, mehrere Dateien, Zustand je Tab über Strg+Tab, Duplikat, Ziehen mit Esc, Strg+1/9/W,
  Kontextmenü) mit Lasttest (30 Tabs: Wechselzeit, Cache-Limit, nach dem Schließen keine Handles, Cache-Einträge oder
  erreichbaren Sitzungen), Fenster („Neuem Fenster“ mit mehreren Dateien, Tab-Leisten-Drop, gleiche Datei in zwei
  Fenstern, zuletzt geöffnete Dateien), das Einstellungsfenster (Kategorien als Bild) und die Phase L: Suchmarkierung
  („searchmark“: Pixelprüfung Text schwarz, kein Rahmen, nichts links vom Treffer, Zeichenzeit, gedrehte Seiten),
  Zoom-/Seitenfeld („inputselect“), Passwortschutz („password“: Dialog, falsches/richtiges Passwort, Abbrechen,
  `broken.pdf`, Strg+S-Rückfrage, Entfernen, Schützen, Original überschreiben, Besitzer-Passwort, kein Passwort im
  Bericht) und Inhaltsverzeichnis („toc“, braucht `toc.pdf`), sowie die Gestaltung („design“, Phase M7: Aufnahmen aller
  Bereiche nach `%TEMP%\PdfViewer-uitest\design` bei 100 %, 150 % und 200 %, Prüfung Feld- gleich Schaltflächenhöhe,
  „von N“, kein Überlauf der Werkzeugleiste bei 1000 DIP, Such-Panel mit Zähler „n / m“, Radius und Schatten).
  Große Dateien („limits“, Entscheidung 111: Ablehnung, Rückfrage, Tabs, Seiten und Undo unverändert) und der Leseprozess („worker“,
  Entscheidung 168: während der Anzeige beenden, automatischer Neustart, Fehleranzeige, „Neu laden“, Herausziehen, Andocken, Schließen).
  Darstellung („display“, ab Entscheidung 178: Textfeld bei 25 bis 200 % mit glatten Kanten und gleicher Lage, Miniaturen bei jeder Leistenbreite,
  Button der Startansicht in allen Designs).
  Ergebnis sind Screenshots und ein Messbericht. Benutzereinstellungen werden dabei nicht verändert.

Gemessen auf der Entwicklungsmaschine (`sample-500.pdf`, 125 % DPI):

| Messgröße | Wert |
|---|---|
| Erste Kachel nach dem Öffnen | 22–150 ms |
| Ø Renderzeit pro Kachel | 2,5–3,7 ms |
| Max. UI-Zeit pro Frame beim schnellen Scrollen (100 % / 400 %) | 4,0 ms / 1,8 ms |
| Cache nach langem Scrollen | 383,8 von 384 MB (Limit eingehalten) |
| Ø Textladezeit pro Seite | 4–10 ms |
| Hit-Test pro Mausbewegung | 5–10 µs |
| Strg+A + Text aufbauen, 500 Seiten (2 Mio. Zeichen) | 2,1–2,7 s im Hintergrund |
| Suche, 500 Seiten | 270–400 ms |
| Speicher nach 10× Öffnen/Schließen | kein Anstieg (privat 216 → 171 MB, verwaltet 3,3 → 2,6 MB) |

Nach den Erweiterungen (Phasen A–D, gleiche Maschine, Debug-Build):

| Messgröße | Wert |
|---|---|
| Max. UI-Zeit pro Frame, schnelles Scrollen Hauptansicht (100 % / 400 %) | 2,4–6 ms / 1–4,4 ms |
| Max. UI-Zeit pro Frame, schnelles Scrollen Seitenleiste (300 Schritte) | 5,7–6,6 ms |
| Miniatur-Cache nach Scrollen durch 500 Seiten | 57 von 64 MB |
| Ø Textladezeit pro Seite (mit Klassifikation; Release: 6,8 ms, davon 2,7 ms Layout) | 8–15 ms |
| Umsortieren sichtbarer Seiten: erneut gerenderte, bereits gecachte Kacheln | 0 |
| Speichern, 505 Seiten aus 2 Quellen | 100–150 ms; danach 0 neu gerenderte Kacheln |
| 5× Öffnen + Einfügen + Export + Speichern | offene PDFium-Dokumente 3 → 1, privat 272 → 155 MB, 0 Temp-Reste |

## Manuelle Prüfung: Textauswahl bei Wasserzeichen

Die automatischen Tests decken synthetische Seiten und mit PDFium erzeugte PDFs ab. Bitte zusätzlich mit dem erzeugten
Scan (`samples/watermark-scan.pdf` aus `New-SamplePdfs.ps1`, Entscheidung 126) und, falls vorhanden, eigenen gescannten
Dateien prüfen. Bei Auffälligkeiten mit **F4** die Zeichenboxen ansehen und mit
**Umschalt+F4** die Zeichentabelle der Seite als CSV exportieren (die Tabelle steht auch in `%TEMP%\PdfViewer.log`).

1. **F4 einschalten:** Fließtext grün, gedrehter Randtext blau, Wasserzeichen/Logo-Text rot, doppelt gezeichnete
   Zeichen orange. Die violetten Zeilenbänder sollen genau eine Textzeile hoch sein und keine Zeilen verschmelzen.
2. **Eine Zeile markieren** (vom ersten bis zum letzten Buchstaben ziehen, auch quer über das Logo). Die Markierung
   deckt genau diese Zeile ab, ohne Lücken und ohne Sprung in Nachbarzeilen.
3. **Über mehrere Zeilen ziehen,** quer durch das Wasserzeichen: Die Markierung folgt Zeile für Zeile.
   Strg+C und Einfügen in einen Editor ergibt den Text in Lesereihenfolge ohne Wasserzeichenbuchstaben.
4. **Über den Seitenrand ziehen** (nach unten in die nächste Seite, mit Autoscroll): Die Auswahl geht im Fließtext
   weiter, der gedrehte Randtext wird weder markiert noch kopiert.
5. **Doppelklick** auf ein Wort unter dem Logo markiert genau dieses Wort, **Dreifachklick** genau die Zeile.
6. **Randtext:** Ziehen auf dem gedrehten Randtext markiert nur ihn (auch wenn die Maus in den Fließtext wandert),
   Strg+C kopiert ihn in seiner Leserichtung.
7. **Strg+A, Strg+C:** Fließtext aller Seiten, ohne Wasserzeichen und ohne Randtext.
8. **Suche** (Strg+F) nach einem Wort des Wasserzeichens findet nichts, Wörter des Fließtexts werden gefunden.
9. **Scan mit lückenhafter OCR-Ebene** (`samples/watermark-scan.pdf`): `New-SamplePdfs.ps1` ausführen, die Datei
   öffnen. Nach dem Laden der Seite (ca. 1–2 s) die Absätze unter dem diagonalen Wasserzeichen „MUSTER“ markieren
   („Liegt dagegen das Werkzeug nur im Transportwagen …“ bis „Verstauen in der Ecke …“). Die Markierung liegt nur auf
   dem Text, ohne Lücken; das Wasserzeichen wird nicht markiert und nicht kopiert. Strg+C ergibt den richtigen Text
   („verrutscht, es bei jeder Fahrt“, „ausgeraeumt ist oder die“, „Montagestaender“, „nach § 12.“), kein „E“, „{}“ oder
   „C“ vom Rand. Jeder Absatz ist eine Zeile, Umbrüche nur zwischen Absätzen und nach Überschriften. Die Suche findet
   „Transportwagen“.
10. **Spalten** (`samples/columns.pdf` und ein Scan mit mehrspaltiger Tabelle): In Spalte 1 zu ziehen beginnen und in
    Spalte 2 loslassen markiert den Rest von Spalte 1 und den Anfang von Spalte 2, keine Zeilen der anderen Spalten.
    Strg+A, Strg+C ergibt den Text Spalte für Spalte, jeder Absatz am Stück. Mit F4 hat jede Spalte eigene
    Zeilenbänder (Entscheidung 102).

Wenn eine Zeile trotzdem falsch erscheint: Im CSV die Spalten `Klasse`, `Winkel`, `Schriftgroesse` und `Zeile` dieser
Zeichen prüfen. Die Schwellen stehen in `TextLayoutOptions` (Entscheidung 24).

## Manuelle Prüfung: Seitenleiste, Bearbeiten, Drag & Drop

Der UI-Test steuert die Drop-Logik mit echten Datenobjekten an. Die Mausgeste selbst und der Explorer als
Drop-Ziel lassen sich nicht skripten, deshalb bitte einmal von Hand prüfen:

1. **Ziehen in der Leiste:** Zwei nicht zusammenhängende Seiten markieren (Strg+Klick) und an eine andere Stelle
   ziehen. Die Vorschau (gestapelt, mit Anzahl) folgt dem Mauszeiger, die orange Einfügemarke steht zwischen den
   Seiten. Am oberen oder unteren Rand scrollt die Leiste, Esc bricht ab. Ein kurzer Klick darf nie als Drag gelten.
2. **Hinausziehen:** Markierte Seiten auf den Desktop und in ein Explorer-Fenster ziehen. Es entsteht
   `<Name>_Seiten_….pdf` mit genau diesen Seiten, und die Seiten bleiben im Dokument (Kopieren, nicht Verschieben).
   Falls ein Ziel keine Datei erhält: `PDFVIEWER_DRAG_EAGER_MAX_PAGES=50` setzen und erneut versuchen (Entscheidung 31).
3. **Hineinziehen:** Mehrere PDFs und Bilder aus dem Explorer auf die Leiste ziehen. Sie werden an der Marke
   eingefügt, nach Dateinamen sortiert; eine `.txt` wird ignoriert und in der Statusleiste genannt. Eine Datei auf
   der Hauptansicht öffnet sich als Tab (bzw. nach der Einstellung in einem neuen Fenster, Abschnitt „Mehrere
   Dokumente“).
4. **Speichern:** Nach Änderungen Strg+S. Die gespeicherte Datei in Edge oder Chrome öffnen: Seitenzahl,
   Reihenfolge und Drehung stimmen, der Text lässt sich markieren. Während des Speicherns lässt sich weiter
   scrollen, „Abbrechen“ lässt die Datei unverändert.
5. **Schließen mit Änderungen:** Tab oder Fenster schließen. Es erscheint die Frage
   Speichern / Nicht speichern / Abbrechen (beim Fenster mit mehreren geänderten Dokumenten eine gemeinsame Frage).
6. **Mausrad und Touchpad** (Entscheidung 36; der UI-Test simuliert nur die Ereignisse): Mit einer echten Maus scrollt
   eine Raste in der Hauptansicht „Zeilen pro Raste“ aus den Windows-Mauseinstellungen × 16 DIP (bei 3 Zeilen etwa
   drei Textzeilen), in der Leiste etwa ein Drittel Miniatur, weich auslaufend. Das muss sich in beiden Ansichten
   deutlich ruhiger anfühlen als vorher. Schnelles Drehen am Rad läuft ohne Ruckeln und überholt sich nicht. Auf einem
   Präzisions-Touchpad folgt die Ansicht dem Finger ohne Sprünge. Einstellungen → Schieberegler wirken sofort, Umschalt+Rad
   scrollt in der Hauptansicht waagerecht (Entscheidung 66), in der Leiste dreimal so weit, Strg+Rad zoomt. Mit „Eine
   Bildschirmseite pro Raste“ in den Windows-Mauseinstellungen scrollt eine Raste einen Bildschirm.
7. **Drehen** (Entscheidung 37): Seite drehen, während sie gelesen wird: Sie bleibt an ihrer Stelle, wird sofort
   gedreht angezeigt und kurz danach scharf. Text auf der gedrehten Seite markieren und kopieren, suchen (Treffer liegen
   auf dem Text). Speichern und die Datei in Edge öffnen: Drehung und Seitengröße stimmen, der Text ist markierbar.
8. **Markieren und Zeichnen in Edge, Chrome, Acrobat** (Entscheidungen 38–40): Einige Zeilen in mehreren Farben
   markieren (Rechtsklick auf die Auswahl → Farbfeld; Strg+H; Textmarker-Modus), mit dem Stift in zwei Farben und
   Stärken zeichnen, einen Strich radieren, eine Markierung umfärben, Strg+Z/Strg+Y. Bei 400 % bleibt markierter Text
   gestochen scharf und schwarz, Striche haben keine Ecken. Speichern, die Datei in Edge **und** Chrome (und, falls
   vorhanden, Adobe Reader) öffnen: Markierungen mit gleicher Farbe genau auf den Zeilen, der Text darunter schwarz
   und markierbar, Striche an derselben Stelle. Die Datei erneut im PDF-Viewer öffnen: Markierungen und Striche sind
   da, lassen sich anklicken, umfärben und löschen. Erneut speichern: Es entstehen keine doppelten Annotationen.
9. **Scan mit Wasserzeichen** (`samples/watermark-scan.pdf` bzw. eine eigene gescannte Datei): Zeilen quer über das
   Wasserzeichen markieren. Die Markierung liegt nur auf dem Fließtext, ohne Lücken und ohne Sprung in Nachbarzeilen,
   das Wasserzeichen wird nicht eingefärbt, wo kein Text markiert ist.
10. **Gedrehte Seiten:** eine Seite drehen und auf ihr markieren und zeichnen; zurückdrehen: Markierung und Striche
    bleiben auf demselben Text. Speichern und in Edge öffnen: Drehung, Markierung und Striche stimmen überein.
11. **Stift und Touch:** Mit einem echten Stift oder Finger (Touchscreen) im Stift-Modus zeichnen. Das funktioniert
    wie mit der Maus, das Mausrad scrollt weiter, Esc beendet den Modus. Im Auswahl-Modus zoomt Pinch wie bisher.

## Manuelle Prüfung: Waagerechtes Scrollen und Suche

Der UI-Test schickt echte `WM_MOUSEHWHEEL`-Nachrichten an das Fenster und simuliert Tasten und Mausrad-Ereignisse;
Touchpad-Gesten, Touch-Bildschirm und echte DPI-Stufen lassen sich nicht skripten.

1. **Touchpad waagerecht** (Entscheidung 66): Ein PDF auf 300–400 % zoomen. Mit zwei Fingern nach links und rechts
   wischen: Die Seite folgt den Fingern flüssig, ohne Sprünge, in der Richtung der Windows-Touchpad-Einstellung
   („Bildlaufrichtung“). Diagonal wischen: Die Ansicht bewegt sich schräg in Fingerrichtung, nicht abwechselnd
   waagerecht und senkrecht. Am linken und rechten Rand bleibt sie stehen. Bei 50 % (Seite schmaler als die Ansicht)
   bleibt die Seite mittig, waagerechtes Wischen bewegt nichts. Über der Seitenleiste bewegt waagerechtes Wischen die
   Hauptansicht nicht. Umschalt+Mausrad und ein Kipprad scrollen waagerecht, Strg+Mausrad und Pinch zoomen wie bisher
   (der Punkt unter dem Mauszeiger bleibt stehen, auch waagerecht). Pfeil ←/→ scrollen waagerecht, Pos1/Ende springen an
   Anfang/Ende des Dokuments. Danach: Strg+Tab in einen anderen Tab und zurück, ein zweites Fenster (Einstellung „Neuem
   Fenster“) und eine gedrehte Seite (`rotated.pdf`, Seite 2): überall gleich. Touch-Bildschirm: Mit einem Finger in
   beide Richtungen ziehen. Bei Problemen `PDFVIEWER_INPUT_LOG=1` setzen und die Zeilen `input:` im Log ansehen.
2. **Suche** (Entscheidung 67): `sample-500.pdf` öffnen, zu Seite 30 scrollen. Strg+F: Das Popup erscheint oben rechts
   unter der Werkzeugleiste, neben (nicht über) der Scrollleiste, der Cursor blinkt im Feld. „Testdokument“ tippen,
   ohne Enter: Nach kurzer Pause erscheinen die Treffer, der Treffer auf Seite 30 ist orange umrandet, der Zähler zeigt
   „30 von 500“ o. Ä. Schnell weitertippen und löschen: kein Hängen, kein Flackern alter Treffer über die Pause hinaus.
   Während die Treffer einlaufen, flüssig scrollen. Ein Buchstabe: „Mindestens 2 Zeichen“; „xyzzy“: „Keine Treffer“,
   Feld rot. Enter, Umschalt+Enter, F3, Umschalt+F3: Treffer wechseln, am Ende geht es zum ersten. Text markieren, in
   die Seite klicken, Esc: Das Popup schließt, die Markierung bleibt; zweites Esc hebt sie auf. Strg+F: „Testdokument“
   steht markiert im Feld, die Treffer sind sofort wieder da; einfach lostippen ersetzt den Begriff. Mit offenem
   Popup Strg+Tab zu einem anderen Dokument und zurück: Der Begriff bleibt, die Treffer gehören zum jeweiligen Dokument.
   Fenstergröße bei offenem Popup ändern (schmal bis ca. 450 px, breit, maximiert): Das Popup bleibt rechts im
   Fenster, wird bei schmalem Fenster schmaler und verdeckt die Scrollleiste nie. Bei 150 % und 200 % Anzeigeskalierung
   (und beim Ziehen auf einen Monitor mit anderer DPI): Popup, Symbole und Text scharf, nichts abgeschnitten.

## Manuelle Prüfung: Suche – Geschwindigkeit

Mit der echten großen PDF (`samples/search-large.pdf`, nicht im Repository) und zum Vergleich mit
`samples/search-large-synthetic.pdf` (Entscheidungen 68–73). Werte aus dem Log `%TEMP%\PdfViewer.log` (Zeilen
`search index …` und `search: …`) oder aus dem Debug-Overlay (F12, Zeile „Index“).

1. **Messen ohne Oberfläche:** `PdfViewer.exe --searchbench samples\search-large.pdf %TEMP%\sb Begriff`. In
   `searchbench.txt`: Tabelle der Schritte pro Seite, „old search … avg … ms“ (die bisherige erste Suche) und
   „index … ms“ (der neue Weg) mit „hits identical to the old search: yes“. Liegt die mittlere Ladezeit der alten Suche
   bei mehreren hundert Millisekunden, ist die Datei ein Scan mit OCR-Textebene (Log: `ocr …: N words recognized`).
2. **Zeit bis zum vollständigen Index:** Datei öffnen, nichts tun. F12: Die Zeile „Index“ zählt hoch und zeigt dann
   „fertig nach … ms“. Erwartet bei Textseiten: wenige Sekunden für 426 Seiten (Richtwert unter 15 s); bei Scans mit
   OCR etwa eine halbe bis eine Sekunde pro Seite.
3. **Zeit bis zur ersten Trefferanzeige:** Nach dem fertigen Index Strg+F, einen Begriff tippen: Treffer und Zähler
   erscheinen ohne spürbare Verzögerung nach der Tipp-Pause (Log: `first hit after` unter 300 ms nach dem Start).
4. **Suche während der Index noch läuft:** Datei neu öffnen und sofort suchen: Treffer der schon indizierten Seiten
   erscheinen sofort, der Zähler zeigt „3 / 27+“, unten rechts in der Statusleiste klein „Index wird erstellt … %“;
   die Zahl der Treffer wächst, bis der Index fertig ist; dann verschwindet die Anzeige und der Zähler hat kein „+“. Die Ansicht
   springt einmal zum ersten Treffer ab der Leseposition und nicht hin und her. Dieselbe Suche danach noch einmal: gleiche
   Trefferzahl.
5. **Suche während Scrollen und Zoomen:** Während der Index läuft, schnell scrollen (Mausrad, Scrollbalken) und mit
   Strg+Mausrad zoomen: kein Ruckeln, Kacheln kommen so schnell wie ohne Index; die Prozentangabe in der Statusleiste
   steht still, solange gescrollt wird, und läuft danach weiter. Dasselbe mit laufender Suche.
6. **Tab schließen während der Indexierung:** Große Datei öffnen, nach einer Sekunde Strg+W. Kein Hängen, kein Fehler
   im Log; im Task-Manager sinken CPU-Last und Speicher wieder.
7. **Mehrere große Dokumente:** Zwei oder drei große PDFs in Tabs öffnen. Nur der sichtbare Tab indiziert (F12:
   „läuft“, in den anderen „pausiert“); nach dem Wechsel läuft der Index des neuen Tabs weiter. Suche in jedem Tab:
   Treffer gehören zum jeweiligen Dokument.
8. **Seiten bearbeiten:** Seiten drehen, umsortieren, löschen, eine andere PDF einfügen: Die Suche findet weiter
   alles, der Index wird nicht neu gebaut (nur eingefügte Seiten kommen dazu), Markierungen sitzen auf den Wörtern.
9. **Gescanntes oder gemischtes Dokument** (Scan mit OCR-Textebene, Windows-OCR-Sprache installiert): Nach dem Öffnen
   steigt die Prozentangabe zuerst schnell (Textseiten), dann langsam (Texterkennung). Sofort suchen: Treffer auf
   Scan-Seiten erscheinen gleich, der Zähler zeigt „(vorläufig)“. Sitzen die Markierungen auf den Wörtern? Während die
   Erkennung fortschreitet, können Treffer dazukommen oder wegfallen, ohne dass die Ansicht springt; am Ende verschwindet
   „(vorläufig)“. Ein Wort, das nur die Texterkennung richtig liest, zeigt zuerst „Keine Treffer (vorläufig)“ (Feld
   nicht rot) und wird später gefunden.
10. **Index auf der Platte:** Einstellungen → „Suche“ → „Suchindex auf der Festplatte zwischenspeichern“ einschalten,
   große Datei öffnen, Index fertig werden lassen, schließen, wieder öffnen: Die Suche ist sofort vollständig (Log:
   `pages loaded from disk`). Datei ändern und speichern: Der alte Index wird nicht benutzt. Einstellung ausschalten: Der
   Ordner `%LOCALAPPDATA%\PdfViewer\SearchIndex` ist leer.

## Manuelle Prüfung: Große und präparierte Dateien

Unter Windows mit den Dateien aus `samples/New-SamplePdfs.ps1 -Oversized` (Ordner `samples/oversized`, Entscheidungen
107–111). Vorher ein normales Dokument öffnen und eine Seite drehen (ungespeicherte Änderung, Rückgängig möglich).

1. **Bild mit extremen Pixelmaßen** (`huge-pixels.png`, 30.000 × 30.000 Pixel): über „Einfügen aus Datei“ (Strg+I), per
   Drag & Drop aus dem Explorer auf die Seitenleiste und auf die Ansicht, und über die Zwischenablage
   (`-ClipboardImage`, dann Strg+V): jeweils sofort die Meldung „Das Bild ist 30.000 × 30.000 Pixel groß …“, kein Absturz,
   die Oberfläche bleibt bedienbar; Tabs, Seitenzahl, die gedrehte Seite und Strg+Z wie vorher.
2. **Mehrseitiges TIFF über der Seitengrenze** (`many-pages.tif`, 501 Seiten): abgelehnt („Höchstens 500 Seiten …“).
   `scans.tif` (30 große Seiten): Rückfrage mit Speicherbedarf; „Nein“ fügt nichts ein, „Ja“ fügt 30 Seiten ein.
3. **PDF über 512 MB** (`large-file.pdf`, 600 MB): Rückfrage „Große Datei öffnen?“; „Nein“ lässt alles unverändert (kein
   neuer Tab), „Ja“ öffnet sie.
4. **PDF mit riesiger MediaBox** (`huge-mediabox.pdf`): Meldung „PDF kann nicht geöffnet werden … Seiten über 200.000 pt
   …“ statt Absturz; `large-mediabox.pdf` (20.000 × 30.000 pt) fragt und öffnet nach „Ja“. `many-pages.pdf` (100.001
   Seiten) fragt vor dem Lesen der Seiten.
5. **Normale PDFs und Bilder** (`samples/*.pdf`, ein Foto) öffnen und fügen weiterhin ohne Rückfrage ein; Speichern,
   Drehen, Rückgängig und Wiederherstellen wie zuvor; eine geöffnete Datei lässt sich im Explorer umbenennen und
   überschreiben.
6. **Speicherverbrauch:** `large-file.pdf` öffnen und im Task-Manager (Details → „Arbeitsspeicher (privater
   Arbeitssatz)“) beobachten: rund 600 MB mehr, nicht 1,2 GB; nach dem Schließen des Tabs wieder frei. Mehrere große
   Dateien gleichzeitig gezogen fragen nacheinander, nicht übereinander.

## Prüfung: Geschützte Dokumente (Phase Q)

Alles, was nach den Änderungen der Phase Q (Entscheidungen 112–117) zu prüfen ist: zuerst die automatischen Tests,
dann die Handprüfung unter Windows. Befehle für PowerShell im Repository-Ordner.

### 1. Automatische Tests

1. **Build** – erwartet: `0 Warnung(en)`, `0 Fehler`.

   ```powershell
   dotnet build
   ```

2. **Alle Unit- und Integrationstests** – erwartet: beide Testprojekte „Bestanden“ (Stand Phase Q: 2089 Core-Tests,
   287 Integrationstests). `SidebarDropTests` scheiterte im vollständigen Lauf
   gelegentlich (Entscheidung 111, Fehler „Der aufrufende Thread kann nicht auf dieses Objekt zugreifen“); behoben mit
   Entscheidung 121 (`Application.Windows` nur auf dem eigenen Thread lesen).

   ```powershell
   dotnet test
   ```

   ```powershell
   dotnet test tests/PdfViewer.IntegrationTests --filter "FullyQualifiedName~SidebarDropTests"
   ```

3. **Nur die Tests der Phase Q** (schnell, nach Änderungen an Speichern, Passwort oder Temp-Ordner):

   ```powershell
   dotnet test --filter "FullyQualifiedName~ProtectionPolicy|FullyQualifiedName~AppTempFolder|FullyQualifiedName~ProtectedSave|FullyQualifiedName~ProtectedTemp|FullyQualifiedName~TempCleanup|FullyQualifiedName~Password|FullyQualifiedName~DragExport|FullyQualifiedName~Print"
   ```

   | Testklasse | prüft |
   |---|---|
   | `ProtectionPolicyTests` (Core) | Entscheidungstabelle und Regeln über alle 160 Kombinationen, mehrere Quellen |
   | `AppTempFolderTests` (Core) | Junctions und Links werden nie betreten, schreibgeschützte Dateien, Dateien in Benutzung |
   | `ProtectedSaveTests` | Speichern/Extrahieren mit Besitzer- und Benutzer-Passwort, danach nur mit Passwort lesbar; kein ungeschütztes Speichern ohne Entscheidung; Abbruch ohne Reste |
   | `ProtectedTempTests` | Drag-Export verschlüsselt bzw. gesperrt, Löschen nach dem Ziehen und beim Schließen, Drucken schreibt keine Datei |
   | `TempCleanupTests` | echte Junctions (`mklink /J`) unter, als und über dem Temp-Ordner; symbolische Links nur mit Entwicklermodus |
   | `PasswordOpenTests`, `PasswordProtectTests` | Öffnen, Schützen, Drucken, kein Passwort im Log |

4. **UI-Szenario „password“** (echtes Fenster außerhalb des Bildschirms, rund eine Minute):

   ```powershell
   $env:PDFVIEWER_UITEST_ONLY = "password"; powershell -ExecutionPolicy Bypass -File samples/Run-UiTest.ps1; Remove-Item Env:PDFVIEWER_UITEST_ONLY
   ```

   Erwartet im Bericht (`%TEMP%\PdfViewer-uitest\uitest.txt`, die Konsole zeigt ihn auch):

   | Zeile | erwartet |
   |---|---|
   | `password Ctrl+S` | `questions 0, saved True`, `opens without password False`, `encrypted with password True`, `dirty False` |
   | `password save as` | `canceled True (file False)`, `saved True`, `opens without password False` |
   | `password extract` | `saved True, opens without password False` |
   | `password drag` | `allowed True, file True, opens without password False`, `readable PDFs in temp 0` |
   | `password drag ended` | `file still there False, pending 0` |
   | `password bypass` | `owner rights False`, `owner prompts 1, saved False, file unchanged True, dirty True, undo True` |
   | `password drag without owner rights` | `allowed False` und ein Hinweis in der Statusleiste |
   | `password rights lost` | `saved True, opens without password False, with open password True` |
   | `protection dialog` | `protected selected True, focused True` |
   | `password temp` | `readable PDFs 0` |
   | `password in report` | `none` |
   | letzte Zeile | `exit code: 0` |

   Aufnahme ansehen: `%TEMP%\PdfViewer-uitest\Q-protection-dialog.png` (Auswahl „Mit Passwort geschützt speichern“
   markiert, Warnung zu den Besitzer-Rechten in Braun, Schaltflächen „Speichern“ und „Abbrechen“).

5. **Vollständiger UI-Test vor dem Zusammenführen** – erwartet: `exit code: 0`, in keiner Zeile `failed` größer 0.

   ```powershell
   powershell -ExecutionPolicy Bypass -File samples/Run-UiTest.ps1 -TimeoutSeconds 1200
   ```

### 2. Testdateien für die Handprüfung

Der UI-Test aus Schritt 1.4 legt unter `%TEMP%\PdfViewer-uitest\password\` zwei unveränderte Dateien ab (selbst
erzeugt, nichts davon liegt im Repository):

| Datei | Passwörter | Rechte |
|---|---|---|
| `manuell-geschuetzt.pdf` | `Geheim-42ä` (Benutzer = Besitzer) | alle |
| `manuell-besitzer.pdf` | Benutzer `Geheim-42ä`, Besitzer `Besitzer-7` | eingeschränkt (Drucken, Kopieren) |

Die Passwörter sind die Testkonstanten `TestPassword` und `TestOwner` aus
`src/PdfViewer.App/Diagnostics/UiTest.Password.cs`. Vor der Prüfung die Dateien an einen eigenen Ort kopieren (der
nächste UI-Testlauf löscht den Ordner). Eigene geschützte PDFs gehen ebenso. Die App starten:

```powershell
dotnet run --project src/PdfViewer.App
```

### 3. Handprüfung unter Windows

Jeder Punkt: Schritte, dann **erwartet**.

1. **Öffnen:** `manuell-geschuetzt.pdf` öffnen, zuerst ein falsches Passwort, dann `Geheim-42ä`. **Erwartet:** rote
   Meldung „Das Passwort ist falsch“, danach die Seiten; „Abbrechen“ im Passwortdialog öffnet keinen Tab.
2. **Strg+S ist geschützt:** in `manuell-geschuetzt.pdf` eine Seite drehen, Strg+S. **Erwartet:** keine Rückfrage, die
   Statusleiste nennt „passwortgeschützt (AES-256)“. Die Datei in Edge oder Acrobat öffnen: Das Passwort wird verlangt,
   die Drehung ist gespeichert.
3. **Speichern unter, Tastatur:** Strg+Umschalt+S, Ziel wählen. **Erwartet:** Dialog „Geschütztes Dokument speichern“,
   „Mit Passwort geschützt speichern (empfohlen)“ ist markiert und hat den Fokusrahmen. Pfeil nach unten markiert „Ohne
   Passwortschutz speichern“, Pfeil nach oben wieder „geschützt“; Enter speichert geschützt. Ein zweiter Versuch mit Esc:
   keine Datei, das Dokument bleibt geändert (Punkt im Tab, Strg+Z möglich).
4. **Ungeschützt mit Besitzer-Rechten:** in `manuell-geschuetzt.pdf` „Speichern unter“, „Ohne Passwortschutz“, Enter.
   **Erwartet:** Der Hinweis „Jeder kann die Datei ohne Passwort öffnen“ stand im Dialog; die neue Datei öffnet sich in
   Edge ohne Passwort. Wählt man als Ziel die Originaldatei, sagt der Dialog zusätzlich, dass sie überschrieben wird.
5. **Ohne Besitzer-Rechte, Strg+S:** `manuell-besitzer.pdf` mit `Geheim-42ä` öffnen, Seite drehen, Strg+S.
   **Erwartet:** Die Auswahl erscheint (diesmal auch bei Strg+S) mit dem braunen Hinweis „ohne Besitzer-Rechte geöffnet
   … Einschränkungen gehen verloren“.
6. **Umgehung geschlossen:** im Dialog aus Punkt 5 „Ohne Passwortschutz“, Enter. **Erwartet:** Es wird das
   Besitzer-Passwort verlangt. „Abbrechen“: nichts wird geschrieben (Datei unverändert, Dokument weiter geändert). Ein
   falsches Besitzer-Passwort fragt erneut; erst `Besitzer-7` speichert ohne Schutz.
7. **Geschützt ohne Besitzer-Rechte:** in `manuell-besitzer.pdf` Strg+S, „Mit Passwort geschützt“, Enter.
   **Erwartet:** gespeichert; die Datei öffnet sich in Edge nur mit `Geheim-42ä`, `Besitzer-7` öffnet sie nicht mehr
   (die neue Datei hat ein Passwort mit allen Rechten – bekannte Einschränkung).
8. **Seiten extrahieren:** in einem geschützten Dokument Seiten markieren, Strg+Umschalt+E. **Erwartet:** Dateidialog,
   dann dieselbe Auswahl (Titel „Seiten aus geschütztem Dokument extrahieren“); geschützt extrahiert verlangt die Datei
   in Edge das Passwort. Mit `manuell-besitzer.pdf` (Benutzer-Passwort) verlangt „Ohne Passwortschutz“ das
   Besitzer-Passwort.
9. **Ziehen in den Explorer:** in `manuell-geschuetzt.pdf` Seiten aus der Seitenleiste auf den Desktop ziehen.
   **Erwartet:** `…_Seiten_….pdf` entsteht und verlangt in Edge das Passwort. Mit `manuell-besitzer.pdf` (Benutzer-
   Passwort): Der Mauszeiger zeigt über dem Desktop „nicht erlaubt“, es entsteht keine Datei, die Statusleiste verweist
   auf „Seiten extrahieren“; Umsortieren innerhalb der Seitenleiste geht weiter.
10. **Ziehen in ein anderes Fenster:** Seiten eines geschützten Dokuments auf die Seitenleiste eines zweiten Fensters
    ziehen. **Erwartet:** Meldung „… ist passwortgeschützt und kann nicht eingefügt werden“, das Zielfenster bleibt
    unverändert.
11. **Kein Klartext im Temp-Ordner:** innerhalb einer Minute nach Punkt 9 prüfen, ob jede PDF dort verschlüsselt ist.
    **Erwartet:** jede Zeile endet mit `True`; nach etwa einer Minute (spätestens nach dem Schließen des Tabs) ist die
    Ziehdatei verschwunden.

    ```powershell
    Get-ChildItem (Join-Path $env:TEMP 'PdfViewer\Work') -Recurse -Filter *.pdf | ForEach-Object { '{0}: {1}' -f $_.FullName, (Select-String -Path $_.FullName -Pattern '/Encrypt' -SimpleMatch -Quiet) }
    ```

12. **Drucken:** ein geschütztes Dokument mit vielen Seiten auf „Microsoft Print to PDF“ drucken und, solange das
    Fortschrittsfenster „Seite … wird vorbereitet“ zeigt, den Befehl aus Punkt 11 ausführen. **Erwartet:**
    `print-…\Druck.pdf` mit `True`; nach dem Druck ist der Ordner weg. Die gedruckte Datei selbst ist ungeschützt
    (Druckausgabe, wie bei jedem Drucker).
13. **Zeichentabelle:** in einem geschützten Dokument mit der Maus über einer Seite Umschalt+F4. **Erwartet:** mit
    Besitzer-Rechten die Frage „Ohne Passwortschutz speichern?“ (Vorgabe Nein); mit `manuell-besitzer.pdf`
    (Benutzer-Passwort) zuerst das Besitzer-Passwort.
14. **Junction im Temp-Ordner:** App beenden, einen Testordner mit einer Datei und eine Junction darauf anlegen:

    ```powershell
    $ziel = Join-Path $env:TEMP 'junction-ziel'; New-Item -ItemType Directory -Force $ziel | Out-Null; Set-Content (Join-Path $ziel 'wichtig.txt') 'bleibt'; New-Item -ItemType Directory -Force (Join-Path $env:TEMP 'PdfViewer\Work') | Out-Null; cmd /c mklink /J (Join-Path $env:TEMP 'PdfViewer\Work\test') $ziel
    ```

    App starten und wieder beenden. **Erwartet:** `wichtig.txt` ist noch da, die Junction auch (sie wird übersprungen):

    ```powershell
    Get-ChildItem (Join-Path $env:TEMP 'junction-ziel'); Get-Item (Join-Path $env:TEMP 'PdfViewer\Work\test')
    ```

    Aufräumen nur so (entfernt den Verweis, nicht das Ziel); **nie** `Remove-Item -Recurse` auf die Junction anwenden,
    Windows PowerShell 5.1 löscht dabei den Inhalt des Ziels:

    ```powershell
    cmd /c rmdir (Join-Path $env:TEMP 'PdfViewer\Work\test'); Remove-Item -Recurse (Join-Path $env:TEMP 'junction-ziel')
    ```

15. **Ungeschützte PDFs wie bisher:** `samples/links.pdf` öffnen, Seite drehen, Strg+S, Speichern unter, Seiten
    extrahieren, Seiten auf den Desktop ziehen, drucken. **Erwartet:** keine neue Frage und kein neuer Dialog, alle
    Dateien öffnen sich ohne Passwort.
16. **Menüpunkte unverändert:** Menü → „Passwortschutz entfernen …“ und „Mit Passwort schützen …“ wie im Abschnitt
    „Passwortschutz“ beschrieben (vorgeschlagene Namen `…_ohne_Passwort.pdf`, `…_geschützt.pdf`, Rückfrage vor dem
    Überschreiben des Originals).
17. **Kein Passwort im Log:** nach den Punkten oben `%TEMP%\PdfViewer.log` nach `Geheim-42ä` und `Besitzer-7`
    durchsuchen. **Erwartet:** kein Treffer.

    ```powershell
    Select-String -Path (Join-Path $env:TEMP 'PdfViewer.log') -Pattern 'Geheim-42ä','Besitzer-7' -SimpleMatch -Encoding UTF8
    ```

## Manuelle Prüfung: Log, Einstellungen und Release-Build

Unter Windows zu prüfen (Entscheidungen 119–122). Release-Build mit `dotnet build -c Release`, die EXE liegt unter
`src\PdfViewer.App\bin\Release\net10.0-windows10.0.19041.0\PdfViewer.exe`. Das Log ist `%TEMP%\PdfViewer.log`
(Archive `PdfViewer.1.log`, `PdfViewer.2.log`), die Einstellungen `%APPDATA%\PdfViewer\settings.json`.

1. **Release-Log ohne Inhalte:** Release-EXE starten, eine Datei aus einem Ordner mit erkennbarem Namen öffnen, einen
   Begriff suchen, F4 drücken (Zeichenboxen erscheinen), Tab wechseln, schließen. Das Log enthält weder den Suchbegriff
   noch Seitentext noch einen vollen Pfad (kein `:\`), nur Zeilen mit `WARN` oder `ERROR` (oft gar keine).
2. **Geschütztes PDF:** ein passwortgeschütztes PDF öffnen (Passwort eingeben) und schließen. Weder Passwort noch
   Dateiname stehen im Log (höchstens `protected document #1`) oder in `settings.json`, auch nicht mit eingeschalteter
   Option „Beim Start die zuletzt geöffneten Dateien wieder öffnen“.
3. **Option aus:** Einstellungen → Allgemein → „Beim Start die zuletzt geöffneten Dateien wieder öffnen“ aus, Dateien
   öffnen, Programm schließen, neu starten: Nichts wird wiederhergestellt; `settings.json` hat `"LastOpenFiles": []`
   und keinen Pfad. Mit eingeschalteter Option: Die Dateien des zuletzt geschlossenen Fensters kommen wieder (ohne
   geschützte).
4. **Rotation:** das Log künstlich über 1 MiB füllen (z. B. in PowerShell
   `Add-Content $env:TEMP\PdfViewer.log ("2026-01-01 00:00:00.000 WARN  [1] " + "x" * 1100000)`), dann die App starten
   und eine Warnung auslösen (z. B. eine beschädigte Datei als Seiten einfügen): Die große Datei heißt jetzt
   `PdfViewer.1.log`, die neue ist klein; nach weiteren Runden gibt es höchstens drei Dateien.
5. **Startparameter im Release:** in PowerShell `.\PdfViewer.exe --uitest samples\sample-500.pdf $env:TEMP\x` startet
   normal (leeres Fenster oder die wiederhergestellten Dateien), kein Testlauf, kein Ordner `$env:TEMP\x`, kein Dokument
   geöffnet; das Log nennt nur „options on the command line ignored“.
6. **Debug-Build:** `powershell -ExecutionPolicy Bypass -File samples/Run-UiTest.ps1` baut Debug und läuft wie zuvor
   (Exit-Code 0, Szenario „privacy“ mit `ok`).

## Manuelle Prüfung: Beispiele und Commit-Identität

Unter Windows zu prüfen (Entscheidungen 125–128):

1. **Wasserzeichen-Beispiel:** `powershell -ExecutionPolicy Bypass -File samples/New-SamplePdfs.ps1` ausführen und
   `samples/watermark-scan.pdf` öffnen. Nach dem Laden (ca. 1–2 s) lässt sich der Text ohne das Wasserzeichen „MUSTER“
   markieren und kopieren: Die Markierung folgt den Zeilen quer über das Wasserzeichen, Strg+C ergibt nur den
   Fließtext (Einzelheiten unter „Manuelle Prüfung: Textauswahl bei Wasserzeichen“, Punkt 9).
2. **Neue Commits:** `git log -n 5 --format="%an <%ae>"` zeigt bei den Commits ab Entscheidung 125 nur
   `mori9ge <320282890+mori9ge@users.noreply.github.com>`; `git config --show-origin --show-scope user.email` nennt
   `local`.
3. **GitHub-Einstellungen** („Emails“): „Keep my email addresses private“ und „Block command line pushes that expose my
   email“ sind eingeschaltet.
4. **Keine privaten Angaben:** „Über PDF-Viewer“ zeigt „Copyright © 2026 mori9ge“, `LICENSE` „Copyright (c) 2026
   mori9ge“; die Dateieigenschaften der EXE (Details: Copyright, Firma) ebenso.
5. **Frischer Klon:** `git clone` in einen leeren Ordner: Unter `samples/` liegt kein PDF. `dotnet build`, dann
   `powershell -ExecutionPolicy Bypass -File samples/Run-UiTest.ps1`: Das Skript meldet „Beispiel-PDFs fehlen, werden
   erzeugt“, erzeugt sie und der UI-Test läuft durch (`exit code: 0`). Danach repo-lokal die Identität setzen
   (Abschnitt „Entwicklung“).

## Manuelle Prüfung: Verschlüsselung, Passwörter und Hintergrundfehler

Unter Windows zu prüfen (Entscheidungen 131–135). Die verschlüsselten Beispiele schreibt
`powershell -ExecutionPolicy Bypass -File samples/Verify-Encryption.ps1` nach `%TEMP%\PdfViewer-encryption`, die
Test-Passwörter stehen dort in `samples.txt` (Datei, Tabulator, Passwort).

1. **Zu langes Passwort setzen:** ein Dokument öffnen, Menü → „Mit Passwort schützen …“, 64 Umlaute (128 Bytes) in
   beide Felder: Am Feld steht „Das Passwort ist zu lang: 128 Bytes, erlaubt sind höchstens 127 Bytes …“, „Schützen“
   bleibt gesperrt; mit 63 Umlauten (126 Bytes) lässt es sich setzen. Nichts wurde gespeichert, solange die Meldung
   steht. „Passwort anzeigen“ ein- und ausschalten: Beide Zeilen bleiben stehen, die Eingabe bleibt, danach ist sie
   wieder verdeckt.
2. **20-stelliges Passwort:** „Mit Passwort schützen …“ mit einem 20-stelligen Passwort, speichern, die neue Datei
   schließen und wieder öffnen: Der Passwortdialog erscheint, mit dem Passwort öffnet die Datei, Seiten und Text wie
   vorher.
3. **Langes Passwort beim Öffnen:** eine geschützte Datei öffnen und im Passwortdialog mehr als 127 Bytes eintippen
   (z. B. 64 Umlaute): Unter dem Feld steht, dass nach dem PDF-Standard nur die ersten 127 Bytes zählen.
4. **qpdf:** qpdf installieren (https://github.com/qpdf/qpdf/releases, nur für diese Prüfung), dann
   `powershell -ExecutionPolicy Bypass -File samples/Verify-Encryption.ps1` (oder mit `-Qpdf <Pfad zu qpdf.exe>`):
   alle vier Beispiele „ok“, `--check` ohne Fehler, Ergebnis „ohne Fehler“, Exit-Code 0. Ohne qpdf: Hinweis „qpdf nicht
   gefunden …“, kein Abbruch, Exit-Code 0.
5. **Firefox (pdf.js):** jede Datei aus `%TEMP%\PdfViewer-encryption` in Firefox öffnen (in ein Fenster ziehen):
   Firefox fragt nach dem Passwort, ein falsches lehnt es ab, mit dem Passwort aus `samples.txt` erscheinen zwei Seiten
   mit „PdfViewer encryption sample“. Dokumenteigenschaften: keine Fehlermeldung.
6. **Acrobat Reader:** dieselben Dateien öffnen: Passwortabfrage, mit dem Passwort zwei Seiten, keine Reparaturmeldung
   beim Schließen; Datei → Eigenschaften → Sicherheit nennt „Kennwortsicherheit“ und AES 256 Bit.
7. **Künstlicher Hintergrundfehler** (nur Debug-Build): App starten, Strg+Alt+Umschalt+F12 drücken. Die App läuft
   weiter (kein Dialog, Fenster bedienbar). `%TEMP%\PdfViewer.debug.log` enthält „background task failed (debug fault
   injection)“ und „unobserved task exception“ (das zweite kann einige Sekunden dauern: Es kommt mit der nächsten
   Speicherbereinigung), beide als `ERROR` mit Stacktrace, und je eine Zeile „release log would write: …“ ohne `:\`,
   nur mit Typ und Meldung (`System.IO.IOException: Test: Datei 'datei.pdf' nicht gefunden.`).
8. **Release-Log:** Release-Build starten und normal arbeiten (öffnen, suchen, Tab schließen): `%TEMP%\PdfViewer.log`
   fehlt meist (die Datei entsteht erst mit der ersten Warnung oder dem ersten Fehler) oder enthält höchstens
   `ERROR`-Zeilen der Form „… failed (…): Typ: Meldung“ ohne Verzeichnis und ohne Stacktrace.

## Manuelle Prüfung: CI, Dependabot und Wartung

Entscheidungen 136–142, Einrichtung im Abschnitt „Wartung“:

1. **GitHub, Actions:** Settings → Actions → General: Actions sind erlaubt. Reiter „Actions“ zeigt „CI“ und „PDFium-Version“.
2. **GitHub, Dependabot:** „Dependabot alerts“ und „Dependabot security updates“ sind eingeschaltet (Settings, Code security).
3. **Branch-Schutz für `main`:** Pull Request und Status-Check „CI“ erforderlich; ein direkter Push auf `main` wird
   abgelehnt.
4. **Dependabot-Konfiguration** (nach dem Merge): Insights → Dependency graph → „Dependabot“ zeigt drei Einträge ohne Fehler.
   Die ersten PRs erscheinen gruppiert („xunit-testing“), `bblanchon.PDFium.Win32` und PDFiumCore einzeln mit Label „pdfium“, PDFiumCore nie mit
   einer Version ab 4000.
5. **PDFium-Version:** Actions → „PDFium-Version“ → „Run workflow“: grün, das Ergebnis steht in der Zusammenfassung.
6. **Lokal unter Windows:** `dotnet test` komplett, übersprungene Tests nur mit Grund (üblich sind die zwei „Nur auf
   Anforderung“ und ohne Entwicklermodus der Test mit symbolischen Links); `samples/Run-UiTest.ps1` wie bisher.
7. **Release** (Entscheidungen 142 und 155, nach dem Merge): Actions → „Release“ zeigt die Auswahl `patch`, `minor`, `major`.
   Mit „Nur prüfen …“: grün, die Zusammenfassung zeigt die zur Auswahl passende Version und den Text aus „Unreleased“, das
   Artefakt `probelauf` startet und „Über PDF-Viewer“ nennt die neue Version; auf `main` und unter „Releases“ hat sich nichts
   geändert. Danach ohne Probelauf: Commit (Changelog und `Directory.Build.props`), Tag `vX.Y.Z`, Text, ZIP und
   Velopack-Dateien stimmen (Prüfung „Installer und Updates“ Punkt 9).
8. **`samples/Check-PdfiumVersion.ps1`** ausführen: Version aus der `csproj`, neuester Build und Ergebnis sind plausibel. Ohne
   Netz: „nicht ermittelbar“ mit Grund, kein Abbruch.

## Manuelle Prüfung: Installer und Updates

Entscheidungen 143–152, unter Windows (am besten in einem eigenen Windows-Benutzerkonto oder einer VM, damit eine vorhandene
Installation, Einstellungen und Dateizuordnungen nicht stören). Was kein Mensch sehen muss, prüfen `VelopackStartTests`,
`VelopackVersionTests`, `InstallLayoutTests`, `FileAssociationPlanTests`, `FileAssociationTests` und
`samples/Test-Package.ps1`.

1. **Lokales Paket:** `powershell -ExecutionPolicy Bypass -File samples/Test-Package.ps1` endet mit „Fertig.“; beide
   Prüfungen melden „in Ordnung“, die zweite mit Delta.
2. **Setup ausführen** (`%TEMP%\PdfViewer-package\releases\PDF-Viewer-win-Setup.exe` oder das Setup eines Release):
   SmartScreen warnt, weil das Setup nicht signiert ist (Entscheidung 147, „Weitere Informationen“ → „Trotzdem
   ausführen“). Danach **keine Admin-Abfrage** (nur wenn die .NET 10 Desktop Runtime fehlt, fragt deren Installer),
   installiert nach `%LOCALAPPDATA%\PDF-Viewer` (`Update.exe`, `current\PdfViewer.exe`), Eintrag „PDF-Viewer“ im
   Startmenü, kein Desktop-Symbol, die App startet. `%TEMP%\PdfViewer.log`/Debug-Log: bei einem Debug-Build „setup:
   installed version X.Y.Z, channel win“; „Über PDF-Viewer“ → „Lizenzen von Drittanbietern“ listet Velopack.
   **Lizenzbedingungen** (Entscheidung 156, in einem Benutzerkonto ohne `AcceptedLicenseTerms` in
   `%APPDATA%\PdfViewer\settings.json`): Vor dem ersten Fenster erscheint „Lizenzbedingungen“ in der Taskleiste, mitten auf
   dem Bildschirm; „Zustimmen und starten“ ist ohne Häkchen grau, der Link zeigt Microsofts Text. „Ablehnen und beenden“
   (oder Esc) beendet ohne Fenster und Prozess; nach der Zustimmung kommt die Frage beim nächsten Start nicht wieder.
   Während der Frage eine PDF per Doppelklick öffnen: Sie erscheint erst nach der Zustimmung als Tab.
3. **Zweite Instanz:** Bei laufender App eine PDF über „Öffnen mit“ → `%LOCALAPPDATA%\PDF-Viewer\current\PdfViewer.exe`
   öffnen: Die Datei landet per Pipe im laufenden Fenster, es entsteht kein
   zweiter Prozess, ungespeicherte Tabs bleiben.
4. **Ohne Installation:** Das ZIP eines Release entpacken und starten, ebenso `dotnet run`: Die App startet wie bisher, es
   entsteht kein Ordner `%LOCALAPPDATA%\velopack` (sofern ihn nicht eine andere Velopack-App anlegt).
5. **Update:** eigene Liste unten.
6. **Nach dem Update:** Einstellungen (`%APPDATA%\PdfViewer\settings.json`) unverändert; mit „zuletzt geöffnete Dateien
   wieder öffnen“ kommen dieselben Tabs wieder; der Suchindex unter `%LOCALAPPDATA%\PdfViewer\SearchIndex` ist noch da.
7. **Dateizuordnung:** eigene Liste unten.
8. **Deinstallation** über Windows-Einstellungen → Apps → „PDF-Viewer“: Programm, Ordner `%LOCALAPPDATA%\PDF-Viewer` und
   Startmenü-Eintrag sind weg; `%APPDATA%\PdfViewer` und `%LOCALAPPDATA%\PdfViewer` bleiben. Läuft die App dabei, beendet
   die Deinstallation sie (vorher speichern).
9. **Workflow „Release“** als Probelauf (Actions → „Release“ → „Nur prüfen …“): grün; das Artefakt `probelauf` enthält
   ZIP, `PDF-Viewer-win-Setup.exe`, Vollpaket, `releases.win.json`, `RELEASES`; im Lauf „Verified VelopackApp.Run() in
   …Program::Main“ und, solange das letzte Release keine Velopack-Dateien hat, der Hinweis „nur Vollpaket, kein Delta“.
   Beim zweiten echten Release mit Installer: Delta-Paket am Release, kein Hinweis.

**Dateizuordnung** (Entscheidungen 148, 149). Die Tests schreiben nur in einen eigenen Schlüssel; was Windows daraus macht,
zeigt erst eine echte Installation:

1. **Nach der Installation:** Einstellungen → Apps → Standard-Apps → `.pdf` zeigt „PDF-Viewer“ mit Icon und Namen zur
   Auswahl, ebenso „Öffnen mit“ im Explorer. Der bisherige Standard ist unverändert.
2. **Als Standard wählen:** Doppelklick auf eine PDF öffnet sie, auch aus einem Pfad mit Leerzeichen und Umlauten
   (`C:\Temp\Prüfung A\Größe ü.pdf`) und von einer Netzwerkfreigabe (`\\server\freigabe\…`). Spalte „Typ“: „PDF-Dokument“.
3. **Bei laufender App:** Der Doppelklick öffnet die Datei per Pipe im vorhandenen Fenster, kein zweiter Prozess.
4. **Update** auf die nächste Version: Zuordnung und Icon bleiben, PDF-Viewer
   ist weiter der Standard, ohne neue Rückfrage.
5. **Deinstallation:** „PDF-Viewer“ verschwindet aus den Standard-Apps. In `regedit` gibt es unter `HKCU\Software` weder
   `Classes\PdfViewer.Document.1` noch `PDF-Viewer`, und weder `Classes\.pdf\OpenWithProgids` noch
   `RegisteredApplications` nennen die App. Andere PDF-Programme öffnen ihre Dateien wie vorher. Von Windows selbst
   können Spuren einer Auswahl bleiben (`Explorer\FileExts\.pdf`, `Classes\Applications\PdfViewer.exe`); die legt nicht
   die App an, und sie löscht sie auch nicht.
6. **ZIP und Debug-Build** starten: keiner dieser Schlüssel entsteht.

**Updates** (Entscheidungen 150–152, 157). Voraussetzung: Das Repository ist öffentlich, und beide Versionen sind Releases mit
Installer. Vorab ohne Release: Debug-Build mit `PDFVIEWER_FAKE_UPDATE=ready` starten (Hinweis nach gut 30 Sekunden oder über
„Jetzt nach Updates suchen“) oder mit `PDFVIEWER_FAKE_UPDATE=pending` (Fenster gleich nach dem Start).

1. **Gefunden:** Version 1.1.0 installieren, danach 1.1.1 veröffentlichen, die App neu starten. Nach etwa 30 Sekunden zeigt
   die Statusleiste „Update wird heruntergeladen“, dann erscheint das Fenster „Update verfügbar“. Ist ein anderes Programm
   im Vordergrund, steht der Cursor in einem Textfeld oder ist ein Menü offen, wartet es, bis das vorbei ist; Scrollen und
   Zoomen laufen beim Herunterladen flüssig. Eingabetaste, Leertaste und Esc im Fenster updaten nie.
   **„Später erinnern“:** Unten rechts steht „Update bereit“ mit „Jetzt neu starten“. Beenden installiert nichts, und beim
   nächsten Start ist das Fenster wieder da. **„Beenden und jetzt updaten“:** wie „Jetzt neu starten“ (Punkt 4).
2. **Mit ungespeichertem Dokument** (auch in einem anderen Fenster oder Tab): kein Neustart, kein „Jetzt neu starten“. Beim
   Schließen kommt zuerst die gewohnte Rückfrage; „Abbrechen“ lässt alles offen und installiert nichts. Das Fenster
   „Update verfügbar“ erscheint erst nach dem Speichern. Wurde noch nicht gefragt, wird nach dem Schließen installiert, beim nächsten Start nennt „Über PDF-Viewer“ 1.1.1.
3. **Während Drucken oder Speichern** und bei offenem Dialog (Druckvorschau, Passwort): ebenfalls kein „Jetzt neu starten“.
4. **Ohne offene Arbeit:** „Jetzt neu starten“ schließt alle Fenster, installiert und startet neu. Einstellungen,
   Suchindex und Dateizuordnung bleiben. Mit „zuletzt geöffnete Dateien wieder öffnen“ sind die Dateien aller Fenster wieder
   da. Auch per Tastatur (Tab bis zur Schaltfläche, Leertaste).
5. **Einstellung aus:** keine automatische Suche; „Jetzt nach Updates suchen“ funktioniert trotzdem und nennt das Ergebnis.
6. **Offline starten:** keine Meldung, die App ist normal nutzbar; „Jetzt nach Updates suchen“ meldet, dass die Suche
   fehlgeschlagen ist. `%TEMP%\PdfViewer.log` nennt nur die Art des Fehlers.
7. **Abmelden oder Herunterfahren** mit bereitem Update: Windows wartet nicht, installiert wird beim nächsten Beenden.
8. **Nach dem Beenden sofort wieder starten**, während das Update noch läuft: Die App startet spätestens beim zweiten
   Versuch, nichts ist beschädigt (Bekannte Einschränkungen).
9. **ZIP und Debug-Build:** keine Suche, keine Meldung in der Statusleiste, die Schaltfläche ist gesperrt.

## Manuelle Prüfung: Paragrafenzeichen und Erscheinungsbild

Unter Windows zu prüfen (Entscheidungen 158–162). Beispiel: `samples/section-scan.pdf` aus `New-SamplePdfs.ps1`, dazu wenn
vorhanden ein eigener Scan mit Textebene.

**Paragrafenzeichen**

1. Scan mit „§§“ öffnen, ein bis zwei Sekunden warten (Texterkennung), eine Zeile markieren, kopieren und in einen Editor einfügen:
   „§“ und „§§“ stimmen.
2. Strg+F, „§ 433“ suchen: Die Stelle wird gefunden, die Markierung liegt genau auf „§ 433“.
3. „SS 2026“ und „S. 12“ markieren und kopieren: beide bleiben unverändert.

**Erscheinungsbild**

4. Einstellungen → Anzeige → „Erscheinungsbild“: Hell, Dunkel, Wie Windows nacheinander wählen, mit zwei Fenstern und mehreren Tabs. Alles
   wechselt sofort, auch die Titelleisten; Seite, Zoom, Auswahl und ungespeicherte Änderungen bleiben.
5. „Wie Windows“ wählen und bei offener App in Windows-Einstellungen → Personalisierung → Farben den App-Modus wechseln: Die App
   folgt ohne Neustart.
6. Dunkel: Menü, Werkzeugleiste mit „…“, Tabs, Suche, Inhaltsverzeichnis, Stift- und Textmarker-Auswahl, Tooltips, alle Dialoge, „Über“ und
   die Druckvorschau ansehen: alles lesbar, Fokusrahmen beim Durchgehen mit Tab sichtbar. PDF-Seiten und Miniaturen sind hell.
7. Dunkel: eine Seite drucken („Microsoft Print to PDF“) und ein Dokument speichern: Ergebnis wie im hellen Design.
8. Windows-Einstellungen → Barrierefreiheit → Kontrastdesigns: ein Design einschalten. Die App nimmt dessen Farben an, bleibt
   bedienbar, Seiten haben einen Rand; nach dem Ausschalten gilt wieder die Einstellung.

## Manuelle Prüfung: Textfelder, Miniaturen und Startansicht

Unter Windows zu prüfen (Phase Z, ab Entscheidung 178).

1. Text-Box anlegen, auf 25 % bis 50 % zoomen: Schrift gleichmäßig, Umbruch unverändert.
2. Dasselbe während der Eingabe und bei 150 % Windows-Skalierung.
3. Seitenleiste ganz schmal ziehen: Miniaturen vollständig und unverzerrt.
4. Seitenleiste wieder verbreitern: Miniaturen scharf.
5. App neu starten, Hell und Dunkel: „Datei öffnen“ nicht blau.
6. Mit Tab zum Button: Fokus sichtbar.

## Manuelle Prüfung: Kommentare

Unter Windows zu prüfen (Phase AA, ab Entscheidung 181). `samples/comments.pdf` (New-SamplePdfs.ps1) enthält Kommentare eines fremden Programms.

1. Text markieren, Kommentar mit Umlauten und „§“ anlegen; ein Wort mit Strg+B, eines mit dem Symbol „Unterstrichen“ formatieren.
2. In einem Scan einen Bereich aufziehen und kommentieren.
3. Kommentar ändern, löschen, Rückgängig prüfen.
4. Gespeicherte Datei in Adobe Reader oder Edge öffnen: Text, Name, Datum, in Adobe Reader auch die Formatierung.
5. Gedrehte Seite, starker Zoom, Dunkel und hoher Kontrast.
6. Drucken: Markierung wie erwartet, kein Kommentarfenster.
7. Formatierten Text aus Word oder dem Browser einfügen: Nur der Text kommt an.
8. Antworten, eine Antwort über „…“ ändern und löschen, als gelöst markieren, speichern: Adobe Reader zeigt Antworten und Status am Kommentar.
9. Umgekehrt: in Adobe Reader antworten und einen Status setzen, hier öffnen.
10. Kommentarleiste mit F8 öffnen: Liste vollständig, auch bei vielen Seiten; mit Pfeiltasten und Enter bedienen; schließen, Zoom wie vorher.

## Manuelle Prüfung: PDF/A

Unter Windows zu prüfen (Phase AB, ab Entscheidung 189). `samples/pdfa.pdf` und `samples/pdfa-blocked.pdf` erzeugt `New-SamplePdfs.ps1`. veraPDF (https://verapdf.org, braucht Java) prüft eine
gespeicherte Datei so:

```powershell
powershell -ExecutionPolicy Bypass -File samples/Verify-PdfA.ps1 -Files "C:\temp\bericht_PDF-A.pdf" -VeraPdf "C:\Tools\verapdf\verapdf.bat"
```

1. Normales Textdokument (z. B. aus Word) als PDF/A speichern und mit veraPDF prüfen.
2. Die Datei in Adobe Reader öffnen: Hinweis auf PDF/A, Darstellung wie im Original.
3. Dokument mit Kommentar, Text-Box und ausgefülltem Formular speichern: Der Dialog nennt die Felder; in der Datei stehen die Werte fest auf der Seite, der Kommentar ist lesbar.
4. Geschütztes Dokument: Der Hinweis erscheint, dass PDF/A keinen Passwortschutz erlaubt. „Nein“ schreibt nichts.
5. Problemfall `samples/pdfa-blocked.pdf`: Der Grund wird genannt; Abbrechen und Eingabetaste erzeugen keine Datei, auch keine `.tmp` daneben. „Als Bilder speichern …“ schreibt eine gültige Datei.
6. Das Original ist unverändert (Änderungsdatum und Größe), der Tab zeigt weiter das Original samt ungespeicherten Änderungen.
7. Während „In PDF/A umwandeln …“ in der Statusleiste „Abbrechen“ wählen (großes Dokument): keine Datei.
8. Beide Dialoge in Dunkel und in einem Kontrastdesign.

## Manuelle Prüfung: Abschottung (PDF-Worker)

Unter Windows 11 (Entscheidung 170), mit dem Setup oder dem ZIP eines Release, nicht aus dem Build-Ordner. Die
automatischen Tests laufen nur auf dem Entwicklungsrechner und auf Windows Server 2025 (CI).

1. **Große PDF:** `samples/sample-500.pdf` und eine eigene große Datei öffnen, schnell scrollen (Mausrad, Bildlaufleiste, Seitenleiste), zwischen
   50 % und 800 % zoomen: flüssig, keine Lücken zwischen den Kacheln, Text scharf.
2. **Task-Manager:** Je offenem Dokument läuft ein „PDF-Viewer Leseprozess“ (`PdfViewer.Worker.exe`). Tab schließen: Er verschwindet. Alle
   Tabs schließen: keiner bleibt. Direkt nach dem Programmstart ohne Datei wartet einer auf das erste Dokument.
3. **Leseprozess beenden:** Eine Seite drehen und etwas markieren. Im Task-Manager den Leseprozess beenden: Die Ansicht läuft weiter. Den neuen
   noch einmal beenden: Der Tab zeigt „Die Anzeige des Dokuments ist abgestürzt“, andere Tabs arbeiten weiter. „Neu laden“: Das Dokument ist
   wieder da, Drehung und Markierung auch, Strg+Z funktioniert. Strg+S speichert und Strg+P druckt ohne Rückfrage.
4. **Programm beenden:** `PdfViewer.exe` im Task-Manager über „Details“ beenden: Alle Leseprozesse verschwinden mit.
5. **Passwort und Formular:** Eine passwortgeschützte PDF öffnen (falsches, dann richtiges Passwort). `samples/form.pdf` ausfüllen, Werte ändern,
   Strg+Z, speichern, wieder öffnen.
6. **Tabs:** Einen Tab in ein eigenes Fenster ziehen und wieder andocken: Der Leseprozess bleibt derselbe (PID im Task-Manager), nichts lädt neu.
7. **Schriften:** Eine PDF ohne eingebettete Schriften (z. B. Arial, Calibri) sieht aus wie in der Version davor.
8. **Anderer Ort:** ZIP in einen Ordner entpacken, den nur ein Administrator ändern darf (z. B. `C:\Werkzeuge`), als normaler Benutzer
   starten und eine PDF öffnen; ebenso von einem Netzlaufwerk. Beides öffnet, unter `%LOCALAPPDATA%\PdfViewer\Worker` liegt dann eine Kopie.
9. **Deinstallieren:** Danach fehlen `%LOCALAPPDATA%\Packages\pdfviewer.worker` und `%LOCALAPPDATA%\PdfViewer\Worker`.
10. **Seiten bearbeiten und speichern:** Seiten umsortieren, löschen, drehen, eine PDF und ein Bild einfügen, speichern, Tab schließen, neu öffnen:
    alles da. Dasselbe mit Textmarker, Strich, Textfeld und einem ausgefüllten Formular; in einem anderen PDF-Programm ansehen.
11. **Passwort:** Schutz setzen, speichern, neu öffnen; eine geschützte PDF ändern und speichern (bleibt geschützt); Schutz entfernen.
12. **Beim Speichern abbrechen:** Eine sehr große PDF ändern (z. B. `samples/oversized/large-file.pdf`) und speichern. Im Task-Manager den zweiten
    Leseprozess dieses Vorgangs beenden: Meldung, die Datei auf der Platte ist unverändert, der Tab zeigt das Dokument weiter, Strg+S
    klappt danach. Noch einmal speichern und in der Statusleiste „Abbrechen“ wählen: ebenso.
13. **Ziehen:** Seiten aus der Seitenleiste in den Explorer und in ein E-Mail-Fenster ziehen, auch aus einer geschützten PDF.
14. **Kaputte Dateien:** `New-SamplePdfs.ps1 -Hostile` ausführen, jede Datei aus `samples/hostile` öffnen, drehen und speichern: Datei oder
    verständliche Meldung, das Programm läuft weiter, im Task-Manager bleibt kein Leseprozess zurück. Dieselben Dateien auf „Microsoft Print to PDF“ drucken: Ausdruck oder Meldung.
15. **Drucken:** die Liste im Abschnitt „Drucken“, vor allem Punkt 7 und 8, auf einem echten Drucker.

## Entscheidungen

1. **PDFium-Wrapper: PDFiumCore 157.0.8100.** Ein Paket `Dtronix.PdfiumCore` gibt es auf NuGet nicht. `PDFiumCore`
   ist das Paket aus dem Repository Dtronix/PDFiumCore. Lizenz und Text-API wurden am echten Paket geprüft
   (Details in THIRD-PARTY-LICENSES.md). Die nativen Binaries (bblanchon) sind der Build ohne V8 und XFA.
2. **PDFium-Threading: eine globale Sperre** für alle PDFium-Aufrufe (Rendern und Text). PDFium hat
   prozessweiten Zustand (Font-Cache, Modulverwaltung, Fehlercode), daher würden Sperren pro Dokument oder eine
   Instanz pro Worker trotzdem kollidieren. Zwei Worker lohnen sich trotzdem: Einer rendert unter der Sperre,
   der andere erzeugt und friert seine Bitmap außerhalb ein.
3. **Seiten-Handles:** Das Dokument hält bis zu 8 geladene `FPDF_PAGE` in einem LRU, denn das Laden parst den
   Seiteninhalt und eine Seite hat viele Kacheln. Die Handles werden beim Verdrängen und bei `Dispose` geschlossen.
   `FPDF_TEXTPAGE` und `FPDF_BITMAP` werden immer sofort in `finally` freigegeben.
4. **Datei im Speicher** (`FPDF_LoadMemDocument64`): umgeht PDFiums ANSI-Pfadbehandlung (Unicode-Pfade) und
   sperrt die Datei nicht. Der Speicherbedarf entspricht der Dateigröße.
5. **Koordinaten:** Core arbeitet ausschließlich in „Anzeige-Punkten“: Ursprung oben links, Y nach unten,
   `/Rotate` und CropBox bereits angewendet. Die Matrix Seite→Anzeige wird aus `FPDF_PageToDevice` mit drei
   Stützpunkten bei 64-facher Auflösung abgeleitet. Sie ist damit identisch mit der Matrix, die PDFium beim Rendern
   benutzt (Genauigkeit ca. 0,01 pt).
6. **Lose Zeichenboxen** (`FPDFText_GetLooseCharBox`, Rückfall auf `GetCharBox`): einheitliche Zeilenhöhe,
   dadurch ruhige Markierungen und robuste Zeilenerkennung.
7. **Text außerhalb der CropBox wird verworfen.** PDFium liefert ihn mit, er ist aber unsichtbar und darf weder
   markierbar noch kopierbar sein.
8. **Rendermarge 64 px links und oben:** Glyphen, deren Ursprung links oder oberhalb der Bitmap liegt, rundet
   PDFium um 1 px anders. Das bricht Glyphen an Kachelgrenzen. Die Marge hält diese Ursprünge in der Bitmap
   und wird danach abgeschnitten. Mit `--selftest` geprüft: Kachel- und Ganzseiten-Rendering sind an den
   Nähten pixelgleich. Vereinzelt bleiben 1-px-Unterschiede im Seiteninneren, weil PDFium in Gleitkomma rechnet.
9. **Zoom-Zwischenwerte:** Gerendert wird nur in den quantisierten Stufen, und zwar in der nächsthöheren
   (Kacheln werden nur verkleinert, bleiben also scharf). Zwischenwerte entstehen durch skaliertes Zeichnen der
   Kacheln im `DrawingContext` (Zielrechteck statt `RenderTransform` am Element). Die Wirkung ist identisch:
   sofortiges Skalieren, danach scharfe Kacheln. Scroll-Offsets, Hit-Test und Auswahl bleiben aber in einem
   einzigen Koordinatensystem.
10. **Fallback:** Für jede sichtbare Seite wird zuerst eine 25-%-Vorschaukachel angefordert (billig, eine Kachel pro
    Seite). Fehlt eine scharfe Kachel, werden Kacheln anderer Stufen von grob nach fein gezeichnet, beschnitten auf
    das Loch. Davor liegt ein hellgrauer Platzhalter, also nie Weiß.
11. **Kachelgröße** 256 px × DPI-Faktor, begrenzt auf 256–512 px (bei 125 % also 320 px). Der DPI-Wert ist nicht
    Teil von `TileKey`: Bei einem DPI-Wechsel werden Cache und Jobs verworfen.
12. **Viewport-Updates werden gedrosselt (30 ms), nicht reines Debouncing.** Beim Dauerscrollen gehen so trotzdem
    regelmäßig Anforderungen hinaus. Gezeichnet wird bei jedem Scrollschritt sofort aus dem Cache.
13. **Auswahlpositionen:** `TextPosition.CharIndex` ist eine Caret-Position in **Leseordnung** (0…Länge), nicht der
    Index im Inhaltsstrom. Ziehen folgt damit dem, was man sieht, auch wenn die Reihenfolge im PDF-Inhaltsstrom
    abweicht. `PageText` bildet beide Indexräume aufeinander ab.
14. **Zeilenerkennung (ursprünglich, ersetzt durch Entscheidung 24):** Die Leserichtung wird aus der Abfolge benachbarter Zeichen erkannt (0/90/180/270°).
    Zeichen werden in ein „Leserahmen“-Koordinatensystem transformiert, nach vertikaler Überlappung
    (≥ 50 % der kleineren Höhe) zu Zeilen gruppiert und entlang der Leserichtung sortiert. Gedrehte Seiten
    brauchen deshalb keine Sonderfälle. Mehrspaltige Layouts werden nicht als Spalten erkannt: Zeilen gleicher
    Höhe bilden eine Zeile. Markierungen werden aber an großen Lücken (> 1,5 × Zeilenhöhe) geteilt.
15. **Kopiertext:** Zeilenumbrüche entstehen aus der Zeilenstruktur (PDFiums `\r\n` werden ignoriert). Ein Leerzeichen
    wird eingefügt, wenn die Lücke größer als 0,15 × Zeilenhöhe ist und kein Leerzeichen-Zeichen existiert.
    Seit Entscheidung 34 werden Zeilen eines Absatzes mit Leerzeichen verbunden, Zeilenumbrüche gibt es nur noch
    zwischen Absätzen.
16. **Maus:** I-Beam bis 3 DIP Abstand zum Text. Beim Ziehen zählt das nächstliegende Zeichen, egal wie weit
    entfernt (Ränder, Seitenzwischenräume). Ein Klick ins Leere hebt die Auswahl auf. Eine Auswahl startet nur
    auf Text, außer der Seitentext lädt noch: Dann wird der Startpunkt gemerkt und nach dem Laden angewendet.
    Ein Doppelklick auf ein Leerzeichen wählt das Wort davor.
17. **Strg+C / Strg+A:** Strg+A braucht keine geladenen Texte (Ende-Marker `EndOfPage`). Beim Kopieren werden fehlende
    Seitentexte im Hintergrund geladen. Die Zwischenablage wird bis zu 5-mal im Abstand von 60 ms versucht,
    falls ein anderes Programm sie gerade sperrt.
18. **Suche (ersetzt durch Entscheidung 67):** ohne Groß-/Kleinschreibung (aktuelle Kultur), in Leseordnung. Zeilenumbrüche und
    Leerraum-Folgen zählen als ein Leerzeichen, daher werden auch umbrochene Phrasen gefunden. Seiten werden der
    Reihe nach durchsucht, Treffer erscheinen fortlaufend, und der erste Treffer ab der aktuellen Seite wird
    angesprungen.
19. **Debug-Overlay auf F12**, weil F3 für die Suche belegt ist.
20. **Touch:** Pinch und Pan über WPF-Manipulationen. Touchpad-Pinch kommt bei Precision-Touchpads als Strg+Mausrad
    an (10 % pro Raste, verankert am Mauszeiger).
21. **Fehler:** Defekte Kacheln werden gemerkt und nicht erneut angefordert, die Seite zeigt den Platzhalter.
    Schlägt die Textextraktion einer Seite fehl, gilt die Seite als textlos. Beim Schließen bricht
    `DocumentSession.Dispose` alle Render- und Textjobs ab. Das Dokument wird außerhalb des UI-Threads
    geschlossen, weil dafür die PDFium-Sperre nötig ist.
22. **Build:** C# 12 (`LangVersion` fest), `TreatWarningsAsErrors`, Analyzer-Stufe `latest-recommended`. Die
    erzeugten Beispiel-PDFs werden nicht eingecheckt.
23. **Diagnose Textauswahl bei Wasserzeichen (Phase A1).** Die echte Problemdatei (ein Scan) lag nicht vor. Untersucht
    wurde deshalb `samples/watermark.pdf` (von `New-SamplePdfs.ps1` erzeugt: 110-pt-Wasserzeichen in Hellgrau, um 45°
    gedreht und im Inhaltsstrom mitten zwischen den Fließtextzeilen, ein um 90° gedrehter Randtext sowie eine Zeile,
    die zeichenweise ein zweites Mal gezeichnet wird). Werkzeuge: F4 (Zeichenboxen nach Klasse, Zeichentabelle im Log), Umschalt+F4 (CSV) und
    `--selftest`. Die drei vermuteten Ursachen wurden einzeln geprüft:
    1. **Bestätigt, Hauptursache:** Die Glyphen des diagonalen Wasserzeichens haben achsenparallele Boxen von ca. 85 × 85 pt.
       Die alte Zeilenbildung ließ das Zeilenband mit jedem überlappenden Zeichen wachsen. Dadurch wurden auf Seite 1
       rund 40 Fließtextzeilen zu **einer** „Zeile“ (12 statt 50 Zeilen), deren Zeichen nach X sortiert wurden. Die
       Markierung sprang deshalb zwischen Zeilen, Rechtecke waren riesig oder lückenhaft. Der gedrehte Randtext wurde
       ebenfalls in Fließtextzeilen einsortiert.
    2. **Bestätigt, verstärkend:** Das Wasserzeichen steht im PDFium-Zeichenstrom zwischen Zeile 13 und 14. Die
       Leseordnung war zwar schon visuell (Entscheidung 13), aber da Wasserzeichenzeichen in Zeilen landeten, lagen sie
       zwischen Anker und Fokus und wurden markiert und mitkopiert.
    3. **Teilweise bestätigt:** PDFium selbst (`CPDF_TextPage`) verwirft ein Textobjekt, das ein anderes Textobjekt
       derselben Zeile mit gleichem Text an fast gleicher Stelle wiederholt. Ganzzeiliger Pseudo-Fettdruck kommt also
       gar nicht doppelt an (Integrationstest `Pseudo_bold_line_is_copied_once(Immediate)`). Wird die Kopie aber
       anders aufgeteilt gezeichnet, z. B. Zeichen für Zeichen, liefert PDFium jedes Zeichen zweimal mit fast
       identischer Box. Im Beispiel sind das 69 Zeichen. Mit der Sortierung entlang der Zeile stünden Original und
       Kopie abwechselnd („LLaabboorriiss“). Das fängt jetzt die Duplikaterkennung ab.

    Nach der Korrektur (Entscheidung 24) erkennt `--selftest` auf derselben Seite 50 Zeilen: 49 Fließtextzeilen und
    den Randtext als eigene Zeile. Jedes Zeilenband liegt exakt auf seinem Text.

    **Nachtrag mit der echten Datei.** Die echte Datei kam erst während der Arbeit auf `main` dazu und wurde dann
    eingemischt und genauso untersucht (F4-Tabelle, Ausschnitte mit eingezeichneten Boxen); sie war fremdes Material und
    ist seit Entscheidung 126 durch das erzeugte `samples/watermark-scan.pdf` mit denselben Eigenschaften ersetzt.
    Ergebnis: Es ist ein **Scan** (`/Rotate 270`, ein Bild) mit **unsichtbarer OCR-Textebene** (383 Textobjekte,
    Render-Modus 3, Helvetica). Das graue Logo und ein gedrehter Copyright-Randvermerk sind Teil des Bildes und gar
    kein Text. Die drei vermuteten Ursachen trafen hier so nicht zu: keine Decorative-, Rotated- oder Duplicate-Zeichen,
    alle 2603 Zeichen stehen auf 0°. Die tatsächlichen Ursachen:
    1. **Überlappende Zeilenbänder:** Die OCR gibt jedem Wort eine eigene Schriftgröße (7,5–11 pt in einer Zeile).
       Das Zeilenband als Vereinigung aller Boxen reichte daher in die Nachbarzeile, 21 von 42 Bändern überlappten.
       Die Markierung deckte halbe Nachbarzeilen ab und „sprang“.
    2. **OCR-Rauschen am Rand:** Den gedrehten Randtext hat die OCR als einzelne Zeichen („€“, „E“, „{}“) bei
       x ≈ 10 pt erkannt. Diese wurden in Fließtextzeilen einsortiert und beim Markieren und Kopieren mitgenommen.
    3. **Fehlende OCR-Wörter:** Einige Wortgruppen mitten in einer Zeile fehlen in der Textebene ganz: Die OCR des
       Scanners hat sie unter dem grauen Logo nicht erkannt. Dazu kommen viele Lesefehler (vertauschte oder falsche
       Buchstaben). Seit Entscheidung 33 liest die App solche Seiten selbst mit der Windows-OCR.

    Behoben durch Medianbänder mit Begrenzung und das Teilen von Zeilen an sehr großen Lücken (Entscheidung 24).
    Danach überlappen 0 Bänder, Dreifachklick liefert genau die Zeile, das Randrauschen bildet eigene Zeilen
    (Integrationstests, heute `WatermarkScanTests` auf dem erzeugten Scan, Entscheidung 126).
24. **Klassifikation, Textströme und Zeilenbildung (Phase A2/A3).** Alle Schwellen stehen in `TextLayoutOptions`.
    - Pro Zeichen liest die App aus PDFium Winkel (`FPDFText_GetCharAngle` + Seitendrehung, also im Anzeigesinn),
      Schriftgröße (`FPDFText_GetFontSize`) und `IsGenerated`. Die Klassifikation ist reine Core-Logik (`TextClassifier`).
    - **Ströme:** 0/90/180/270° (±5°) und „sonstiger Winkel“ (je nächstem Quadranten) bilden getrennte Ströme. Der
      achsenparallele Strom mit den meisten Zeichen ist der Hauptstrom (`Body`), alle anderen sind `Rotated` und
      bekommen eigene Zeilen und eine eigene Reihenfolge. Ohne Winkelangabe (synthetische Daten) gilt die aus
      Nachbarzeichen erkannte Seitenorientierung.
    - **Decorative:** Schriftgröße oder Boxhöhe quer zur Leserichtung über dem 4-fachen Median des Hauptstroms
      (bei schrägen Zeichen über dem 2-fachen, dort zählt die kleinere Boxseite). Mindestens 8 Hauptstromzeichen
      sind nötig, sonst wird nichts als dekorativ eingestuft (z. B. Titelseite mit wenig Text). Eine 24-pt-Überschrift
      auf 10-pt-Text bleibt `Body`, sehr große Titel (≥ 4-facher Median) gelten als dekorativ (bewusster Kompromiss).
    - **Duplicate:** gleiches Zeichen, gleicher Strom, Schnittfläche ≥ 70 % der kleineren Box. Das spätere Zeichen im
      Inhaltsstrom ist das Duplikat.
    - Decorative und Duplicate (und an sie angehängte generierte Zeichen) stehen im Leseindex **nach** allen Strömen.
      Sie bleiben im Modell (F4, CSV), werden aber nie getroffen, markiert, durchsucht oder kopiert.
    - **Zeilen:** pro Strom nach Mittellinie geclustert. Ein Zeichen gehört zur Zeile, wenn seine Mitte höchstens
      0,6 × Medianhöhe des Stroms von der Referenzmitte der Zeile abweicht. Die Referenz stammt nur von Zeichen bis
      2,5 × Medianhöhe, ein einzelnes riesiges Zeichen kann Zeilen also nicht mehr verschmelzen.
    - **Zeilenband:** Median der Ober- und Unterkanten dieser Zeichen (nicht ihre Vereinigung). Benachbarte Bänder
      werden in der Mitte begrenzt und überlappen nie. Das ist nötig für OCR-Ebenen mit Schriftgröße pro Wort.
    - **Teilen an großen Lücken:** Eine Zeile wird an Lücken über 3 × Medianhöhe in mehrere Zeilen geteilt
      (Randnotizen, OCR-Rauschen, weit links stehende Beschriftungen, weite Spalten). Normale Wortabstände und schmale
      Spaltenabstände bleiben in einer Zeile. Teile derselben Zeile teilen sich das Band (`TextLine.Row`). Beim
      Kopieren werden sie mit Tabulator verbunden, nicht mit Zeilenumbruch, damit Tabellenzeilen zusammenbleiben.
      Der Hit-Test wählt unter gleich weit entfernten Teilen den horizontal nächsten.
    - **Leseindex:** Hauptstrom, dann übrige Ströme (nach Größe), dann ausgeschlossene Zeichen. `PageText.CharAt` /
      `ReadingPositionOf` bilden PDFium-Index und Leseindex aufeinander ab.
    - **Hit-Test:** Der Hauptstrom gewinnt, solange ein Hauptstromzeichen höchstens 3 pt entfernt ist. Erst danach
      gewinnt das nächste Zeichen eines anderen Stroms. Beim Ziehen bleibt der Fokus im Strom des Ankers.
      Auswahlen im Hauptstrom dürfen über Seiten gehen, Auswahlen in anderen Strömen bleiben auf ihrer Seite.
      `SelectionModel.GetPageRange` klemmt jede Seite auf den Bereich dieses Stroms. Strg+A wählt den Hauptstrom aller
      Seiten, gedrehter Randtext wird also nicht mitkopiert.
25. **Seitenleiste (Phase B).** Eigenes virtualisiertes Element wie `PdfCanvas`, also kein `ItemsControl`.
    `ThumbnailLayout` nutzt `DocumentLayout` mit festen Zellhöhen je Seitenverhältnis (Bild auf Miniaturbreite,
    Höhe höchstens 1,6 × Breite) und der Beschriftung als Seitenabstand. Miniaturen haben einen eigenen
    `ThumbnailCache` (64 MB, `PDFVIEWER_THUMB_CACHE_MB`) und einen eigenen `ThumbnailScheduler` mit einem Worker.
    Jeder Miniatur-Job wartet, bis der Kachel-Scheduler der Hauptansicht leer ist, Hauptansicht-Kacheln haben also
    immer Vorrang. Angefordert werden die sichtbaren Zellen plus eine Viewport-Höhe Puffer, alles andere wird
    abgebrochen. Drei Größen (96/144/200 DIP), Breite, Sichtbarkeit und Größe stehen in
    `%APPDATA%\PdfViewer\settings.json`. Ein Klick ohne Strg/Umschalt springt in der Hauptansicht zur Seite
    (Oberkante oben, `GoToPage` lässt den Rand nicht mehr stehen). Strg-/Umschalt-Klick ändern nur die Auswahl.
    Die Hauptansicht hebt ihre aktuelle Seite in der Leiste hervor und scrollt sie dort sichtbar. Umgekehrt bewegt
    nur ein Klick oder eine Taste die Hauptansicht, Scrollen in der Leiste nie. Dadurch gibt es keine Rückkopplung.
26. **Gepoolte Renderpuffer.** Kacheln und Miniaturen werden in `ArrayPool`-Puffer gerendert und nach
    `BitmapSource.Create` (kopiert in nativen WIC-Speicher) zurückgegeben. Vorher lag jeder Puffer auf dem Large
    Object Heap. Beim schnellen Scrollen löste das gen-2-Sammlungen aus (208 in 7 s) und vereinzelt 17–31-ms-Frames.
    Jetzt sind es 65 gen-2-Sammlungen, die maximale Framezeit liegt bei 4 ms (Hauptansicht) bzw. 6 ms (Leiste).
27. **Bearbeitungsmodell (Phase C1/C2).** Das angezeigte Dokument ist eine Liste von
    `PageRef(SourceId, SourcePageIndex, Rotation)`, die Quelldokumente bleiben unverändert. Kachel-, Miniatur- und
    Textcache sind über `PageRef` gekeyt. Die Drehung ist Teil des Schlüssels, weil eine gedrehte Seite anders
    gerendert wird; dieselbe Seite zweimal in der Liste teilt sich die Einträge. Nach Umsortieren, Einfügen und
    Löschen baut die Ansicht nur ihr Layout neu. Der UI-Test prüft: Nach dem Vertauschen sichtbarer Seiten wird
    keine bereits gecachte Kachel neu gerendert. `PdfiumSources` verwaltet alle Quelldokumente (aus dem Speicher
    geöffnet, also ohne Dateisperre). PDFium-Aufrufe bleiben über die globale Sperre serialisiert. Das gilt damit
    pro Quelldokument und zusätzlich für PDFiums prozessweiten Zustand (Entscheidung 2). Die Seitenliste ist ein
    unveränderlicher Schnappschuss, Hintergrundleser (Suche, Kopieren, Export) sehen also nie halbe Änderungen.
    - Operationen: Verschieben (mehrere Seiten als Block, Reihenfolge bleibt), Einfügen, Löschen (eine Seite muss
      bleiben), Drehen. Jede ist mit Strg+Z/Strg+Y rückgängig zu machen. No-ops erzeugen keinen Undo-Eintrag. Das
      Dirty-Flag vergleicht Zustands-IDs: Rückgängig bis zum gespeicherten Stand ist wieder „sauber“.
    - Zielindex beim Ablegen: Die Einfügemarke ist eine Lücke der *aktuellen* Liste (`PageMove`, Core, getestet).
    - Textauswahl und Suchtreffer adressieren angezeigte Seitennummern und werden nach jeder Änderung verworfen.
      Die gerade gelesene Seite (bei einem Drittel der Viewport-Höhe) behält ihre Bildschirmposition.
    - Befehle wirken auf die in der Leiste markierten Seiten, sonst auf die aktuelle Seite. Entf funktioniert nur
      mit Fokus in der Leiste.
28. **Einfügen und Bilder (Phase C3).** Jede eingefügte Datei ist eine eigene Quelle. Passwortgeschützte (es wird
    beim Einfügen bewusst nicht nach dem Passwort gefragt), defekte oder unlesbare Dateien werden am Ende gesammelt
    gemeldet, die übrigen trotzdem eingefügt, als ein einziger Undo-Schritt. Bilder werden über WIC
    (WPF-Imaging, Teil von .NET/Windows) dekodiert und mit PDFium in ein PDF umgewandelt: Seitengröße aus der
    Bild-DPI (sonst 96 DPI), verkleinert auf A4 (hoch oder quer, passend zum Bild), EXIF-Orientierung angewendet.
    JPEGs ohne Drehung werden unverändert eingebettet (`/DCTDecode`, kein Qualitätsverlust), alles andere als
    Pixel. PDFium komprimiert sie verlustfrei, Transparenz wird auf Weiß verrechnet. Mehrseitige TIFFs ergeben eine
    Seite pro Bild, GIF nur das erste Bild. WebP funktioniert nur mit dem Windows-Codec „WebP-Bilderweiterungen“
    (unter Windows 11 vorinstalliert, sonst Fehlermeldung). Dafür ist keine Fremdbibliothek nötig.
29. **Schreib-Bibliothek: PDFium selbst (Phase C4).** `PdfiumAssembler` (hinter `IPdfAssembler`) importiert pro
    Quelldokument alle benötigten Seiten in **einem** `FPDF_ImportPagesByIndex`-Aufruf (gemeinsame Schriften und
    Bilder werden einmal kopiert, getestet mit 40 Seiten und einem Bild), ordnet mit `FPDF_MovePages`, dreht mit
    `FPDFPage_SetRotation` und schreibt mit `FPDF_SaveAsCopy` über einen Stream-Callback. Geprüft mit echten Dateien:
    mehrere Quellen, Duplikate, Drehung, Bildseiten, eine Quelle mit komprimierten Objekt- und XRef-Streams; die
    Textebene bleibt erhalten und es entstehen keine Rasterbilder. PDFsharp 6.1.1 (MIT) bestand dieselben Fälle in
    einem Wegwerf-Test ebenfalls, wurde aber nicht aufgenommen. Gründe: keine zusätzliche Abhängigkeit; derselbe
    Parser, der die Datei schon anzeigt (was angezeigt wird, lässt sich auch speichern); mit Passwort geöffnete
    Quellen bleiben ohne erneute Passworteingabe kopierbar; die Quelldaten liegen nicht ein zweites Mal im Speicher.
    **Bekannte Einschränkungen:** Seitenimport kopiert nur Seiten. Lesezeichen, Formularfelder (Widgets bleiben
    sichtbar, verlieren aber ihre Interaktivität), benannte Ziele, Dateianhänge, Dokument-JavaScript,
    XMP-Metadaten und eine Verschlüsselung gehen verloren. Das gespeicherte PDF ist unverschlüsselt. *Nachtrag
    (Entscheidung 43):* Formulare werden seither entweder aus einer Arbeitskopie ihrer Datei gespeichert (bleiben
    ausfüllbar) oder eingebrannt, nie mehr als tote Widgets. *Nachtrag (Entscheidung 81):* Enthält die Seitenliste alle
    Seiten genau einer Datei ohne Formular je einmal (umsortiert und gedreht), wird ebenfalls aus der Arbeitskopie
    gespeichert; dann bleiben Lesezeichen, benannte Ziele, interne Links, Anhänge und Metadaten erhalten.
30. **Speichern (Phase C5).** Strg+S schreibt in die Datei des Dokuments, Strg+Umschalt+S (oder ein Dokument ohne
    Datei, z. B. ein geöffnetes Bild) fragt nach einem Namen. `AtomicFileWriter` (Core, getestet) schreibt zuerst in
    `<Name>.~pdfviewer-xxxxxxxx.tmp` im Zielordner (gleiches Laufwerk), erzwingt das Schreiben auf die Platte und
    ersetzt dann das Original in einem Schritt (`File.Replace` = Win32 `ReplaceFile`, Attribute und Rechte bleiben
    erhalten; neue Dateien per Move). Bei Fehler oder Abbruch wird die Temp-Datei gelöscht, das Original bleibt
    unverändert. Getestet: Schreibfehler, Abbruch, schreibgeschützte Datei, im UI-Test per Hash. Reste eines
    Absturzes, die älter als eine Stunde sind, werden beim nächsten Speichern derselben Datei gelöscht. Das
    Speichern läuft im Hintergrund mit Fortschrittsbalken und „Abbrechen“ in der Statusleiste. Ansehen, Scrollen
    und Zoomen gehen weiter, Bearbeiten ist gesperrt, damit der gespeicherte Stand eindeutig ist. Danach wird die
    gespeicherte Datei als neue, einzige Quelle geladen (aus dem Speicher, sie bleibt also ersetzbar). Die Undo-Historie
    beginnt neu, das Dirty-Flag ist zurückgesetzt. Weil Seite i der gespeicherten Datei genau wie die bisherige Seite i
    aussieht, werden Kacheln, Miniaturen und Texte auf die neuen Schlüssel übertragen; der UI-Test zählt danach 0 neu
    gerenderte Kacheln. Schließen oder Öffnen eines anderen Dokuments mit ungespeicherten Änderungen fragt
    „Speichern / Verwerfen / Abbrechen“, die Titelleiste zeigt „*“. Gemessen: 505 Seiten aus zwei Quellen in
    100–150 ms gespeichert. Die gespeicherten Dateien liest auch PDFsharp (unabhängiger Parser) mit allen 505 Seiten
    und der Drehung.
31. **Drag & Drop (Phase D).** Ein Drag startet erst nach `SystemParameters.MinimumHorizontal/VerticalDragDistance`.
    Ein einfacher Klick auf eine Seite einer Mehrfachauswahl reduziert die Auswahl erst beim Loslassen, damit die
    Auswahl gezogen werden kann. Als Daten dient ein eigenes `IDataObject` (`PageDragData`), weil WPFs `DataObject`
    versiegelt ist. WPF verpackt es für OLE und reicht jede Anfrage durch. Es bietet drei Formate:
    - `PdfViewer.Pages.v1`: Dokument-Token und Seitenindizes. Gleiches Token bedeutet Verschieben; ein Drop in ein
      anderes Fenster oder Dokument kommt als Datei an.
    - `FileDrop`: ein PDF mit genau diesen Seiten, so wie sie gerade angezeigt werden (auch ungespeichert, mit
      Drehung, über `IPdfAssembler`). Es wird erst beim ersten `GetData(FileDrop)` erzeugt. Der Integrationstest
      prüft das auf COM-Ebene, wie ein Drop-Ziel es sieht: Formate aufzählen und `QueryGetData` erzeugen nichts.
      Die eigene Leiste und die Hauptansicht lesen bei Seiten-Drags nie `FileDrop`. Die Hauptansicht ignoriert
      Seiten-Drags ganz.
    - „Preferred DropEffect“ = Kopieren, damit der Explorer kopiert und die Seiten im Dokument bleiben.

    Name: `<Dokument>_Seiten_3-5,8.pdf`, Bereiche zusammengefasst, ab vier Bereichen „…_und_N_weitere“. Ablage in
    `%TEMP%\PdfViewer\Work\drag-…\`; gelöscht wird erst beim Beenden und beim nächsten Start (der Explorer kopiert
    ggf. verzögert). Fallback, falls ein Ziel-Programm verzögerte Daten nicht abruft:
    `PDFVIEWER_DRAG_EAGER_MAX_PAGES` erzeugt die Datei bei kleinen Auswahlen schon beim Drag-Start (Standard 0, also
    immer verzögert). Mit dem echten Explorer konnte das hier nicht automatisch geprüft werden, siehe manuelle
    Prüfung. Die Vorschau ist ein eigenes, durchklickbares Fenster (`WS_EX_TRANSPARENT`, versetzt zum Zeiger), damit
    sie auch über dem Explorer sichtbar ist und nie selbst zum Drop-Ziel wird. Die Einfügemarke berechnet
    `ThumbnailLayout.GetInsertionIndex` (obere/untere Bildhälfte). Ein Drop auf die eigene Position zeigt keine Marke.
    Dateien von außen werden nach Dateiname sortiert (natürliche Sortierung wie im Explorer, „2“ vor „10“). Die
    Reihenfolge der Auswahl im Explorer ist über `FileDrop` nicht zuverlässig verfügbar. Strg+V fügt Dateien oder
    Bilddaten aus der Zwischenablage ein (Bilder werden als PNG im Temp-Ordner abgelegt).
32. **Leck-Prüfung.** `PdfiumDocument.LiveCount` zählt offene PDFium-Dokumente. Der UI-Test prüft nach 5 Zyklen aus
    Öffnen, Einfügen, Export und Speichern, dass nur noch das aktuelle Dokument offen ist und keine Temp-Dateien des
    Speicherns übrig sind. Schließt eine Sitzung, werden ihre Quellen im Hintergrund geschlossen (PDFium-Sperre).
33. **Eigene OCR für Scans mit OCR-Textebene.** Anlass: Auf der echten Scan-Datei (heute ersetzt durch das erzeugte
    `samples/watermark-scan.pdf`, Entscheidung 126) und der gleichen Seite des Nutzers blieben beim Markieren ganze
    Wortgruppen frei. Ursache ist nicht die Auswahl: Die unsichtbare OCR-Ebene der Datei enthält diese Wörter nicht,
    weil die OCR des Scanners Text über dem grauen Logo nicht erkannt hat (in einer Zeile fehlt der Mittelteil, eine
    Zeile fehlt ganz; im Ersatz: „Liegt | dagegen das Werkzeug nur im Transportwagen | verrutschK“). Nur eine eigene
    Texterkennung kann sie liefern. Ein erster Stand ergänzte nur die fehlenden Wörter und ließ der Datei Vorrang. Beim
    Kopieren zeigte sich aber, dass ihre Ebene auch voller Lesefehler ist („verstecK“, „.,'srbleibt“, „Tä+er“,
    „fiemden“, „OLc Harnm“, „€“ aus der Randnotiz). Deshalb ist jetzt die eigene OCR die Hauptquelle.
    - **Erkennung (PdfiumDocument):** Eine Seite gilt als Scan mit OCR-Ebene (`PageText.IsScanWithTextLayer`), wenn
      mindestens 90 % der Textobjekte (auch in Form-XObjects) den Render-Modus „unsichtbar“ haben und ein Bild
      mindestens die halbe Seite bedeckt. Nur diese Seiten bekommen OCR. Normale PDFs und Scans ohne Textebene
      bleiben unverändert, die OCR-Kosten fallen also nur dort an, wo eine Lücke überhaupt möglich ist.
    - **OCR (App, `OcrTextProvider`):** Die Seite wird aufrecht gedreht (`OcrTextMerger.UprightRotation`, aus der
      Orientierung des Hauptstroms) mit 300 dpi in Streifen zu 512 px gerendert. Zwischen den Streifen wird die
      PDFium-Sperre frei, die Kacheln der Ansicht laufen also weiter. Danach erkennt `Windows.Media.Ocr` die Seite
      (Sprache des Benutzerprofils, sonst Deutsch). 200 dpi war schneller, erkannte aber deutlich schlechter
      („Begriindung“, „kfine“). 400 dpi und Schwarz-Weiß-Schwellen (120–200) wurden ebenfalls gemessen: Sie
      beheben einzelne Wörter und verschlechtern andere („11993“, „•“), Graustufen mit 300 dpi waren insgesamt am
      besten. Gemessen 0,7–1,9 s pro Seite im Text-Worker (Rendern 0,2–0,4 s, OCR 0,5–0,7 s). Der Text einer
      Scan-Seite kommt damit später, ist dann aber gecacht. Jeder Fehler (keine OCR-Sprache, Ausnahme) behält die
      Textebene der Datei.
    - **Zweiter Durchgang für Zeilen mit Löchern (`OcrGapFinder`):** Auf ganzen Seiten überspringt die Windows-OCR
      unter dem Wasserzeichen manchmal Wörter mitten in einer Zeile, die sie auf einem Ausschnitt nur dieser Zeile
      liest (Seite 5 des Nutzer-PDFs: „„reiner Versuch" ist“ ohne „Versuch"“; im Zeilenausschnitt gefunden, ebenso „Rn“
      in „LKH, § 246 Rn 5“). Gesucht werden OCR-Zeilen mit einer Lücke über 1,5 Zeilenhöhen zwischen zwei Wörtern
      (`OcrGapFactor`) oder mit einem so viel späteren Anfang als die Zeilen direkt darüber und darunter. Die Zeile
      wird aus dem schon gerenderten Seitenbild ausgeschnitten (weißer Rand, höchstens 60 Zeilen pro Seite) und neu
      erkannt. Übernommen werden nur Wörter auf dieser Zeile, die die Seiten-OCR noch nicht hat (Abdeckung unter 30 %).
      Kosten: rund 0,3 s pro Seite mit Löchern (gemessen 1,0–1,5 s pro Seite insgesamt).
    - **Zusammenführen (Core, `OcrTextMerger`):** Alle OCR-Wörter werden Text. Sie bekommen eine Box pro Zeichen
      (Wortbox aufgeteilt, Satzzeichen halb so breit), die Höhe ihrer OCR-Zeile, den Winkel des Hauptstroms und danach
      ein generiertes Leerzeichen. OCR-Zeilen aus einem einzelnen Nicht-Ziffer-Zeichen sind Rauschen und entfallen.
      Von der Ebene der Datei bleibt nur, was die OCR nicht gelesen hat:
      - Ein Wort der Ebene entfällt, wenn OCR-Wörter auf seiner Zeile mindestens 30 % seiner Breite abdecken
        (`TextLayoutOptions.OcrCoverageRatio`). Die OCR hat es dann auch gelesen, meist richtiger. So entsteht nichts
        doppelt, auch bei anderer Wortgrenze (OCR „2015,“ über dem „5,“ der Ebene).
      - Nicht abgedeckte Wörter bleiben, wenn ein OCR-Wort auf ihrer Zeile höchstens 2 Zeilenhöhen entfernt ist
        (`OcrNeighborGapFactor`). Das ist ein Wort, das die OCR übersprungen hat, z. B. „Rn“ in „StR 373/14 Rn 4“.
      - Sie bleiben auch, wenn sie mindestens 3 Buchstaben oder Ziffern haben, zusammen mit ihren Nachbarn. Das ist
        Text, den die OCR gar nicht lesen konnte, z. B. eine verwaschene graue Kopfzeile, die die Windows-OCR in
        keiner Auflösung erkennt. Deren schlechte Lesung ist besser als eine Lücke.
      - Einzelne Rauschzeichen weit weg von anderem Text („€“, „E“, „{}“ aus der gedrehten Randnotiz) entfallen.
      - Gedrehter Text der Ebene bleibt immer, weil die OCR nur aufrechten Text liest.
      Zeilenbildung und Leseindex (Entscheidung 24) ordnen das Ergebnis wie jeden anderen Text ein, ohne Sonderfälle in
      Auswahl, Kopieren oder Suche.
    - **Ergebnis auf der Beispielseite:** Die Fehler der Datei sind behoben, ebenso die Lücken. Verbleibende Fehler der
      Windows-OCR: Die fett gedruckte Überschrift über dem Logo („3. Schwer transporticrbarc Ccgcnstönde“; keine
      Auflösung liest sie richtig), „BT 11“ statt „BT II“, „Jus“ statt „JuS“ und das „©“ der Fußzeile als „O“.
    - **„§“ statt „$“ oder „g“:** Beide OCRs lesen das Paragrafenzeichen als „$“ oder „g“. Auf OCR-Seiten wird ein
      Wort nur aus „$“ oder „g“ (ein- oder zweimal), auf das in derselben Zeile direkt ein Wort mit Ziffer am Anfang
      folgt („$ 263“, „g 263a“, „gg 102, 103“), zu „§“/„§§“, ebenso „$263“. „263 $“, „250 g Mehl“, „g2“ und „$x“
      bleiben. Ein Dollarbetrag „$ 263“ würde ebenfalls umgewandelt; in deutschen Scans ist das ein bewusster
      Kompromiss. Seit Entscheidung 159 erkennt die App auch „S“, „SS“, Ziffern und ausgelassene Zeichen.
    - **Warum Windows-OCR:** Sie ist Teil von Windows, braucht keine Downloads und erkennt die Beispielseite
      vollständig, in besserer Qualität als die OCR-Ebene der Datei. Aufgerufen wird sie über die
      Windows-SDK-Projektion (`net8.0-windows10.0.19041.0`, seit Entscheidung 104 `net10.0-…`, Paket
      `Microsoft.Windows.SDK.NET.Ref`). Dieses Paket steht unter der Microsoft-Windows-SDK-Lizenz, nicht unter MIT/BSD/Apache. Diese Ausnahme hat der Nutzer ausdrücklich
      freigegeben (THIRD-PARTY-LICENSES.md). Geprüfte Alternativen: Tesseract (Apache-2.0, aber rund 30 MB native
      Dateien und Sprachmodelle) und eigene COM/WinRT-Interop ohne Paket (lizenzrein, aber viel fehleranfälliger Code).
    - Tests: `OcrTextMergerTests` (synthetisch: Lücke in der Zeile, ersetzte Lesefehler, übersprungenes Wort,
      Randrauschen, keine Doppelung bei anderer Wortgrenze, einzelnes Rauschzeichen, unlesbare Kopfzeile, „§“,
      gedrehte Seite), `OcrGapFinderTests` (Loch in der Zeile, später Zeilenanfang, normale Abstände, nur Wörter im
      Loch übernehmen) und `WatermarkScanTests` (erzeugter Scan mit Windows-OCR; übersprungen, wenn keine
      OCR-Sprache installiert ist).
34. **Kopieren in Absätzen.** Anlass: Kopierter Text hatte nach jeder Bildschirmzeile einen Zeilenumbruch, gewünscht
    ist er nur am Ende eines Absatzes. `ParagraphDetector` (Core) entscheidet einmal pro Seite für je zwei
    aufeinanderfolgende Zeilen A und B, ob B den Absatz von A fortsetzt. Das gilt nur, wenn alles zutrifft:
    - gleicher Strom, verschiedene Zeilen, und B ist nicht an einer großen Lücke geteilt (Tabellenzeilen; eine Zeile,
      die mit einer Randbeschriftung wie „Beispiel:“ beginnt, beginnt eine neue Zeile). A darf der Textteil nach einer
      Randbeschriftung sein: „Problem:“ + „… in den Gewahrsams-“ und darunter „wechsel (zu unterscheiden …)“ ergibt
      „Problem:⇥… in den Gewahrsamswechsel (zu unterscheiden …)“;
    - kein zusätzlicher Abstand: Mittenabstand höchstens 1,4 × typischer Zeilenabstand des Stroms (Median,
      `ParagraphPitchFactor`);
    - B ist nicht mehr als 1 Zeilenhöhe eingerückt (`ParagraphIndentFactor`) und beginnt nicht mehr als 4 Zeilenhöhen
      links von A (sonst ist A z. B. ein Logo-Text rechts oben);
    - A ist voll: Das erste Wort von B hätte nicht mehr in A gepasst, gemessen am rechten Rand der Nachbarzeilen
      (längste der je 3 Zeilen davor und danach). Endet A früher (letzte Absatzzeile, Überschrift, Listeneintrag),
      war der Umbruch gewollt. Das funktioniert für Blocksatz wie für Flattersatz, ohne Spaltenerkennung.
    Verbundene Zeilen bekommen ein Leerzeichen, führende Leerzeichen von B entfallen. Ein Bindestrich am Ende von A
    (nach einem Buchstaben) wird vor einem kleingeschriebenen Wort entfernt („Geschäfts-“ + „inhaber“), bleibt vor
    Großbuchstaben oder Ziffern ohne Leerzeichen („SB-“ + „Märkten“) und bleibt mit Leerzeichen vor „und“, „oder“,
    „bzw“, „sowie“, „bis“ („Sach- und Rechtslage“). Die PDFium-Silbentrennung (U+0002/U+00AD, als „-“ ausgegeben)
    folgt denselben Regeln. Seitengrenzen bleiben Zeilenumbrüche. Auf der Beispielseite ergibt das 21 Absätze statt
    46 Zeilen; Überschriften, „Unterscheidung notwendig:“ und kurze Absatzenden brechen korrekt. Tests:
    `PageTextTests` (Absätze, Abstand, Einrückung, Randbeschriftung, Bindestriche) und `WatermarkScanTests`.
35. **Randbeschriftungen als eigener Textstrom.** Anlass: In den Skripten stehen links vom Text Kästen mit
    „Problem 1:“, „Lösung:“, „Beispiel:“. In Leserichtung lagen sie mitten im Absatz daneben. Eine Auswahl über den
    Absatz kopierte „Lösung:⇥“ mit, und der Absatz brach dort um. `TextLayoutBuilder.SplitMarginLabels` trennt sie
    im Hauptstrom ab:
    - **Textspalte:** Ihr linker Rand ist das dichteste Fenster von einer Zeilenhöhe über den Zeilenanfängen,
      gewichtet mit der Zeichenzahl, mit mindestens 5 Zeilen.
    - **Beschriftung:** eine Zeile (bzw. ein Zeilenteil), die mindestens eine Zeilenhöhe links von diesem Rand endet,
      höchstens 30 sichtbare Zeichen hat (`MarginLabelMaxChars`, 0 schaltet ab) und höchstens 30 % einer typischen
      Textzeile breit ist (`MarginLabelMaxWidth`).
    - **Schutz für andere Layouts:** Nichts wird abgetrennt, wenn die Kandidaten mehr als 10 % der Zeichen ausmachen
      (zweispaltiger Satz) oder neben mehr als jeder vierten Zeile der Textspalte stehen (erste Spalte einer Tabelle).
      Einspaltige PDFs ohne Kästen ändern sich nicht. Tests: `MarginLabelTests` (Beschriftungen, Ziehen über den
      Absatz, Beschriftung einzeln wählbar, zwei Spalten, Tabelle, abschaltbar) und `WatermarkScanTests`.
    Die Beschriftungen bilden einen eigenen Strom direkt nach dem Hauptstrom (wie gedrehter Randtext,
    Entscheidung 24). Ziehen im Fließtext erfasst sie nicht, Absätze werden durchgehend erkannt. Klick oder Ziehen
    auf einer Beschriftung wählt nur sie. Strg+A kopiert sie, wie jeden Nebenstrom, nicht. Auf Seite 2 des
    Nutzer-PDFs werden „Grundlagen:“, „Problem 1:“, „Lösung:“, „Problem 2:“, „Beispiel:“ abgetrennt, und „Bei
    unauffälligen … wegrennt (BGH, 2 StR 154/16, …)“ wird ein Absatz. Grenzfall dort: Die Ziffer „3“ einer
    Überschrift steht ebenfalls links vom Textblock und wird wie eine Beschriftung behandelt.

36. **Scrollgeschwindigkeit mit dem Mausrad (Phase E1).** Anlass: Hauptansicht und Seitenleiste scrollten zu
    schnell. **Diagnose** mit dem UI-Test (`UiTest.Scrolling`: echte Ereignispaare `PreviewMouseWheel` +
    `MouseWheel`, Messung des Offsets und der Scroll-Schritte pro Ereignis) auf der Entwicklungsmaschine mit
    `SystemParameters.WheelScrollLines = 9`:
    - Hauptansicht **288 DIP pro Raste**, Leiste **240 DIP** (mehr als eine ganze mittlere Miniatur). Ursache: Beide
      `MouseWheelDown`-Implementierungen rechneten `48 bzw. 40 × Zeilen / 3 × 2`, also das Doppelte des
      Windows-Standards (16 DIP pro Zeile) und in der Leiste unabhängig von der Miniaturgröße.
    - **Touchpads:** 10 Ereignisse mit Delta 12 (eine Raste Bewegung) scrollten **2880 DIP**. Ursache: Der
      `ScrollViewer` ruft pro Wheel-Ereignis genau einmal `MouseWheelDown/Up` auf und ignoriert die Größe des Deltas.
      Präzisions-Touchpads senden viele kleine Deltas, jedes wurde zu einer vollen Raste.
    - **Keine Doppelverarbeitung:** Pro Ereignis genau ein Scroll-Schritt. Preview-Handler gibt es nur für Strg+Rad
      (Zoom), es gibt keine Handler im Fenster. **Keine Rückkopplung:** Eine Raste über der Leiste bewegt die
      Hauptansicht um 0 DIP (Entscheidung 25: Die Leiste folgt nur der aktuellen Seite).

    **Lösung:** Beide Ansichten verarbeiten das (Bubble-)Ereignis `MouseWheel` selbst und markieren es als behandelt,
    der `ScrollViewer` sieht es nicht mehr. Die Schrittweite berechnet `ScrollSpeedCalculator` (Core, getestet):
    Hauptansicht `WheelScrollLines × 16 DIP` pro Raste, Leiste ein Drittel der Miniaturzelle (die Zeilenzahl des
    Systems gilt dort bewusst nicht, mit 9 Zeilen würden ganze Seiten übersprungen), jeweils mal Faktor
    (25–300 %, getrennt für beide Ansichten), Umschalt+Rad mal 3 (Hauptansicht seit Entscheidung 66: waagerecht). Deltas werden proportional umgerechnet (Delta/120
    einer Raste, ohne Mindestschritt), zehn Touchpad-Deltas ergeben also genau eine Raste. „Eine Seite pro Raste“
    (`uint.MaxValue`, über WPF als -1) scrollt 90 % der Viewport-Höhe wie Bild↓, 0 Zeilen schalten das Rad ab.
    Nachher gemessen: Hauptansicht 144 DIP, Touchpad 144 DIP, Leiste 77 DIP (mittlere Miniatur). Strg+Rad zoomt
    unverändert (eigener Preview-Handler, markiert das Ereignis vorher als behandelt).

    **Easing** (abschaltbar, Standard an): Ganze Rasten laufen in 120 ms mit Ease-out (`ScrollAnimation`, Core).
    Weitere Rasten verlängern das Ziel, statt eine zweite Animation zu starten; die Position überholt das Ziel nie
    und landet exakt darauf. Jeder Frame setzt den echten Offset (`CompositionTarget.Rendering`), daher zeigen
    Scrollbalken, Seitenfeld und Leistenmarkierung immer die wahre Position, und die gedrosselten Kachel- und
    Miniaturanforderungen (30/40 ms) laufen während der Animation normal weiter. Jede andere Offset-Änderung
    (Scrollbalken, Tasten, Sprung, Zoom, Änderung der Seitenliste) bricht die Animation ab. Touchpad-Deltas kommen
    schon fein an und werden sofort angewendet (laufende Animation: auf deren Ziel addiert).
    Einstellungen: Zahnrad-Schaltfläche in der Toolbar (Glyphe aus der Systemschrift Segoe Fluent Icons bzw. Segoe MDL2
    Assets), Schieberegler mit Live-Wirkung, gespeichert in `settings.json`.

37. **Seiten drehen (Phase E2).** Vorhanden waren schon `PageRef.Rotation` (zusätzliche Drehung relativ zum
    eingebauten /Rotate), `PageListModel.Rotate` mit Undo/Redo und Dirty-Flag, Strg+L/Strg+R, das Kontextmenü und
    das Schreiben von „eigenes /Rotate + Zusatzdrehung“ modulo 360 in `PdfiumAssembler` (`FPDFPage_SetRotation`, keine
    Rasterung). Ergänzt:
    - **Bedienung:** Split-Button „Drehen“ in der Toolbar (Klick: markierte Seiten der Leiste, sonst die angezeigte
      Seite, 90° im Uhrzeigersinn; Pfeil: Links drehen, Rechts drehen, Alle Seiten rechts, Alle Seiten links, 180°).
      Strg+Umschalt+R dreht links (Strg+L bleibt). Das Kontextmenü der Leiste hat dieselben Einträge. Symbole aus der
      Systemschrift (Segoe Fluent Icons/Segoe MDL2 Assets, „Rotate“ E7AD, für links gespiegelt), kein Icon-Paket.
    - **Modell:** `RotateAll` (ein Undo-Schritt, die Auswahl der Leiste bleibt), eigene Beschreibung für 180°.
      Viermal rechts ergibt wieder dieselben `PageRef`s; das Dirty-Flag bleibt dabei gesetzt, weil es Zustände
      vergleicht und nicht Inhalte (wie bisher, Entscheidung 27).
    - **Zentrale Transformation `PageTransform` (Core):** Seitenkoordinaten (Punkte, Ursprung oben links, eigenes
      /Rotate und CropBox angewendet, Zusatzdrehung **nicht** angewendet) ↔ Ansicht. Nur sie kennt die Zusatzdrehung.
      `DocumentLayout` bekommt die Drehung pro Seite; `ToPagePoint`/`ToLayoutPoint`/`ToLayoutRect` gehen durch sie,
      Kacheln (die gedreht gerendert werden) nutzen `DisplayToLayoutRect`. Auswahl, Suchtreffer, Hit-Test und die
      F4-Diagnose (eine Matrix pro Seite) zeichnen über diese Transformation. Ein Integrationstest prüft für 0/90/180/270
      und Seiten mit eigenem /Rotate und CropBox-Versatz, dass sie genau dort landet, wo PDFium den Text der gedrehten
      Seite meldet und zeichnet.
    - **Text-Cache bleibt gültig:** `PageTextCache` keyt nur noch nach Quellseite (Drehung 0) und lädt immer in
      Seitenkoordinaten. Drehen lädt keinen Text neu (UI-Test: 0 Ladevorgänge), OCR-Seiten müssen also nicht erneut
      erkannt werden. Das ersetzt für Texte den Drehungs-Teil des Schlüssels aus Entscheidung 27; Kacheln und Miniaturen
      bleiben nach Drehung gekeyt. Nach dem Speichern werden Texte gedrehter Seiten nicht übertragen (die gespeicherte
      Seite hat ein neues /Rotate, also andere Seitenkoordinaten) und einmal neu geladen.
    - **Fallback beim Drehen:** Fehlen Kacheln der neuen Drehung, zeichnet die Hauptansicht als unterste Lage die
      gecachten Kacheln derselben Seite in anderer Drehung, gedreht und auf das Loch beschnitten (Rechtecke über
      `PageTransform.RotateDisplayRect`). Gesucht wird nur auf Seiten, die in dieser Sitzung gedreht wurden, ungedrehte
      Seiten kostet das nichts. Die Leiste macht dasselbe mit Miniaturen. Der erste Frame nach dem Drehen zeigt die Seite
      daher sofort gedreht (UI-Test: 0 Kacheln vor dem ersten Frame gerendert, danach 26 scharfe).
    - **Scrollposition:** Die angezeigte Seite bleibt die aktuelle Seite, der Punkt auf einem Drittel der Viewport-Höhe
      behält seine relative Lage in der Seite (UI-Test: 26,9 % → 26,9 %). Eine Textauswahl wird beim Drehen aufgehoben
      (wie bei jeder Änderung der Seitenliste); dieselbe Ziehbewegung ergibt vor und nach dem Drehen denselben Text.

38. **Annotationsmodell, Darstellung und Speichern (Phase E3).**
    - **Modell (Core):** `HighlightAnnotation` (Farbe, ein Quad pro Zeile) und `InkAnnotation` (Farbe, Strichstärke in
      pt, Strokes als Punktlisten, Deckkraft), alle Koordinaten in Seitenkoordinaten (zoomunabhängig, Zusatzdrehung
      nicht angewendet) und nur über `PageTransform` in die Ansicht. `AnnotationStore` ist ein unveränderlicher
      Schnappschuss pro Quellseite (`SourceId`, `SourcePageIndex`, Drehung ignoriert, wie der Text-Cache), Umsortieren
      und Drehen verlieren also nichts. Er liegt im `PageListModel`: Hinzufügen, Entfernen und Umfärben laufen über
      **denselben Undo-Stack** wie die Seitenoperationen (ein Verlaufseintrag speichert Seitenliste und Store), setzen
      dasselbe Dirty-Flag und lösen `AnnotationsChanged` aus (kein Neuaufbau des Layouts, die Textauswahl bleibt). Ids
      sind prozessweit eindeutig. `PageAnnotations.Revision` kennzeichnet den Inhalt einer Seite (Undo stellt die alte
      Instanz mit alter Revision wieder her), `HighlightRevision` ändert sich nur, wenn sich Textmarker ändern.
      Hit-Test: oberste Annotation, Textmarker über ihre Quads, Striche über den Abstand zur Linie (halbe Strichstärke
      plus 4 DIP Toleranz).
    - **Darstellung: Variante B gewählt** (eigene Nachbearbeitung), mit einer Änderung für Striche. Textmarker werden im
      Render-Worker direkt nach PDFium auf die BGRA-Kachel multipliziert (`HighlightCompositor`: Ergebnis = Pixel ×
      Farbe / 255, Randpixel nach Flächenanteil). Weißes Papier nimmt die Markerfarbe an, schwarzer Text bleibt exakt
      schwarz und so scharf wie ohne Markierung, weil jede Kachel in ihrer Auflösung gerendert wird (Pixeltest in
      `AnnotationTests`). `HighlightRevision` ist Teil von `TileKey` und `ThumbnailKey`: Ändert sich ein Textmarker,
      werden nur die Kacheln dieser Seite neu angefordert; bis sie da sind, bleiben die scharfen Kacheln des vorigen
      Stands sichtbar (kein Flackern). **Striche** werden nicht in Kacheln gerastert, sondern als WPF-Vektorgeometrie
      in Seitenkoordinaten mit der Seitenmatrix gezeichnet (eine eingefrorene Zeichnung pro Seitenstand). Sie sind bei
      jedem Zoom und jeder Drehung scharf, und Zeichnen oder Radieren invalidiert keine einzige Kachel.
      Gegen **Variante A** (PDFium rendert die Annotationen in der Quellkopie) sprach:
      1. Jede Änderung müsste das PDFium-Dokument unter der globalen Sperre verändern und Undo müsste sie dort
         rückgängig machen.
      2. Jeder Strich und jede Markierung müsste die ganze Seite neu rendern lassen, bevor er sichtbar ist (Latenz
         beim Zeichnen).
      3. Dieselbe Quellseite zweimal in der Liste oder ein Export mitten im Bearbeiten bräuchten Kopien.

      Multiply gibt es in WPF nicht als Mischmodus, deshalb die Pixelnachbearbeitung statt einer Fläche über dem Text.
    - **Vorhandene Annotationen der Datei:** Beim ersten Laden einer Seite (`PdfiumDocument.GetPage`, also beim Rendern,
      beim Textladen oder vor dem ersten Bearbeiten) liest PDFium ihre Highlight- und Ink-Annotationen (Farbe, QuadPoints
      bzw. InkList, Strichstärke aus /Border, Deckkraft aus /CA) und entfernt sie aus der Speicherkopie. Sie werden
      dadurch nicht doppelt gerendert und nicht doppelt gespeichert. Ihr Appearance-Stream wird dabei gelöscht, weil
      PDFium sonst die Farbe nicht herausgibt. Das geschieht seitenweise, weil `FPDF_LoadPage` den Seiteninhalt parst
      und ein Durchgang über 500 Seiten beim Öffnen zu teuer wäre. Diese Basisebene ist kein Undo-Schritt. Bearbeitete
      Seiten liegen im Store, nie geladene Seiten behalten ihre Annotationen unverändert in der Quelle. Eine Kachel, die
      für einen veralteten Stand angefordert wurde (die Datei-Annotationen wurden gerade erst gelesen), wird verworfen
      und neu angefordert.
    - **Speichern:** `IPdfAssembler` hat eine Überladung mit Annotationen. Geprüft mit echten Dateien: Der
      Seitenimport (`FPDF_ImportPagesByIndex`) übernimmt vorhandene Annotationen (eine Notiz-Annotation bleibt
      erhalten, Test). Für Seiten, deren Annotationen der Viewer verwaltet, ersetzt ein abschließender Durchgang im
      selben Speichervorgang ihre Highlight- und Ink-Annotationen durch die des Stores:
      - Highlight mit `/QuadPoints` in der üblichen Reihenfolge (oben links, oben rechts, unten links, unten rechts),
        `/C` und Druck-Flag. PDFium bildet das Rechteck aus Punkt 2 und 3, das passt zu dieser Reihenfolge.
      - Ink mit `/InkList`: die geglättete Kurve dicht abgetastet, weil Viewer die Liste als gerade Segmente zeichnen.
        Dazu `/C`, `/CA` und `/Border`-Breite.
      - Die Seitenmatrix wird mit zurückgedrehter Zusatzdrehung bestimmt, die Annotation liegt also auch auf gedrehten
        Seiten auf demselben Text (Test).
      - Danach erzeugt PDFium die Appearance-Streams (Highlight mit `/BM /Multiply`, Ink mit runden Enden), indem die
        Seite einmal in 1 × 1 px gerendert wird. Viewer ohne eigene Erzeugung zeigen die Annotationen damit ebenfalls.

      Zwei PDFiumCore-Wrapper erwarten einen einzelnen Punkt statt eines Arrays (`FPDFAnnot_GetInkListPath`,
      `FPDFAnnot_AddInkStroke`), einer akzeptiert kein `null` (`FPDFAnnot_SetAP`). Diese drei Funktionen werden direkt
      aus derselben `pdfium.dll` aufgerufen (`NativeMethods`), unter derselben Sperre, ohne neue Abhängigkeit.

39. **Textmarker (Phase E4).** Aus einer Textauswahl wird pro Seite eine `HighlightAnnotation`. Die
    Zeilenrechtecke der Auswahl (`SelectionModel.GetPageRects`, also nur Hauptstrom, ohne Wasserzeichen- und
    Duplikatzeichen) werden pro Zeile zu einem Quad zusammengeführt (`InkGeometry.MergeLines`, Zeilen laufen
    waagerecht oder bei senkrechtem Text senkrecht). Eine seitenübergreifende Auswahl ist ein Undo-Schritt, danach
    wird die Auswahl aufgehoben. Fehlende Seitentexte (Strg+A) werden vorher im Hintergrund geladen. Die Quads liegen
    in Seitenkoordinaten und damit bei jedem Zoom und jeder Drehung auf dem Text (UI-Test: 0,00 pt Abweichung von den
    Zeilenbändern).
    - **Kontextmenü** wird beim Öffnen passend zur Stelle gebaut, ein Rechtsklick ändert die Auswahl nie. Auf einer
      Auswahl: Farbfelder, dann „Kopieren“. Auf einer Markierung: „Markierung entfernen“ und „Farbe ändern“ mit
      Farbfeldern. Sonst das bisherige Menü. Die Farben stehen als Konstanten in `AnnotationPalette`.
    - **Auswählen:** Ein Klick (ohne Ziehen) auf eine Markierung wählt sie aus (gestrichelter Rahmen), Entf löscht die
      ganze Annotation. Ziehen auf markiertem Text wählt weiterhin Text aus.
    - **Toolbar-Split-Button „Textmarker“:** Klick mit Auswahl markiert in der zuletzt gewählten Farbe, ohne Auswahl
      schaltet er den Textmarker-Modus um. In diesem Modus wird jede Textauswahl beim Loslassen markiert, Esc oder ein
      erneuter Klick beendet ihn. Der Pfeil öffnet die Farben, ein Farbbalken unter dem Symbol zeigt die aktive. Die
      Farbe steht in `settings.json`; der Modus selbst startet bewusst immer als Auswahl-Modus.
    - **Tasten:** Strg+H markiert die Auswahl, war vorher nicht belegt. Strg+Z/Strg+Y gelten für Seiten- und
      Annotationsschritte gemeinsam.
    - Während des Speicherns sind Annotationen wie die Seitenliste gesperrt, damit der gespeicherte Stand eindeutig
      ist.

40. **Freihandzeichnen, Radierer, Werkzeugmodi (Phase E5).**
    - **Modi:** Auswahl, Textmarker, Stift und Radierer schließen sich aus (`ToolModeState`, Core, getestet). Erneutes
      Wählen des aktiven Modus oder Esc führt zurück zur Auswahl. Die Toolbar zeigt den aktiven Modus über ihre
      Umschaltknöpfe. Cursor: Stift `Cursors.Pen`, Radierer ein zur Laufzeit gezeichneter Radiergummi (eine .cur mit
      PNG-Bild, kein Icon-Paket), über einer Annotation im Auswahl-Modus die Hand. Im Stift- und Radierer-Modus sind
      Textauswahl und Touch-Manipulation aus, damit Stift und Touch als Mauseingabe ankommen. Das Mausrad scrollt
      weiter.
    - **Strichaufnahme (`StrokeRecorder`, Core):**
      - Die Punkte werden sofort über `PageTransform` in Seitenkoordinaten umgerechnet. Der Strich gehört zur Seite, auf
        der er begann.
      - Beim Loslassen wird er am Seitenrand abgeschnitten (Liang-Barsky; Teile außerhalb entfallen, jeder innere
        Abschnitt wird ein eigener Stroke derselben Annotation).
      - Danach Punktreduktion mit Ramer-Douglas-Peucker, Toleranz 0,4 Bildschirmpixel bei aktuellem Zoom (UI-Test: 120
        Punkte → 29).
      - Ein Klick ohne Bewegung ergibt einen Punkt, ein Doppelklick keinen zweiten.

      Dargestellt wird mit quadratischen Bézierkurven von Mittelpunkt zu Mittelpunkt, runden Enden und Ecken. In die
      PDF wird dieselbe Kurve dicht abgetastet geschrieben.
    - **Live-Vorschau:** ein eigenes `DrawingVisual` über der Ansicht. Pro Mausbewegung wird nur es neu gezeichnet, nicht
      die Kacheln (UI-Test: höchstens 2 ms pro Bewegung bei 600 Punkten). Es wird aus den Seitenpunkten berechnet und
      bleibt daher auch beim Scrollen während des Zeichnens an seiner Stelle.
    - **Radierer:** Klick oder Ziehen entfernt die ganze Ink-Annotation unter dem Zeiger, Textmarker bleiben. Jede
      entfernte Annotation ist ein eigener Undo-Schritt. Striche lassen sich wie Markierungen per Klick auswählen und mit
      Entf löschen.
    - **Stift-Popup:** neun Farben (Schwarz und acht Farben), vier Stärken (1, 2, 4, 8 pt), Schieberegler 0,5–20 pt
      und Deckkraft 10–100 % (Marker-Stift). Jede Änderung wirkt sofort, schaltet in den Stift-Modus und wird in
      `settings.json` gespeichert.
    - Viele Annotationen kosten beim Scrollen kaum UI-Zeit. Striche einer Seite sind eine eingefrorene Zeichnung, die mit
      einer Matrix gezeichnet wird (UI-Test: 30 Seiten mit je 40 Strichen, höchstens 1,5 ms pro Frame).

41. **Fehlerbehebung: Striche wuchsen bei jedem Speichern, Annotationen verschwanden nach dem Speichern.**
    - **Einfrieren und 2 GB Speicher:** Beim Schreiben wird die geglättete Kurve eines Strichs dicht abgetastet
      (6 Punkte pro Stützpunkt). Beim Neuladen wurden diese Abtastpunkte als Stützpunkte genommen und beim nächsten
      Speichern erneut abgetastet. Jeder Strich wuchs dadurch pro Speichern um etwa das Sechsfache. In der
      Nutzerdatei hatte ein Strich nach einigen Speichervorgängen 121.567 Punkte und einen Appearance-Stream von 2,1 MB.
      Zeichnen, der Treffertest bei jeder Mausbewegung und die Appearance-Erzeugung von PDFium beim nächsten Speichern
      blockierten dann die Anwendung. Lösung:
      - `InkAnnotation.IsSmooth` unterscheidet selbst gezeichnete Striche (Stützpunkte, als Kurve gezeichnet und
        geschrieben) von Strichen aus der Datei (Polylinie, so gezeichnet und unverändert zurückgeschrieben).
      - Striche aus Dateien werden beim Einlesen mit Ramer-Douglas-Peucker ausgedünnt, mit 0,05 pt Toleranz und
        höchstens 4.000 Punkten (`InkGeometry.ReduceImported`). Das repariert auch bereits aufgeblähte Dateien: Der
        Strich der Nutzerdatei hat danach 215 Punkte.
      - Die Umrandung einer Annotation wird einmal berechnet; der Treffertest prüft sie, bevor er Abstände rechnet.

      Tests: fünfmal Speichern und Neuladen ändert Punktzahl und Appearance-Größe nicht, ein Strich mit 120.000 Punkten
      wird ohne sichtbare Abweichung reduziert.
    - **Annotationen nach dem Speichern weg:** Nach dem Speichern wird die gespeicherte Datei zur Quelle. Ihre Annotationen
      wurden erst beim ersten Laden einer Seite übernommen. Eine Seite, deren Kacheln alle übertragen wurden (z. B. nur
      Striche, keine Textmarker), wurde nie geladen, ihre Striche fehlten. Jetzt übernehmen die Seiten mit Annotationen
      diese gleich nach dem Speichern im Hintergrund. Kacheln und Miniaturen werden mit der neuen Textmarker-Revision
      übertragen. Der UI-Test (`UiTest.RotatedInk`: Seite drehen, zeichnen, markieren, speichern, dreimal erneut
      speichern, neu öffnen) zeigt sie direkt nach dem Speichern, ohne neu gerenderte Kachel.

42. **Formular-Technik (Phase G1.1): Variante B, PDFium nur als Werte- und Appearance-Backend.** Am echten Wrapper
    geprüft (Wegwerf-Programm, festgehalten in `PdfiumFormCapabilityTests`, Testformular `FormPdf`, echte Datei
    ein echtes Formular mit 18 Widgets, heute ersetzt durch das erzeugte `samples/form-registration.pdf`,
    Entscheidung 126):
    - PDFiumCore 157.0.8100 bietet die komplette Form-Fill-API (`FPDFDOC_InitFormFillEnvironment`, `FORM_*`,
      `FPDF_FFLDraw`, `FPDFAnnot_GetFormField*`, `FPDF_GetFormType`), aber keine Funktion „Feldwert setzen“.
    - `FPDF_RenderPageBitmap` mit `FPDF_ANNOT` zeichnet **keine** Widgets (0 dunkle Pixel in allen 18 Feldern), erst
      `FPDF_FFLDraw` mit Form-Handle. Bisher zeigte der Viewer Formularfelder also gar nicht an. `FPDF_FFLDraw` hat
      dieselben Parameter wie das Rendern (Versatz, Größe, Drehung) und passt damit direkt in die Kachel-Pipeline.
    - Werte lassen sich ohne Bildschirm-Ereignisse setzen: Fokus auf das Widget, `FORM_SelectAllText`,
      `FORM_ReplaceSelection`, `FORM_ForceToKillFocus` (Text, editierbare Combobox), Leerzeichen (`FORM_OnChar`) für
      Checkbox/Optionsfeld, `FORM_SetIndexSelected` für Combobox und Listbox (auch Mehrfachauswahl). PDFium setzt /V und
      erzeugt sofort echte Appearance-Streams mit der Schrift aus /DR (auch eingebettete Schriften wie „OpenSans“ im
      damals geprüften echten Formular). Umlaute, ß und € erscheinen richtig und überstehen Speichern und Neuladen. MaxLen und Kamm
      werden von PDFium eingehalten. ReadOnly wird von `FORM_ReplaceSelection` **nicht** geprüft, das macht das Modell.
    - Optionsfelder kann PDFium nur ein-, nie ausschalten (weder Leertaste noch Klick, auch ohne NoToggleToOff).
      Abwählen und Zurücksetzen geschehen deshalb über `/AS /Off` an den Widgets (`FPDFAnnot_SetStringValue`); danach
      melden und zeichnen PDFium Edge und Acrobat „aus“, eine spätere Auswahl stellt saubere Namen her (Test).

    **Entscheidung:** Kein Weiterreichen von Maus- und Tastaturereignissen an PDFium (Variante A), sondern eigene
    Verwaltung (Variante B): Core hält Feldmodell, Werte (mit Undo) und Navigation, die Eingabe läuft über ein
    WPF-Editor-Control nur für das fokussierte Feld. Die Werte gehen über die Form-Fill-Umgebung als reines Backend an
    PDFium, das die Appearance-Streams erzeugt; gezeichnet wird mit `FPDF_FFLDraw` in den Kacheln. Gründe gegen A:
    - Jede Taste bräuchte die globale PDFium-Sperre auf dem UI-Thread, die ein Render-Worker zig Millisekunden halten
      kann (Regel „nichts über 16 ms“).
    - IME, Zwischenablage, Auswahl und Undo im Feld müssten über Callbacks nachgebaut werden, WPF bringt sie mit.
    - Der zentrale Undo-Stack und das Dirty-Flag brauchen die Werte ohnehin im Modell.
    - JavaScript (V8) ist im verwendeten Build gar nicht enthalten.

    Was A geliefert hätte, bleibt erhalten: Die Appearance-Streams erzeugt PDFium selbst, sie sind in Edge, Chrome und
    Acrobat sichtbar (nicht nur über /NeedAppearances; PDFium setzt das Flag zusätzlich).

43. **Speicherweg für Formulare (Phase G1.2).** Geprüft: `FPDF_ImportPagesByIndex` kopiert die Widgets samt
    Felddictionary (/Parent), aber nicht das /AcroForm des Katalogs (`FPDF_GetFormType` = keine Form). Im
    zusammengesetzten Dokument sind die Felder also tot. Eine öffentliche API, um /AcroForm im Ziel anzulegen, gibt es
    nicht. `FPDFPage_Flatten` brennt Widgets ein, **entfernt dabei aber alle Annotationen** der Seite (auch Links,
    Notizen, versteckte Markierungen; Test). Ein zweites PDFium-Dokument auf demselben Speicherpuffer ist eine
    unabhängige, unveränderte Arbeitskopie der Datei: Seiten löschen, Werte setzen, speichern, das Formular bleibt
    ausfüllbar (geprüft).

    **Modell:** Werte leben im Core als `FormFieldValueStore` (unveränderlich, pro Quelldokument, Feldname → Wert mit
    Revision), im `PageListModel` neben dem Annotations-Store: gemeinsamer Undo-Stack, Dirty-Flag. Ungeänderte Felder
    stehen nicht im Store, ihr Wert ist der der Datei. Die Anzeige gleicht vor jedem Rendern unter der PDFium-Sperre das
    Quelldokument an den Store-Stand der angeforderten Kachel an. Beim Speichern schreibt der abschließende Durchgang
    die Werte in die fertige Datei. **Regeln** (`FormSavePlanner`, Core, getestet), angewendet auf die zu schreibende
    Seitenliste (Speichern, Speichern unter, Export):
    - **Formular bleibt ausfüllbar**, wenn genau eine Quelle der Seitenliste Formularfelder hat, keine ihrer Seiten
      doppelt vorkommt, keine ihrer Seiten **mit Feldern** fehlt (gelöscht oder beim Export nicht ausgewählt) und die
      Einstellung „Formular beim Speichern flachklopfen“ aus ist. Dann wird eine Arbeitskopie dieser Quelle
      zusammengesetzt: fehlende Seiten ohne Felder löschen, Seiten anderer Quellen (ohne Felder) importieren, ordnen,
      drehen, Werte über die Form-Fill-Umgebung setzen, Annotationen schreiben, speichern. /AcroForm, Feldbaum,
      Feldnamen, Lesezeichen und Metadaten dieser Datei bleiben dabei erhalten.
    - **Flachklopfen** in allen anderen Fällen mit Feldern (zwei Quellen mit Feldern, doppelte Seiten, also doppelte
      Feldnamen, fehlende Seite mit Feldern) und bei eingeschalteter Einstellung: Die Widgets werden mit ihrem aktuellen
      Aussehen in den Seiteninhalt eingebrannt, die Felder verschwinden. Eigenes Verfahren statt `FPDFPage_Flatten`:
      Seite in ein Hilfsdokument importieren, dort alle Nicht-Widget-Annotationen entfernen und flachklopfen, im Ziel
      den Seiteninhalt durch dieses Ergebnis als Form-XObject ersetzen und nur die Widgets entfernen. Links, Notizen,
      Textmarker usw. bleiben so erhalten, die Textebene auch (16 ms pro Seite gemessen). Die App nennt beim Speichern
      kurz den Grund.
    - Seiten ohne Felder: wie bisher (Entscheidung 29).

    Standard der Einstellung: aus. Mit doppelten Feldnamen aus zwei Dokumenten wüsste kein Viewer, welcher Wert gilt;
    ein Feld, dessen Widget mit der gelöschten Seite verschwände, bliebe unsichtbar mit seinem Wert in der Datei.

44. **Textfeld-Technik (Phase G1.3): FreeText mit eigenem Appearance-Stream aus Glyphenpfaden.** Geprüft:
    `FPDFPage_CreateAnnot` legt FreeText an, `/Contents`, `/DA`, `/Q`, `/Rect` lassen sich setzen. PDFium erzeugt ein
    fehlendes FreeText-Aussehen selbst, aber nur als **eine** Zeile ohne Umbruch (Zeilenumbrüche in /Contents werden
    ignoriert) und mit Rahmen. Ein eigenes Aussehen über `FPDFAnnot_SetAP` bekommt keine /Resources (Test): Ein
    Textoperator `/Helv 18 Tf` verweist dann auf eine Schrift, die es in der Datei nicht gibt. PDFium zeichnet ihn mit
    einer Ersatzschrift, andere Viewer müssen das nicht. Ressourcen ergänzen ginge nur über eine selbst geschriebene
    inkrementelle Aktualisierung der fertigen Datei.

    **Entscheidung:** Das Aussehen besteht aus **Pfaden der Glyphen** der Base-14-Schrift Helvetica (PDFium liefert sie
    über `FPDFText_LoadStandardFont`/`FPDFFont_GetGlyphPath`, keine Einbettung, keine neue Abhängigkeit). Pfade brauchen
    keine Ressourcen und sehen in jedem Viewer gleich aus, ohne Schriftersatz. Die Annotation selbst ist eine normale
    FreeText-Annotation: /Contents (Text), /DA (`/Helv 18 Tf 1 0 0 rg`), /Q (Ausrichtung), /Rect, /Rotate, Druck-Flag,
    ohne Rahmen. Acrobat oder Edge erzeugen beim Bearbeiten daraus ihr eigenes Aussehen.
    - **Eine Layoutlogik:** `TextBoxLayout` (Core) bricht den Text nach den Helvetica-Breiten um (Wortumbruch,
      überlange Wörter zeichenweise, Absätze aus Zeilenumbrüchen). Der Editor, die Anzeige und der Appearance-Stream
      benutzen dieselben Zeilen und Positionen, die Anzeige dieselben Glyphenpfade wie die Datei. Was man sieht, wird
      gespeichert.
    - **Breiten:** die 218 Zeichen der WinAnsi-Kodierung für Helvetica und Helvetica-Bold, einmal aus PDFium gelesen
      und als Tabelle in Core abgelegt (identisch mit den Adobe-AFM-Werten; Oblique hat die Breiten der aufrechten
      Schrift). Unterstützt sind genau diese Zeichen (Umlaute, ß, €, typografische Anführungszeichen). Andere Zeichen
      werden bei der Eingabe abgewiesen, mit einer kurzen Meldung in der Statusleiste.
    - **Anzeige:** als Vektorebene pro Seite wie die Striche, mit der Seitenmatrix gezeichnet, also scharf bei jedem
      Zoom und jeder Drehung, ohne Kachel-Invalidierung. So bleibt beim Bearbeiten nichts von der alten Fassung unter
      dem Editor stehen und nichts flackert, bis neue Kacheln da sind.
    - Geprüft, aber verworfen: PDFiums eigenes FreeText-Aussehen (kein Umbruch), Textoperatoren über `FPDFAnnot_SetAP`
      (keine Schrift in der Datei), eigene inkrementelle Aktualisierung (eigener PDF-Schreiber für Objektnummern und
      Querverweise, fehleranfällig).

45. **Eingabereihenfolge in der Hauptansicht (Phase G1.4):** Formularfeld vor Text-Box vor Textmarker/Strich vor
    Text. Formularfelder und Text-Boxen reagieren nur im Auswahl-Modus bzw. im Textfeld-Modus, nie im Stift-,
    Radierer- oder Textmarker-Modus (dort bleiben sie sichtbar, aber ohne Fokus und ohne Cursorwechsel).

46. **Formulare anzeigen (Phase G2).**
    - **Modell (Core):** `FormField` (voll qualifizierter Name als Identität, Typ, /Ff-Bits, MaxLen, Schriftgröße,
      Optionen, Widgets mit Seite, Rechteck in Seitenkoordinaten, Control-Index und Exportwert), `FormValue` (Text,
      angehakter Control-Index bzw. gewählte Optionen, Wertvergleich), `FormModel` pro Quelldokument (Widgets pro
      Quellseite in Annotationsreihenfolge = Tab-Reihenfolge, Treffertest) und `FormFieldValueStore`.
    - **Lesen:** `PdfiumDocument` richtet beim Öffnen einer Datei mit /AcroForm die Form-Fill-Umgebung ein (ohne
      Callbacks, Version 1), `ReadFormModel` liest danach im Hintergrund Seite für Seite (eine Sperre pro Seite) über den
      Seiten-Cache, weil PDFium Exportwerte von Checkboxen und Optionsfeldern nur mit Seitenansicht liefert. Dabei
      werden auch die Annotationen dieser Seiten übernommen (Entscheidung 38). Gemessen: ein echtes Formular (18 Widgets)
      und `form.pdf` jeweils unter 20 ms.
    - **Zeichnen:** `RenderTile` ruft nach `FPDF_RenderPageBitmap` `FPDF_FFLDraw` mit denselben Parametern auf, also
      auch für Kacheln mit Versatz und gedrehte Seiten (Test: Kachel und ganze Seite pixelgleich). Seitenansichten der
      Form-Umgebung werden mit dem Seiten-Cache angelegt und vor dem Schließen abgebaut, die Umgebung vor dem Dokument.
    - **Kachel-Schlüssel:** `TileKey.AnnotationRevision` ist jetzt eine `RenderRevision` aus Textmarker-Revision,
      Formular-Revision der Seite (höchste Revision der geänderten Felder mit Widget auf der Seite) und
      Hervorhebung ja/nein. Die drei Werte werden zu einer prozessweit eindeutigen Zahl zusammengefasst. Eine
      Feldänderung fordert also nur die Kacheln der Seiten mit diesem Feld neu an. Der Worker übernimmt den
      Werte-Schnappschuss der Anfrage unter derselben Sperre, mit der er rendert; Undo setzt einfach den alten
      Schnappschuss.
    - **Hervorhebung:** PDFiums eigene Feldhervorhebung (Hellblau, Alpha 100 wie in Chromium), pro Kachel ein- oder
      ausgeschaltet. Eine Fläche über der Kachel hätte schwarzen Text bläulich gefärbt. Umschalten rendert nur Seiten
      von Dokumenten mit Formular neu (UI-Test: 21 Kacheln). Toolbar-Schalter „Felder“ und Hinweisleiste „Dieses
      Dokument enthält Formularfelder“ mit Schalter und Schließen-Knopf (pro Dokument); Einstellung
      `HighlightFormFields` (Standard an).
    - **Nicht unterstützt:** XFA (`FPDF_GetFormType` 2/3) wird erkannt, die Hinweisleiste sagt, dass das Formular nur
      angezeigt wird. JavaScript-Aktionen (Tastendruck, Format, Prüfung, Berechnung) werden pro Feld erkannt und in der
      Hinweisleiste genannt, aber nie ausgeführt. Signaturfelder und Knöpfe werden gezeichnet, aber nicht bedient.
    - Beispiele: `samples/New-SamplePdfs.ps1` erzeugt `form.pdf` (alle Feldtypen, gedrehte Seite) und
      `form-two-pages.pdf`, dieselben Formulare wie `FormPdf` in den Integrationstests (Test vergleicht beide).

47. **Formulare ausfüllen (Phase G3).** Regeln und Zustand im Core (`FormValueLogic`, `FormNavigator`, `FormFocus`,
    getestet), WPF nur als dünne Schicht (`PdfCanvas.Forms`).
    - **Nur ein Editor:** Das fokussierte Textfeld bekommt eine `TextBox` (Passwort: `PasswordBox`), eine Combobox eine
      `ComboBox` (editierbar oder nicht), eine Listbox eine `ListBox` (Mehrfachauswahl mit Strg/Umschalt). Sie liegt auf
      einer eigenen Ebene über der Seite, Größe in der Ausrichtung des Feldes mal Zoom, gedreht und verschoben mit der
      Seitenmatrix (`PageTransform`), also auch auf gedrehten Seiten genau auf dem Feld (UI-Test mit /Rotate 90 und
      zusätzlicher Drehung). Sie wird in jedem Frame nachgeführt (Scrollen, Zoom). Schrift Arial (metrisch wie
      Helvetica), Größe aus /DA; bei „auto“ (0) passend zur Feldhöhe, mehrzeilig 12 pt. Weißer Hintergrund verdeckt den
      alten Kachelinhalt. Alle anderen Felder bleiben Kachelinhalt, auch bei hunderten Feldern entstehen keine weiteren
      Controls.
    - **Checkbox/Optionsfeld:** kein Control. Klick oder Leertaste schaltet sofort (ein Undo-Schritt), der Fokus ist
      ein gestrichelter Rahmen. Optionsfelder sind exklusiv (ein Wert pro Gruppe); Klick auf das gewählte Feld wählt es
      ab, außer bei NoToggleToOff. Cursor: I-Beam über Textfeldern, Hand über Checkbox, Optionsfeld, Combo- und Listbox.
    - **Übernehmen:** Während der Eingabe gilt das Undo des Editors, der Wert ist nur „ausstehend“. Klick daneben, Tab
      oder Enter (einzeilig; mehrzeilig ist Enter ein Zeilenumbruch) übernehmen ihn als **einen** Schritt im zentralen
      Undo-Stack, unveränderte Werte erzeugen keinen. Eine Option der Combobox auszuwählen übernimmt sofort, die Listbox
      beim Verlassen. Esc verwirft die Eingabe und beendet den Fokus. MaxLen und Kamm begrenzen die Eingabe
      (`TextBox.MaxLength`, im Modell zusätzlich gekürzt), einzeilige Felder bekommen Umbrüche als Leerzeichen.
    - **Tab-Reihenfolge:** angezeigte Seiten in ihrer aktuellen Reihenfolge (auch nach dem Umsortieren; eine doppelte
      Seite wird zweimal besucht), pro Seite Annotationsreihenfolge; nur bearbeitbare Felder, eine Optionsgruppe ist ein
      Halt (ihr gewähltes Feld). Am Ende geht es vorn weiter. Ein Feld auf einer anderen Seite wird ins Bild gescrollt.
      Ohne Fokus beginnt Tab auf der aktuellen Seite. Die Tasten der Ansicht (Leertaste, Entf, F-Tasten) gelten nicht,
      solange ein Editor die Tastatur hat.
    - **Formular zurücksetzen:** Toolbar-Knopf mit Rückfrage, setzt alle bearbeitbaren Felder auf /DV (sonst leer bzw.
      aus), ein Undo-Schritt. /DV liest PDFium nur am Widget-Dictionary; Felder mit Kind-Widgets haben dann „leer“ als
      Standard.
    - Während des Speicherns sind Felder wie Annotationen gesperrt. Ändert sich die Seitenliste (Drehen, Löschen), wird
      die laufende Eingabe übernommen und der Fokus beendet.

48. **Text-Boxen (Phase G4).**
    - **Modell (Core):** `TextBoxAnnotation` im `AnnotationStore` wie Textmarker und Striche (Rechteck in
      Seitenkoordinaten, Text, Größe 6–96 pt, Farbe, Helvetica normal/fett/kursiv, Ausrichtung, Textdrehung). Eine Box,
      die auf einer vom Benutzer gedrehten Seite entsteht, bekommt die Gegendrehung, ihr Text steht also beim Schreiben
      aufrecht und dreht sich danach mit der Seite. `TextBoxGeometry` (Aufziehen in jede Richtung, Klick = 200 × 40 pt
      in Bildschirmrichtung, Mindestgröße 20 × 12 pt, auf der Startseite gehalten, Verschieben und acht Anfasser mit
      Begrenzung), `TextBoxLayout` (die eine Umbruchlogik), `TextBoxPaths` (Glyphenpfade an den Layout-Positionen, über
      den Rahmen in Seitenkoordinaten). `PageListModel.ReplaceAnnotation` macht jede Änderung zu einem Undo-Schritt.
    - **Editor:** Eine unsichtbare WPF-`TextBox` liegt auf der Box und nimmt Tasten, IME, Zwischenablage und Undo
      entgegen. Sichtbar sind Text, Auswahl und blinkender Cursor auf einer eigenen Zeichenebene, berechnet aus
      `TextBoxLayout` und den Glyphenpfaden; die gespeicherte Fassung der Box ist währenddessen ausgeblendet. Auf/Ab,
      Pos1/Ende folgen den umbrochenen Zeilen, Klick setzt den Cursor, Ziehen wählt, Doppelklick wählt ein Wort. Enter
      ist ein Zeilenumbruch, Klick daneben oder Esc bestätigt. Nicht unterstützte Zeichen werden schon bei der Eingabe
      (und beim Einfügen) abgewiesen und in der Statusleiste genannt. Gemessen: 2,4 ms pro Taste im Mittel, höchstens
      5,6 ms (der erste Aufbau einmalig rund 40 ms).
    - **Anzeige:** Vektorebene pro Seite wie die Striche (Entscheidung 44), auch in der Seitenleiste. Die Glyphenpfade
      liest `PdfiumGlyphOutlines` beim Start einmal im Hintergrund (vier Schriftschnitte, 218 Zeichen).
    - **Bedienung:** Toolbar „Textfeld“ als exklusiver Werkzeug-Modus (Fadenkreuz, Esc zurück zur Auswahl). Daneben
      der Formatbereich, sichtbar im Modus oder solange eine Box gewählt bzw. bearbeitet wird: Schriftgröße (Feld mit
      Liste und Pfeilen), Farbe (Schwarz und acht Farben), F (fett), K (kursiv), Ausrichtung links/zentriert/rechts.
      Änderungen gelten für die Box (seit Entscheidung 50 beim Bearbeiten für die markierte Passage) und werden Standard für neue Boxen (`settings.json`). Im Auswahl-Modus: Klick wählt
      (Rahmen mit acht Anfassern), Ziehen verschiebt, Anfasser ändern die Größe (Text wird nie gekürzt, nur abgeschnitten
      gezeichnet), Doppelklick oder Enter bearbeitet, Entf löscht, Rechtsklick: Bearbeiten, Löschen, Schriftgröße, Farbe.
      Eine neue Box ohne Text wird verworfen, ohne Undo-Schritt; wird der Text einer gespeicherten Box gelöscht, wird sie
      entfernt.
    - **Speichern:** FreeText mit /Contents, /DA (`/Helv 18 Tf 0.898 0.224 0.208 rg`, fett `/HeBo`, kursiv `/HeOb`),
      /IT /FreeTextTypeWriter, /NM, Druck-Flag, ohne Rahmen, Aussehen aus Pfaden, auf die Box beschnitten. /Q und
      /Rotate lassen sich mit PDFium nicht als Zahl schreiben (keine API für Zahlenwerte von Annotationen); Ausrichtung
      und Drehung stehen deshalb zusätzlich in dem eigenen Schlüssel `/PdfViewerTextBox (q=1 r=0)`, das Aussehen enthält
      beides ohnehin. Beim Öffnen werden FreeText ohne /RC, ohne Callout und nur mit unterstützten Zeichen als Box
      übernommen (auch von anderen Programmen, dann mit /Q und /Rotate), alle anderen bleiben unverändert in der Datei
      und werden nur angezeigt. Mehrfaches Speichern erzeugt keine Duplikate (Test).

49. **Speichern mit Formularen und Text-Boxen (Phase G5).**
    - **Ein Durchgang:** `IPdfAssembler.Assemble(pages, AssembleOptions, …)` schreibt Seitenreihenfolge, Drehung,
      Textmarker, Striche, Text-Boxen und Feldwerte zusammen; `AssembleOptions` ist ein Schnappschuss vom Beginn
      (`DocumentSession.ExportOptions`). Der atomare Austausch bleibt (`AtomicFileWriter`). Rückgabe ist der
      `FormSavePlan`, die Statusleiste nennt ihn.
    - **Formular erhalten:** Basis ist eine zweite PDFium-Instanz auf dem Speicherpuffer der Formulardatei (der Stand
      auf der Platte, ohne die Änderungen der Sitzung; mit Passwort geöffnete Dateien mit demselben Passwort). Nicht
      benötigte Seiten ohne Felder werden gelöscht, Seiten anderer Quellen importiert, alles geordnet und gedreht, die
      geänderten Werte über die Form-Fill-Umgebung dieser Kopie gesetzt (PDFium schreibt /V, /AS und die
      Appearance-Streams), die Annotationen geschrieben (Highlight/Ink/FreeText der Datei auf verwalteten Seiten
      ersetzt) und ohne Verschlüsselung gespeichert (`FPDF_REMOVE_SECURITY`, wie der übrige Speicherweg).
    - **Einbrennen:** Die Anzeige-Dokumente übernehmen erst den Werte-Schnappschuss, dann werden die Seiten wie bisher
      importiert und auf jeder Seite mit Feldern nur die Widgets eingebrannt (`PdfiumFlattener`, Verfahren aus
      Entscheidung 43, vor der Benutzerdrehung).
    - **Warten auf die Felder:** Speichern und Extrahieren warten, bis alle Formulare gelesen sind
      (`WhenFormModelsLoadedAsync`), sonst wüsste der Planer nicht, welche Seiten Felder haben.
    - **Nach dem Speichern** wird die gespeicherte Datei wie bisher die neue Quelle, ihr Formular wird neu gelesen,
      der Werte-Store ist leer (die Werte stehen jetzt in der Datei). Kacheln werden übertragen, außer bei Seiten, deren
      Formular eingebrannt wurde (ohne Hervorhebung sieht die Seite anders aus).
    - **Tests:** `FormSavePlannerTests` (Regeln), `FormSaveTests` (Ausfüllen mit Umlauten/ß/€, Speichern und Neuladen
      mit frischer PDFium-Instanz, Aussehen in der Kachel; Umsortieren, Löschen, Drehen mit Text-Box; zweimal speichern
      ohne Duplikate; Einstellung; XFA und Datei ohne Felder), `TextBoxSaveTests` (Größe 18, Rot, rote Pixel in der Box
      aus der Datei allein, gedrehte Seiten), UI-Test `formsave`.

50. **Formate pro Passage in Text-Boxen; Leertaste im Editor.**
    - **Fehler „Leertaste scrollt“:** Die Hauptansicht gab Tasten nur dann an einen Editor weiter, wenn ein
      Formularfeld bearbeitet wurde. Die unsichtbare Eingabe der Text-Box zählte nicht dazu, also wurde die Leertaste als
      „Seite weiter“ behandelt (und Entf hätte die gewählte Box gelöscht). Jetzt gehört jede Taste aus der Editor-Ebene
      dem Editor (UI-Test mit echtem Tastenereignis: nicht behandelt, kein Scrollen).
    - **Modell:** `StyledText` (Core) ist Text mit Läufen gleicher Formatierung (`TextStyle`: Größe, Helvetica-Schnitt,
      Farbe), zusammengefasst und unveränderlich. `TextBoxAnnotation.Styles` hält sie; ohne sie hat der ganze Text den
      Grundstil der Box (wie bisher), der Grundstil ist sonst der des ersten Zeichens. Ausrichtung und Drehung bleiben
      Eigenschaften der Box.
    - **Layout:** `TextBoxLayout` misst jedes Zeichen in seinem Schnitt und seiner Größe; eine Zeile ist 1,15 em ihrer
      größten Schrift hoch, ihre Grundlinie liegt eine Oberlänge dieser Größe unter ihrer Oberkante. Glyphenpfade werden
      pro Farbe gruppiert (Anzeige: eine Füllung pro Farbe; Aussehen in der PDF: ein `rg … f` pro Farbe).
    - **Editor:** Die WPF-Eingabe bleibt die Quelle des Textes; jede Änderung wird über gemeinsamen Anfang und gemeinsames
      Ende mit dem formatierten Text abgeglichen. Neue Zeichen bekommen das Format des Zeichens davor oder, wenn vorher
      ohne Markierung ein Format gewählt wurde, dieses („Tippformat“, verfällt, sobald der Cursor woanders hin gesetzt
      wird). Formatbefehle (Toolbar, Strg+B/I) wirken auf die Markierung, ohne Markierung auf das Weitergetippte; ist
      die Box nur gewählt (nicht in Bearbeitung), auf den ganzen Text, die übrigen Formate jeder Passage bleiben (z. B.
      „fett“ ändert keine Größen). Die Toolbar zeigt das Format an der Cursorstelle bzw. am Beginn der Markierung.
      Weil das WPF-Undo Formate nicht kennt, hat der Editor ein eigenes Undo mit Schnappschüssen (Text, Formate,
      Ausrichtung, Auswahl); Tippen innerhalb eines Worts ist ein Schritt. Nach dem Bestätigen gilt wie bisher der
      zentrale Undo-Stack.
    - **Speichern:** Die Läufe stehen kompakt im eigenen Schlüssel (`runs=Länge,Größe,Schnitt,Farbe;…`), daraus liest
      die App die Box wieder. Zusätzlich wird für gemischte Formate /RC (XHTML-Rich-Text, ein Absatz pro Zeilenumbruch,
      ein `span` pro Lauf) und /DS geschrieben, damit Acrobat beim Bearbeiten dort die Formate behält. /RC anderer
      Programme bleibt unverändert (die Box wird nicht übernommen), weil ihr XHTML beliebig sein kann. Test: Passagen fett,
      kursiv, 20 pt rot gespeichert und neu geladen ergeben dieselben Läufe; das Aussehen enthält beide Farben.

51. **Druckweg (Phase H1.1): Variante B, PDFium-Vektorausgabe auf den Drucker-HDC über `System.Drawing.Printing`.**
    Geprüft am echten Setup (Windows 11, PDFium 157.0.8100, „Microsoft Print to PDF“, ein Wegwerf-Programm; die
    Ergebnisse sind in `PrintPathTests` festgehalten):
    - `pdfium.dll` exportiert `FPDF_RenderPage` (HDC) und `FPDF_SetPrintMode`; PDFiumCore kapselt sie nicht (nur
      Windows-Builds haben sie). Aufruf direkt aus derselben DLL (`NativeMethods`), keine neue Abhängigkeit.
    - **Textschärfe:** Auf einem Drucker- oder EMF-DC benutzt PDFium seinen GDI-Druckertreiber. Im EMF-Druckmodus werden
      Glyphen und Pfade als Vektorpfade ausgegeben (Seite mit 11 Textzeilen: rund 1000 Pfade, kein einziges Bitmap).
      Der Text ist damit unabhängig von der Druckerauflösung scharf; in „Microsoft Print to PDF“ bleibt er Vektor, ist
      dort aber kein markierbarer Text (Pfade).
    - **Spool-Größe:** 20 dichte Textseiten über „Microsoft Print to PDF“: Vektor 3,9 MB Ergebnis in 14 s, Raster
      (300 dpi, Bänder) 20 MB in 20 s. Eine Rasterseite A4 hat bei 300 dpi 33 MB, bei 600 dpi 133 MB Rohdaten, die der
      Spooler unkomprimiert in die EMF-Spooldatei schreibt; eine dichte Vektorseite rund 0,1–1 MB.
    - **Speicher:** 100 Seiten gegenüber 1 Seite: privater Speicher in der Spitze 45 MB gegenüber 38 MB (die Seiten
      werden einzeln geladen, gerendert und geschlossen). Die Zeit lag fast ganz im Treiber (100 Seiten in 69 s bei
      „Microsoft Print to PDF“; PDFium selbst ca. 60 ms pro dichter Seite unter der Sperre).
    - **Transparenz/Multiply:** PDFium setzt den Textmarker (Highlight mit `/BM /Multiply`) im Druckertreiber selbst
      zusammen: Nur der markierte Bereich wird in Geräteauflösung als Bitmap ausgegeben, der Text darunter bleibt
      schwarz (Pixeltest im Vektor- und im Rasterweg).
    - **Gemischte Formate und Ausrichtungen:** `PrintDocument.QueryPageSettings` ändert Papier und Ausrichtung pro
      Seite (`ResetDC`); geprüft mit einer Hoch- und einer Querformatseite in einem Auftrag (Ergebnis 595 × 842 und
      842 × 595 pt).
    - **Kopien, Sortieren, Duplex, Farbe** gehen über `PrinterSettings` in das DEVMODE des Treibers; `MaximumCopies`,
      `CanDuplex` und `SupportsColor` zeigen, was der Treiber kann („Microsoft Print to PDF“: 1 Kopie, kein Duplex).
    - **Bedienbarkeit, Abbruch:** `PrintDocument.Print()` läuft auf einem eigenen Thread; `PrintPageEventArgs.Cancel`
      bricht mit `AbortDoc` ab, der halb übergebene Auftrag wird vom Spooler gelöscht.

    **Variante A** (WPF: `XpsDocumentWriter` mit Seiten als Bitmaps in Druckauflösung) wurde verworfen: Text wäre nur so
    scharf wie die Rasterauflösung, jede Seite ein großes Bild im Spool-Job (bei 100+ Seiten Hunderte MB), und PDFium
    müsste jede Seite ganz in Druckauflösung rendern (Bänder lassen sich als mehrere Bilder pro Seite ausgeben, ändern
    an der Größe aber nichts). Ihr Vorteil (PrintTicket pro Seite) bietet B über `QueryPageSettings` ebenso.
    **Ergänzung:** „Als Bild drucken“ (Häkchen im Dialog) rendert mit PDFium in horizontalen Bändern von höchstens
    8 MB in der gewählten Qualität (150/300/600 dpi, höchstens die Druckerauflösung) und gibt sie mit `StretchDIBits`
    aus, als Ausweg für Treiber, die mit komplexen Vektorseiten nicht zurechtkommen.
    `System.Drawing.Printing` (Teil der Windows-Desktop-Laufzeit, MIT) wird über `UseWindowsForms` eingebunden; das
    ist keine zusätzliche Abhängigkeit. Jeder PDFium-Aufruf läuft unter `PdfiumLibrary.Sync`, die Sperre wird pro Seite
    bzw. pro Band gehalten, nie während der Treiber die Seite verarbeitet.

52. **Quelle des Drucks (Phase H1.2): eine temporäre Druck-PDF aus dem aktuellen Bearbeitungsstand.** Für die zu
    druckenden Seiten (nur diese, in Druckreihenfolge) schreibt der vorhandene `IPdfAssembler` mit demselben
    Schnappschuss wie beim Speichern (`DocumentSession.ExportOptions`) eine PDF nach
    `%TEMP%\PdfViewer\Work\print-…\Druck.pdf`: Reihenfolge, Drehung, Textmarker, Striche, Text-Boxen und Formularwerte.
    Formularfelder werden dabei **immer eingebrannt** (`flattenForms: true`, Verfahren aus Entscheidung 43): Ihr
    aktuelles Aussehen wird Seiteninhalt, die Feld-Hervorhebung der Ansicht existiert in der Datei nicht und kann nie
    mitgedruckt werden. Gespeichert werden muss nichts, die Originaldatei wird nicht berührt. Die Druck-PDF wird frisch
    mit PDFium geöffnet (`PdfiumPrintDocument`, blockweises Lesen über `FPDF_LoadCustomDocument`, die Datei liegt
    nie ganz im Speicher) und Seite für Seite gerendert. Danach, bei Abbruch und bei Fehlern wird der Ordner gelöscht;
    was in dem Moment nicht löschbar ist, räumt `AppTempFolder` beim Beenden und beim nächsten Start auf.
    Mit „Anmerkungen mitdrucken“ aus enthält die Druck-PDF nur die Seiten (keine verwalteten Annotationen, keine
    Werte) und wird ohne `FPDF_ANNOT` gerendert: Seiteninhalt und eingebrannte Inhalte bleiben, Annotationen und
    Formularfelder fallen weg.
    (Seit Entscheidung 175 ohne Datei: Der Druck-Worker setzt die Seiten zusammen und behält sie im Speicher.)
    Kein Teilfall, für den das nicht trägt, ist bekannt; Kosten: das Zusammensetzen (500 Seiten ca. 100–150 ms,
    Entscheidung 30, für einen kleinen Bereich nur die gewählten Seiten).

53. **Vorschau gegen Ausdruck (Phase H1.3).** Die Druckvorschau benutzt die Live-Pipeline: dieselbe Renderfunktion wie
    Kacheln und Miniaturen (`DocumentSession.RenderPrintPreview`: PDFium mit `FPDF_PRINTING`, Formularwerte über die
    Form-Umgebung, ohne Feld-Hervorhebung, Textmarker per `HighlightCompositor`), Striche und Text-Boxen als dieselben
    Vektorzeichnungen wie in der Ansicht. Ohne „Anmerkungen mitdrucken“ rendert sie ohne `FPDF_ANNOT` und ohne
    `FPDF_FFLDraw` (`TileRenderMode.PrintWithoutAnnotations`). Der Druck rendert die Druck-PDF.
    `PrintPathTests` vergleicht beide Wege pixelweise (150 dpi, Blöcke von 8 × 8 Pixeln): Textseite mit Textmarker,
    Strich und Text-Box sowie eine Formularseite mit geändertem Wert, mittlere Abweichung 0,12–0,13 von 255, größte
    Blockabweichung 31–35 (Kantenglättung von WPF-Vektoren gegenüber PDFium). Ein fehlendes oder verschobenes Element
    liegt weit über 60. Den GDI-Druckertreiberweg prüft der Test Ende-zu-Ende über den Spooler („Microsoft Print to
    PDF“, Phase H4/H5): Die Wiedergabe einer EMF im Test gibt PDFiums Clip-Regionen nicht exakt wieder (Feldtexte
    fehlten im wiedergegebenen Bild, im echten Ausdruck über den Spooler waren sie da), deshalb vergleicht der
    EMF-Test nur Seiten ohne Clipping (Vektornachweis, Textmarker).

54. **Druck-Logik im Core (Phase H2), Annahmen.** Alles UI- und PDFium-frei unter `PdfViewer.Core.Printing`:
    - **`PrintRangeParser`:** Einträge durch Komma oder Semikolon getrennt, Leerzeichen überall erlaubt, Bindestrich
      oder Gedankenstrich verbindet. `8-` bis zur letzten Seite, `-4` ab Seite 1, `5-3` rückwärts (5, 4, 3). Ein
      Bereichsende hinter der letzten Seite wird dort begrenzt (`3-100`), eine Seite oder ein Bereichsanfang hinter der
      letzten Seite ist ein Fehler, ebenso Seite 0, Buchstaben, ein zweiter Bindestrich und ein „-“ allein. Leere
      Einträge (`1,,3,`) werden übergangen. Fehlermeldungen nennen die Position (1-basiert). Doppelte Seiten bleiben
      standardmäßig in Eingabereihenfolge erhalten; der Modus „zusammenführen“ druckt jede Seite einmal, aufsteigend.
    - **`PrintSelection`:** Alle, Aktuelle Seite, Ausgewählte Seiten der Leiste (aufsteigend, Fehler ohne Auswahl), Seiten
      von–bis. Danach ungerade/gerade **nach der Seitenzahl im Dokument** (nicht nach der Position im Bereich, damit
      manuelles Duplex mit „ungerade“ und „gerade“ zusammenpasst), danach umgekehrte Reihenfolge.
    - **Kopien und Sortieren:** Standard ist der Treiber (`Copies`/`Collate` im DEVMODE). Kann er nicht so viele Kopien
      (`MaximumCopies`), erzeugt `PrintCopies` die Reihenfolge selbst: sortiert 1,2,3,1,2,3, nicht sortiert 1,1,2,2,3,3.
      Mit Duplex beginnt jede sortierte Kopie auf einem neuen Blatt (Leerseite bei ungerader Seitenzahl), nicht sortierte
      Kopien entstehen blattweise ((1|2),(1|2),(3|leer),…), damit nie eine Seite auf der Rückseite ihrer eigenen Kopie
      landet.
    - **`PrintLayoutCalculator`:** Skalierung „An Druckbereich anpassen“ (Standard), „Nur verkleinern“, „Tatsächliche
      Größe“, „Eigener Faktor“ (10–400 %); Bezugsfläche ist der bedruckbare Bereich des Druckers (mit Versatz), weiter
      verkleinert durch einen Rand vom Papierrand; Zentrieren oder links oben. Ausrichtung „Automatisch“ wählt pro Seite
      Hoch- oder Querformat (Quadrate: Hochformat); kann der Drucker kein Querformat (`LandscapeAngle` 0), wird eine
      Querformatseite stattdessen um 90° gegen den Uhrzeigersinn auf das Hochformat gedreht (wie ein Querformatausdruck).
      Ungültige oder extreme Maße (0, negativ, NaN, A0, 10 × 5000 pt) werden begrenzt, es gibt keine Division durch null.
      Was über den bedruckbaren Bereich hinausragt (100 % auf randlosem Format), wird dort abgeschnitten und im Dialog
      gemeldet.
    - **`PrintPlanner`:** baut die Seiten des Auftrags (eine Druckseite pro Seite bzw. N-up-Gruppe, Ausrichtung,
      Platzierung, Software-Kopien). Vorschau und Druck verwenden denselben Plan. Zusammenfassung „X Seiten auf Y Blatt“:
      X = Seiten × Kopien, Y = Blätter (Duplex zwei Seiten pro Blatt, jede Kopie auf neuem Blatt, N-up berücksichtigt).
    - **N-up (H2.4, `NUpLayout`):** 1, 2, 4, 6, 9 Seiten pro Blatt in gleich großen Zellen, Reihenfolge zeilen- oder
      spaltenweise, Abstand und Rahmen wählbar; bei „Automatisch“ drehen 2 und 6 das Papier gegen die Seitenausrichtung
      (zwei Hochformatseiten nebeneinander auf Querformat). Die Core-Logik entstand mit dem Planer; im Dialog
      („Seiten pro Blatt“, Reihenfolge, Rahmen) kam N-up erst nach den Pflichtteilen dazu. Bei N-up wird jede Seite in
      ihre Zelle eingepasst („Tatsächliche Größe“ und „Eigener Faktor“ gelten dann als „Anpassen“, „Nur verkleinern“
      bleibt), damit sich Seiten nie überlappen.
    - **`PrintJobName`:** „Bericht – Seiten 3-5, 8“, eine Seite „Bericht – Seite 7“, das ganze Dokument nur „Bericht“;
      mehr als drei Bereiche „… und 9 weitere“, höchstens 120 Zeichen.

55. **Druckdialog (Phase H3).** Ein eigener WPF-Dialog (`PrintDialogWindow`), weil der Windows-Druckdialog keine
    Vorschau mit Annotationen und keine eigenen Optionen (Skalierung, Anmerkungen, Bereich mit Prüfung) bietet.
    - **Sofort offen:** Der Dialog braucht beim Öffnen weder Drucker noch Treiber (UI-Test: 130–160 ms bis zum ersten
      Bild, die Druckerliste kommt nach 0,8–0,9 s). Druckerliste (`PrinterSettings.InstalledPrinters`), Fähigkeiten
      (Papierformate, Duplex, Farbe, `MaximumCopies`, Sortieren über `DeviceCapabilities(DC_COLLATE)`,
      Querformat über `LandscapeAngle`), Status (`System.Printing.PrintQueue`: offline, angehalten, Papierstau, kein
      Papier, Fehler) und der bedruckbare Bereich jedes Papiers und jeder Ausrichtung (Informationskontext des Treibers:
      `PHYSICALOFFSET`, `HORZRES`) werden im Hintergrund gelesen. Bis dahin rechnet die Vorschau mit dem Papier ohne Rand.
    - **Vorschau:** zeigt eine Druckseite des Plans (Papier mit Schatten, bedruckbarer Bereich gestrichelt, platzierte
      Seite, bei N-up mehrere, Leerseiten für Kopien). Bitmaps über die Live-Pipeline (Entscheidung 53) mit dem
      vorhandenen `JobScheduler` (ein Worker, beim Blättern werden veraltete Anforderungen abgebrochen) und eigenem
      `LruCache` (64 MB, wird mit dem Dialog verworfen). Fehlt eine Bitmap, wird eine vorhandene derselben Seite in
      anderer Größe gestreckt, sonst ein grauer Platzhalter mit „Seite n wird geladen …“ gezeichnet. Optionsänderungen
      bauen den Plan nach 150 ms Ruhe neu; der Seitenbereich wird bei jedem Tastendruck geprüft (Fehlertext mit Position,
      roter Rahmen, „Drucken“ gesperrt). Blättern mit Pfeilen, Seitenzahl + Enter, Bild↑/Bild↓.
    - **Einstellungen (`settings.json`):** zuletzt benutzter Drucker (fehlt er, der Windows-Standarddrucker), Skalierung,
      eigener Faktor, Zentrieren, Ausrichtung, Anmerkungen, „Als Bild“, Qualität. Papier, Duplex und Farbe werden **pro
      Drucker** gespeichert und nur übernommen, wenn der Drucker sie noch anbietet (sonst Treiberstandard bzw. aus).
      Bereich und Kopien werden bewusst nicht gespeichert (jeder Druck beginnt mit „Alle Seiten“, 1 Kopie).
    - **Druckereinstellungen …:** öffnet den Dialog des Treibers (`DocumentProperties` mit dem DEVMODE des
      Dialogstands). Was dort gewählt wird (Fach, Qualität, …), geht als DEVMODE in den Auftrag; Papier, Duplex, Farbe,
      Kopien und Ausrichtung aus dem Treiberdialog erscheinen im Dialog.
    - **Tastatur:** Enter druckt (Standardschaltfläche; im Seitenzahlfeld der Vorschau springt Enter nur), Esc bricht ab,
      Zugriffstasten an allen Beschriftungen, Tab-Reihenfolge von oben nach unten, links dann rechts. Jedes Element hat
      einen Tooltip und einen Namen für Screenreader.
    - `UseWindowsForms` liefert nur `System.Drawing.Printing`; die globalen Usings von WinForms sind entfernt, damit
      keine Typnamen mit WPF kollidieren. Die WinForms-Regel WFAC010 (DPI im Manifest; ab .NET 9 WFO0003,
      Entscheidung 104) gilt für WinForms-Apps und ist für diese WPF-App abgeschaltet.

56. **Druckausführung (Phase H4).**
    - **Momentaufnahme statt Sperre:** Beim Klick auf „Drucken“ werden Seitenliste, Annotations-Store und Formularwerte
      als unveränderliche Schnappschüsse übernommen (`PrintJob.Create`). Nur während des Zusammensetzens der Druck-PDF
      (Millisekunden bis wenige Sekunden) sind Bearbeiten, Speichern und erneutes Drucken gesperrt wie beim Speichern
      (`IsSaving`), weil das Einbrennen von Formularfeldern die Werte in die Anzeige-Dokumente schreibt und die Quellen
      bis dahin offen bleiben müssen. Danach ist der Auftrag vom Dokument unabhängig: Bearbeiten, Speichern, Schließen
      gehen weiter, gedruckt wird der Stand vom Klick. Es läuft höchstens ein Auftrag gleichzeitig.
    - **Ablauf:** Fortschrittsdialog (nicht modal, „Seiten werden zusammengesetzt …“, „Seite x von y wird
      vorbereitet“, „Abbrechen“; Schließen bricht ebenfalls ab) → Zusammensetzen im Hintergrund → eigener STA-Thread
      mit `PrintDocument` und `StandardPrintController` (STA, weil manche Treiber beim Start Fenster zeigen, z. B. den
      Dateinamen bei „Microsoft Print to PDF“). Pro Druckseite setzt `QueryPageSettings` Papier, Ausrichtung und Farbe;
      `PrintPage` liest Papier und bedruckbaren Bereich aus dem Seiten-DC (der Treiber hat das letzte Wort; weicht er vom
      gemessenen Plan ab, wird die Seite neu platziert) und rendert mit Clip auf den bedruckbaren Bereich bzw. die N-up-Zelle.
    - **Abbruch und Fehler** setzen `PrintPageEventArgs.Cancel`: Der Controller ruft `AbortDoc`, der Spooler löscht den
      halb übergebenen Auftrag. Eine Ausnahme darf `PrintPage` nicht verlassen, denn dann würde `EndDoc` die bisher
      gesendeten Seiten drucken; sie wird gemerkt und nach `Print()` weitergereicht. Die Druck-PDF wird danach immer
      geschlossen und ihr Ordner gelöscht (`PrintJob.Dispose`, auch bei Abbruch und Fehler; Test und UI-Test prüfen das).
      Das Hauptfenster fragt beim Schließen während eines Auftrags, bricht ihn ab und schließt erst danach.
    - **Fehlermeldungen** (`PrintErrors`): Drucker nicht installiert/nicht gefunden, Zugriff verweigert,
      Druckwarteschlange nicht erreichbar, zu wenig Speicher (mit Tipp), nicht unterstützte Einstellung (z. B.
      Papierformat), sonst die Windows-Meldung mit Code. Ein ungültiger Bereich, ein fehlender Drucker oder Papier werden
      schon im Dialog abgefangen (der Dialog bleibt mit allen Einstellungen offen); ein offline gemeldeter Drucker wird
      erst nach Rückfrage benutzt (der Auftrag wartet dann in der Warteschlange). Abgebrochene Treiberdialoge
      (`ERROR_CANCELLED`) gelten als Abbruch, nicht als Fehler.
    - **Speicher und Geschwindigkeit:** eine Seite nach der anderen (laden, rendern, schließen), Druck-PDF blockweise
      gelesen; Raster in Bändern von höchstens 8 MB, jedes Band gesendet und an den `ArrayPool` zurückgegeben, bevor
      das nächste entsteht. Die PDFium-Sperre gilt pro Seite bzw. Band, nicht während der Treiber arbeitet. Gemessen
      (UI-Test, 12 Seiten an „Microsoft Print to PDF“): 22 s, fast ganz im Treiber; während des Drucks gescrollt, längster
      Frame 2,3 ms.
    - **Prüfung über den Spooler:** `PrintJobTests` druckt eine Textseite mit Textmarker, Strich, Text-Box und eine
      Formularseite mit geändertem Wert über „Microsoft Print to PDF“ in eine Datei und vergleicht sie mit der Vorschau:
      mittlere Abweichung 0,19 bzw. 0,24 von 255, größte Blockabweichung 41 bzw. 29 (Kanten ohne Kantenglättung).

57. **Tests zum Drucken (Phase H5).** Zuordnung der geforderten Prüfungen:
    (1) Teilmenge umsortiert, mit gelöschter und gedrehter Seite → `PrintAssemblyTests` (Seitenzahl, Reihenfolge über den
    Seitentext, `/Rotate`, Seitengröße, Auftragsname); (2) Anmerkungen an/aus → `PrintAssemblyTests` und `PrintPathTests`
    (Pixelzählung rot/gelb in Druck-PDF und Vorschau); (3) schwarzer Text unter dem Textmarker → `PrintPathTests` (Vektor-
    und Rasterweg); (4) Vorschau gegen Druckweg → `PrintPathTests` (Druck-PDF) und `PrintJobTests` (echter Spooler);
    (5) Temp-Dateien nach Job, Abbruch und Fehler → `PrintAssemblyTests`, `PrintJobTests`, UI-Test; (6) nur benötigte
    Seiten → `PrintAssemblyTests` (3 von 500 Seiten ca. 1 ms gegen 12 ms für alle, Erwartung mindestens Faktor 3).
    Zeitmessungen laufen in einer eigenen xUnit-Gruppe ohne Parallelisierung (`TimingTestGroup`), weil parallel laufende
    PDFium-Tests dieselbe globale Sperre halten und die Messung sonst verfälschen (ein Ausreißer wurde so gefunden). Die
    Spooler-Tests brauchen „Microsoft Print to PDF“; fehlt der Drucker, melden sie das im Testprotokoll und prüfen nichts.

58. **Bestandsaufnahme für mehrere Dokumente (Phase I1.1).** Vor dem Umbau hielt ein Fenster genau ein Dokument. Wo
    der Zustand lag und wohin er gehört:

    | Zustand | bisher | künftig |
    |---|---|---|
    | Dateipfad, „hat Datei“, Seitenliste, Quelldokumente | `DocumentSession` (App) im Feld `MainWindow._session` | pro Dokument (`DocumentSessionBase` in Core bzw. `DocumentSession`) |
    | Annotationen (`AnnotationStore`), Formularwerte (`FormFieldValueStore`), Undo/Redo, Dirty-Flag | `PageListModel` in der Sitzung | pro Dokument (unverändert im `PageListModel`) |
    | Formularmodelle, Feld-Hervorhebung, fehlgeschlagene Kacheln, Perf-Zähler | Sitzung | pro Dokument |
    | Kachel-, Miniatur- und Textcache | **pro Sitzung** (eigene Limits) | **gemeinsam** für alle Dokumente, ein Limit (Entscheidung 59) |
    | Kachel-, Miniatur- und Text-Scheduler | pro Sitzung | pro Dokument; inaktive Dokumente werden abgebrochen |
    | „Speichern läuft“ (`IsSaving`), Abbrechen-Knopf, Fortschritt | **Fenster** (`_isSaving`, `_saveCts`) | pro Dokument (`IsSaving`, `Tasks`) |
    | Druckauftrag | Fenster (`_printTask`, höchstens einer) | Fenster (höchstens einer), als Vorgang des Dokuments registriert |
    | Hinweisleiste „Formularfelder“ geschlossen, Hinweis „eingebrannt“ gezeigt | **Fenster** | pro Dokument |
    | Zoom, Scrollposition, aktuelle Seite | `PdfCanvas` | im Canvas, beim Tabwechsel in der Sitzung gesichert (`ViewState`) |
    | Textauswahl, Suche (Begriff, Treffer, aktueller Treffer) | `PdfCanvas` | dito (`SelectionSnapshot`, `SearchState`) |
    | Seitenauswahl und Scrollposition der Leiste | `ThumbnailPanel` | dito (`SidebarState`) |
    | Werkzeugmodus, Textmarker-/Stift-/Text-Box-Format | Canvas/Fenster | Fenster (beim Tabwechsel zurück auf „Auswahl“) |
    | Einstellungen (`settings.json`) | je Fenster geladen | eine Instanz pro Prozess (Phase I4) |
    | PDFium-Initialisierung, `PdfiumLibrary.Sync`, Temp-Ordner | Prozess | Prozess (unverändert) |
    | SourceIds | **pro `PdfiumSources`** ab 1 | prozessweit eindeutig (gemeinsame Caches) |

59. **Dokumentzustand pro Dokument (Phase I1.2–I1.4).**
    - **Core `DocumentSessionBase`** (`PdfViewer.Core.Sessions`, ohne WPF/PDFium) bündelt, was zu einem Dokument gehört:
      Pfad (normalisiert über `SessionPath`) und Anzeigename, `PageListModel` (Annotationen, Formularwerte, Undo, Dirty),
      `IsSaving`, laufende Vorgänge (`SessionTasks`: Speichern, Exportieren, Drucken, je mit eigener
      `CancellationTokenSource`, verknüpft mit der Lebensdauer der Sitzung) und den Ansichtszustand des Tabs
      (`ViewState`, `SidebarState`, `SearchState`, `SelectionSnapshot`). `Dispose` läuft genau einmal: Lebensdauer
      abbrechen (damit alle Vorgänge und Hintergrundladungen), dann `DisposeCore`.
    - **App `DocumentSession`** bleibt der Name der vollständigen Sitzung und erbt davon. Sie fügt Quelldokumente
      (`PdfiumSources`), Formularmodelle und die Render-Pipeline hinzu. `DisposeCore` stoppt Scheduler und Textladen,
      entfernt ihre SourceIds aus den gemeinsamen Caches und schließt die PDFium-Dokumente im Hintergrund (Sperre).
      Temp-Dateien: Eine Sitzung legt selbst keine an; die Druck-PDF räumt `PrintJob.Dispose` (Abbruch beim Schließen
      des Tabs), Dateien aus „Seiten auf den Explorer ziehen“ bleiben bis zum Programmende, weil das Ziel sie nach dem
      Drop noch lesen kann (Entscheidung 31), und `AppTempFolder` räumt sie beim Beenden und beim nächsten Start auf.
      Begründung für die Teilung statt einer Verschiebung: Die Sitzung hält WPF-Bitmaps und PDFium-Handles; die Regel
      „Core ohne WPF und PDFium“ bleibt so bestehen, die vorhandenen Aufrufer (Speichern, Drucken, Tests) bleiben gleich.
    - **Gemeinsam** (`ViewerResources.Shared`): ein Kachel-Cache (384 MB), ein Miniatur-Cache (64 MB) und ein
      Text-Speicher (500 Seiten), jeweils ein Limit für alle Tabs und Fenster; die Größen kommen wie bisher aus den
      Umgebungsvariablen. Die Schlüssel enthalten die SourceId, die `PdfiumSources` jetzt **prozessweit** eindeutig vergibt;
      Dokumente sehen nie Einträge anderer. `PageTextCache` kann einen gemeinsamen Speicher nutzen (Laden, Warteschlange und
      Wartende bleiben pro Dokument). Eine Kachel, die nach dem Schließen noch fertig wird, wird verworfen.
    - **Scheduler bleiben pro Dokument:** `JobScheduler` startet Aufgaben, keine Threads, ein ruhender Scheduler kostet
      nichts. Beim Verlassen eines Tabs bricht `DocumentSession.Deactivate` Kachel-, Miniatur- und Textaufträge ab; die
      Rechenzeit gehört dem aktiven Dokument. Ein gemeinsamer Scheduler hätte mit zwei Fenstern ein Problem: Jedes
      sichtbare Fenster ersetzt mit `Update` die gewünschte Menge, die Fenster würden sich gegenseitig abbrechen.
    - **Ein Canvas pro Fenster** (Empfehlung übernommen): `PdfCanvas` und `ThumbnailPanel` werden beim Tabwechsel an die
      Sitzung gebunden. Vorher sichern `CaptureState` (Canvas: Zoom, Scrollposition, aktuelle Seite, Textauswahl, Suche;
      laufende Feld- oder Text-Box-Eingaben werden übernommen) und `ThumbnailPanel.CaptureState` (Auswahl,
      Scrollposition) den Zustand in der Sitzung; `SetSession` stellt ihn wieder her. Inaktive Tabs halten so keine
      Visuals, Editoren oder Bitmaps außerhalb des gemeinsamen Caches; ihre Kacheln bleiben im Cache, solange das Limit
      es erlaubt, und erscheinen beim Zurückwechseln sofort. Eine Suche, die beim Verlassen noch lief, wird neu gestartet.
    - **Speichern, Extrahieren und Drucken** arbeiten mit der Sitzung, für die sie gestartet wurden, nicht mit „dem
      aktuellen Dokument“: `SaveSessionAsync(session, …)` markiert nur diese Sitzung als gespeichert, auch wenn
      inzwischen ein anderer Tab aktiv ist. Die Statusleiste zeigt Fortschritt und „Abbrechen“ des aktiven Dokuments.
    - **Ersetzen mit Wiederholung:** `AtomicFileWriter` wiederholt den Austausch bis zu sechsmal (zusammen ca. 1,5 s),
      wenn das Ziel kurz von einem anderen Prozess gehalten wird (Freigabeverletzung, `ERROR_UNABLE_TO_REMOVE_REPLACED`).
      Der UI-Test fand das beim schnellen erneuten Speichern derselben Datei (der Virenscanner prüfte die eben geschriebene
      Datei noch); es schützt auch die Einstellungsdatei bei mehreren Instanzen (Phase I4). Das Ziel bleibt dabei immer
      unbeschädigt.

60. **Tabs eines Fensters: `TabManager` (Phase I2, Core).** `TabManager<TSession>` hält die geordnete Liste der
    `DocumentTab`s eines Fensters und den aktiven Tab; `TSession` ist alles, was `ITabSession` erfüllt (die App-Sitzung,
    in Tests Fakes). Öffnen und Speichern übernimmt eine `ITabSessionFactory`, Rückfragen ein `IDialogService`.
    - **Öffnen:** Der Pfad wird normalisiert (`SessionPath`: absolut, `.`/`..` aufgelöst, ohne abschließenden Trenner,
      Groß-/Kleinschreibung egal). Ist die Datei in diesem Fenster schon offen (auch noch ladend), wird ihr Tab aktiviert.
      Sonst erscheint der Tab **sofort** im Zustand „wird geöffnet“ und wird aktiv; die Fabrik öffnet im Hintergrund.
      Scheitert das Öffnen (defekt, nicht lesbar, kein PDF), zeigt der Dialogdienst die Meldung, der Tab verschwindet und
      der vorher aktive Tab wird wieder aktiv; andere Tabs bleiben unberührt. Bricht der Benutzer den Passwortdialog ab,
      verschwindet der Tab ohne Meldung. Ein Tab, der während des Ladens geschlossen wird, verwirft das spät gelieferte
      Dokument (es wird sofort entsorgt). Dokumente ohne Datei (Bild als neues PDF) sind nie Duplikate.
    - **Aktivieren:** Klick, Strg+Tab/Strg+Umschalt+Tab (zyklisch), Strg+1–8, Strg+9 (letzter). Verschieben ändert
      nur die Reihenfolge, der aktive Tab bleibt aktiv. `ActiveSessionChanged` meldet jeden Wechsel des sichtbaren
      Dokuments (auch „Tab fertig geladen“ und „geschlossen“), und zwar **bevor** eine geschlossene Sitzung entsorgt
      wird, damit die Ansicht sie vorher loslassen kann.
    - **Schließen:** Wird der aktive Tab geschlossen, wird der rechte Nachbar aktiv, sonst der linke, sonst Leerzustand.
      Läuft in dem Dokument Speichern, Exportieren oder Drucken, wird gefragt („Vorgang abbrechen und schließen?“); Ja
      bricht den Vorgang ab und **wartet**, bis er beendet ist. Hat das Dokument Änderungen: „Speichern / Nicht speichern /
      Abbrechen“. Abbrechen, ein fehlgeschlagenes oder abgebrochenes Speichern beenden den gesamten Vorgang; bei „Alle
      schließen“, „Andere schließen“ und „Tabs rechts schließen“ bleiben die schon geschlossenen Tabs geschlossen, die
      übrigen offen (von links nach rechts abgearbeitet). Für die Frage wird das betroffene Dokument kurz aktiviert, damit
      man sieht, worum es geht; danach ist wieder der vorher aktive Tab aktiv (kein Umweg über einen Nachbarn).
    - **Fenster schließen:** erst laufende Vorgänge (pro Dokument gefragt), dann **eine** Rückfrage mit der Liste aller
      geänderten Dokumente: „Alle speichern / Nichts speichern / Abbrechen“ (bei genau einem geänderten Dokument die
      normale Frage). Scheitert ein Speichern, bleibt das Fenster offen; was schon gespeichert ist, bleibt gespeichert.
    - **Entsorgen:** Jede geschlossene Sitzung wird genau einmal entsorgt; ein zweiter Schließen-Wunsch während einer
      Rückfrage wird ignoriert. `Detach` gibt eine Sitzung heraus, ohne sie zu entsorgen, `Add` nimmt eine auf: Damit
      lassen sich Tabs später zwischen Fenstern verschieben (nicht im Umfang, aber nicht verbaut).
    - **Tests** (`TabManagerTests`, Fakes für Sitzung, Fabrik und Dialoge): Öffnen, Duplikat (andere Schreibweise, auch
      während des Ladens), Einfügeposition, Ladezustand, Fehler und Abbruch beim Öffnen, Schließen während des Ladens,
      Aktivierungsregel (Mitte, erster, letzter, einziger, inaktiver Tab), Andere/Rechts/Alle schließen, alle
      Dirty-Abläufe inklusive Abbruch mitten in „Alle schließen“, fehlgeschlagenes Speichern, laufende Vorgänge,
      Fenster schließen (eine, mehrere Änderungen, Alle speichern mit Fehler), Verschieben, Strg+Tab zyklisch, Strg+1–9,
      `Detach`/`Add` und „jede Sitzung genau einmal entsorgt“.

61. **Kopfzeile, Menü und Tab-Leiste (Phase I3).**
    - **Kopfzeile:** eine neue Zeile über der Werkzeugleiste, 34 DIP hoch (Systemfarben, `UseLayoutRounding`, daher bei
      100–200 % DPI scharf). Links der Button „Menü“ (Glyphe E700 aus Segoe Fluent Icons/MDL2), rechts daneben die
      Tab-Leiste über die restliche Breite.
    - **Menü:** ein `ContextMenu` direkt unter dem Button (Esc und Klick daneben schließen, Pfeiltasten bewegen, Enter
      führt aus, Zugriffstasten) mit genau „Datei öffnen …“ (Strg+O), „Drucken …“ (Strg+P), „Speichern“ (Strg+S),
      „Speichern unter …“ (Strg+Umschalt+S) und „Einstellungen“; die Kürzel stehen rechts. Die Einträge sind die
      vorhandenen Befehle: Ohne aktives Dokument sind Drucken, Speichern und Speichern unter deaktiviert. Per Tastatur
      öffnet **F10** das Menü (der erste Eintrag ist dann ausgewählt), sonst Tab bis zum Button und Leertaste/Enter.
    - **Werkzeugleiste:** „Öffnen…“ und „Drucken“ sind entfernt, Strg+O und Strg+P bleiben. Alle übrigen Elemente sind
      unverändert und wirken auf das aktive Dokument; ohne Dokument sind sie deaktiviert (außer „Seiten“ und dem
      Zahnrad, die nichts mit einem Dokument zu tun haben).
    - **Tab-Leiste (`TabStrip`, eigenes Control):** Ein WPF-`TabControl` erzeugt Inhalt pro Tab (oder baut ihn bei jedem
      Wechsel neu); hier gibt es nur einen Canvas pro Fenster, die Leiste zeigt nur Köpfe. Jeder Kopf: Ladeindikator
      (drehender Bogen) oder Dirty-Punkt „●“, Dateiname mit Ellipse, Tooltip mit vollem Pfad, Schließen-Knopf (×) beim
      aktiven Tab und bei Hover/Fokus, Mittelklick schließt. Der aktive Tab hat Fensterhintergrund, Hervorhebungsfarbe als
      Oberkante und fette Schrift. Breite 220 DIP, bei vielen Tabs schmaler bis 100 DIP; reicht das nicht, erscheinen
      Pfeil-Knöpfe, Scrollen mit dem Mausrad und ein Dropdown „Alle Tabs“, und der aktive Tab wird immer sichtbar
      gescrollt. Alle Farben sind Systemfarben (`SetResourceReference`), damit Hochkontrast funktioniert; der Tastaturfokus
      eines Kopfs wird als gepunkteter Rahmen in Textfarbe gezeichnet.
    - **Ziehen:** Ab der System-Mindestdistanz wird der Tab live verschoben (der Platz unter dem Mauszeiger), am Rand
      einer scrollenden Leiste scrollt sie mit; Esc setzt ihn an die alte Stelle zurück. Auf die Leiste gezogene Dateien
      zeigen eine Einfügemarke und öffnen sich dort als Tabs (Phase I5).
    - **Kontextmenü eines Tabs:** Schließen, Andere schließen, Tabs rechts schließen, Alle schließen, Pfad kopieren, Im
      Explorer anzeigen (`explorer.exe /select,…`; deaktiviert für Dokumente ohne Datei).
    - **Tastatur:** Strg+Tab / Strg+Umschalt+Tab (zyklisch), Strg+W, Strg+1–8, Strg+9 (letzter Tab) im ganzen Fenster
      (auch aus Eingabefeldern). Ein Tab-Kopf mit Fokus: Enter/Leertaste aktiviert, Entf schließt, Pfeil links/rechts
      wechselt den Fokus, Kontextmenütaste öffnet das Menü.
    - **Leerzustand:** ohne Tabs der Hinweis „PDF hierher ziehen oder über Menü > Datei öffnen öffnen“ und ein Button
      „Datei öffnen“; ein ladender aktiver Tab zeigt „„Name“ wird geöffnet …“ mit Fortschrittsbalken.
    - **Titelleiste:** „Dateiname* – PDF-Viewer“ des aktiven Tabs (Stern bei Änderungen). Der Produktname bleibt
      „PDF-Viewer“ (wie bisher), der Stern steht jetzt hinter dem Dateinamen.

62. **Tabwechsel und Öffnen im Hintergrund (Phase I3.5, I3.6).**
    - **Wechsel:** `TabManager.ActiveSessionChanged` → `CaptureState` (Canvas, Leiste) der verlassenen Sitzung, dort
      `Deactivate` (Kachel-, Miniatur- und Textaufträge abgebrochen; die offen gehaltenen PDFium-Seiten werden im
      Hintergrund geschlossen, `PdfiumDocument.ReleaseOpenPages`), Werkzeugmodus zurück auf „Auswahl“, dann Canvas und
      Leiste an die neue Sitzung binden; deren Zustand (Zoom, Scrollposition, Seite, Textauswahl, Suche mit Treffern und
      aktuellem Treffer, Leistenauswahl und -position, Undo-Stapel, Hinweisleiste) erscheint wie verlassen, Suchfeld und
      Statusleiste (Speicherfortschritt) folgen. Gemessen (UI-Test, Debug, 30 Tabs): 0,6–1,6 ms UI-Zeit pro Wechsel im
      Mittel, höchstens 4,7–10 ms; erstes Bild nach dem Wechsel nach höchstens 20–70 ms, für zurückgewechselte Tabs ohne
      eine neu gerenderte Kachel.
    - **Öffnen:** Der Tab erscheint sofort (Ladeindikator), gelesen, geparst und die Sitzung aufgebaut wird im Hintergrund
      (`SessionFactory`); nur der Passwortdialog läuft im UI-Thread. Beim Start lädt ein Worker PDFium (`EnsureInitialized`),
      damit das erste Öffnen nicht im UI-Thread auf die native Bibliothek (und deren Virenscan) wartet: Im UI-Test dauerte
      das erste Öffnen nach einem frischen Build vorher 10,5 s bis zum ersten Bild, danach 47 ms. 30 Dateien öffnen sich in
      100–170 ms (alle Tabs sofort da, die Dokumente parallel).
    - **Schließen des Fensters** läuft über `TabManager.CloseWindowAsync` (eine Rückfrage für alle geänderten Dokumente);
      ein laufender Druck ist ein Vorgang seines Dokuments und wird dabei wie Speichern abgefragt. Nach dem Schließen
      eines Tabs sind seine Kacheln, Texte und Miniaturen aus den gemeinsamen Caches entfernt, die PDFium-Dokumente
      geschlossen und die Sitzung per `WeakReference` nicht mehr erreichbar (UI-Test „load“).

63. **Einstellungen (Phase I4).**
    - **Modell in Core:** `AppSettings` (bisher App) liegt jetzt in `PdfViewer.Core.Settings`, damit Standardwerte,
      Dateiformat, Migration und Korrekturen ohne WPF getestet werden (`SettingsTests`). Dafür wanderte die Aufzählung
      `PrintDuplex` nach `PdfViewer.Core.Printing`. Neu: `OpenNewDocumentsIn` („Neuem Tab“/„Neuem Fenster“),
      `RestoreOpenFiles` mit `LastOpenFiles`/`LastActiveFile`, `SettingsPage` (zuletzt gewählter Reiter), Fensterlage
      (`WindowLeft`, `WindowTop`, `WindowWidth`, `WindowHeight`, `WindowMaximized`) und `SettingsVersion` (2).
    - **Datei:** weiterhin `%APPDATA%\PdfViewer\settings.json` (System.Text.Json). `SettingsStore` liest jede ältere
      Datei: fehlende Schlüssel bekommen die Standardwerte, unbekannte werden ignoriert, eine Datei ohne
      `SettingsVersion` gilt als Version 1 und wird beim Laden migriert. Ungültige Werte korrigiert `Normalize`
      (Zahlen auf ihren Bereich begrenzt, unbekannte Aufzählungswerte, Farben, Auswahlen auf den Standard, leere
      Pfade entfernt, Druckernamen ohne Groß-/Kleinschreibung); eine Datei, die kein gültiges JSON-Objekt ist oder
      falsche Typen enthält, ergibt die Standardwerte (im Log vermerkt), nie einen Absturz.
    - **Mehrere Fenster und Instanzen:** Es gibt **eine** `AppSettings`-Instanz pro Prozess (`SettingsService`). Jede
      Änderung (Einstellungsfenster, Werkzeugleiste, Druckdialog, Leisten-Kontextmenü) meldet `NotifyChanged`, und jedes
      Fenster wendet sie sofort an (Scrollgeschwindigkeit, weiches Scrollen, Feldhervorhebung aller seiner Dokumente,
      Miniaturgröße). Geschrieben wird atomar (`AtomicFileWriter`: Temp-Datei, `ReplaceFile`, Wiederholung bei kurz
      gesperrtem Ziel, Aufräumen der `~RF….TMP`-Reste, die ein unterbrochenes `ReplaceFile` hinterlässt). Schreiben
      mehrere Instanzen gleichzeitig, gewinnt die letzte, die Datei ist immer gültig (Test mit sechs parallelen
      Schreibern). Eine zweite Instanz übernimmt Änderungen der ersten erst bei ihrem nächsten Start.
    - **Fenster (`SettingsWindow`, in Code gebaut):** modal, Besitzer ist das Hauptfenster, zentriert, feste Größe
      700 × 580 DIP, Esc oder „Schließen“ schließen. Links die Reiter als Liste (Pfeiltasten, Klick), datengetrieben
      (`Pages`: Schlüssel, Symbol, Inhalt; ein neuer Reiter ist ein Eintrag), rechts Überschrift, Einstellungen und
      „Auf Standard zurücksetzen“ (nur die Einstellungen dieses Reiters, `AppSettings.ResetPage`). Änderungen wirken
      sofort in allen Fenstern, die Datei wird beim Schließen geschrieben. Der zuletzt gewählte Reiter öffnet beim
      nächsten Mal (`SettingsPageSelection`, reine Logik in Core, getestet). Alle Steuerelemente haben Zugriffstasten
      und Namen für Screenreader; Farben sind Systemfarben.
    - **Zuordnung der vorhandenen Einstellungen:**

      | Reiter | Einstellung | Schlüssel |
      |---|---|---|
      | Anzeige | Wenn bereits eine PDF geöffnet ist, neue PDF öffnen in: Neuem Tab (Standard) / Neuem Fenster | `OpenNewDocumentsIn` |
      | Anzeige | Scrollgeschwindigkeit Hauptansicht und Seitenleiste (25–300 %) | `MainScrollSpeedPercent`, `SidebarScrollSpeedPercent` |
      | Anzeige | Weiches Scrollen | `SmoothScrolling` |
      | Anzeige | Formularfelder hervorheben (Standard an) | `HighlightFormFields` |
      | Anzeige | Vorschaugröße der Seitenleiste (Klein, Mittel, Groß) | `ThumbnailSize` |
      | Allgemein | Beim Start die zuletzt geöffneten Dateien wieder öffnen (Standard aus) | `RestoreOpenFiles` |
      | Allgemein | Formular beim Speichern flachklopfen (Standard aus) | `FlattenFormsOnSave` |
      | Allgemein | Hinweis: Druckvoreinstellungen wählt und merkt der Druckdialog | – |
      | — (bleibt, wo sie gewählt wird) | Seitenleiste sichtbar und Breite (F9, Trennlinie), Textmarker-, Stift- und Text-Box-Formate (Werkzeugleiste), Druckeinstellungen und Druckerpräferenzen (Druckdialog), Fensterlage, Liste der offenen Dateien, letzter Reiter | `SidebarVisible`, `SidebarWidth`, `HighlightColor`, `Pen…`, `TextBox…`, `Print…`, `PrinterPreferences`, `Window…`, `LastOpenFiles`, `LastActiveFile`, `SettingsPage` |

      Es wurden keine weiteren Einstellungen erfunden; die Druckeinstellungen im Einstellungsfenster zu wiederholen
      hätte zwei Orte für denselben Wert ergeben. Das bisherige kleine Dialogfenster (`ScrollSettingsDialog`) ist durch
      das Einstellungsfenster ersetzt; das Zahnrad der Werkzeugleiste öffnet ebenfalls das neue Fenster.

64. **Öffnen-Verhalten, Fenster, Kommandozeile, Einzelinstanz (Phase I5).**
    - **Regel (`MainWindow.OpenFilesAsync`):** Datei öffnen (Menü, Strg+O, Button im Leerzustand) erlaubt
      Mehrfachauswahl. Zeigt das Fenster noch kein Dokument, öffnen sich **alle** gewählten Dateien hier als Tabs (bei
      mehreren Dateien im leeren Fenster wäre „die erste hier, der Rest woanders“ überraschend). Sonst gilt die
      Einstellung: „Neuem Tab“ öffnet jede Datei als eigenen Tab, der zuletzt geöffnete wird aktiv; „Neuem Fenster“
      öffnet **ein** neues Fenster mit allen gewählten Dateien als Tabs. Eine in diesem Fenster schon offene Datei
      aktiviert ihren Tab (in einem anderen Fenster darf dieselbe Datei unabhängig offen sein).
    - **Drag & Drop:** PDFs auf der Hauptansicht folgen derselben Regel; Bilder ohne PDF werden ein neues, noch nicht
      gespeichertes Dokument (das erste Bild, die übrigen angehängt). Auf die Tab-Leiste gezogene Dateien werden immer
      Tabs dieses Fensters an der Einfügemarke. Auf die Seitenleiste gezogene PDFs und Bilder werden wie bisher als
      Seiten in das aktive Dokument eingefügt. Nicht unterstützte Dateien werden ignoriert und in der Statusleiste
      genannt.
    - **Fenstermodell: gleicher Prozess** (Empfehlung übernommen). Alle Fenster teilen Caches und deren Limits,
      Einstellungen und die PDFium-Initialisierung; jedes Fenster hat seinen eigenen `TabManager`, Sitzungen sind nicht
      an ein Fenster gebunden (`Detach`/`Add`). Ein eigener Prozess pro Fenster hätte die Caches vervielfacht und
      Tabs zwischen Fenstern unmöglich gemacht. `ShutdownMode.OnLastWindowClose`: Die App endet mit dem letzten Fenster.
      Ein neues Fenster erscheint 30 DIP rechts unterhalb des aktuellen in dessen Größe (würde es den Bildschirm
      verlassen, oben links im Arbeitsbereich). Beim Schließen merkt sich jedes Fenster Position, Größe und
      Maximiert-Zustand; das erste Fenster beim Start übernimmt sie, wenn die Stelle noch auf einem Bildschirm liegt.
    - **Kommandozeile:** `PdfViewer.exe a.pdf b.pdf` („Öffnen mit“, Doppelklick) öffnet die Dateien beim Start als Tabs
      (das Fenster ist leer, also hier).
    - **Zuletzt geöffnete Dateien (I5.6):** Schließt das letzte Fenster, speichert es die Pfade seiner Tabs in
      Tab-Reihenfolge und den aktiven Tab (`LastOpenFiles`, `LastActiveFile`; nur Dateien mit Pfad, keine
      ungespeicherten Änderungen). Ist „Beim Start die zuletzt geöffneten Dateien wieder öffnen“ an und wurden keine
      Dateien übergeben, öffnet der Start sie wieder; nicht mehr vorhandene Dateien werden still übersprungen, der
      aktive Tab wird wieder aktiv. Werden Dateien übergeben, gelten nur diese.
    - **Einzelinstanz (I5.5, `InstanceChannel`):** Ein zweiter Start verbindet sich über eine Named Pipe
      (`PdfViewer.<Domäne>.<Benutzer>.<Sitzung>`, `PipeOptions.CurrentUserOnly`, Verbindung höchstens 0,4 s, Antwort
      höchstens 3 s) mit der laufenden Instanz, übergibt seine Dateien als absolute Pfade und beendet sich. Die laufende
      Instanz öffnet sie im zuletzt benutzten Fenster nach der Einstellung (Tab oder neues Fenster; ein leeres Fenster
      nimmt sie als Tabs) und holt das Fenster nach vorne (der zweite Start erlaubt das mit
      `AllowSetForegroundWindow`). Ein zweiter Start **ohne** Dateien öffnet in der laufenden Instanz ein neues Fenster.
      Antwortet keine Instanz (keine läuft, Zeitüberschreitung, Fehler), öffnet der zweite Start seine Dateien selbst
      als eigener Prozess. Starten zwei Instanzen gleichzeitig, bedient die erste die Pipe, die zweite läuft für sich.
      `PDFVIEWER_MULTI_INSTANCE=1` schaltet das ab. UI-Test und `--selftest` nehmen nicht teil.
    - **Status beim Tabwechsel:** Die Statusleiste zeigt nach einem Wechsel Name, Seitenzahl und „geändert“ des
      aktiven Dokuments statt der letzten Meldung des verlassenen Tabs.
    - **Speichern ohne Fenster:** Der Kern des Speicherns (Zusammensetzen, atomarer Austausch, gespeicherte Datei als
      neue Quelle) liegt in `DocumentSaver` (App, ohne Fenster); das Fenster ergänzt Dialog, Fortschritt und Meldungen.
      So prüfen die Integrationstests „Speichern in Tab A, während Tab B aktiv ist“ ohne Fenster.

65. **Qualität mehrerer Dokumente (Phase I6), Tests und Messungen.** Zuordnung der geforderten Prüfungen:
    (1) zehn PDFs öffnen, durchschalten, schließen → `MultiDocumentTests` (die Beispiel-PDFs aus `samples/`, soweit
    erzeugt, sonst hier gebaute; danach keine offenen PDFium-Dokumente mehr, keine SourceId in den gemeinsamen Caches,
    keine neuen Einträge im Temp-Ordner; eine defekte Datei ergibt eine Meldung und keinen Tab); (2) Speicher → eine
    geschlossene Sitzung ist nach dem GC per `WeakReference` nicht mehr erreichbar (auch mit Ereignis-Handler, gerenderter
    Kachel und geladenem Text), im UI-Test zusätzlich für 30 Sitzungen mit Fenster, Canvas und Leiste; (3) dieselbe Datei
    in zwei Fenstern → zwei Sitzungen ohne gemeinsame SourceId, Änderungen bleiben getrennt, Schließen eines Fensters lässt
    das andere unberührt; (4) Markierung, Seitenreihenfolge und Formularwert in Tab A sind in Tab B nicht sichtbar und
    nach dem Hin- und Zurückwechseln noch da (mit Undo); (5) Speichern in Tab A, während B aktiv ist, macht nur A
    „nicht geändert“ und schreibt die neue Reihenfolge. Die Einzelinstanz-Pipe prüft `InstanceChannelTests` (mit eigenem
    Pipe-Namen, nie gegen eine laufende App). Die Tests laufen in der nicht parallelen Gruppe, weil sie die offenen
    PDFium-Dokumente des Prozesses zählen.

    **Lasttest (UI-Test, 30 Tabs aus gemischten Beispiel-PDFs inkl. `sample-500.pdf`, Debug-Build):**

    | Messgröße | Wert |
    |---|---|
    | 30 Dateien öffnen (alle Tabs sofort da) | 100–240 ms |
    | UI-Zeit pro Tabwechsel (60 Wechsel) | Ø 0,5–1,6 ms, max. 2,8–64 ms (Ausreißer: erster Wechsel zu einem Formular, GC) |
    | Erstes Bild nach dem Wechsel | max. 20–72 ms |
    | Längstes `OnRender` beim Scrollen direkt nach dem Wechsel | 4,4–5,6 ms |
    | Caches nach 60 Wechseln | Kacheln 384,0 von 384 MB, Miniaturen 14,9 von 64 MB, Texte 67 von 500 |
    | Zusätzlicher privater Speicher je Tab (ohne die gemeinsamen Caches) | ca. 7–27 MB (PDF im Speicher, PDFium-Strukturen; schwankt mit Inhalt und Vorgeschichte) |
    | Nach „Alle schließen“ | 0 PDFium-Dokumente, 0 SourceIds im Cache, 0 erreichbare Sitzungen |
    | Zurück zu einem Tab | 0 neu gerenderte Kacheln für das erste Bild, Zustand vollständig wiederhergestellt |

    Das gemeinsame Limit gilt: Der Kachel-Cache bleibt bei 384 MB, egal wie viele Tabs offen sind; inaktive Tabs halten
    nur ihre Quelldokumente (die geöffneten Seiten gibt `ReleaseOpenPages` frei). Hochkontrast und 150/200 % DPI
    stehen in der manuellen Prüfliste (Abschnitt „Mehrere Dokumente“), weil der UI-Test die Systemeinstellung nicht
    umschalten kann.
66. **Waagerechtes Scrollen mit Touchpad, Kipprad und Umschalt+Mausrad (Phase J1).** Anlass: Weit hineingezoomt ließ
    sich das PDF mit zwei Fingern nicht nach links und rechts verschieben.

    **Diagnose** (J1.1): Ein Hook auf die Fensterprozedur des Fensters der Hauptansicht zählt und protokolliert die für
    Gesten relevanten Nachrichten (`WM_MOUSEWHEEL`, `WM_MOUSEHWHEEL`, `WM_POINTER*`, `WM_TOUCH`, `WM_GESTURE`),
    die Hauptansicht zusätzlich ihre WPF-Ereignisse `PreviewMouseWheel`/`MouseWheel`/`Manipulation*` mit dem
    Handled-Zustand (`InputDiagnostics`, im Log mit `PDFVIEWER_INPUT_LOG=1`). Der UI-Test (`UiTest.HorizontalScroll`)
    schickt echte `WM_MOUSEHWHEEL`-Nachrichten (Delta im High-Word, Bildschirmposition im lParam) an das Fenster, wie
    Windows sie für ein Kipprad und für waagerechte Zwei-Finger-Gesten eines Präzisions-Touchpads sendet. Vor der
    Änderung gemessen (300 %, `sample-500.pdf`): Alle 66 Nachrichten kamen in der Fensterprozedur an, keine bewegte die
    Ansicht (0,0 DIP), weder im ersten Tab noch auf einer gedrehten Seite, nach dem Tabwechsel oder in einem neuen
    Fenster. Es kam kein WPF-Ereignis dazu. Umschalt+Mausrad scrollte senkrecht (432 DIP = 3 × 144). Pfeil → bewegte
    nichts, Pos1/Ende bewegten die Ansicht nicht (über den `ScrollViewer`, der bei Pfeiltasten zuerst eine
    Fokusbewegung versucht). Der waagerechte Bereich war korrekt: Breite 3392 DIP, Viewport 774 DIP, Offset 0–2618 DIP,
    Scrollleiste sichtbar; bei 50 % Breite ≤ Viewport, Seite mittig, keine Scrollleiste. Der Zoom-Anker stimmte
    (0,00 DIP Abweichung auch bei 80 % Breite).

    **Ursache:** WPF verarbeitet `WM_MOUSEHWHEEL` (0x020E) nicht. Es gibt kein WPF-Ereignis für das waagerechte Rad,
    der `ScrollViewer` ruft `IScrollInfo.MouseWheelLeft/Right` nie auf, und die Nachricht endet in `DefWindowProc`.
    Präzisions-Touchpads senden für WPF-Fenster keine Pointer- oder Touch-Nachrichten, sondern senkrecht
    `WM_MOUSEWHEEL` (kommt als `MouseWheel` an, daher ging senkrecht alles) und waagerecht `WM_MOUSEHWHEEL`; diagonale
    Gesten abwechselnd beide. Der waagerechte Anteil ging also verloren, nichts wurde fälschlich als „handled“ markiert.

    **Lösung:** `PdfCanvas` hängt sich über `PresentationSource.AddSourceChangedHandler` in die Fensterprozedur seines
    Fensters (`HwndSource.AddHook`, beim Wechsel in ein anderes Fenster umgehängt). Jedes Fenster hat seinen Canvas,
    und der Canvas bleibt beim Tabwechsel derselbe; daher gilt der Hook in neuen Fenstern und nach jedem Tabwechsel.
    Eine `WM_MOUSEHWHEEL` wird nur verarbeitet (und dann als behandelt markiert), wenn die Bildschirmposition aus dem
    lParam über der Hauptansicht oder ihren Scrollleisten liegt: `InputHitTest` am Fenster (dieselben Regeln wie das
    Maus-Routing; `VisualTreeHelper.HitTest` traf die unsichtbare Lade-Ebene über der Ansicht) muss die Ansicht oder
    ein Element in ihr treffen. Über der Seitenleiste oder dem Such-Popup passiert nichts. Die Umrechnung liegt im Core:
    `WheelMessage.Decode` (vorzeichenbehaftetes Delta, Tastenzustand, vorzeichenbehaftete Bildschirmkoordinaten aus den
    unteren 32 Bit; Monitore links/oberhalb haben negative Koordinaten) und `HorizontalScroll` (Bereich, Zentrierung,
    Zoom-Anker, Deltas). Ein Delta wird wie senkrecht proportional umgerechnet (Delta/120 einer Raste, kein
    Mindestschritt, Bruchteile bleiben im Offset erhalten, zehn Touchpad-Deltas ergeben genau eine Raste) mit **derselben
    Rastenweite** (`WheelScrollLines × 16 DIP`, „Eine Seite pro Raste“: 90 % der Viewport-Breite) und demselben
    Geschwindigkeitsfaktor. Dieselbe Rastenweite sorgt dafür, dass diagonale Gesten ihren Winkel behalten; die
    Windows-Einstellung „Zeichen pro Raste“ (`WheelScrollChars`) gilt deshalb bewusst nicht. Die Richtung kommt vom
    System (positiv = nach rechts, Windows wendet die Touchpad-Bildlaufrichtung schon an). Ganze Rasten (Kipprad)
    laufen wie senkrecht weich aus; eine zweite `WheelScroller`-Instanz für X ist unabhängig von der für Y, daher
    stören sich die beiden Anteile diagonaler Gesten nicht.

    **Umschalt+Mausrad** scrollt in der Hauptansicht waagerecht (Rad vom Benutzer weg = nach links, wie in Explorer und
    Browsern). Das bisherige „dreimal so weit“ gilt nur noch in der Seitenleiste, die nicht waagerecht scrollt.
    **Tasten:** Die Hauptansicht verarbeitet ←/→/↑/↓ und Pos1/Ende selbst (`KeyDown`, also nach Werkzeug-, Formular-
    und Text-Box-Kürzeln und nie in einem Editor): ←/→ eine Zeile (48 DIP) waagerecht, ↑/↓ eine Zeile senkrecht,
    Pos1/Ende (mit und ohne Strg) an Anfang und Ende des Dokuments. Mit Umschalt oder Alt bleiben die Tasten beim
    `ScrollViewer`. **Touch-Bildschirm:** Die Manipulation war schon für beide Richtungen eingerichtet
    (`ManipulationModes.Translate`) und bleibt unverändert, Pinch ebenso; Strg+Mausrad ebenso. **Schmaler Inhalt:**
    Ist die Breite höchstens 0,5 DIP größer als der Viewport (`HorizontalScroll.FitTolerance`), gibt es keinen
    waagerechten Bereich; der Inhalt ist mittig, die Scrollleiste verschwindet (`ExtentWidth` = Viewport), Rad, Tasten
    und Touchpad bewegen waagerecht nichts. **Zoom:** Der Punkt unter dem Mauszeiger (bzw. die Viewport-Mitte) bleibt
    stehen (`HorizontalScroll.AnchoredOffset`), am Rand wird begrenzt, passt der Inhalt nach dem Zoom, wird zentriert.
    Nachher gemessen (UI-Test, 9 Zeilen pro Raste, 100 %): Kipprad-Raste 144 DIP, 10 × Delta −12 −144 DIP, diagonal
    20 × (−6 senkrecht, +6 waagerecht) 144/144 DIP, Umschalt+Rad +120 −144 DIP waagerecht und 0 senkrecht, über der
    Leiste 0 DIP, Pfeil → +48 DIP, Ende → Seite 500, Pos1 → Seite 1; gleiche Werte auf der gedrehten Seite in einem
    zweiten Tab, nach dem Tabwechsel und in einem neuen Fenster.
67. **Suche: Popup, Suche beim Tippen, Normalisierung (Phase J2).** Vorher gab es ein Suchfeld mit ▲/▼ und
    Statustext in der Werkzeugleiste (`MainWindow`), die Suche lief über `PdfCanvas.SearchAsync` und
    `TextSearch.SearchDocumentAsync` erst nach Enter, immer ab Seite 1 in Seitenreihenfolge, ohne Trefferlimit; den
    Zustand hielt der Canvas und gab ihn beim Tabwechsel an die Sitzung (`SearchState`). Einen `SearchService` gab es
    nicht. Das Suchfeld ist ersetzt; die Logik liegt jetzt im Core und ist ohne WPF getestet:

    - **`SearchController`** (einer pro Fenster): Popup offen/zu, Text im Feld, Option, zuletzt benutzter Begriff,
      Ergebnisse, Zählertext. **Debounce** 200 ms (`DebounceMilliseconds`, Vorgabe 150–250 ms) über einen
      injizierten `TimeProvider` (BCL; die Tests nutzen eine eigene manuelle Uhr, kein Paket). Feuert der System-Timer
      etwas vor der Fälligkeit, wird für den Rest neu gestellt (im UI-Test so gefunden: ohne das blieb die Suche
      gelegentlich hängen). Jede Eingabe bricht die laufende Suche **sofort** ab (`CancellationTokenSource.Cancel` im
      selben Aufruf); veraltete Ergebnisse, die noch eintreffen, werden verworfen. Unter 2 Zeichen wird nicht gesucht.
      Enter/F3 während der Pause sucht sofort (und springt nur zum ersten Treffer, nicht einen weiter).
    - **`SearchService`** sucht im Hintergrund (Thread-Pool) Seite für Seite in der Reihenfolge Startseite … Ende,
      dann 1 … Startseite − 1, und meldet jede Seite sofort. So wird der erste Treffer **ab der aktuellen
      Scrollposition** zuerst gefunden und sofort angesprungen, auch am Ende eines großen Dokuments. Startseite ist die
      Seite am oberen Rand der Ansicht; deren Treffer, die ganz oberhalb des sichtbaren Bereichs liegen, kommen zyklisch
      zuletzt. `SearchResults` hält die Treffer trotzdem in Dokumentreihenfolge (Zähler „3 von 27“ zählt immer ab
      Dokumentanfang, eingefügte frühere Seiten verschieben die Nummer des aktuellen Treffers, nicht den Treffer).
      Weiter/zurück sind zyklisch. Ergebnisse kommen über den Dispatcher mit Priorität `Background` zurück, also hinter
      Eingabe und Rendern; gemessen: längster Frame beim Scrollen während einer Suche 2,98 ms (ohne Suche 0,64 ms).
    - **Trefferlimit** 10.000 (`SearchService.DefaultMaxHits`): Die Suche hört danach auf, der Zähler zeigt „10.000+“
      (deutsche Zifferngruppierung unabhängig von der Systemkultur). Genau 10.000 Treffer gelten nicht als „+“ (es wird
      ein Treffer mehr gesucht). Gemessen: „en“ in `sample-500.pdf` 10.000+ Treffer in 160–200 ms.
    - **Austauschbare Textquelle** (J2.6): Die Suche fragt nur `ISearchTextSource.GetPageAsync` nach einem
      `SearchablePageText` (normalisierter Text plus Position jedes Zeichens im `PageText`). Heute liefert
      `PageTextSearchSource` ihn aus dem `PageTextCache` der Sitzung bei Bedarf; ein späterer Index (Texte im
      Hintergrund vorbereitet, pro Quellseite gehalten) ersetzt nur diese Klasse.
    - **Normalisierung** (`SearchNormalizer`, für Suchbegriff und Seitentext gleich): Ligaturen ﬀ ﬁ ﬂ ﬃ ﬄ ﬅ ﬆ Ĳ ĳ werden
      zu Buchstaben erweitert (beide Buchstaben zeigen auf das eine Ligaturzeichen, die Markierung deckt die Ligatur),
      jedes Leerzeichen (auch geschützte U+00A0/U+202F/U+2007), Tabulator, Zeilenumbruch und Steuerzeichen sowie Folgen
      davon zählen als ein Leerzeichen, Nullbreitenzeichen fallen weg, ein weiches Trennzeichen liest sich als „-“. Ohne
      „Groß-/Kleinschreibung beachten“ wird jedes Zeichen mit `char.ToLowerInvariant` gefaltet (ein Zeichen zu einem,
      die Positionen bleiben gültig) und ordinal verglichen; vorher war es `CurrentCultureIgnoreCase`. „ß“ und „SS“
      gelten wie vorher als verschieden.
    - **„Hauptstrom“** (J2.5) ist als der durchsuchbare Teil des `PageText` umgesetzt: alles vor `ExcludedStart`, also
      ohne Wasserzeichen, Logos und Duplikate. Gedrehter Randtext und Randbeschriftungen bleiben wie bisher durchsuchbar
      (ein vorhandener Test erwartet „Randnotiz“), aber zwischen zwei Textströmen steht ein Trennzeichen, das nie zu
      einem Suchbegriff passt: Ein Treffer liegt immer in genau einem Strom. Die Rechtecke kommen wie bei der Auswahl
      aus `PageText.GetRangeRects`; `TextSearch.FindInPage` nutzt dieselbe Normalisierung.
    - **Popup** (`MainWindow.Search`): ein eigenes Overlay (kein WPF-`Popup`-Fenster) im Inhaltsbereich, rechtsbündig
      oben, Abstand rechts = Breite der senkrechten Scrollleiste (falls sichtbar) + 8 DIP, angepasst bei Größen- und
      Scrollleistenänderungen; es ist höchstens so breit wie der Inhaltsbereich und bleibt damit im Fenster. Größe und
      DPI folgen dem WPF-Layout in DIP. „Direkt unter der Werkzeugleiste“ heißt: oben im Inhaltsbereich; ist die
      Formular-Hinweisleiste sichtbar, sitzt es darunter, damit deren Schließen-Knopf frei bleibt. Gemessen (UI-Test):
      bei 1000/640/420 DIP Fensterbreite innerhalb des Fensters, links neben der Scrollleiste, unter der Werkzeugleiste.
      Der Such-Button liegt in einer eigenen, rechtsbündigen `ToolBarTray` (die Werkzeugleiste kann keine Elemente
      rechts ausrichten), ohne Überlaufbereich.
    - **Tastatur:** Esc schließt das Popup über einen `PreviewKeyDown`-Handler des Fensters, der vor allen anderen
      registriert ist; er greift überall (auch mit Fokus in der Ansicht, einem Formularfeld oder einer Text-Box) und vor
      Auswahl aufheben, Werkzeug beenden oder dem Abbruch eines Tab-Ziehens. Strg+F bei offenem Popup fokussiert nur und
      markiert den Text. F3/Umschalt+F3 bei geschlossenem Popup öffnen es (der letzte Begriff wird gesucht, der erste
      Treffer ab der Position angesprungen), statt unsichtbar weiterzuspringen. Debug-Overlay bleibt F12,
      Textdiagnose F4.
    - **Zuletzt benutzter Begriff** (pro Fenster): der Text im Feld beim Schließen, wenn er durchsuchbar ist (≥ 2
      Zeichen), sonst der zuletzt gesuchte; ein vor dem Schließen geleertes Feld verliert den Begriff also nicht.
    - **Tabs** (J2.3): Der Begriff gehört dem Fenster, die Treffer der Sitzung. Beim Wechsel gibt `Detach` die Treffer
      des verlassenen Dokuments als `SearchState` (jetzt mit Option und Limit) in dessen Sitzung, `Attach` sucht im neuen
      Dokument. Liegt dort schon eine **vollständige** Suche nach demselben Begriff mit derselben Option, wird sie
      sofort gezeigt (mit ihrem aktuellen Treffer) statt neu gesucht; das Ergebnis ist dasselbe, und der Zustand je Tab
      bleibt erhalten (Entscheidung 59). Ein Tab, der noch lädt, hat keine Sitzung: Das Popup bleibt offen und sucht,
      sobald das Dokument da ist; erst ohne Tabs schließt es. Nach einer Änderung der Seitenliste (Treffer adressieren
      angezeigte Seiten) meldet der Canvas `SearchInvalidated`, und eine offene Suche läuft neu.
    - **Tests:** `SearchNormalizerTests`, `SearchServiceTests` (Reihenfolge, inkrementelle Meldung, Limit, Abbruch,
      Dokumentreihenfolge, aktueller Treffer, Zyklik, Zähler, Zustand) und `SearchControllerTests` (Debounce mit
      manueller Uhr, auch bei zu früh feuerndem Timer, sofortiger Abbruch, veraltete Ergebnisse, inkrementelle Treffer
      mit Sprung, Enter in der Pause, ein Zeichen, „Keine Treffer“, Option, Limit, Schließen/Wiederöffnen mit letztem
      Begriff, Tabwechsel); UI-Test `UiTest.Search`.
68. **Suche: Messung vor der Optimierung (Phase J3.1).** Symptom laut Auftrag: Die erste Suche in einer echten PDF mit
    426 Seiten dauert fast 5 Minuten, danach ist die Suche sofort da. Die echte Datei (`samples/search-large.pdf`) liegt
    nicht im Repository. Deshalb gibt es zwei neue Werkzeuge:

    - **`samples/search-large-synthetic.pdf`** (`New-SamplePdfs.ps1`, durch `samples/*.pdf` in `.gitignore`
      ausgeschlossen): 450 Seiten wie ein Lehrbuch, zwei Spalten im Blocksatz (`Tw`), Absätze mit Einzug, Kapitel- und
      Abschnittsüberschriften in Helvetica-Bold, laufender Kolumnentitel, 1–3 Fußnoten pro Seite in 7,5 pt mit
      hochgestellten Verweisen (`Ts`) im Text, Silbentrennung am Zeilenende, deutsche Wörter mit ä, ö, ü, Ä, Ö, Ü und ß
      (WinAnsi, im Inhaltsstrom als Oktal-Escapes, die Datei bleibt reines ASCII). PDFium zählt im Mittel 4.048
      Zeichen pro Seite (mit den von PDFium erzeugten Leerzeichen und Zeilenumbrüchen).
    - **Messung:** `PdfiumDocument.ProfilePageText` führt die Textextraktion von `GetPageText` Schritt für Schritt aus
      und misst jeden Schritt einzeln (jeder Aufruf pro Zeichen in einem eigenen Durchlauf, damit die Anteile
      vergleichbar sind); `SearchBenchmark` (Pdfium-Projekt, ohne WPF) misst damit alle Seiten und die bisherige erste
      Suche Ende-zu-Ende (Texte über `PageTextCache` mit dem gemeinsamen Speicher der App in den `SearchService`), dieselbe
      Suche während zwei Threads Kacheln rendern (Wartezeit auf `PdfiumLibrary.Sync`), und mit einem Textspeicher, der
      kleiner ist als das Dokument (andere Tabs belegen den gemeinsamen Speicher). Aufruf in der App:
      `PdfViewer.exe --searchbench datei.pdf ausgabeordner [begriff]` schreibt `searchbench.txt`; dort kommt der Text wie in
      der App aus `OcrTextProvider`, Scans mit OCR-Textebene werden also wie beim Anzeigen neu erkannt.

    Gemessen in einem Linux-Container (4 Kerne, Intel Xeon 2,1 GHz, Release, PDFium 157 über PDFiumCore; die Zahlen der
    Entwicklungsmaschine unter Windows können abweichen), Summe über alle Seiten:

    | Schritt | synthetisch, 450 S. | Anteil | `sample-500.pdf` | Anteil |
    |---|---|---|---|---|
    | Seite laden (`FPDF_LoadPage`) | 151 ms | 7,1 % | 112 ms | 4,8 % |
    | Textseite laden (`FPDFText_LoadPage`) | 462 ms | 21,6 % | 497 ms | 21,3 % |
    | Zeichen zählen | 0,2 ms | 0 % | 0,2 ms | 0 % |
    | Unicode + „generiert“ pro Zeichen | 36 ms | 1,7 % | 38 ms | 1,6 % |
    | Zeichenboxen pro Zeichen | 91 ms | 4,2 % | 99 ms | 4,3 % |
    | Winkel + Schriftgröße pro Zeichen | 55 ms | 2,5 % | 60 ms | 2,6 % |
    | Scan-Erkennung (Seitenobjekte) | 34 ms | 1,6 % | 6 ms | 0,3 % |
    | Klassifikation und Zeilenbildung (`PageText`) | 1.168 ms | 54,6 % | 1.348 ms | 57,7 % |
    | Suchtext aufbereiten (`SearchablePageText.Build`) | 140 ms | 6,6 % | 172 ms | 7,3 % |
    | Cache-Einfügen (LRU) | 4 ms | 0,2 % | 4 ms | 0,2 % |
    | **Summe pro Seite** | **4,8 ms** | | **4,7 ms** | |
    | zum Vergleich: ganzer Seitentext in einem Aufruf (`FPDFText_GetText`) | 4,7 ms | – | 4,7 ms | – |
    | Aufrufe pro Zeichen (Interop) | 8,9 Mio., 20 ns je Aufruf | | 10,1 Mio., 20 ns | |
    | bisherige erste Suche („Prüfung“ / „Testdokument“) | 2,07 s, erster Treffer nach 28 ms | | 2,03 s | |
    | dieselbe Suche, während 2 Threads Kacheln rendern | 4,24 s, davon 1,97 s Warten auf die PDFium-Sperre (bis 40 ms je Seite) | | 4,09 s, 1,80 s Warten | |
    | zweite Suche (Texte im Cache) | 146 ms | | 160 ms | |
    | Textspeicher 100 Seiten (andere Tabs belegen ihn) | zweite Suche 1,75 s, alle 450 Seiten neu geladen | | 1,82 s, 500 neu | |

    **Befund:**
    - Mit Text-PDFs lässt sich das Symptom nicht nachstellen: 4,7–4,8 ms pro Seite, also rund 2 s für die erste Suche
      über 450–500 Seiten (4 s, wenn gleichzeitig gescrollt wird), nicht 5 Minuten. 5 Minuten für 426 Seiten sind
      ca. 700 ms pro Seite. Das passt zu **gescannten Seiten mit OCR-Textebene**: Für sie rendert `OcrTextProvider` die
      Seite mit 300 dpi und lässt Windows-OCR laufen (Entscheidung 33), was je Seite eine halbe bis eine Sekunde dauert.
      Ob die echte Datei so ein Scan ist, zeigt `--searchbench` (Zeile „old search“, mittlere Ladezeit pro Seite) oder das
      Log (`ocr …: N words recognized`). Für diesen Fall hilft nur, die Arbeit aus der ersten Suche herauszunehmen
      (Index im Hintergrund nach dem Öffnen, J3.3) und sie beim nächsten Öffnen nicht zu wiederholen (Index-Cache auf der
      Platte, J3.5); schneller wird die OCR selbst dadurch nicht.
    - Der teuerste Schritt bei Text-PDFs ist **nicht** der Interop pro Zeichen (20 ns je Aufruf, zusammen 8,6 %), sondern
      die Klassifikation und Zeilenbildung von `PageText` (55 %). Ein CPU-Profil (`dotnet-trace`, Stichproben) zeigt
      darin rund 40 % in `Array.Sort` mit Vergleichs-Delegaten (`TextLayoutBuilder.BuildRows` und
      `TextClassifier.MarkDuplicates`). Danach kommt PDFiums eigene Textanalyse (`FPDFText_LoadPage`, 22 %), die jeder
      Weg braucht. Ein einziger Aufruf für den ganzen Seitentext spart also höchstens die 8,6 % der Aufrufe pro Zeichen.
    - **Lock-Konkurrenz:** Rendert die Ansicht, wartet eine Textseite im Mittel 4 ms und bis zu 40 ms auf die globale
      PDFium-Sperre; die erste Suche dauert dann doppelt so lange.
    - **Verdrängung:** Der gemeinsame Textspeicher (500 Seiten für alle Tabs, Entscheidung 59) verwirft bei mehreren großen
      Dokumenten Seitentexte, und die nächste Suche lädt sie alle neu (gemessen mit 100 Seiten Platz: 1,75 s statt
      0,15 s). Cache-Einfügen selbst kostet nichts (0,01 ms).
69. **Suche: zweistufiges Textmodell mit Suchindex (Phase J3.2).** Die Suche arbeitet nicht mehr auf `PageText`, sondern
    auf einem **Suchindex** (`SearchIndex`, Core): pro Quellseite nur der normalisierte Suchtext (`SearchablePageText`:
    Text und zu jedem Zeichen seine Leseposition), keine Boxen, keine Zeilengeometrie. `PageText` mit Zeichenboxen bleibt
    die zweite Stufe und wird wie bisher nur für Seiten geladen, die angezeigt, markiert oder angesprungen werden.

    - **Was der Index enthält, und was nicht:** Gefordert war „pro Seite nur der Klartext, ein Aufruf für den ganzen
      Seitentext“. Der Klartext von `FPDFText_GetText` steht aber in Inhaltsreihenfolge und enthält Wasserzeichen,
      doppelt gezeichnete Zeichen (Pseudo-Fett), Text außerhalb der CropBox und gedrehten Randtext mitten im Fließtext.
      Die bisherige Suche sucht in der Lesereihenfolge von `PageText` ohne diese Zeichen (Entscheidung 67). Ein reiner
      Klartext-Index würde auf solchen Seiten andere Treffer liefern; „Treffer identisch zur bisherigen Implementierung“
      hat Vorrang. Der Index entsteht deshalb aus **denselben Rohdaten mit derselben Klassifikation und
      Zeilenbildung**, aber ohne den Rest von `PageText` (Absatzerkennung, Zeilengeometrie für Hit-Tests):
      `PdfiumDocument.GetRawPageText` liefert nur Zeichen, Boxen und Metriken (`RawPageText`, Core),
      `RawPageText.ToSearchText` legt sie aus (`TextLayoutBuilder`) und baut daraus den Suchtext. Das Ergebnis ist
      bitgleich zu `SearchablePageText.Build(PageText)`: geprüft mit SHA-256 über Leseordnung, Zeilen, Ströme,
      Klassifikation, Suchtext und Positionen aller Seiten (beide Drehungen 0° und 90°) von `sample-500.pdf`,
      `search-large-synthetic.pdf`, `watermark.pdf`, `rotated.pdf`, `form.pdf`, `notext.pdf`, einem echten Formular und
      einem echten Scan (heute `form-registration.pdf` und `watermark-scan.pdf`, Entscheidung 126), und mit Unit-Tests
      (`SearchIndexTests`).
    - **Ein Aufruf für die Zeichen:** Die Zeichen kommen jetzt mit einem `FPDFText_GetText` für die ganze Seite statt
      einem `FPDFText_GetUnicode` pro Zeichen. Gemessen an allen Beispieldateien stimmt das Ergebnis Zeichen für Zeichen
      überein, bis auf PDFiums Marke für Trennstriche am Zeilenende (U+0002 einzeln, U+FFFE im Massenaufruf); sie wird
      abgebildet. Liefert der Aufruf nicht genau eine UTF-16-Einheit pro Zeichen (Zeichen außerhalb der BMP), werden die
      Zeichen wie bisher einzeln gelesen. Boxen, Winkel und Schriftgrößen gibt es in PDFium nur pro Zeichen; sie bleiben
      Einzelaufrufe (zusammen 8,6 % der Zeit, Entscheidung 68).
    - **Layout außerhalb der PDFium-Sperre:** `GetPageText` hält die Sperre nur noch für die native Extraktion; die
      Klassifikation und Zeilenbildung (über die Hälfte der Zeit) laufen danach. Das gilt auch für den normalen
      Seitentext der Ansicht und verkürzt die Zeit, in der die Textextraktion das Kachel-Rendering blockiert.
    - **Schnellere Zeilenbildung:** Die drei Sortierungen mit Vergleichs-Delegaten (`BuildRows` zweimal,
      `MarkDuplicates`) sortieren jetzt Schlüssel-Strukturen mit einem Struct-Comparer (`KeySort`); `MarkDuplicates`
      gruppiert zuerst nach Zeichen (primitive Sortierung). Bei Gleichstand beider Schlüssel entscheidet der Index, die
      Ordnung ist also total; vorher war die Reihenfolge gleicher Schlüssel beliebig, das Ergebnis aber davon
      unabhängig (gleiche Zeilenmitte landet in derselben Zeile, bei gleichen Zeichen an gleicher Stelle ist immer das
      spätere das Duplikat). Die Prüfsummen oben sind vorher und nachher gleich. Layout pro Seite 2,6 → 2,2 ms.
    - **Schlüssel:** Quellseite (`PageRef` mit Drehung 0, `SearchIndex.Key`), wie beim Text-Cache. Umsortieren, Drehen,
      Löschen und Annotationen lassen den Index gültig; eingefügte Seiten einer anderen Datei sind neue Schlüssel. Die
      Suche bekommt eine Momentaufnahme der Seitenliste (`IndexSearchSource`) und gibt angezeigte Seitenzahlen zurück
      (`SearchablePageText.ForPage` teilt den Inhalt ohne Kopie). Nach dem Speichern übernimmt die gespeicherte Datei die
      Einträge ungedrehter Seiten (`SearchIndex.Alias`, wie beim Text-Cache); gedrehte Seiten werden neu indiziert, weil
      ihr Text nach dem Speichern andere Seitenkoordinaten hat.
    - **Speicher und Grenze:** ca. 6 Byte pro Zeichen (Text 2, Position 4) plus 2 Byte für den kleingeschriebenen Text
      nach der ersten Suche ohne „Groß-/Kleinschreibung“. Gemessen: 450 Seiten Lehrbuch (1,8 Mio. Zeichen) 13,7 MB,
      also etwa 30 KB pro Seite; zum Vergleich hält der Text-Cache etwa 75 Byte pro Zeichen. Deshalb kein LRU: Der Index
      lebt so lange wie die Sitzung (der Tab), wird beim Schließen mit `Clear` freigegeben und hängt nicht am gemeinsamen
      Textspeicher, den andere Tabs verdrängen können (Entscheidung 68). Obergrenze ist die Dokumentgröße: 1.000 Seiten
      dieser Dichte etwa 30 MB.
    - **Quellen für einen Eintrag:** Liegt der Seitentext schon im Text-Cache (angezeigte Seite), wird der Suchtext
      daraus gebaut (0,3 ms) statt neu extrahiert; jeder für die Ansicht geladene Seitentext füllt auch den Index. Für
      den Index wird eine Seite, die nicht zum Rendern offen ist, nur für die Extraktion geladen und gleich wieder
      geschlossen (`keepPageOpen: false`), damit sie die 8 offenen Seiten der Ansicht nicht verdrängt. Scans mit
      OCR-Textebene bekommen dieselbe OCR wie beim Anzeigen (`OcrTextProvider.Recognize`); dieser teure Text geht
      zusätzlich in den Text-Cache (`PageTextCache.Offer`), damit das Anzeigen ihn nicht noch einmal erkennt.
    - **Zuordnung Klartext ↔ Seitentext:** `PositionAt` (normalisiertes Zeichen → Leseposition), `CharIndexAt`
      (→ Zeichenindex in PDFium-Reihenfolge über die Leseordnung des `PageText`), `IndexOfPosition` (Leseposition →
      erstes normalisiertes Zeichen, Binärsuche; die Positionen fallen nie). Beide Buchstaben einer Ligatur zeigen auf
      die Ligatur, eine Folge von Leerraum auf ihr erstes Zeichen, das Leerzeichen für einen Zeilenumbruch auf das
      letzte Zeichen der Zeile davor (bei PDFiums erzeugtem „\r\n“ auf das „\r“), Zeichen ohne Box gehören zu der
      Zeile, der sie folgen.
    - **Markierungen erst bei Bedarf:** Treffer sind Lesepositionen; ihre Rechtecke berechnet der Canvas nur für
      gezeichnete Seiten (deren Text er ohnehin lädt). Springt die Suche auf einen Treffer, dessen Seitentext noch fehlt,
      zeigt der Canvas sofort die Seite, lädt den Text mit Vorrang und zentriert den Treffer, sobald er da ist (wenn er
      dann noch der aktuelle ist).
    - **Gemessen** (Container wie in Entscheidung 68, `search-large-synthetic.pdf`, „Prüfung“): Index mit einem Worker
      1,54 s (3,4 ms je Seite), Suche im fertigen Index 8 ms; bisher erste Suche 1,88 s, zweite 137 ms. 1.699 Treffer,
      identisch mit der bisherigen Suche (Seite, Start, Ende).
70. **Suche: Index im Hintergrund, Suche auf dem wachsenden Index (Phase J3.3).** Der Index wird nicht erst bei der
    ersten Suche gebaut:

    - **Start:** sobald die erste Kachel des Dokuments gerendert ist (die erste Seite ist zu sehen), spätestens bei der
      ersten Suche (`DocumentSession.StartIndexing`). Ein `SearchIndexBuilder` pro Sitzung arbeitet ab der Seite im
      Blick nach beiden Seiten (f, f+1, f−1, f+2, …, `SearchIndexBuilder.Order`). Springt der Benutzer weit, folgt die
      Reihenfolge der neuen Seite (`Focus`, bei jeder Aktualisierung der Kachelanforderungen); eine Suche, die auf eine
      Seite wartet, zieht sie ebenso vor. Bereits indizierte Seiten (z. B. aus dem Text-Cache) werden übersprungen,
      eingefügte Seiten kommen nach `SetPages` dazu.
    - **Vorrang für Rendern, Scrollen und Zoomen:** Die Worker sind Hintergrund-Threads mit `BelowNormal`-Priorität.
      Vor jeder Seite warten sie am gemeinsamen `RenderPriorityGate` (Core, eines für alle Fenster in
      `ViewerResources`): Weiter geht es erst, wenn kein Dokument Kacheln in der Warteschlange oder in Arbeit hat und
      250 ms lang nicht gescrollt oder gezoomt wurde (`QuietPeriod`; Kachelanforderungen kommen beim Scrollen alle
      30 ms, dazwischen kann der Scheduler kurz leer sein). Geprüft wird alle 40 ms. Die PDFium-Arbeit einer Seite
      dauert 1–2 ms (Entscheidung 68); eine Seite, die beim ersten Scrollen schon läuft, wird fertig, die nächste wartet.
    - **Mehrere Tabs:** Ein verlassener Tab pausiert seinen Index (`Deactivate` → `Pause`), der aktive läuft
      (`Activate` → `Resume`); so bremsen sich mehrere große Dokumente nicht gegenseitig, und das sichtbare ist zuerst
      fertig. Beim Schließen beendet `Dispose` den Builder (laufende Extraktionen sehen ihr Token, danach wird nichts
      mehr eingetragen) und der Index wird geleert.
    - **Suche während der Indexierung:** Die Textquelle der Suche ist der Index (`IIndexedSearchTextSource`).
      `SearchService` durchsucht sofort alle schon indizierten Seiten in Suchreihenfolge, wartet dann auf neue Seiten
      und durchsucht sie, sobald sie im Index sind, bis alle Seiten durch sind. Treffer erscheinen also sofort und werden
      live ergänzt; bisherige Treffer ändern sich dabei nie, es kommen nur neue hinzu. Jede Meldung sagt, wie viele
      Seiten noch auf den Index warten (`SearchPageResult.PagesWaiting`).
    - **Aktueller Treffer:** Seiten kommen jetzt außer der Reihe. Ein Treffer wird erst aktuell (und angesprungen), wenn
      alle Seiten zwischen der Leseposition und ihm durchsucht sind (`SearchResults`, „Frontier“). Sonst würde die
      Ansicht zuerst zu einem späten Treffer springen und dann zurück zu einem früheren. Ohne Index (Seiten in
      Suchreihenfolge) wählt das genau wie vorher.
    - **Anzeige im Popup:** Solange Seiten auf den Index warten, zeigt der Zähler „3 von 27+“ (ohne Index wie bisher
      „3 von 27 …“ während der Suche). Unter der Option steht, solange der Index des aktiven Dokuments nicht fertig ist,
      „Index wird erstellt 143 / 426“ mit einem schmalen Fortschrittsbalken; aktualisiert über ein gebündeltes
      Dispatcher-Update mit Priorität `Background`.
    - **Diagnose:** Das Log schreibt beim Abschluss des Index „search index datei: N pages in X ms (W workers), M MB“
      und nach jeder Suche „search: "begriff" N hits on P pages, first hit after X ms, complete after Y ms“. Das
      Debug-Overlay (F12) hat die Zeile „Index i / n Seiten, MB, läuft/pausiert/fertig nach X ms, Worker“.
71. **Suche: Parallelisierung der Indexierung, PDFium bleibt serialisiert (Phase J3.4).** Vorher geprüft mit einem
    Stresstest (`PdfiumStress`, Integrationstests): mehrere Threads, jeder mit einer eigenen PDFium-Dokumentinstanz aus
    demselben Speicherpuffer, Seiten in zufälliger Reihenfolge, Textextraktion (ein Aufruf für die Zeichen, Boxen,
    Schriftgröße) und Rendern (300 × 400 px) gemischt; jedes Ergebnis wird als Prüfsumme mit einem
    Single-Thread-Referenzlauf verglichen. Gemessen im Linux-Container (PDFium 157, 4 Kerne):

    | Lauf | Ergebnis |
    |---|---|
    | ohne Sperre, 4 Threads, Text + Rendern, `sample-500.pdf` | 3.958 von 4.000 Ergebnissen falsch (leere Texte und Bilder) |
    | ohne Sperre, 4 Threads, Text + Rendern, `search-large-synthetic.pdf`, `watermark.pdf` | Absturz des Prozesses (Segmentation fault) |
    | ohne Sperre, 4 Threads, nur Text | Dokumente lassen sich parallel nicht öffnen, Abbruch in PDFium (`bad_variant_access`), alle Texte falsch |
    | mit einer Sperre um jeden PDFium-Aufruf, 8 Threads, eigene Dokumente | 15.248 Operationen auf drei Dateien, 0 Abweichungen |

    PDFium ist also auch über getrennte Dokumentinstanzen hinweg nicht threadsicher (globaler Zustand: Schrift-Caches,
    Modul-Initialisierung). **Entscheidung:** Alle PDFium-Aufrufe bleiben unter `PdfiumLibrary.Sync`. Parallel laufen nur
    die verwalteten Schritte: Der Index hat bis zu `Environment.ProcessorCount / 2` Worker (höchstens 4,
    `SearchBenchmark.DefaultIndexWorkers`, Umgebungsvariable `PDFVIEWER_INDEX_WORKERS` 1–8). Jeder holt die Rohdaten
    einer Seite unter der Sperre (ca. 1,4 ms) und legt sie danach ohne Sperre aus (Klassifikation, Zeilen, Suchtext,
    ca. 2,5 ms); während ein Worker auslegt, extrahiert der nächste. Gemessen auf 450 Seiten: 1 Worker 1,54 s, 2 Worker
    0,86 s (Faktor 1,8), Treffer identisch. Mehr als die Hälfte der Kerne bringt nichts, weil die serialisierte
    PDFium-Arbeit dann die Grenze ist, und es nähme dem Kachel-Rendering die Sperre öfter weg.
    `PdfiumThreadSafetyTests` prüft die serialisierte Variante bei jedem Testlauf (alle Kerne, eigene Dokumente, 0
    Abweichungen); der Lauf ohne Sperre würde den Testprozess beenden und läuft nur mit `PDFVIEWER_PDFIUM_STRESS=1`.
72. **Suche: Zielvorgabe, Messung nachher, Index auf der Platte (Phase J3.5).** Gemessen mit `SearchBenchmark` im
    Linux-Container aus Entscheidung 68 (4 Kerne, also 2 Index-Worker), Suchbegriff „Prüfung“ bzw. „Testdokument“:

    | Messgröße | vorher | nachher | Faktor |
    |---|---|---|---|
    | `search-large-synthetic.pdf` (450 S.): Text aller Seiten aufbereiten | 2,1 s in der ersten Suche | 0,86–1,1 s Index im Hintergrund nach dem Öffnen | 2–2,4 |
    | dasselbe, während gescrollt/gerendert wird | 3,8–4,2 s | im Programm pausiert der Index (Entscheidung 70); im Dauer-Render-Test 2,0 s | 2 |
    | erste Suche, Index fertig (der Normalfall: 1 s nach dem Öffnen) | 2,1 s (3,8 s beim Scrollen) | 5–13 ms | > 150 |
    | Treffer bereits indizierter Seiten nach dem Tippen | 200 ms Pause + Seite für Seite | 200 ms Pause + < 15 ms | – |
    | jede weitere Suche | 90–145 ms (Texte im Cache, solange nicht verdrängt) | 5–13 ms | 10–20 |
    | wieder geöffnete, unveränderte Datei mit Index auf der Platte | wie erste Suche | 0,25 s Laden, Suche sofort vollständig | – |
    | `sample-500.pdf` (500 S.): erste Suche / Index / Suche im Index | 2,2 s | 1,15 s / 5 ms | 2 / > 400 |
    | Speicher des Index | – | 13,7 MB (450 S.), 15,4 MB (500 S.); auf der Platte 0,8 MB (GZip) | – |
    | Treffer | 1.699 / 490 | identisch (Seite, Start, Ende) | – |

    **Bewertung der Zielvorgabe:** Mindestens Faktor 10 für die erste Suche wird im Normalfall erreicht, weil die Arbeit
    nicht mehr in der Suche steckt: Der Index ist etwa eine Sekunde nach dem Öffnen fertig, die erste Suche dauert dann
    Millisekunden. Der Richtwert „426 Seiten in unter ca. 15 s“ wird mit 1–2 s deutlich unterschritten, „Treffer
    indizierter Seiten innerhalb von ca. 300 ms“ ebenfalls (Pause 200 ms + Suche < 15 ms). Sucht der Benutzer sofort
    nach dem Öffnen, ist die Suche nach etwa 1 s vollständig statt nach 2 s (Faktor 2): Die Untergrenze ist die
    serialisierte PDFium-Arbeit (Seite und Textseite laden, ca. 1,4 ms pro Seite, Entscheidungen 68 und 71); Treffer
    der schon indizierten Seiten erscheinen dabei sofort.

    **Belegter Engpass für die echte Datei:** Die 5 Minuten der echten 426-seitigen Datei lassen sich mit Text-PDFs nicht
    nachstellen (Entscheidung 68: 4,8 ms pro Seite). Ist die Datei ein Scan mit OCR-Textebene, kostet jede Seite das
    Rendern mit 300 dpi und Windows-OCR (eine `OcrEngine`, serialisiert, Entscheidung 33), also ca. 0,5–1 s. Daran ändert
    der Index nichts an der Rechenzeit; er verlagert sie in den Hintergrund (ab der Seite im Blick), zeigt Treffer der
    fertigen Seiten sofort und vermeidet sie mit dem Index auf der Platte beim nächsten Öffnen ganz. Mit zwei Workern
    rendert der eine die nächste Seite, während der andere erkennt. Prüfen lässt sich das mit
    `PdfViewer.exe --searchbench datei.pdf ausgabe` (die Zeilen „old search … avg … ms“ und „index …“ nutzen dieselbe OCR
    wie die App) und im Log (`ocr …`, `search index …`).

    **Index auf der Platte** (`SearchIndexStore`, Einstellung „Suchindex auf der Festplatte zwischenspeichern“ im Reiter
    „Allgemein“, `CacheSearchIndex`, **Standard aus**): Ist der Index eines Dokuments vollständig, wird er für jede
    Quelldatei, deren Seiten alle indiziert sind, nach `%LOCALAPPDATA%\PdfViewer\SearchIndex` geschrieben (atomar, GZip,
    Positionen als Differenzen). Dateiname ist ein SHA-256 aus vollständigem Pfad (ohne Groß-/Kleinschreibung), Größe und
    Änderungszeit der Datei, so wie sie beim Öffnen gelesen wurde; Pfad, Größe und Zeit stehen zusätzlich in der Datei
    und werden beim Laden geprüft, dazu eine Version des Suchtexts (`TextVersion`), damit eine geänderte Normalisierung
    oder Zeilenbildung nie alte Treffer liefert. Beim Öffnen (und beim Einfügen einer Datei) wird ein passender Index im
    Hintergrund geladen; der Builder überspringt diese Seiten. Höchstens 50 Dateien, die am längsten nicht benutzten
    werden gelöscht; eine beschädigte Datei wird ignoriert und gelöscht. Der Hinweis in den Einstellungen sagt, dass die
    Dateien den Text der Dokumente lesbar enthalten (komprimiert, nicht verschlüsselt); Ausschalten löscht alle. Der
    UI-Test nutzt einen eigenen Ordner (`DocumentSession.IndexStoreFolder`) und ändert die Einstellung nur im Speicher.
    Die Einstellung ist ein Wahrheitswert; `AppSettings.Normalize` muss nichts korrigieren (fehlender Schlüssel = aus),
    „Auf Standard zurücksetzen“ im Reiter „Allgemein“ schaltet sie aus.
73. **Suche: Rendern und Scrollen werden nicht gebremst (Phase J3.6).** Was die Suche jetzt auf welchem Thread tut:

    - **Worker (unter Normalpriorität):** Index-Worker (`BelowNormal`) warten vor jeder Seite am `RenderPriorityGate`
      (keine Kacheln offen, 250 ms ohne Scrollen/Zoomen, Entscheidung 70). Sie halten die PDFium-Sperre nur für die
      native Extraktion einer Seite (im Mittel 1,4 ms statt bisher 4,8 ms für Extraktion plus Layout unter der Sperre,
      Entscheidungen 68 und 69); das gilt auch für den Seitentext der Ansicht. Gemessen mit zwei Threads, die wie beim
      schnellen Scrollen Kacheln rendern (512 px, 150 %, je Kachel 4 ms Umwandlung außerhalb der Sperre), während der Index
      ohne Gate gebaut wird: Eine Kachel wartet im Mittel 1,5 ms und höchstens 5,6 ms auf die Sperre (`SearchBenchmark`,
      Zeile „index … while rendering“). In der App kommt das Gate dazu: Solange Kacheln anstehen, beginnt keine neue
      Index-Seite.
    - **UI-Thread:** Nur noch Konstantes oder Lineares in der Seitenzahl, nie PDFium oder Layout: `NoteViewport` bei
      jeder Kachelanforderung (alle 30 ms beim Scrollen; neue Reihenfolge des Index nur, wenn sich die Seite im Blick
      ändert: ein Feld mit n Einträgen, bei 450 Seiten wenige Mikrosekunden), die Fortschrittszeile des Popups
      (gebündelt, Priorität `Background`), das Anlegen der Textquelle einer Suche (Momentaufnahme der Seitenliste, keine
      Kopie). **Neu gebündelt:** Bisher stellte der `SearchController` jede durchsuchte Seite einzeln in den Dispatcher
      und zeichnete jedes Mal neu. Auf dem fertigen Index sind hunderte Seiten in wenigen Millisekunden durchsucht; die
      Seiten kommen jetzt in eine Warteschlange, höchstens ein Dispatcher-Aufruf wartet, und er übernimmt alle bis
      dahin eingetroffenen Seiten mit einem einzigen Neuzeichnen und einer Aktualisierung des Zählers (Test: 200 Seiten
      → höchstens 4 Neuzeichnungen).
    - **Markierungen:** Rechtecke nur für gezeichnete Seiten, deren Seitentext die Ansicht ohnehin lädt (Entscheidung 69).
    - **Messung im Programm:** Der UI-Test (`UiTest.SearchIndex`) misst die längste `OnRender`-Zeit, während 60
      Scroll-Schritte über ein Dokument laufen, dessen Index gerade gebaut wird, und wie viele Seiten in dieser Zeit
      indiziert wurden (erwartet: kaum welche, der Index wartet). Die Messung braucht Windows und WPF und ist in der
      manuellen Prüfliste „Suche: Geschwindigkeit“ eingetragen.
74. **Suche: Tests der Geschwindigkeitsphase (Phase J3.7).** Core (`PdfViewer.Tests`, ohne PDFium):
    `SearchIndexTests` (Suchtext aus Rohzeichen gleich dem aus `PageText` für Fließtext, zwei Spalten, Wasserzeichen,
    Randtext, Pseudo-Fett, Ligaturen und Leerraum, erzeugte Leerzeichen, große Überschrift; Zuordnung Klartextposition ↔
    Leseposition ↔ Zeichenindex für Ligaturen, Leerzeichenfolgen, Zeilenumbrüche mit und ohne PDFiums „\r\n“, Zeichen
    ohne Box; Index pro Quellseite, Alias, Entfernen, Warten auf Änderungen, Textquelle mit umsortierten, gedrehten und
    doppelten Seiten), `SearchIndexBuilderTests` (Reihenfolge ab der aktuellen Seite, Fokuswechsel, bereits indizierte
    und doppelte Seiten, Pause/Fortsetzen, Warten auf das Rendern, Fortschritt, Abbruch durch `Dispose`, fehlerhafte
    Seite, neue Seiten nach Abschluss, mehrere Worker), `SearchOnIndexTests` (Suche auf teilweise fertigem Index:
    indizierte Seiten sofort, Rest live, Ergebnis wächst nur um neue Treffer, Abbruch beim Warten, Limit; aktueller
    Treffer bei Seiten außer der Reihe; Zähler „+“; gebündelte Anzeige; `RenderPriorityGate`), `SearchIndexStoreTests`,
    `SettingsTests`. Integrationstests (echtes PDFium): `SearchIndexRegressionTests` vergleicht auf `sample-500.pdf`,
    `search-large-synthetic.pdf`, `watermark.pdf`, `rotated.pdf` (wo erzeugt), den eingecheckten echten Dateien und einer
    vom Test geschriebenen Lehrbuch-PDF die bisherige Suche (Seitentexte wie vor J3 mit einem `FPDFText_GetUnicode` pro
    Zeichen, `PdfiumDocument.GetPageTextReference`) mit der Suche im Index: Suchtext und Positionen jeder Seite und die
    Treffer (Seite, Start, Ende) von zwölf Begriffen; die Zeiten beider Wege stehen im Testlog, ebenso der Bericht von
    `SearchBenchmark`. `PdfiumThreadSafetyTests` (Entscheidung 71). Im Linux-Container liefen diese Vergleiche über eine
    Konsolenanwendung mit denselben Quelldateien: alle Seiten und alle Begriffe identisch. UI-Test
    (`UiTest.SearchIndex`, `PDFVIEWER_UITEST_ONLY=searchindex`): Zeit bis zum fertigen Index, Suche auf dem fertigen und
    auf dem entstehenden Index (erster Treffer, Zähler, Fortschrittszeile, gleiche Trefferzahl), Scrollen während der
    Indexierung (längster Frame, indizierte Seiten währenddessen), Drehen und Verschieben, Tab schließen während der
    Indexierung, zwei Tabs (der inaktive pausiert), Index auf der Platte in einem Testordner.
75. **Suche: Scans zuerst aus der Textebene der Datei, Index-Anzeige in der Statusleiste (Phase J3.8).** Wunsch nach
    J3: Bis die OCR den Index erstellt hat, soll die Suche schon mit dem Text arbeiten, den die Datei mitbringt; der
    Fortschrittsbalken im Popup soll weg, stattdessen unauffällig „Index wird erstellt“ mit Prozent unten rechts.

    - **Zwei Durchgänge** (`SearchIndexBuilder`): Der erste Durchgang liest jede Seite schnell aus der Datei
      (`DocumentSession.ExtractSearchText`, 2–4 ms je Seite). Ob die App eine Seite neu erkennt, entscheidet wie bisher
      die Scan-Erkennung pro Seite (`IsScanWithTextLayer`: ein Bild über mindestens die halbe Seite und mindestens 90 %
      unsichtbare Textobjekte, und eine installierte OCR-Sprache, Entscheidung 33). Reine Textseiten sind damit
      endgültig. Scan-Seiten bekommen den Text ihrer eingebetteten Textebene als **vorläufigen** Eintrag
      (`SearchIndex.AddProvisional`). Erst wenn keine Seite mehr ganz fehlt, ersetzt der zweite Durchgang die vorläufigen
      Einträge durch den Text mit der Windows-OCR der App (`FinishSearchText`, dieselbe Erkennung wie beim Anzeigen),
      wieder ab der Seite im Blick. Vorher blockierten Scan-Seiten nahe der aktuellen Seite die Worker. Jetzt sind auch
      in gemischten Dokumenten alle Textseiten nach wenigen Sekunden durchsuchbar. Scheitert die OCR einer Seite, wird
      der vorläufige Text endgültig (kein endloses Wiederholen). Reine Text-PDFs merken davon nichts.
    - **Suche:** Vorläufige Seiten werden sofort durchsucht und noch einmal, sobald ihr endgültiger Text da ist; diese
      Meldung ersetzt die Treffer der Seite (`SearchPageResult.Replaces`). Die Suche ist erst fertig, wenn jede Seite in
      ihrem endgültigen Text durchsucht ist. Treffer können sich dabei ändern: Die eingebettete Textebene liest öfter
      falsch („Prufung“), deshalb ergänzt die App sie ja durch eigene OCR. Ein Treffer kann wegfallen, sich verschieben
      oder neu dazukommen.
    - **Aktueller Treffer beim Ersetzen:** Liegt er auf einer anderen Seite, bleibt er derselbe (nur seine Nummer
      verschiebt sich). Liegt er auf der ersetzten Seite, wird der erste neue Treffer an oder nach seiner alten Stelle
      aktuell, sonst der nächste Treffer im Dokument. Die Ansicht springt dabei nicht.
    - **Kennzeichnung:** Solange Treffer aus vorläufigen Texten stammen, zeigt der Zähler „3 von 27 (vorläufig)“ und
      ohne Treffer „Keine Treffer (vorläufig)“, das Feld wird dann nicht rot. Begründung: Die Trefferzahl kann sinken,
      ein angesprungener Treffer kann verschwinden, und ein fehlender Treffer ist noch kein Ergebnis. Ohne Hinweis sähe
      das wie ein Fehler aus.
    - **Markierungen vorläufiger Treffer:** Ihre Positionen beziehen sich auf die Textebene der Datei, nicht auf den
      OCR-Text, den die Ansicht für die Seite lädt. Die Rechtecke kommen deshalb aus einem kleinen eigenen Cache mit
      der Textebene ohne OCR (`DocumentSession.LayerTextCache`, 32 Seiten, nur für sichtbare oder angesprungene Seiten
      mit vorläufigen Treffern). Sobald die Ansicht den OCR-Text einer sichtbaren Seite geladen hat, kommt er auch in den
      Index; die Seite wird endgültig und ihre Treffer werden ersetzt.
    - **Index auf der Platte und Speichern:** Gespeichert wird nur ein Dokument, dessen Seiten alle endgültig sind;
      nach dem Speichern werden nur endgültige Einträge übernommen.
    - **Anzeige:** Die Zeile mit Fortschrittsbalken im Such-Popup (Entscheidung 70) ist entfernt. Rechts in der
      Statusleiste steht, solange der Index des aktiven Dokuments nicht vollständig ist, klein und grau
      „Index wird erstellt 37 %“ (Anteil der Seiten mit endgültigem Text; höchstens 99 %, bei 100 % verschwindet die
      Anzeige). Die Anzeige ist unabhängig vom Popup sichtbar. Ein Tooltip erklärt, dass die Suche schon funktioniert und
      Treffer auf Scans bis zur Texterkennung vorläufig sind. F12 zeigt „endgültig“ und „vorläufig“ getrennt.
    - **Tests:** `ProvisionalIndexTests` (Einträge, beide Durchgänge mit Reihenfolge, Fortschritt, gescheiterte OCR,
      erneute Suche mit Ersetzen, aktueller Treffer beim Ersetzen, Zähler). Mit echtem PDFium unverändert identische
      Treffer (Regressionsvergleich aus Entscheidung 74). Die Windows-OCR selbst lässt sich nur unter Windows prüfen
      (manuelle Prüfliste).
76. **Links lesen (Phase J4.1).** Bestandsaufnahme: Link-Annotationen wurden bisher weder gelesen noch bedient. Sie
    bleiben in der Speicherkopie einer Quelle (übernommen und entfernt werden nur Highlight, Ink und einfache FreeText),
    PDFium zeichnet sie nicht (sie haben meist kein Aussehen), `FPDF_ImportPagesByIndex` kopiert sie beim Speichern mit.
    Die Hit-Test-Reihenfolge der Hauptansicht stand in Entscheidung 45, das Kontextmenü baut `PdfCanvas` beim Öffnen
    je nach Position, die Textquelle folgt dem Muster `IPageTextProvider` → `PageTextCache`.

    - **Core** (`PdfViewer.Core.Links`, ohne PDFium): `PageLink` (Art `Uri` | `Internal` | `Unsupported`, Rechtecke in
      Seitenkoordinaten, Ziel als String, bei internen Links `LinkDestination`), `PageLinks` (Hit-Test),
      `IPageLinkProvider` (Seite → Links, interne Ziele auflösen; nur aus Worker-Threads) und `PageLinkCache` (LRU über
      **64 Quellseiten** pro Dokument, ein Hintergrund-Worker über den `JobScheduler`, dedupliziert, abbrechbar).
      Schlüssel ist wie beim Text die **Quellseite** (`PageRef` mit Drehung 0): Links liegen in Seitenkoordinaten,
      Umsortieren, Drehen oder doppelt gezeigte Seiten behalten den Eintrag, und weil SourceIds prozessweit eindeutig
      sind, sieht kein Tab die Links eines anderen.
    - **Hit-Test im Core statt `FPDF_GetLinkAtPoint`:** Ein PDFium-Aufruf pro Mausbewegung bräuchte die globale Sperre
      auf dem UI-Thread (verboten, Entscheidung 2). Stattdessen werden die Links einer Seite einmal im Hintergrund
      gelesen; der Hit-Test vergleicht nur Rechtecke (Bruchteile einer Mikrosekunde pro Link). Die Ansicht rechnet den
      Mauspunkt über die zentrale `PageTransform` in Seitenkoordinaten um (Zoom, Drehung, CropBox).
      Überlappen sich Links, gewinnt die oberste Annotation (die letzte in Dateireihenfolge), Annotationen vor im Text
      erkannten URLs.
    - **PDFium** (`PdfiumLinks`): Link-Annotationen über die Annotations-API (`FPDFAnnot_GetLink`; der PDFiumCore-Wrapper
      von `FPDFLink_Enumerate` hat keinen brauchbaren Ausgabeparameter für das Link-Handle), Ziel über
      `FPDFLink_GetAction`/`FPDFAction_GetType`: URI → `FPDFAction_GetURIPath` (Bytes; gültiges UTF-8, sonst Latin-1,
      damit die Prüfung die echten Zeichen sieht), GoTo bzw. /Dest → `FPDFAction_GetDest`/`FPDFLink_GetDest` (benannte
      Ziele löst PDFium auf) mit `FPDFDest_GetDestPageIndex` und `FPDFDest_GetLocationInPage`; Launch, GoToR,
      eingebettete Ziele, JavaScript und alles andere sind „nicht unterstützt“. Aktive Fläche sind die /QuadPoints,
      wenn sie innerhalb von /Rect liegen, sonst /Rect (PDF 32000-1, 12.5.6.5). Text-URLs über
      `FPDFLink_LoadWebLinks` mit einem Rechteck pro Zeile. PDFium ergänzt „www.example.com“ zu „http://www.…“; der Link
      behält deshalb den geschriebenen Text, die Prüfung macht daraus https (Entscheidung 77). Alle Rechtecke werden an
      der CropBox abgeschnitten, Links außerhalb fallen weg. Jedes Annotations-, Textseiten- und Weblink-Handle wird im
      `finally` geschlossen, alles unter `PdfiumLibrary.Sync`; die Seite kommt aus dem Seiten-LRU des Dokuments.
    - **Interne Ziele** werden erst beim Klick in Seitenkoordinaten umgerechnet (`ResolveDestination`): Dafür muss die
      Zielseite geladen werden, und ein Inhaltsverzeichnis mit 50 Einträgen soll nicht 50 Seiten parsen, nur weil es
      angezeigt wird.
    - **App:** `DocumentSession.Links` (pro Dokument, beim Schließen entsorgt, beim Tabwechsel abgebrochen, nach dem
      Speichern werden die Einträge der alten Quellen entfernt). Die Ansicht fordert die Links der sichtbaren Seiten im
      gedrosselten Viewport-Update an (`SetWanted`, veraltete Aufträge entfallen beim schnellen Scrollen).
    - Am echten PDFium geprüft (`links.pdf`, Entscheidung 83): genau die erwarteten acht Links auf Seite 1 (vier URI-,
      ein interner, ein Launch-Link, zwei Text-URLs), auf der gedrehten Seite mit CropBox liegt das Rechteck an der
      richtigen Stelle (gedreht, um den CropBox-Ursprung verschoben).
77. **LinkPolicy (Phase J4.2).** Reine Logik im Core (`LinkPolicy.Evaluate` → `LinkCheck`), gilt immer, unabhängig von
    der Einstellung „Vor dem Öffnen von Links nachfragen“. Erlaubt sind **ausschließlich http und https**
    (Groß-/Kleinschreibung egal); alles andere wird weder geöffnet noch nachgefragt. Reihenfolge der Prüfung:

    1. Führende und nachfolgende Leerzeichen, Steuer- und Formatzeichen (Zeilenumbrüche, Tabs, NUL, Nullbreiten-
       Leerzeichen, BOM) werden entfernt. **Im Inneren** wird jedes Steuer-, Format- (Bidi-Überschreibungen, weiches
       Trennzeichen, Nullbreite) und Trennzeichen sowie jedes Leerzeichen außer U+0020 **abgelehnt**, nicht entfernt:
       Browser entfernen Tabs und Zeilenumbrüche in URLs, „java\tscript:“ würde dort zu „javascript:“. Ein normales
       Leerzeichen im Pfad bleibt erlaubt (`Uri` macht daraus %20), im Host lehnt `Uri` es ab.
    2. Länge höchstens **2048 Zeichen** nach dem Kürzen (`LinkPolicy.MaxLength`; Eingaben über 8192 Zeichen werden vor
       jeder weiteren Arbeit abgelehnt). Ein Backslash irgendwo lehnt ab (UNC-Pfade, „http:\\host“, „host\@andere“).
    3. Ein ausdrückliches Schema (RFC 3986: Buchstabe, dann Buchstaben, Ziffern, „+ - .“, dann „:“) ist Pflicht; ein
       einzelner Buchstabe vor „:“ ist ein Laufwerk, kein Schema. Ohne Schema („datei.pdf“, „/etc/passwd“,
       „//server/share“, „C:/…“) wird abgelehnt, bevor `Uri` die Adresse als Dateipfad deuten könnte (unter Windows
       wird „//server/share“ sonst zu einer UNC-`file:`-Uri). Kodiertes „javascript&colon;“ hat kein Schema.
    4. Nach „http:“/„https:“ müssen „//“ und ein Host folgen („http:example.com“, „http:/x“ abgelehnt; „http:///“,
       „https://?x“, „https://@host“ als fehlender Host).
    5. `Uri.TryCreate(…, UriKind.Absolute)`; danach noch einmal: Schema http(s), keine Datei, keine UNC-Uri, Host nicht
       leer und vom Typ DNS, IPv4 oder IPv6 (`-a-.com` ist für `Uri` „Basic“ und wird abgelehnt).
    6. **Warnungen** (nur im Dialog): Benutzerinfo („https://www.bank.de@evil.example“: hervorgehoben wird der echte
       Host evil.example) und internationale Hosts. International heißt: ein Zeichen über U+007F im Host oder ein
       Punycode-Label („xn--“). Angezeigt werden dann beide Formen (Unicode und Punycode), auch für eine in Punycode
       geschriebene Adresse, damit ein kyrillisches „а“ in „аpple.com“ auffällt.

    **„www.“ ohne Schema:** Nur für im Text erkannte URLs (`PageLinkOrigin.Text`) wird „www.…“ zu „https://www.…“
    ergänzt. Eine Link-Annotation mit „www.example.com“ als URI ist eine relative Adresse und wird abgelehnt (so
    verlangt es die Vorgabe, Acrobat würde sie öffnen). **Annahme:** „nur geöffnet, wenn der Benutzer im Dialog die
    endgültige Adresse sieht“ heißt, dass ergänzte Adressen **immer** den Dialog zeigen, auch wenn „Nicht mehr fragen“
    gewählt wurde (`LinkCheck.RequiresConfirmation`). Dasselbe gilt für Adressen mit Warnung: Benutzerinfo und
    verwechselbare Hosts sind typische Phishing-Muster, sie werden nie ungefragt geöffnet.

    Geöffnet und kopiert wird nur `LinkCheck.Address` = `Uri.AbsoluteUri` (Schema und Host klein, Standardport
    entfernt, Sonderzeichen maskiert), nie der Rohstring. Internationale Hosts bleiben darin in Unicode (so liefert es
    .NET 8 wie .NET 10); der Browser wandelt sie selbst um, der Dialog hat beide Formen gezeigt. `LinkCheck.SplitAddress` teilt die
    Adresse für die Hervorhebung in „vor dem Host“, Host, „nach dem Host“ (die Teile ergeben immer genau die Adresse).
    Tests: `LinkPolicyTests` (177 Fälle).
78. **Links bedienen (Phase J4.3).** `PdfCanvas.Links` (Partial), Logik im Core.

    - **Nur im Auswahl-Modus.** Im Textmarker-, Stift-, Radierer- und Textfeld-Modus gibt es keinen Hit-Test auf Links:
      weder Hand noch Tooltip, ein Klick zeichnet bzw. markiert wie bisher. Das Kontextmenü bietet die Link-Einträge
      ebenfalls nur im Auswahl-Modus.
    - **Priorität** (Entscheidung 45 erweitert): Formularfeld > Text-Box > Textmarker/Strich > Link > Text. `ToolPress`
      prüft in dieser Reihenfolge; ein Link wird nur gemerkt, wenn nichts davor den Klick nimmt. Der Cursor folgt
      derselben Reihenfolge (`LinkAt` schließt ausfüllbare Felder, Text-Boxen und Annotationen aus). Ein Textmarker auf
      einem Link gewinnt also: Klick wählt die Markierung.
    - **Klick gegen Ziehen** (`LinkClickTracker`, Core): Ein Druck auf einen Link merkt ihn nur, die Textauswahl beginnt
      wie bisher (Anker am Zeichen). Bewegt sich der Zeiger waagerecht oder senkrecht um mindestens die
      System-Mindestdistanz (`SystemParameters.MinimumHorizontal/VerticalDragDistance`, Regel wie WPF-Drag), wird der
      Link endgültig vergessen, auch wenn der Zeiger zurückkommt; es bleibt eine Textauswahl. Loslassen davor ist ein
      Klick: Ist die Auswahl leer, wird der Link verfolgt. Umschalt+Klick (Auswahl erweitern) und Doppel-/Dreifachklick
      (Wort, Zeile) merken keinen Link. Das Ereignis wird über den Dispatcher nachgereicht, damit der Dialog erst nach
      der Mauseingabe aufgeht.
    - **Erlaubte Links** (`PageLink.CanOpen`: Uri mit erlaubter Adresse; die Prüfung läuft einmal beim Lesen im
      Worker, `PageLink.Check`): Hand-Cursor, nach 400 ms Ruhe ein Tooltip mit der **geprüften** Adresse (nicht dem
      Rohtext), ab 80 Zeichen in der Mitte gekürzt (`LinkText.Shorten`). Der Tooltip ist ein eigenes `ToolTip`-Objekt
      neben dem Mauszeiger, weil der eingebaute Tooltip-Dienst einen wechselnden Inhalt am selben Element nicht neu
      öffnet; er schließt beim Verlassen des Links, beim Scrollen, beim Klick und beim Tabwechsel.
    - **Nicht erlaubte Links** (javascript:, file:, Launch, GoToR, JavaScript-Aktionen, Links ohne Ziel …): kein
      Cursorwechsel, kein Tooltip, kein Kontextmenü-Eintrag; ein Klick zeigt **einmal kurz** (4 s, ein erneuter Klick
      startet die Zeit neu statt Meldungen zu stapeln) „Dieser Linktyp wird aus Sicherheitsgründen nicht geöffnet“.
    - **Kontextmenü** auf einem erlaubten Link: „Link öffnen …“ (derselbe Ablauf wie der Klick, also mit Rückfrage) und
      „Link-Adresse kopieren“ (die geprüfte Adresse `LinkCheck.Address`), darunter die üblichen Einträge. Eine
      bestehende Textauswahl hat wie bisher Vorrang (Rechtsklick ändert die Auswahl nie).
    - Die Links einer Seite, deren Links noch nicht geladen sind, zählen als nicht vorhanden; sie werden angefordert und
      der Cursor wird nach dem Laden aufgefrischt. Seitenänderungen, Tabwechsel und Moduswechsel vergessen einen
      gemerkten Link-Klick.
    - Tests: `LinkInteractionTests` (Klick, Zittern unter der Mindestdistanz, Ziehen in jede Richtung, kein Klick nach
      Zurückkommen, getrennte Achsen, Doppelklick, welche Links reagieren, Tooltip-Text und Kürzung).
79. **Rückfrage vor dem Öffnen (Phase J4.4).** Regeln im Core (`LinkConfirmation`), Dialog `Links/LinkOpenDialog`,
    Öffnen über `Links/ShellLinkLauncher`, Ablauf in `MainWindow.Links`.

    - **Ablauf:** Klick bzw. „Link öffnen …“ → `LinkConfirmation.Decide`: von der Prüfung abgelehnt → kurze
      Statusmeldung, nichts wird gefragt oder geöffnet; Einstellung an **oder** Adresse mit Warnung bzw. aus „www.“
      ergänzt → Dialog; sonst sofort öffnen.
    - **Dialog** „Möchten Sie diesen Link öffnen?“ (modal, in Code gebaut wie die anderen Dialoge): die vollständige
      Adresse in einer schreibgeschützten, markierbaren `RichTextBox` (Strg+C kopiert die Markierung), Host fett auf
      Info-Hintergrund (Systemfarben, also auch im Kontrastdesign lesbar), lange Adressen umbrochen und ab 140 DIP
      scrollbar; darunter die Warnungen aus J4.2 (Benutzerinfo mit dem echten Host, internationaler Host mit Unicode-
      und Punycode-Form, ergänztes „https://“), die Checkbox „Nicht mehr fragen“, „Öffnen“ (Standard-Button, hat den
      Fokus: Enter öffnet) und „Abbrechen“ (Esc, auch Schließen des Fensters).
    - **Checkbox nur bei Bestätigung:** `LinkConfirmation.Resolve` wertet „Nicht mehr fragen“ nur aus, wenn mit
      „Öffnen“ bestätigt wurde; dann wird die Einstellung sofort gespeichert (`SettingsService.Save`) und allen
      Fenstern gemeldet. Abbrechen mit gesetzter Checkbox ändert nichts. Ist die Einstellung schon aus und erscheint
      der Dialog nur wegen einer Warnung, gibt es keine Checkbox (sie hätte keine Wirkung).
    - **Öffnen:** `Process.Start` mit `UseShellExecute = true` auf `LinkCheck.Address` (`Uri.AbsoluteUri`), nie auf dem
      Rohstring. Der Launcher prüft Schema und Freigabe ein zweites Mal, damit kein anderer Aufrufer ein anderes Schema
      an die Shell geben kann. `Win32Exception` (z. B. ERROR_NO_ASSOCIATION 1155: kein Standardbrowser),
      `InvalidOperationException`, `FileNotFoundException` und `PlatformNotSupportedException` werden abgefangen und als
      kurze Meldung „Der Link konnte nicht geöffnet werden.“ gezeigt. Das Log nennt nur Schema und Host.
    - **Testbarkeit:** Der UI-Test ersetzt Launcher (`MainWindow.LinkLauncher`) und Dialog (`MainWindow.AskLink`);
      dort wird nie ein Browser gestartet und kein modales Fenster geöffnet. Die Regeln testet `LinkConfirmationTests`.
80. **Einstellung „Vor dem Öffnen von Links nachfragen“ (Phase J4.5).** `AppSettings.ConfirmBeforeOpeningLinks`,
    Standard **an**, im Einstellungsfenster unter „Allgemein“ → „Links“ mit einem Hinweis, dass nur http(s) geöffnet
    wird und Adressen mit Warnung immer nachgefragt werden. „Auf Standard zurücksetzen“ des Reiters schaltet sie wieder
    ein. **Live auf alle Fenster:** Es gibt keinen Zustand pro Fenster; jeder Klick liest `SettingsService.Current`
    (eine Instanz für alle Fenster), das Häkchen im Einstellungsfenster wirkt also sofort überall, ebenso „Nicht mehr
    fragen“ aus dem Dialog eines anderen Fensters (dort zusätzlich `NotifyChanged` und sofortiges Speichern, weil der
    Dialog keinen Schließen-Zeitpunkt des Einstellungsfensters hat). Wieder eingeschaltet erscheint die Rückfrage beim
    nächsten Klick. **Datei und Migration:** Format-Version 3 (`AppSettings.CurrentVersion`). Fehlt der Schlüssel (Version
    1 und 2), gilt der Standard; zusätzlich setzt `SettingsStore.Migrate` ihn für Dateien vor Version 3 ausdrücklich auf
    „an“, auch wenn eine von Hand bearbeitete Datei etwas anderes enthält: Bis der Benutzer selbst „Nicht mehr fragen“
    wählt, öffnet sich kein Link ohne Rückfrage. Ein bool hat keinen ungültigen Wert; `Normalize` braucht keine Korrektur
    (vermerkt im Code). Die Prüfung nach J4.2 gilt unabhängig von der Einstellung immer. Tests: `SettingsTests`
    (Standard, Rundreise, Migration von Version 1 und 2, Version 3 mit „aus“, Wiedereinschalten, Zurücksetzen).
81. **Links beim Speichern (Phase J4.6).** Am echten PDFium mit `links.pdf` geprüft (`LinkSaveTests`):
    `FPDF_ImportPagesByIndex` kopiert Link-Annotationen mit ihrer Seite. **URI-Links** (und Launch-Links, die nie
    geöffnet werden) bleiben in jedem Fall erhalten: Speichern, Speichern unter, Umsortieren, Drehen (das Rechteck dreht
    mit der Seite, weil es in Benutzerkoordinaten steht), Extrahieren, Hinausziehen, Duplikate, mehrere Quellen; ebenso
    die nur im Text stehenden URLs (sie sind Text). **Interne Links** (/Dest oder GoTo auf eine Seite): PDFium ersetzt
    beim Import einen Verweis auf eine Seite durch `null`, wenn diese Seite im selben Aufruf **noch nicht** importiert
    wurde (die Seitenzuordnung gilt nur für bereits kopierte Seiten); benannte Ziele gehen mit dem Namensbaum des
    Katalogs verloren. Zwei Maßnahmen:

    - **Vollständiges Dokument aus der Arbeitskopie:** Enthält die Liste alle Seiten genau einer Quelle ohne Formular je
      einmal (der übliche Fall „bearbeiten und speichern“, auch umsortiert und gedreht), schreibt `PdfiumAssembler` aus
      einer Arbeitskopie dieser Datei (derselbe Weg wie für ausfüllbare Formulare, Entscheidung 43): Seiten nur
      umsortieren (`FPDF_MovePages` behält die Objekte, interne Links zeigen danach auf die richtige, verschobene Seite),
      drehen, Annotationen ersetzen. Alle Links bleiben, auch benannte Ziele, dazu Lesezeichen und Metadaten. Teilmengen
      nutzen diesen Weg bewusst **nicht**: Eine Arbeitskopie trüge Anhänge, Dokument-JavaScript und Lesezeichen der
      ganzen Datei in einen Auszug. Geprüft: Gelöschte Seiten einer Arbeitskopie landen nicht in der gespeicherten
      Datei (PDFium schreibt nur erreichbare Objekte).
    - **Importreihenfolge:** Beim Zusammensetzen wird jede Quelle in **absteigender** Seitenreihenfolge importiert und
      danach umsortiert. Verweise auf **spätere** Seiten (Inhaltsverzeichnis, Literaturverweise, Fußnoten am Ende) bleiben
      dadurch erhalten, Verweise auf frühere Seiten („zurück zum Inhalt“) gehen beim Extrahieren, Einfügen anderer
      Dateien, Löschen oder Duplizieren verloren. Vorher war es umgekehrt; vorwärts gerichtete Verweise sind in
      typischen Dokumenten (Word-Inhaltsverzeichnisse, LaTeX-Querverweise auf Literatur) häufiger. Einen vollständigen
      Erhalt erlaubt PDFium nicht: Es gibt keine Funktion, das Ziel einer Link-Annotation zu setzen, und ein zweiter
      Import im selben Aufruf löst die Zyklen (A → B → A) nicht. Ein verlorener interner Link bleibt als Annotation ohne
      Ziel stehen (Fläche ohne Wirkung, „nicht unterstützt“).

    Formularfelder sind davon unberührt (Entscheidung 43); beim Einbrennen bleiben Links Annotationen. Tests:
    `LinkSaveTests` (ganzes Dokument, umsortiert und gedreht mit richtigem Ziel und gedrehtem Rechteck, Teilmengen,
    zwei Quellen mit Duplikaten, Links neben geschriebenen Annotationen, zweimal speichern ohne doppelte Links, Wahl
    des Speicherwegs). Die bestehenden Speichertests (Annotationen, Text-Boxen, Drehung, Formulare) laufen mit dem
    neuen Weg unverändert grün.
82. **Interne Sprungziele und Zurück (Phase J4.7, optional, umgesetzt).** Interne Links (/Dest oder GoTo-Aktion,
    auch benannte Ziele, die PDFium auflöst) reagieren im Auswahl-Modus wie erlaubte Links (Hand, Tooltip „Seite n“,
    Klick ohne Ziehen), aber **ohne Rückfrage**: Es verlässt nichts das Programm.

    - **Ziel in der angezeigten Seitenliste** (`LinkNavigation`, Core): Das Ziel ist eine Seite der Quelle, auf der
      der Link steht. Gesucht wird sie über ihre `PageRef` (Quelle und Quellseite), nicht über die Seitenzahl, daher
      stimmt der Sprung nach Umsortieren, Drehen und Einfügen; bei doppelt vorhandenen Seiten wird die nächstgelegene
      Kopie genommen (bei gleichem Abstand die spätere). Ist die Zielseite gelöscht, zeigt der Link weder Hand noch
      Tooltip, ein Klick meldet „Die Zielseite dieses Links ist nicht mehr im Dokument“.
    - **Position:** Die Zielkoordinaten (/XYZ links/oben, /FitH oben, /FitV links) rechnet `ResolveDestination` im
      Hintergrund unter der PDFium-Sperre in Seitenkoordinaten um (Zielseite laden, Seitenmatrix; bei /Rotate 90/270
      tauschen x und y ihre Rolle), die Ansicht bildet sie über `PageTransform` ab (Zoom, Benutzerdrehung). Der Punkt
      kommt mit 12 DIP Abstand an den oberen Rand; waagerecht wird nur gescrollt, wenn er außerhalb der sichtbaren Breite
      liegt. Ziele ohne Position (/Fit) springen an den Seitenanfang. Der Zoom bleibt (das Zoom-Feld von /XYZ wird
      bewusst ignoriert, wie in Browsern). Wechselt der Tab oder die Seitenliste, während das Ziel berechnet wird,
      entfällt der Sprung.
    - **Zurück-Navigation** (`NavigationHistory`, Core, pro Sitzung also pro Tab): Vor jedem Sprung wird die Stelle
      gemerkt (Quellseite, Abstand vom Seitenanfang in Punkt, waagerechter Offset; zoomunabhängig). **Alt+←** kehrt
      zurück, **Alt+→** geht wieder vor, ebenso die Maustasten „Zurück“/„Vorwärts“ über der Ansicht; ein neuer Sprung
      löscht die Vorwärts-Liste (wie im Browser). Höchstens 50 Stellen; Stellen auf gelöschten Seiten werden
      übersprungen. Die Tasten laufen über das bubbelnde `KeyDown` des Fensters, ein Editor, der sie selbst braucht,
      behält sie.
    - Kontextmenü auf einem internen Link: „Zu Seite n springen“. Tests: `LinkNavigationTests` (Ziel nach Umsortieren
      und in der eigenen Quelle, gelöschte und doppelte Seiten, Zurück/Vor wie im Browser, übersprungene Stellen,
      Begrenzung), Integrationstest der Zielumrechnung in `LinkProviderTests`.
83. **Tests für Links (Phase J4.8).** Zuordnung der geforderten Prüfungen:

    | Geforderte Prüfung | Test |
    |---|---|
    | LinkPolicy: erlaubte Fälle in jeder Schreibweise, alle abgelehnten Schemata, Leer-/Steuerzeichen, Zeilenumbrüche, Nullzeichen, Backslashes, UNC, „javascript:“ mit Tricks („java\tscript:“, führende Leerzeichen, BOM, Nullbreite, Bidi), fehlender Host, „http:///“, Benutzerinfo, IDN und Punycode (auch Homograph), sehr lange URLs, www-Normalisierung | `LinkPolicyTests` (177 Fälle) |
    | Hit-Test von Link-Rechtecken bei Drehung 0/90/180/270 und CropBox, Zoom, Toleranz, Überlappung | `PageLinkTests`; mit echtem PDFium `LinkProviderTests.Rotated_page_with_crop_box_puts_the_link_on_its_words` |
    | Klick gegen Ziehen | `LinkInteractionTests` (Core); UI-Test „links“ (Ziehen vom Link markiert Text) |
    | Rückfragelogik (Checkbox nur bei Bestätigung wirksam) | `LinkConfirmationTests`; UI-Test „links“ mit aufgezeichneten Antworten |
    | Einstellung, Migration | `SettingsTests` |
    | `links.pdf`: Provider liefert genau die erwarteten Links, Policy lässt genau http und https durch | `LinkProviderTests` (über `LinkPdf`, dieselben Bytes wie `New-SamplePdfs.ps1`; liegt `samples/links.pdf` vor, wird sie byteweise verglichen) |
    | Speichern, Zusammensetzen, Umsortieren, Drehen, Exportieren | `LinkSaveTests` |
    | Cache (lazy, Schlüssel Quellseite, LRU, Abbruch) | `PageLinkTests`, `LinkProviderTests.Link_cache_over_pdfium_…` |
    | Interne Sprünge, Zurück | `LinkNavigationTests`, UI-Test „links“ |

    `links.pdf` ist reines ASCII (PDF 1.7, klassische XRef-Tabelle): Seite 1 mit URI-Annotationen auf http, https (Schema
    in Großbuchstaben), javascript: und file:, einem internen Link (/Dest), einem Launch-Link und zwei URLs nur im Text
    (`https://…`, `www.…`); Seite 2 mit dem Sprungziel und einem GoTo zurück; Seite 3 mit /Rotate 90 und einer CropBox,
    die nicht bei 0/0 beginnt. `New-SamplePdfs.ps1` und `LinkPdf` erzeugen dieselben Bytes (mit PowerShell 7 geprüft).
    **Umgebung dieser Phase:** Gebaut wurde unter Linux mit dem .NET SDK 10 und `EnableWindowsTargeting` (0 Warnungen,
    gleiche Analyzer wie unter Windows). Die Core-Tests liefen dort (alle neuen grün; vorhandene Tests mit Windows-Pfaden
    wie `C:\docs\a.pdf` schlagen unter Linux erwartungsgemäß fehl). Die PDFium-Integrationstests ohne WPF (Annotationen,
    Text-Boxen, Drehung, Formulare, Links, nach dem Zusammenführen mit J3 auch Suchindex und PDFium-Stresstest: 89
    Tests) liefen gegen das echte PDFium (Linux-Build desselben Pakets) in einem Hilfsprojekt grün, bis auf
    dem Formulartest auf dem damals eingecheckten echten Formular, das dort nicht gefunden wurde (das Hilfsprojekt liegt außerhalb des
    Repositorys). Nicht ausgeführt werden konnten hier: die WPF-, OCR- und Druck-Integrationstests und
    `Run-UiTest.ps1`; das UI-Szenario „links“ ist geschrieben und baut, muss aber unter Windows laufen.
84. **Tabs umsortieren per Drag & Drop (Phase J5.1).** Bestandsaufnahme: `TabStrip` verschob einen gezogenen Tab
    bisher **live** im Modell (`TabManager.Move` bei jedem Platzwechsel, der Platz unter dem Mauszeiger), ohne dass der
    Tab der Maus folgte und ohne Animation; Esc wurde nur erkannt, wenn ein Tab-Kopf den Tastaturfokus hatte. Sitzungen
    waren schon vom Fenster entkoppelt (`Detach`/`Add`, Entscheidung 60), Caches und Scheduler gemeinsam bzw. pro
    Sitzung (Entscheidung 59); daran ändert J5 nichts.
    - **Logik im Core:** `TabDragController` (Zustände `Idle`, `Pressed`, `Reordering`, `Cancelled`; Erweiterung um
      Herausziehen in J5.2/J5.3) bekommt Zeigerposition und Geometrie der Leiste (`TabBarGeometry`: Fensterrahmen,
      Leiste, ein Rechteck pro Tab, Skalierung) in **physischen Bildschirmpixeln** und entscheidet. Ein Druck wird erst
      nach der System-Mindestdistanz (`SystemParameters.MinimumHorizontalDragDistance`, in DIP, mit der Skalierung der
      Leiste umgerechnet) in einer der beiden Richtungen zum Ziehen; vorher ist es ein Klick (der Tab wird wie bisher
      beim Drücken aktiv).
    - **Zielposition:** Der gezogene Tab behält den Punkt, an dem er gefasst wurde, unter dem Zeiger, nur waagerecht
      und begrenzt auf den Bereich der Tabs (nicht über den ersten hinaus nach links, nicht über den letzten hinaus nach
      rechts). Ziel ist der Platz, dessen Mittelpunkt der Mitte des gezogenen Tabs am nächsten liegt. Bei gleich breiten
      Tabs heißt das: Zwei Tabs tauschen, sobald sie sich zur Hälfte überdecken, in beide Richtungen gleich (wie in
      Chrome). Annahme: Der reine Mauszeiger als Bezugspunkt hätte bei einem am Rand gefassten Tab erst getauscht, wenn
      er den Nachbarn fast ganz verdeckt.
    - **Anzeige:** Das Modell ändert sich erst beim Loslassen (genau ein `TabManager.Move`, ein `TabsChanged`). Während
      des Ziehens verschiebt `TabStrip.Drag` nur `RenderTransform`s: Der gezogene Kopf folgt ohne Verzögerung und liegt
      über den Nachbarn (Z-Index), die Köpfe zwischen altem und neuem Platz gleiten in 150 ms (Ease-out) um einen Platz
      zur Seite, bei einem Richtungswechsel vom gerade gezeichneten Wert aus (kein Springen). Beim Loslassen werden die
      anderen ohne sichtbaren Sprung auf ihre neuen Plätze gesetzt, der gezogene Kopf gleitet von der Stelle, an der er
      gezeichnet war, in seinen Platz. **Esc** (über `InputManager.PreProcessInput`, also vor jedem anderen Handler,
      auch vor dem Esc des Such-Popups und unabhängig vom Tastaturfokus) lässt alle zurückgleiten; die Reihenfolge war
      nie geändert. Der Rest der Geste (Bewegungen bis zum Loslassen) wird ignoriert. Der aktive Tab bleibt aktiv.
    - **Mausfang:** ab Beginn des Ziehens auf der Leiste (`CaptureMouse`); geht er verloren (Alt+Tab, Dialog), gilt das
      wie Loslassen an der aktuellen Stelle. Fängt die Leiste nicht schon beim Drücken, bleiben Klick, Mittelklick und
      Kontextmenü unverändert.
    - **Überlauf:** Am linken und rechten Ende einer scrollenden Leiste (24 DIP) scrollt sie mit, auch wenn der Zeiger
      ruht (Zeitgeber, 40 ms); zuerst wird gescrollt, dann die Geometrie gelesen, damit der Tab unter dem Zeiger bleibt.
    - **Tests:** `TabDragControllerTests` (Klick, Mindestdistanz bei 100 und 150 %, Ziel in beide Richtungen mit
      Grenzen und Halb-Überdeckung, gefasster Punkt, Begrenzung, gescrollte Leiste, einzelner Tab, Esc, verschwundener
      Tab), UI-Szenario „tabdrag“ (synthetische Zeigerpositionen über denselben Code, Screenshot
      `35-tabdrag-reorder.png`).
85. **Tab herausziehen, in ein anderes Fenster einfügen (Phase J5.2).**
    - **Fenstermodell (unverändert, jetzt genutzt):** ein Prozess, jedes Fenster mit eigenem `TabManager`, Canvas und
      Seitenleiste; Caches, Render-Vorrang (`RenderGate`), Einstellungen und PDFium-Sperre bleiben global. Eine Sitzung
      wechselt das Fenster über `TabManager.Detach` (dort) und das neue `TabManager.Attach(session, index)` (hier):
      Für das abgebende Fenster ist das ein Tabwechsel (Ansichtszustand, Textauswahl, Leiste und Suchtreffer in die
      Sitzung, ihre Kachel-, Miniatur-, Text- und Link-Aufträge abgebrochen, der Index pausiert, offene PDFium-Seiten
      im Hintergrund freigegeben), für das aufnehmende einer in die andere Richtung (Zustand wiederhergestellt, die
      sichtbaren Kacheln kommen aus dem gemeinsamen Cache, der Index läuft weiter). Damit wird nichts geöffnet,
      gespeichert, entsorgt oder doppelt gerendert, und kein Auftrag einer Sitzung arbeitet für ein Fenster, das sie
      nicht mehr zeigt (alle Ereignis-Abos der Ansicht sind beim Tabwechsel symmetrisch). Seitenliste, Annotationen,
      Formularwerte, Undo-Stapel und Dirty-Flag liegen ohnehin in der Sitzung.
    - **Abreißen:** Zieht man den Tab mehr als 32 DIP (`TabDragController.DetachDistance`, mit der Skalierung der
      Leiste in Pixel umgerechnet) über oder unter die Leiste oder seitlich aus dem Fenster, entsteht ein neues Fenster
      in der Größe des Quellfensters (bei maximiertem Quellfenster die wiederhergestellte Größe, `RestoreBounds`), ohne
      Aktivierung (das Quellfenster behält Mausfang und Tastatur für Esc); die Sitzung zieht hinein, das Quellfenster
      aktiviert den rechten Nachbarn, sonst den linken. Das Fenster steht schon an der richtigen Stelle, bevor es
      sichtbar wird (`SourceInitialized`, geschätzter Griffpunkt aus dem Quellfenster), und wird nach dem ersten Layout
      exakt so gelegt, dass der gefasste Punkt des Tab-Kopfs unter dem Zeiger liegt (waagerecht an derselben relativen
      Stelle des Tabs, der im neuen Fenster breiter sein kann).
    - **Einziger Tab eines Fensters:** Es entsteht kein weiteres Fenster; nach der Mindestdistanz folgt das Fenster
      selbst dem Zeiger (kein leeres Fenster bleibt zurück). Ein maximiertes Fenster wird dabei zuerst
      wiederhergestellt (wie in Chrome). Esc legt es exakt zurück (Position und Größe per `SetWindowPos`, ein
      maximiertes über `SetWindowPlacement` wieder maximiert auf seinem Monitor).
    - **Mitziehen – gewählte Umsetzung:** eigener Drag-Controller mit Mausfang auf der Quellleiste; jede Mausbewegung
      liest `GetCursorPos` (physische Pixel) und setzt das Fenster mit `SetWindowPos` (ohne Größe, ohne Z-Reihenfolge,
      ohne Aktivierung) unter den Zeiger. Begründung: Ein Code-Pfad für Umsortieren, Abreißen, Einfügen, Rückkehr und
      Esc; Esc und das Ziel unter dem Zeiger sind vollständig unter eigener Kontrolle; skriptbar (UI-Test). Das
      Verschieben ist flüssig, weil DWM die schon gezeichnete Fläche nur versetzt (kein Neuzeichnen).
      **Alternativen:** (a) die native Verschiebeschleife (`WM_NCLBUTTONDOWN`/`HTCAPTION` oder `SC_MOVE`, wie
      `Window.DragMove`) mit Hook auf `WM_MOVING`/`WM_EXITSIZEMOVE`: bringt Aero Snap, ist aber modal, setzt das Fenster
      bei Esc selbst zurück (Abbruch und Loslassen sind danach kaum zu unterscheiden), braucht für die Rückkehr in eine
      Leiste das Beenden der Schleife mitten im Zug und lässt sich nicht skripten; (b) ein halbtransparentes Vorschaubild
      (wie `DragPreviewWindow` beim Seiten-Ziehen), das erst beim Loslassen das Fenster erzeugt: als Rückfall
      vorgesehen, falls das Mitziehen ruckelt – nicht nötig, das echte Fenster folgt ohne Verzögerung. Zum Ziehen auf
      Aero-Snap-Kanten ist die native Schleife die einzige Möglichkeit; das bleibt bewusst aus (siehe „Bekannte
      Einschränkungen“).
    - **Mehrere Monitore, PerMonitorV2:** Alle Koordinaten der Geste sind physische Bildschirmpixel (`GetCursorPos`,
      `PointToScreen`, `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)` für den sichtbaren Rahmen, `GetWindowRect` für
      `SetWindowPos`), nie WPF-`Left`/`Top`, deren DIP vom Monitor abhängen. Der Griffpunkt wird in DIP des gezogenen
      Fensters gehalten und bei jeder Bewegung mit dessen aktueller Skalierung (`GetDpiForWindow`) umgerechnet. Wechselt
      das Fenster dabei auf einen Monitor mit anderer Skalierung, skaliert Windows es während `SetWindowPos`
      (`WM_DPICHANGED`, WPF übernimmt das vorgeschlagene Rechteck); dann wird es im selben Schritt noch einmal mit der
      neuen Skalierung gelegt, so bleibt der gefasste Punkt unter dem Zeiger. Die Titelleiste bleibt beim Ziehen im
      Arbeitsbereich des Monitors unter dem Zeiger; nach dem Loslassen hält `TabWindowPlacement.KeepVisible` das Fenster
      im sichtbaren Bereich (mindestens 120 DIP waagerecht, Titelleiste senkrecht).
    - **Ziel unter dem Zeiger, Z-Reihenfolge:** `EnumWindows` liefert die Fenster von oben nach unten; berücksichtigt
      werden sichtbare, nicht minimierte, nicht „cloaked“ (andere virtuelle Desktops) und nicht klick-durchlässige
      Fenster (geschichtet und transparent, z. B. Vorschaubilder), deren sichtbarer Rahmen den Zeiger enthält. Der
      Controller nimmt davon das oberste, das nicht das gezogene Fenster ist: Ist es ein Fenster dieser App, das gerade
      Tabs annimmt (nicht beim Schließen, nicht minimiert, nicht durch einen modalen Dialog gesperrt), und liegt der
      Zeiger über seiner Tab-Leiste, zeigt diese die Einfügemarke (`Merging`, Einfügeposition = Zahl der Tab-Mitten
      links vom Zeiger); ein fremdes Fenster darüber verdeckt die Leiste. Das gilt auch für die eigene Quellleiste
      (Rückkehr).
    - **Loslassen:** über einer Leiste wird die Sitzung dort an der Marke eingefügt und aktiv, das Zielfenster
      aktiviert, das Fenster, das sie trug, schließt sich, wenn es leer ist (`CloseAfterLastTabLeft`: ohne Rückfrage,
      ohne Fensterlage und Dateiliste zu merken); anderswo bleibt das neue Fenster dort und wird aktiv. **Esc** bricht ab:
      Der Tab kehrt an seine ursprüngliche Stelle im Quellfenster zurück, das temporäre Fenster schließt sich. Verliert
      die Leiste den Mausfang (Alt+Tab, Dialog), gilt das wie Loslassen.
    - **Gleicher Pfad im Ziel:** Ist dieselbe Datei im Zielfenster schon offen, wird trotzdem eingefügt (zwei
      unabhängige Sitzungen); die Duplikatprüfung gilt nur beim Öffnen einer Datei (`Attach` prüft nicht).
    - **Speichern, Export, Drucken:** Läuft einer davon in der Sitzung (`IsBusy`), ist Herausziehen gesperrt, nur
      Umsortieren geht (`TabManager.CanDetach`). Erst wenn man wirklich herauszieht, erscheint einmal pro Geste der
      Hinweis in der Statusleiste („… wird gerade gespeichert – der Tab lässt sich erst danach in ein eigenes Fenster
      ziehen.“). Begründung: Fortschritt, Abbrechen-Knopf und Druckauftrag gehören dem Fenster, in dem sie laufen; ein
      ladender Tab hat noch keine Sitzung.
    - **Suche:** Das neue Fenster übernimmt Begriff, Groß-/Kleinschreibung und „offen“ des Quellfensters
      (`SearchController.CopyQueryFrom`), also zeigt es die behaltenen Treffer der Sitzung (Zähler, aktueller Treffer)
      sofort, ohne zu suchen. Das Popup selbst wird erst nach dem Loslassen sichtbar: Ein Fenster mit sichtbarem Popup
      erschien in der Messung in rund 130 ms statt 40 ms (Textfeld und Schatten-Effekt beim ersten Anzeigen), was das
      Fenster genau im Moment des Abreißens anhalten würde. Beim Einfügen in ein anderes Fenster gelten dessen Begriff
      und Popup (die Suchtreffer bleiben in der Sitzung und erscheinen, sobald derselbe Begriff gesucht wird).
    - **Ende der Anwendung:** unverändert `ShutdownMode.OnLastWindowClose`; beim Einfügen besteht das Zielfenster immer,
      bevor das leere Fenster schließt.
    - **Messung (UI-Test „tabdrag“, Fenster außerhalb des Bildschirms, Debug und Release):** neues Fenster anlegen,
      zeigen und die Sitzung anhängen 130–630 ms, davon `Window.Show` 120–560 ms (Fensterhandle und Render-Ziel warten
      auf den Render-Thread, der außerhalb des Bildschirms ohne Grafikkarte zeichnet), Verlassen des Quellfensters
      2–56 ms, Anhängen und Layout 9–25 ms. Ein Hauptfenster ohne Popup erscheint bei ruhendem Render-Thread in 32–42
      ms (Messung im selben Lauf). Danach kostet jede Bewegung nur `SetWindowPos` und die Zielsuche (`EnumWindows`).
      Der Griffpunkt lag in allen Messungen auf 0 px genau unter dem Zeiger.
86. **Zustandsautomat `TabDragController` (Phase J5.3).** Reine Logik im Core (`PdfViewer.Core.Sessions`), ohne WPF und
    ohne Fensterzugriffe: Die App übergibt Zeigerposition, Geometrie der Quellleiste (`TabBarGeometry`: Fensterrahmen,
    Leiste, ein Rechteck pro Tab, Skalierung) und nach dem Abreißen die Fenster unter dem Zeiger in Z-Reihenfolge
    (`TabDropWindow`: Identität, Rahmen, Leiste oder null); alles in physischen Bildschirmpixeln, Schwellen in DIP mit
    der Skalierung der jeweiligen Leiste umgerechnet. Der Controller liefert Zustand, Zielindex, Versatz des gezogenen
    Tabs, Zielfenster und beim Loslassen bzw. Esc ein `TabDragResult`. Die Fensterlage (Griffpunkt unter dem Zeiger,
    Titelleiste im Arbeitsbereich, sichtbarer Bereich nach dem Loslassen, Griffpunkt auf einem breiteren Tab) rechnet
    `TabWindowPlacement`, ebenfalls im Core.

    | Von | Ereignis | Nach |
    |---|---|---|
    | `Idle` | Drücken auf einem Tab | `Pressed` |
    | `Pressed` | Bewegung unter der Mindestdistanz | `Pressed` (bleibt ein Klick) |
    | `Pressed` | Mindestdistanz, einziger Tab, darf hinaus | `Detached` (das Fenster selbst folgt) |
    | `Pressed` | Mindestdistanz | `Reordering` |
    | `Reordering` | 32 DIP über/unter der Leiste oder seitlich aus dem Fenster, darf hinaus | `Detached` |
    | `Reordering` | dasselbe, darf nicht hinaus (lädt, speichert, druckt) | `Reordering`, `DetachBlocked` (Hinweis) |
    | `Detached` | Zeiger in der Leiste des obersten App-Fensters unter ihm (nicht das gezogene) | `Merging` (Zielfenster, Einfügeposition) |
    | `Merging` | Zeiger mehr als 12 DIP außerhalb dieser Leiste oder von einem anderen Fenster verdeckt | `Detached` (oder `Merging` mit anderem Ziel) |
    | `Pressed`, `Reordering`, `Detached`, `Merging` | Esc | `Cancelled` (ursprünglicher Index und Quellfenster) |
    | jeder | Loslassen | `Idle` mit Ergebnis: `None`, `Reordered`, `Detached`, `Merged` oder nichts nach Esc |
    | `Pressed`, `Reordering` | der Tab verschwindet (z. B. Strg+W) | `Cancelled` |

    - **Hysterese, damit nichts flackert:** (1) Umsortieren: Das Ziel wechselt erst, wenn die Mitte des gezogenen Tabs
      4 DIP (`ReorderHysteresis`) über den Halb-Überdeckungspunkt hinaus ist, in beide Richtungen; zittert die Hand
      genau dort, gleitet der Nachbar nicht hin und her. (2) Abreißen: Hinaus geht es erst 32 DIP über oder unter der
      Leiste, zurück erst, wenn der Zeiger wieder **in** einer Leiste ist; dazwischen liegt ein 32 DIP breites Band, in
      dem sich nichts umschaltet (kein Fenster entsteht und verschwindet im Wechsel). (3) Einfügemarke: Sie erscheint,
      wenn der Zeiger in der Leiste ist, und verschwindet erst 12 DIP (`MergeLeaveMargin`) außerhalb, nicht an der Kante.
    - **Rückkehr während desselben Zugs:** Die Leiste des Quellfensters ist nach dem Abreißen ein Ziel wie jede andere
      (Einfügemarke, Loslassen setzt den Tab dort ein, das temporäre Fenster verschwindet). Annahme: Chrome hängt den
      Tab beim Zurückziehen sofort wieder live in die Leiste und entfernt das Fenster; das hätte beim Pendeln über die
      Leistenkante Fenster erzeugt und zerstört. Mit Marke und Hysterese bleibt das Fenster bis zum Loslassen stabil;
      vor dem Abreißen (innerhalb der 32 DIP) bleibt es ohnehin beim live Umsortieren.
    - **Einzel-Tab-Fenster:** `IsWindowMove` (einziger Tab, darf hinaus): kein Umsortieren, nach der Mindestdistanz
      sofort `Detached` mit dem Quellfenster als gezogenem Fenster, das deshalb nie sein eigenes Ziel ist.
    - **Abbruch:** Esc aus jedem aktiven Zustand meldet Quellfenster und ursprünglichen Index; bis zum Loslassen werden
      Bewegungen ignoriert, das Loslassen danach bewirkt nichts. Eine neue Geste beginnt immer mit leerem Zustand.
    - **Tests:** `TabDragControllerTests` (Hysterese in beide Richtungen und in DIP, Band beim Abreißen, Rand der
      Einfügemarke, Zielwechsel, nicht annehmende Fenster, verdeckte Leisten, gezogenes Fenster nie Ziel, Esc in jedem
      Zustand, neue Geste) und `TabWindowPlacementTests` (Griffpunkt bei 100/150 %, breiterer Tab, Titelleiste, sichtbarer
      Bereich links, rechts, oben, unten, zweiter Monitor).
87. **Tests für Tabs ziehen (Phase J5.4).** Zuordnung der geforderten Prüfungen:

    | Geforderte Prüfung | Test |
    |---|---|
    | TabDragController: Umsortieren in beide Richtungen, Randpositionen | `TabDragControllerTests`: `Dragging_right_…`, `Dragging_left_…` (Halb-Überdeckung, Begrenzung an beiden Enden), `The_dragged_tab_keeps_its_grab_point_and_stays_inside_the_bar`, `Reordering_reaches_every_place_in_bars_of_2_to_30_tabs`, `A_scrolled_bar_is_followed_by_the_target`, `The_insertion_index_covers_both_ends_of_a_target_bar`, `An_empty_window_takes_the_tab_at_the_first_place` |
    | Schwelle, Hysterese | `The_drag_distance_is_in_DIP_of_the_bar`, `Pulling_below_the_bar_beyond_the_threshold_tears_off` (100/150 %), `Pulling_out_of_the_window_sideways_tears_off`, `Trembling_at_the_half_way_point_does_not_flip_the_target`, `The_reorder_band_is_in_DIP_of_the_bar`, `The_insertion_marker_stays_close_to_the_bar_and_goes_beyond_the_margin` |
    | Rückkehr, Ziele | `A_torn_off_tab_comes_back_only_when_the_pointer_is_inside_a_bar_again`, `Torn_off_over_another_windows_bar_merges_at_the_pointer`, `Moving_from_one_bar_to_another_switches_the_target_and_its_index`, `A_foreign_window_above_the_target_bar_hides_it`, `A_window_of_the_app_that_takes_no_tabs_now_is_no_target` |
    | Abbruch | `Esc_in_every_state_reports_the_original_place` (Pressed, Reordering, Detached, Merging), `Esc_reports_the_original_index_and_ignores_the_rest_of_the_gesture`, `Esc_while_torn_off_reports_the_source_window_and_index`, `A_tab_that_disappears_during_the_gesture_cancels_it` |
    | Einzel-Tab-Fenster, gesperrter Tab | `The_only_tab_of_a_window_moves_the_window_after_the_drag_distance`, `A_window_moved_by_its_only_tab_is_never_its_own_target`, `A_single_tab_cannot_move`, `A_tab_that_may_not_leave_keeps_reordering_and_reports_it` |
    | Fensterlage | `TabWindowPlacementTests` |
    | TabManager: Detach/Attach ohne Dispose | `Detach_removes_without_disposing_and_Add_takes_a_session_in`, `A_session_moved_back_and_forth_is_disposed_once_by_the_window_that_closes_it`, `A_loading_tab_cannot_be_detached`, `CanDetach_only_for_a_loaded_tab_of_this_window_without_running_work` |
    | Aktivierungsregel beim Entfernen | `Detaching_the_active_tab_activates_right_else_left_neighbor_and_disposes_nothing` (erster, mittlerer, letzter Tab; die Ansicht lässt die Sitzung los, bevor sie geht), `Detaching_an_inactive_tab_keeps_the_active_one` |
    | Einfügeposition, gleicher Pfad | `Attach_puts_the_tab_at_the_insertion_position` (auch begrenzt), `Attach_inserts_at_the_position_activates_and_allows_the_same_file_twice`, `The_dirty_marker_follows_the_session_into_its_new_window` |
    | Quellfenster ohne Tabs | `The_last_tab_leaving_leaves_an_empty_window_that_closes_without_questions` |
    | Integration (echtes PDFium): Sitzung zwischen zwei TabManagern verschieben, Dirty-Flag, Undo-Stapel, Ansichtszustand | `TabTransferTests.A_moved_session_keeps_dirty_flag_undo_stack_and_view_state_and_nothing_is_opened_or_rendered_again` (dieselbe Sitzung, keine neue PDFium-Instanz, gleiche SourceIds, die erste Kachel kommt im neuen Fenster aus dem Cache, Undo/Redo, nur das neue Fenster hört das Dirty-Flag) |
    | … danach funktionieren Textauswahl, Annotationen, Formulare, Speichern, Drucken, Suche | `After_the_move_selection_annotations_forms_search_printing_and_saving_work` (Auswahl wiederhergestellt mit gleichem Text, Markierung mit neuer Render-Revision gerendert, Formularwert, Suche auf dem im neuen Fenster fortgesetzten Index, Druck-PDF und Druck über „Microsoft Print to PDF“, Speichern mit Markierung und eingebranntem Formular), `A_form_moved_to_another_window_is_filled_there_and_stays_fillable_when_saved`, `The_last_tab_leaving_a_window_leaves_it_empty_and_the_session_alive`, `A_file_open_in_the_target_window_does_not_prevent_the_drop`, `A_session_being_saved_may_not_leave_its_window` |
    | Fenster, Mitziehen, Marke, Esc, Einzel-Tab, Überlauf (UI) | UI-Szenario „tabdrag“: Umsortieren (Klick, Halb-Überdeckung, Esc, beide Enden), Abreißen (Zustand, Größe, Griffpunkt 0 px unter dem Zeiger, Mitziehen), Marke in der Quellleiste, Esc, Loslassen woanders, Einzel-Tab-Fenster verschieben und einfügen, Esc beim Einzel-Tab-Fenster, gesperrter Tab mit Hinweis, Funktionen im neuen Fenster (Suche, Auswahl, Markierung, Undo, Speichern), 24 Tabs mit Mitscrollen beim Umsortieren und unter der Marke; Screenshots `35`–`39` |
    | Multi-Monitor, DPI-Wechsel, maximiertes Fenster, echte Mausgesten | manuelle Prüfliste im Abschnitt „Tabs und Fenster“ (der UI-Test läuft auf einem Monitor außerhalb des sichtbaren Bereichs und kann Monitore und Maximieren nicht nachstellen) |

    Die Integrationstests simulieren das Fenster mit einem `TabManager`, dessen Tabwechsel die Sitzung wie das Fenster
    deaktivieren bzw. aktivieren (`Deactivate`/`Activate`): So ist geprüft, dass der im alten Fenster pausierte Suchindex
    im neuen weiterläuft (die Suche endet sonst nie).
88. **Ganzes Fenster an eine Tab-Leiste andocken (Phase J5.5).** Ein an der Titelleiste verschobenes Fenster, das mit dem
    Mauszeiger über der Tab-Leiste eines anderen Fensters losgelassen wird, gibt dort alle Tabs ab und verschwindet.
    - **Bestand aus J5 (geprüft, darauf aufgebaut, nichts ersetzt):** `TabManager.Detach`/`Attach` ohne Dispose, die
      Zielsuche in physischen Pixeln mit Z-Reihenfolge (bis dahin im `TabDragController`), die Einfügemarke der
      `TabStrip`, `CloseAfterLastTabLeft`, `NativeWindows` (EnumWindows, DPI pro Fenster), `TabDropWindowsAt`. Nicht
      vorhanden waren Hooks auf die Verschiebeschleife von Windows und ein eigener Fenster-Manager; die Fenster der App
      liefert weiterhin `Application.Current.Windows` (ein zusätzlicher Manager hätte nur dieselbe Liste doppelt geführt).
    - **Auslöser – nur echtes Verschieben mit der Maus:** Ein Hook der Fensterprozedur (`WindowMoveDocking`, eines je
      Fenster) gibt die Nachrichten an `WindowMoveTracker` (Core). `WM_SYSCOMMAND` mit `SC_MOVE` plus Trefferzone
      (0xF012: Titelleiste, `Window.DragMove`) ist eine Mausverschiebung, `SC_SIZE` (Ränder, Ecken) eine
      Größenänderung, `SC_MOVE` ohne Trefferzone (Alt+Leertaste → Verschieben) eine Tastaturverschiebung; ohne
      Systembefehl entscheidet die erste `WM_MOVING` bzw. `WM_SIZING`. Nur die Mausverschiebung dockt an: Mit der
      Tastatur steht der Zeiger nicht dort, wo der Benutzer hinschaut. Ein maximiertes Fenster, das Windows beim Ziehen
      wiederherstellt, bleibt eine Mausverschiebung (ein `WM_SIZING` dabei ändert die Art nicht). Der leere Teil der
      Kopfzeile neben den Tabs startet dieselbe Schleife (`DragMove`, Doppelklick maximiert); Tabs, Schließen-Knöpfe,
      Pfeile, „Alle Tabs“ und der Menü-Knopf behalten ihr Verhalten.
    - **Ziel – eine Zielsuche für Tab und Fenster:** `TabBarHitTest` (Core) ersetzt die Zielsuche des
      `TabDragController` und dient beiden Wegen. Fenster kommen von oben nach unten (`EnumWindows`), alle, deren
      sichtbarer Rahmen den Zeiger enthält oder höchstens `SearchMargin` (48 px) entfernt ist; das bewegte Fenster wird
      übersprungen, minimierte, verborgene, „cloaked“ und klick-durchlässige gar nicht geliefert, App-Fenster, die gerade
      keine Tabs annehmen (schließend, minimiert, durch einen modalen Dialog gesperrt), ohne Leiste. Für jedes Fenster:
      Liegt der Zeiger in seiner Leiste oder bis `EnterTolerance` (8 DIP) daneben, ist sie das Ziel (Einfügeposition =
      Zahl der Tab-Mitten links vom Zeiger); sonst verdeckt das Fenster, wenn sein Rahmen den Zeiger enthält, alles
      darunter. Die Toleranz gilt in DIP der Leiste (mal deren Skalierung), also auf jedem Monitor gleich groß; alle
      Koordinaten sind physische Bildschirmpixel (PerMonitorV2), auch negative links und oberhalb des Hauptmonitors.
      Entscheidend ist allein der Zeiger, nicht die Überdeckung der Fensterflächen. Für den Tab-Zug änderte sich nur,
      dass die Marke schon 8 DIP vor der Leiste erscheint (vorher erst in ihr); der Rest blieb gleich (`TabDragControllerTests`).
    - **Hysterese, Klick-Schutz:** Die getroffene Leiste bleibt Ziel bis `LeaveTolerance` (12 DIP) außerhalb, erscheint
      aber erst ab 8 DIP: Zittern an der Kante schaltet nicht hin und her. Ein Klick auf die Titelleiste dockt nie an:
      Erst wenn der Zeiger sich seit Beginn der Verschiebung um die System-Ziehdistanz (`MinimumHorizontalDragDistance`,
      mit der Skalierung des Fensters in Pixel) bewegt hat (`WindowDockState.Moved`), zählt eine Leiste – dann auch eine,
      die schon beim Anfassen unter der Titelleiste lag. **Korrektur nach dem ersten echten Test:** Zuerst zählte eine
      solche Leiste erst, nachdem der Zeiger sie einmal verlassen hatte. Ein knapp unter der Leiste abgerissenes Fenster
      liegt aber genau so (seine Titelleiste über der Leiste des Quellfensters); das Zurückziehen blieb dann ohne jede
      Marke und ohne Andocken. Marke, Transparenz und Strg machen das Zusammenführen ohnehin sichtbar und abwendbar.
    - **Fenster der Shell während der Verschiebung:** Während Windows ein Fenster verschiebt, zeigt die Shell eigene
      Fenster (unter Windows 11 die Snap-Leiste oben in der Bildschirmmitte, Snap-Vorschauen). Die hätten als „fremdes
      Fenster darüber“ jede Leiste darunter verdeckt (im UI-Test außerhalb des Bildschirms unsichtbar). Deshalb merkt
      `WindowMoveDocking` beim Beginn alle sichtbaren Fenster mit ihrem Rahmen (`VisibleWindowsSnapshot`), und
      `WindowDockPolicy.StableWindows` lässt als Abdeckung nur Fenster gelten, die schon damals mit demselben Rahmen da
      waren; Leisten der App zählen immer. Ein Editor, der schon über der Zielleiste lag, verdeckt also weiter. Endet
      eine Mausverschiebung ohne Andocken, schreibt die App die Fenster am Zeiger mit Klasse, Rahmen und Leiste ins
      Protokoll (`tabs: windows at the release point`), damit sich ein solcher Fall erklären lässt.
    - **Strg, Esc, Busy:** `WindowDockPolicy` (Core) liefert `Dock`, `Blocked` (ein Dokument des Fensters wird
      gespeichert, exportiert, gedruckt oder noch geöffnet: `TabManager.CanDetachAll`), `Suppressed` (Strg gedrückt)
      oder `None`. Strg wird während der Bewegung und beim Loslassen gelesen (`GetAsyncKeyState`, wirkt auch in der
      modalen Schleife). Windows sendet `WM_EXITSIZEMOVE` beim Loslassen und bei Esc gleichermaßen und hat das Fenster
      nach Esc schon zurückgelegt; unterschieden wird über den physischen Zustand der primären Maustaste (bei
      vertauschten Tasten die rechte, `SM_SWAPBUTTON`): Die Schleife endet beim Loslassen erst nach dem Hochgehen der
      Taste, nach Esc ist sie noch unten (zusätzlich Esc selbst). Damit ist der in Entscheidung 85 genannte Nachteil der
      nativen Schleife („Abbruch und Loslassen kaum zu unterscheiden“) gelöst. Ein Fenster ohne Tabs dockt nie an
      (nichts zu übernehmen; es zu schließen wäre überraschend).
    - **Rückmeldung:** Neu ausgewertet bei jeder `WM_MOVING` und per Zeitgeber alle 25 ms (Strg bei ruhendem Zeiger,
      Fenster darunter ändern sich); das Zielfenster wird bis zum Loslassen nie aktiviert. `Dock`: Die Zielleiste zeigt
      die Einfügemarke und daneben einen Platzhalter („3 Tabs“, bei einem Tab dessen Name; links der Marke, wo rechts kein
      Platz ist) als Element ihres Overlays – kein Tab rückt, kein Layout; das bewegte Fenster wird 60 % deckend, damit
      die Marke durch seine Titelleiste sichtbar bleibt (das Fenster liegt ja über der Zielleiste). `Blocked`: keine
      Marke, das Fenster bleibt deckend, und der Hinweis („Speichern läuft, Andocken derzeit nicht möglich“, ebenso
      „Drucken läuft …“, „Export läuft …“, „Dokument wird geöffnet …“) steht in der **eigenen** Leiste direkt unter dem
      Zeiger, nur solange er über einer Ziel-Leiste steht: Die Zielleiste liegt dort unter dem deckenden Fenster und
      wäre unsichtbar. Zuerst als Popup umgesetzt, kostete dessen erstes Öffnen gemessen 45 ms (eigenes Fensterhandle)
      auf dem UI-Thread; als Overlay-Element bleibt die langsamste Auswertung bei 5–7 ms (UI-Test, Debug, inklusive
      `EnumWindows`, Geometrie aller App-Fenster und erster Anzeige), danach unter 1 ms. Aktualisiert wird nur, was sich
      ändert (kein Flackern). Esc und jedes Ende der Schleife nehmen alle Markierungen weg.
    - **Transparenz trotz WPF:** `WS_EX_LAYERED` + `SetLayeredWindowAttributes` (Alpha 153). WPFs `HwndTarget` entfernt
      das Bit bei jeder Stiländerung eines Fensters ohne `AllowsTransparency` in `WM_STYLECHANGING` wieder (gemessen:
      Stil unverändert, `SetLayeredWindowAttributes` scheitert mit Fehler 87). Der Hook des Fensters läuft vor
      `HwndTarget`, setzt das Bit im neuen Stil und markiert die Nachricht als erledigt, solange das Fenster durchscheinen
      soll (`NativeWindows.KeepLayeredStyle`). Gemessen in einem Testfenster (60 % Blau über Rot): Bildschirmpixel exakt
      R102 B153, WPF zeichnet weiter, nach dem Entfernen wieder deckend. `AllowsTransparency` war keine Alternative: Es
      lässt sich nach dem Anzeigen nicht ändern, verlangt ein Fenster ohne Rahmen (`WindowStyle.None`, also ohne die
      Titelleiste, an der hier gezogen wird) und überträgt jedes Bild per `UpdateLayeredWindow`, auch wenn das Fenster
      gerade gar nicht durchscheint.
    - **Übernahme:** Nach `WM_EXITSIZEMOVE` (per Dispatcher, nicht in der Fensterprozedur der endenden Schleife)
      verschiebt `MainWindow.MoveAllTabsTo` alle Tabs mit `TabManager.TransferAllTo`: `DetachAll` hier (atomar: alle
      oder keiner; erst lässt die Ansicht die aktive Sitzung los, dann verlassen die Tabs die Liste in einem Schritt,
      ohne Dispose, ohne Rückfrage), `AttachRange` dort (ein zusammenhängender Block in der ursprünglichen Reihenfolge an
      der Einfügeposition, der hier aktive Tab wird dort aktiv, keine Duplikatprüfung: dieselbe Datei bleibt zwei
      unabhängige Sitzungen). Für beide Fenster ist das ein gewöhnlicher Tabwechsel (Entscheidung 85): Ansicht, Auswahl,
      Leiste und Suche werden gesichert bzw. wiederhergestellt, Render-, Miniatur-, Text- und Link-Aufträge abgebrochen
      bzw. neu angefordert, der Index pausiert in inaktiven Tabs und läuft im aktiven weiter; Annotationen,
      Formularwerte, Undo-Stapel und Dirty-Flag liegen ohnehin in der Sitzung. Danach meldet der leere `TabManager`
      `CloseRequested`; das Fenster schließt über `CloseAfterLastTabLeft` (ohne Rückfrage, ohne Fensterlage und Dateien
      zu merken, die App läuft weiter, weil das Ziel offen ist), das Zielfenster wird aktiviert. Das bewegte Fenster
      bleibt bis dahin durchscheinend. Gemessen: 5–7 ms für drei Tabs (UI-Test).
    - **Rückfall:** `TransferAllTo` lehnt ab, ohne etwas zu ändern (`Refused`), wenn Quelle und Ziel gleich sind, ein
      Fenster geschlossen ist (`TabManager.IsClosed` nach `CloseWindowAsync`) oder ein Tab nicht hinaus darf. Wirft eine
      Ansicht mittendrin (Ziel beim Aufnehmen oder Quelle beim Loslassen), kommen alle Tabs in ihrer Reihenfolge mit
      ihrem aktiven Tab zurück in die Quelle (`RolledBack`, zuerst nur Listenoperationen, damit keine Sitzung in zwei
      Fenstern landet); nichts wird entsorgt oder geht verloren, das Quellfenster bleibt. Wurde das Zielfenster zwischen
      Loslassen und Übernahme geschlossen, findet `MoveAllTabsTo` keine Leiste mehr und tut nichts; das Fenster wird
      wieder deckend.
    - **Eine Umsetzung für beide Wege:** Auch das Einfügen eines gezogenen Tabs (J5.2) geht jetzt über
      `MoveAllTabsTo`, denn das gezogene Fenster trägt immer genau diesen einen Tab (abgerissen oder einziger Tab):
      gleiche Zielsuche, gleiche Übernahme, gleiches Schließen.
    - **Ansicht in Seitenkoordinaten:** `ViewState` merkt sich zusätzlich den Dokumentpunkt oben in der Mitte der
      Ansicht (Seite und Seitenkoordinaten, `ViewAnchoring`) und die Größe der Ansicht. Wird der Zustand in einer anders
      großen Ansicht wiederhergestellt (anderes Fenster, Monitor mit anderer Skalierung: dasselbe Fenster hat dann eine
      andere Größe in DIP), landet dieser Punkt wieder oben in der Mitte (waagerecht begrenzt bzw. zentriert, wenn das
      Dokument schmaler ist); bei gleicher Größe gelten die Offsets wie bisher pixelgenau. Gemessen im UI-Test: im
      250 DIP breiteren Fenster derselbe Punkt (Seite 8, 207/0 pt).
    - **Nicht im Umfang:** Andocken in die Seitenleiste oder den Explorer, Tab-Vorschau, Tab-Gruppen.
89. **Tests für das Andocken (Phase J5.5.4).** Zuordnung der geforderten Prüfungen:

    | Geforderte Prüfung | Test |
    |---|---|
    | Move versus Resize | `WindowDockPolicyTests`: `A_title_bar_drag_is_a_mouse_move`, `Resizing_is_never_a_move` (Rand, Ecke, Tastatur), `A_keyboard_move_is_a_move_but_not_by_mouse`, `Without_a_system_command_the_first_message_decides`, `A_maximized_window_restored_while_dragged_stays_a_mouse_move`, `Only_a_real_move_with_the_mouse_docks` |
    | Zeigerposition versus Überlappung, Z-Reihenfolge | `The_pointer_decides_not_the_overlap_of_the_windows`, `A_window_on_top_covers_a_bar_below_it_in_z_order`, `The_moved_window_is_never_its_own_target`, `A_window_that_takes_no_tabs_now_is_no_target` |
    | Toleranz, DPI, Monitore | `The_tolerance_around_the_bar_is_8_DIP_of_its_monitor` (100/150/200 %), `The_tolerance_reaches_past_the_frame_of_the_target_window`, `Monitors_left_of_and_above_the_primary_one_have_negative_coordinates` |
    | Strg verhindert Andocken, Esc | `Ctrl_held_on_release_prevents_docking`, `Ctrl_held_while_moving_hides_the_marker_and_keeps_the_window_opaque`, `Esc_ends_the_loop_without_docking`, `Released_anywhere_else_does_nothing` |
    | Busy sperrt Andocken | `A_busy_document_blocks_docking_with_a_hint_instead_of_the_marker`, `The_hint_names_what_blocks_docking`; Integration: `A_window_with_a_document_being_saved_is_not_docked_and_keeps_its_tabs` |
    | Hysterese, Klick-Schutz, Fenster der Shell | `Entering_needs_8_DIP_leaving_12_DIP_no_flicker_at_the_edge`, `A_click_on_the_title_bar_never_docks_even_over_another_bar`, `A_bar_under_the_title_bar_when_grabbed_counts_as_soon_as_the_window_moved`, `Windows_the_shell_shows_only_during_the_move_do_not_cover_a_bar`, `Bars_of_the_app_count_whether_or_not_they_were_there_when_the_move_began`, `Moving_from_one_bar_to_another_switches_the_target`; UI: Fenster, das erst während der Verschiebung erscheint, bzw. schon vorher da war; Klick, 2 DIP, 10 DIP |
    | Block-Einfügen in alle Positionen, 2 bis 30 Tabs | `TabManagerTests`: `AttachRange_inserts_the_block_adjacent_in_its_order` (auch begrenzt), `TransferAllTo_inserts_at_the_front_in_the_middle_and_at_the_end`, `TransferAllTo_keeps_the_order_of_2_to_30_tabs_at_every_position`; `WindowDockPolicyTests.Every_insertion_place_of_bars_with_2_to_30_tabs_is_reachable` |
    | Aktiver Tab, kein Dispose, Quellfenster ohne Tabs | `DetachAll_takes_every_tab_out_in_order_without_disposing_after_the_views_let_go`, `AttachRange_activates_the_tab_that_was_active_in_the_source`, `TransferAllTo_moves_all_tabs_as_a_block_keeps_the_active_one_and_asks_the_source_to_close` (CloseRequested, Schließen ohne Rückfrage), `Moved_back_and_forth_every_session_is_disposed_once_by_the_window_that_closes_it`, `An_empty_window_has_nothing_to_give_away`, `DetachAll_is_refused_as_a_whole_while_one_tab_may_not_leave` |
    | Rückfall bei Fehlern | `A_failure_while_the_target_takes_the_block_in_puts_everything_back`, `A_failure_while_the_source_lets_go_keeps_the_tabs_in_the_source`, `TransferAllTo_is_refused_without_any_change_for_the_same_window_a_closed_target_and_busy_or_loading_tabs`, `A_closed_window_takes_no_block`; UI: Zielfenster zwischen Loslassen und Übernahme geschlossen |
    | Gleiche Datei | `The_same_file_in_both_windows_stays_two_independent_sessions` |
    | Ansicht in Seitenkoordinaten | `ViewAnchoringTests` (gleiche Größe exakt, andere Breite und Skalierung, Begrenzung, Zentrierung, gedrehte Seiten, alte Zustände, fehlende Seite) |
    | Integration: 3 + 2 Sitzungen, Block-Übernahme, Zustand, danach alle Funktionen | `TabTransferTests.A_window_of_three_docked_into_a_window_of_two_keeps_everything_and_everything_works` (Reihenfolge der 5 Sitzungen, aktiver Tab, Dirty-Flag, Undo-Stapel, Ansichts-, Leisten-, Auswahl- und Suchzustand, keine neue PDFium-Instanz, Kachel aus dem Cache; danach Textauswahl, Undo/Redo, Annotation mit neuer Render-Revision, Suche auf dem fortgesetzten Index, Druck-PDF und Druck über „Microsoft Print to PDF“, Formular ausfüllen und ausfüllbar speichern, Speichern) |
    | Rückmeldung, Transparenz, Übernahme im echten Fenster | UI-Szenario „windock“: Zieh-Bereich der Kopfzeile, Marke mit „3 Tabs“, Opazität 0,60 über `WM_STYLECHANGING`, Strg, Rand der Leiste, Busy-Hinweis, Esc, Größe ändern, Tastatur, Strg beim Loslassen, Übernahme (Reihenfolge, aktiver Tab, Dirty, Undo, Seitenanker, Suche, Fenster weg), Platzhalter mit Tab-Namen, Ziel geschlossen; Screenshots `40`–`42`; langsamste Auswertung |
    | Mehrere Monitore, echte Verschiebeschleife, Maximieren, Aero Snap | manuelle Prüfliste „Fenster andocken“ im Abschnitt „Tabs und Fenster“ (Punkte 11–23) |
90. **Symbole der Icon-Schrift nur als Escapes im Code.** Das × der Tabs, die Scroll-Pfeile und „Alle Tabs“ der
    Tab-Leiste waren seit J5.1 unsichtbar (Knopf da und klickbar, aber leer): Beim Umschreiben von `TabStrip.cs` gingen die
    Zeichen der „Segoe Fluent Icons“ (Private-Use-Bereich U+E000–U+F8FF) verloren und wurden zu leeren Zeichenketten.
    Wiederhergestellt aus I3 (✕ `U+E711`, ‹ `U+E76B`, › `U+E76C`, ⌄ `U+E70D`). Seitdem stehen alle solchen Symbole im
    C#-Code als `""` usw. (auch Menü, Drehen, Einstellungen, Link-Warnung), nie als rohes Zeichen, das ein Editor
    oder Werkzeug unbemerkt verschlucken kann; in XAML als `&#xE700;`. Das × erscheint wie bisher (Entscheidung 61) auf dem
    aktiven Tab, beim Überfahren und beim Tastaturfokus.
91. **Suchmarkierung wie ein Textmarker, ohne Rahmen, ab dem ersten Buchstaben (Phase L1–L3).**
    - **Vorher:** Treffer wurden als halbtransparente Rechtecke über die Seite gezeichnet (gelb mit Alpha 0x70, der
      aktuelle Treffer orange mit Alpha 0x90 und zusätzlich einem 1,5-DIP-Stift `CurrentHitPen`). Alpha-Mischen hellt
      schwarzen Text auf (gemessen im UI-Test bei 300 %: dunkelster Kanal 144 statt 0, Text braun statt schwarz).
    - **L1 – Multiplikation als eigene Ebene:** `ergebnis = seitenpixel × markerfarbe / 255` wie beim Textmarker
      (Entscheidung 39, `HighlightCompositor.Multiply`), aber **nicht** in die gecachten Kacheln gerendert: Beim Zeichnen
      kopiert die Ansicht für jede Kachel und jeden Treffer genau den bedeckten Ausschnitt der Kachel
      (`BitmapSource.CopyPixels`), multipliziert ihn (`Core/Rendering/SearchHighlight`: Geometrie im Pixelraster der
      Kachel, Randpixel nach Flächenanteil, 1 Pixel unveränderter Rand für skaliert gezeichnete Kacheln) und zeichnet
      dieses kleine eingefrorene Bild direkt über die Kachel (`PdfCanvas.DrawSearchPatches`, auch über Ersatzkacheln
      anderer Zoomstufen). `SearchPatchCache` hält die Ausschnitte, gekeyt über Kachel und Trefferlage in Kachelpixeln
      (beim Scrollen unverändert); was zwei Frames nicht gezeichnet wurde, fällt weg, neue Treffer leeren alles. Damit
      bleibt nach dem Schließen der Suche nichts stehen, keine Kachel wird für die Suche neu gerendert, und das Ergebnis
      liegt bei jedem Zoom, jeder Drehung (Trefferrechtecke über `PageTransform`) und jeder DPI-Skalierung pixelgenau auf
      dem Seitenbild. Farben: gelb (255, 226, 64), aktueller Treffer orange (255, 150, 40). Ein WPF-Pixel-Shader (echter
      Mischmodus) wurde verworfen: Er braucht kompilierten HLSL-Bytecode (fxc, nicht mit der dotnet CLI baubar).
      Gemessen (UI-Szenario „searchmark“, `sample-500.pdf`, „en“, 125 % DPI): erster Frame mit allen Ausschnitten neu
      0,6–3,3 ms (50–400 %, bis 60 Ausschnitte), danach ≤ 0,2 ms pro Frame. Einschränkung: Ersatzkacheln aus einer
      anderen Drehung (die ersten Millisekunden nach dem Drehen einer Seite) zeigen keine Markierung; Freihandstriche
      und Text-Boxen liegen als Vektorebene über der Markierung.
    - **L2 – Rahmen:** Ursache war der Stift `CurrentHitPen` (Breite 1,5 DIP) in `DrawRectangle` des aktuellen
      Treffers, kein Fokusrechteck und kein vergrößertes Rechteck. Er ist ersatzlos entfernt; der aktuelle Treffer
      unterscheidet sich nur durch die Farbe.
    - **L3 – Treffer beginnt einen Buchstaben zu früh:** Untersucht wurden alle Kandidaten. Zuordnung normalisierter
      Text ↔ Leseposition ↔ Zeichen (Index und Ansicht), `FPDFText_GetText` gegen `FPDFText_GetUnicode`, lockere gegen
      enge Zeichenboxen (Vorgängerbuchstabe überdeckt?) und Index- gegen Ansichtstext einer echten Sitzung (auch Scan mit
      OCR): fehlerfrei auf 42 PDFs mit rund 200.000 Buchstaben (Beispieldateien und echte PDFs mit eingebetteten
      Schriften). Rechtecke entstehen aus den Zeichenboxen per `PageText.GetRangeRects` ohne Rundung und ohne Inflate;
      der Suchindex aus J3 liefert dieselben Treffer wie die Seitentexte (ein Pfad, `SearchablePageText.Build`). Die
      sichtbare Ursache war die Zeichnung: Der 1,5-DIP-Stift liegt mittig auf der Rechteckkante, ragt also 0,75 DIP (mit
      `EdgeMode.Aliased` auf Gerätepixel gerundet bis 2 Pixel) nach links über den rechten Rand des Buchstabens davor, und
      die halbtransparente Fläche färbte dessen Überhang mit. Am Zeilenanfang liegt dort nur weißer Rand, deshalb stimmte
      die Markierung dort. Gemessen bei 300 % links neben dem aktuellen Treffer: vorher 53 gefärbte Pixel, nachher 0.
      Mit L1/L2 verändert die Markierung nur noch Pixel innerhalb des Trefferrechtecks (Randpixel anteilig).
      Regressionstests: `SearchHitGeometryTests` (Core: Zeilenanfang, Mitte, Ende, nach Punkt/Komma/Klammer, nach
      mehreren Leerzeichen, mit und ohne Leerzeichen-Boxen, über einen Zeilenumbruch, Umlaute, ß, gedrehte Seiten; Index-
      und Ansichtspfad), `SearchHitPdfTests` (echtes PDFium, WinAnsi-Umlaute, Wortabstand nur durch Positionierung, Mark
      auf einer echt gerenderten Kachel: Text bleibt schwarz, Pixel links vom Treffer unverändert),
      `SearchHighlightTests` (Multiplikation, keine Pixel außerhalb, Pixelraster bei 100–200 %), UI-Szenario
      „searchmark“ (Pixelprüfung im echten Fenster, schlägt mit dem alten Zeichnen fehl). Bildvergleich:
      `docs/screenshots/L1-L3-vorher-…` und `…-nachher-…` (gleiche Seite, gleiche Zoomstufe, Treffer mitten in der Zeile).
92. **Zoom- und Seitenfeld markieren beim Anklicken (Phase L6).** Beide Felder sind WPF-`TextBox`en (kein WinForms,
    keine `ComboBox`). Auch hier setzt der Mausklick nach `GotKeyboardFocus` die Schreibmarke und hebt ein `SelectAll`
    wieder auf. Lösung (`SelectAllOnFocus`): Tastaturfokus (Tab) markiert in `GotKeyboardFocus`; ein Klick in das noch
    nicht fokussierte Feld wird in `PreviewMouseLeftButtonDown` übernommen (Fokus, alles markieren, Ereignis erledigt,
    die `TextBox` sieht den Klick nicht), ein Klick in das schon fokussierte Feld bleibt unberührt (Schreibmarke,
    Doppelklick markiert ein Wort). Enter übernimmt, **Esc stellt den Wert beim Betreten wieder her** (vorher übernahm
    Esc den getippten Wert, weil der Fokuswechsel `LostKeyboardFocus` auslöste); ein unverändertes Feld ändert beim
    Verlassen den Zoom nicht mehr (vorher wurde z. B. 125,4 % auf die angezeigten 125 % gerundet). Gelesen wird im Core
    (`ToolbarInput`): Zoom „125“, „125 %“, „125%“, „87,5“, „87.5“ (Dezimalkomma oder -punkt unabhängig von der Kultur,
    keine Tausendertrennzeichen), auf 10–800 % begrenzt; ungültig (leer, keine Zahl, ≤ 0) ändert nichts. Seitenzahlen
    1-basiert, auf das Dokument begrenzt. Tests: `ToolbarInputTests`, UI-Szenario „inputselect“.
93. **Passwortgeschützte PDFs öffnen und den Schutz entfernen (Phase L4a/L4b).** Bestandsaufnahme: Es gab schon einen
    einfachen Passwortdialog; PDFium-Fehler 4 wurde aber für „Passwort fehlt“ und „Passwort falsch“ gleich gemeldet, und
    Speichern einer geschützten Datei schrieb sie stillschweigend **ohne** Schutz über das Original (alle Speicherwege
    nutzen `FPDF_REMOVE_SECURITY`).
    - **Öffnen:** Alle Wege (Menü, Drag & Drop, Kommandozeile/Doppelklick über die Einzelinstanz, zuletzt geöffnete
      Dateien) laufen über `SessionFactory.OpenAsync` → `MainWindow.AskPassword` → `PasswordDialog`: maskiertes Feld,
      „Passwort anzeigen“, „Öffnen“ erst mit Eingabe, nach einem falschen Passwort rot „Das Passwort ist falsch“ und
      erneute Eingabe; Abbrechen öffnet nichts (kein Tab, keine Fehlermeldung, Status „Öffnen abgebrochen“).
      `PdfOpenException` unterscheidet `PasswordRequired`, `WrongPassword` (Fehler 4 mit bzw. ohne Passwort),
      `InvalidFormat` (beschädigt, z. B. `broken.pdf`, kein Passwortdialog) und `UnsupportedSecurity` (Fehler 5).
      PDFium liest RC4-40, RC4-128, AES-128 und AES-256 (getestet, auch mit Umlauten im Passwort).
    - **Ein Dokument, eine Instanz:** Rendern, Miniaturen, Text, Suchindex (J3: dieselbe Instanz, Index-Worker legen nur
      aus), Links (J4) und Formulare arbeiten auf dem entsperrten `PdfiumDocument`. Der einzige zweite Ladevorgang, die
      Arbeitskopie für das Speichern ausfüllbarer Formulare (`OpenWorkingCopy`), bekommt das Passwort; alles daraus
      Abgeleitete (Speichern, Export, Ziehen auf den Explorer, Druck-PDF) ist unverschlüsselt und öffnet ohne Passwort.
      Der Suchindex auf der Platte (`CacheSearchIndex`) wird für verschlüsselte Dateien weder gelesen noch geschrieben,
      weil er den Text lesbar enthält.
    - **Besitzer-Rechte:** `PdfiumDocument.HasOwnerRights` = alle Rechte-Bits gesetzt. Gemessen: PDFium prüft zuerst das
      Besitzer-Passwort und meldet danach /P mit allen Rechte-Bits (z. B. `0xFFFFFFFC`), nicht wie dokumentiert
      `0xFFFFFFFF`; PDFiumCore liefert C-`unsigned long` als `ulong`. `VerifyOwnerPassword` prüft ein eingegebenes
      Besitzer-Passwort auf einer zweiten, kurzlebigen PDFium-Instanz.
    - **Schutz entfernen** (Menü → „Passwortschutz entfernen …“, nur bei geschützter Datei): Ohne Besitzer-Rechte
      (geöffnet mit einem Öffnen-Passwort, das sich vom Besitzer-Passwort unterscheidet, oder eine Datei nur mit
      Besitzer-Passwort) wird zuerst das Besitzer-Passwort verlangt, bei falscher Eingabe erneut. Gespeichert wird der
      aktuelle Stand als neue Datei („Speichern unter“, Vorschlag `Name_ohne_Passwort.pdf`); ist das Ziel das Original,
      fragt die App ausdrücklich („Original überschreiben?“, Standard Nein). Geschrieben wird immer atomar
      (`AtomicFileWriter`), bei Fehlern bleibt das Original unverändert. Danach zeigt der Tab die neue Datei.
    - **Strg+S / Speichern unter bei geschützter Datei:** Rückfrage „Passwortschutz geht verloren … Ohne Passwortschutz
      speichern?“ (Standard Nein, mit Hinweis auf „Mit Passwort schützen …“), auch beim Schließen mit „Speichern“.
    - **Sicherheit:** Passwörter erscheinen in keinem Log, keiner Meldung (`PdfOpenException` nennt nie das Passwort), nicht
      in Einstellungen, zuletzt geöffneten Dateien oder UI-Test-Berichten (geprüft: `PasswordOpenTests` mit
      Trace-Listener, UI-Szenario „password“). Dialogfelder werden beim Schließen geleert; das Passwort wird einmal
      benutzt und verworfen. Ausnahme, nötig: `PdfiumDocument` behält das Öffnen-Passwort für die Arbeitskopie, solange
      das Dokument offen ist (.NET-Zeichenketten lassen sich nicht sicher überschreiben). Keine Funktion zum Erraten oder
      Umgehen; entfernt wird nur nach erfolgreicher Eingabe. Grenze: Gewährt eine Datei dem Benutzer ohnehin alle
      Rechte, unterscheidet PDFium Öffnen- und Besitzer-Passwort nicht; dann wird nicht nach dem Besitzer-Passwort gefragt.
94. **Mit Passwort schützen: eigene AES-256-Umsetzung (Phase L4c).** PDFium schreibt keine Verschlüsselung.
    - **Bibliothekswahl:** PDFsharp steht ab 6.5.0 (2026-10-14) unter AGPL-3.0 (6.2.4 war die letzte MIT-Version, kein
      gepflegter MIT-Zweig) und scheidet aus. QPDF 12.4 (Apache-2.0, aktiv) hat kein offizielles NuGet-Paket; mitzuliefern
      wären `qpdf30.dll` und die MSVC-Laufzeit, die Lizenzen der gebündelten Bibliotheken sind ungeklärt. Entscheidung des
      Nutzers (2026-11-26): eigene Umsetzung nach ISO 32000-2, Revision 6, nur mit .NET-Kryptographie
      (`System.Security.Cryptography`, MIT); QPDF als Rückfall, falls sich das als unsauber erweist. **Keine neue
      Abhängigkeit.**
    - **Ablauf:** `PdfiumAssembler` schreibt den aktuellen Stand unverschlüsselt in den Speicher. Gemessen an Dateien mit
      und ohne Objekt-/XRef-Streams: PDFium schreibt nicht-inkrementell immer eine klassische Querverweistabelle ohne
      Objekt-Streams (Korrektur in Entscheidung 96: beim Speichern eines ganzen Dokuments kopiert PDFium den alten
      XRef-Stream als gewöhnliches Objekt mit). `Core/Security/PdfEncryptor` liest genau diese Form (eigener Parser `PdfParser`, Objekte über die
      Querverweistabelle), verschlüsselt alle Strings und Stream-Daten (AES-256-CBC, zufälliger IV, PKCS#7; nicht die
      /Contents von Signaturen), setzt /Length, ergänzt das /Encrypt-Objekt, /ID, für PDF 1.7 `/Extensions /ADBE` Stufe 8
      und schreibt eine neue Querverweistabelle. Alles andere (XRef-Stream, /Prev, schon verschlüsselt) wird abgelehnt,
      nichts wird geraten. `Aes256Encryption`: zufälliger 256-Bit-Schlüssel, /U, /O mit Algorithmus 2.B
      (SHA-256/384/512, AES-128-Runden), /UE, /OE (Algorithmen 8/9), /Perms (10); Passwort SASLprep-ähnlich vorbereitet
      (NFKC, Sonderleerzeichen, unsichtbare Zeichen), UTF-8, höchstens 127 Bytes (`PasswordRules` lehnt längere ab, PDFium
      kürzt nicht). Keine Berechtigungsmatrix: /P = -4 (alles erlaubt), Besitzer-Passwort = Öffnen-Passwort.
    - **Prüfung vor dem Ersetzen** (`DocumentSaver.Protect`): PDFium muss die Datei ohne Passwort ablehnen und mit Passwort
      mit derselben Seitenzahl öffnen; sonst wird nichts geschrieben. Danach lädt der Tab die geschützte Datei mit dem
      Passwort. Unabhängig geprüft mit qpdf 12.3.2 (`--check`): „No syntax or stream encoding errors“, R6/AESv3, ohne
      Passwort „invalid password“.
    - **Bedienung:** Menü → „Mit Passwort schützen …“: Passwort und Bestätigung (maskiert, „Passwort anzeigen“; leer, zu
      lang oder ungleich wird mit Grund abgelehnt), dann „Speichern unter“ mit Vorschlag `Name_geschützt.pdf`;
      Überschreiben des Originals nur nach Rückfrage. Bei einer geschützten Datei ohne Besitzer-Rechte erst das
      Besitzer-Passwort.
    - **Tests:** `PdfSecurityTests` (Parser, AES-256, Passwortregeln, Ablehnung von XRef-Streams), `PasswordProtectTests`
      (Rundlauf: schützen → ohne Passwort abgelehnt → mit Passwort gleicher Inhalt: Seiten, Text, Links; echtes Formular),
      `PasswordOpenTests` (RC4-40, RC4-128 und AES-128 erzeugt eine reine Testhilfe `LegacyEncryption` mit MD5/RC4, die
      nicht ins Produkt gehört; AES-256 das Produkt; richtig/falsch/leer, Besitzer ≠ Benutzer, nur Besitzer-Passwort,
      beschädigt, unbekanntes Verfahren, Sitzung mit Rendern/Index/Suche/Links/Druck-PDF, kein Passwort im Log). Die
      Test-PDFs entstehen im Test, nichts Binäres im Repository. UI-Szenario „password“ (erzeugt seine geschützten
      Dateien aus `links.pdf` mit dem Produktcode).
95. **Inhaltsverzeichnis in der Seitenleiste (Phase L5).** Bestandsaufnahme: Lesezeichen wurden nicht gelesen; die Leiste
    zeigte nur Miniaturen; ein Menü „Anzeige“ gab es nicht (das Hauptmenü ist eine Liste), es ist jetzt ein Untermenü.
    - **Lesen** (`PdfiumOutline`, `PdfiumDocument.ReadOutline`, im Hintergrund unter der PDFium-Sperre, einmal pro
      Dokument und nach dem Speichern erneut): `FPDFBookmark_GetFirstChild`/`GetNextSibling`/`GetTitle` (UTF-16LE;
      PDFium dekodiert PDFDocEncoding- und UTF-16BE-Titel), Ziel aus `FPDFBookmark_GetDest`, sonst aus einer GoTo-Aktion
      (`FPDFBookmark_GetAction` + `FPDFAction_GetDest`), Seite und Position wie bei den Links (`FPDFDest_GetDestPageIndex`,
      `FPDFDest_GetLocationInPage`). Die Baumlogik liegt im Core (`OutlineBuilder`, `DocumentOutline`, `OutlineEntry`) und ist
      ohne PDFium getestet. **Schutz:** Ein Lesezeichen, das ein zweites Mal erreicht wird (Zyklus über /First oder /Next),
      beendet seinen Zweig; höchstens 32 Ebenen und 10.000 Einträge, Titel höchstens 300 Zeichen; gekürzte Bäume werden
      protokolliert. **Lazy:** Der Baum legt die Elemente eines Zweigs erst beim Aufklappen an (WPF-`TreeView` mit
      Virtualisierung, `OutlineItem.Children` erst bei Bedarf); gelesen wird in einem Durchgang, weil PDFium-Handles nur
      unter der Sperre und nicht auf dem UI-Thread benutzt werden dürfen.
    - **Anzeige:** Menü → „Anzeige“ → „Miniaturen“ / „Inhaltsverzeichnis“ (sich ausschließend, Häkchen). Die Wahl ist
      die Einstellung `SidebarView` (Standard Miniaturen) und gilt für jedes Dokument mit Inhaltsverzeichnis. Ohne
      Inhaltsverzeichnis ist der Eintrag deaktiviert und die Leiste zeigt Miniaturen; die Wahl bleibt erhalten und greift
      beim nächsten Dokument mit Inhaltsverzeichnis wieder (auch beim Tabwechsel). Die Wahl blendet die Leiste ein, falls
      sie verborgen war. Solange das Inhaltsverzeichnis sichtbar ist, ist die Miniaturen-Leiste ausgeblendet; sie bricht
      dabei ihre Render-Aufträge ab (`IsVisible`) und fordert keine neuen an (gemessen: 0 neue Miniaturen beim Blättern
      durch das ganze Dokument).
    - **Bedienung:** Klick auf eine Überschrift springt zur Zielseite und, wenn das Ziel eine Position hat, an diese
      Stelle (oben in der Ansicht); Alt+← zurück. Der Sprung läuft über denselben Weg wie interne Links
      (`PdfCanvas.JumpToDestinationAsync`, aus `FollowInternalLinkAsync` herausgelöst): Zielseite über die Quellseite
      (`LinkNavigation.FindPage`), auch nach Umsortieren, Löschen und Einfügen. Tastatur: Pfeile bewegen, Enter springt,
      ←/→ klappen zu/auf (Standard der `TreeView`), Klick auf den Pfeil klappt nur. Einträge ohne gültiges Ziel (fehlendes
      Ziel, Seite außerhalb des Dokuments, Ziel ist keine Seite) stehen grau und kursiv da, Tooltip „Kein gültiges Ziel“,
      ein Klick meldet das nur in der Statusleiste. Lange Titel werden mit „…“ gekürzt, der Tooltip zeigt Titel und Seite.
    - **Beispiel und Tests:** `samples/toc.pdf` (New-SamplePdfs.ps1, reines ASCII, byte-gleich mit `TocPdf` der
      Integrationstests): drei Ebenen, Ziele mit und ohne Position, GoTo-Aktion statt /Dest, ungültiges Ziel, Eintrag
      ohne Ziel, Titel als UTF-16BE und in PDFDocEncoding. `OutlineBuilderTests` (Ebenen, Zyklus, Grenzen, Titel),
      `OutlineTests` (echtes PDFium: Titel mit Umlauten, Ebenen, Zielseiten und Positionen, Dokument ohne Gliederung,
      zyklische Datei), `SettingsTests` (Standard, Korrektur, Rundlauf), UI-Szenario „toc“.
    - **Grenzen:** Der Aufklappzustand wird beim Tabwechsel nicht gemerkt. Speichern mit Zusammensetzen (Seiten
      gelöscht, eingefügt) verliert die Lesezeichen (Entscheidung 29); dann ist das Inhaltsverzeichnis danach leer.
      Ziele in anderen Dateien und das Zoom-Feld eines Ziels werden ignoriert (wie bei Links).
96. **Fehlerkorrektur Passwortschutz: Dateien mit Objekt-/XRef-Streams schützen, Öffnen ohne Ausnahme (Phase L4).**
    Gemeldet: „Mit Passwort schützen …“ scheiterte bei einer normalen Datei mit „Objekt- und Querverweis-Streams werden
    nicht unterstützt“, und beim Öffnen einer geschützten Datei hielt Visual Studio mit „Das Dokument ist
    passwortgeschützt“ als „vom Benutzer nicht behandelte Ausnahme“ an.
    - **Ursache Schützen:** Die Messung in Entscheidung 94 war unvollständig. Speichert PDFium ein ganzes Dokument
      (`FPDF_SaveAsCopy` auf der Arbeitskopie, Entscheidung 81), schreibt es zwar eine klassische Querverweistabelle und
      jedes Objekt einzeln, kopiert aber den alten XRef-Stream (`/Type /XRef`) der Originaldatei als gewöhnliches
      Objekt mit, obwohl ihn nichts mehr verwendet (nachgestellt mit `ObjectStreamPdf`; das Objekt-Stream-Objekt selbst
      ließ PDFium weg, weil es als solches bekannt war). Die meisten aktuellen PDFs (Word, Acrobat, Browser) haben
      XRef-Streams, deshalb traf es fast jede echte Datei. Der Verschlüssler lehnte jedes Objekt dieser Art ab.
    - **Lösung:** `PdfEncryptor` lässt solche Reste weg: XRef-Streams, Objekt-Streams (`/Type /ObjStm`) und das
      Linearisierungs-Dictionary (`/Linearized`, es beschreibt die alte Datei und würde Readern falsche Längen nennen).
      Weggelassen wird nur, wenn weder ein verbleibendes Objekt noch der Trailer darauf verweist; sonst wird die Datei
      weiterhin abgelehnt und nichts geschrieben. Verschlüsselt würde ein XRef-Stream ohnehin nicht (ISO 32000-2,
      7.6.2), ein unverschlüsselter Rest in einer verschlüsselten Datei wäre unsauber; Umnummerieren ist nicht nötig (die
      Nummern bleiben frei, das /Encrypt-Objekt bekommt die nächste freie Nummer). Als Querverweistabelle der Datei
      selbst wird ein XRef-Stream weiterhin abgelehnt (PDFium schreibt nie eine).
    - **Geprüft** an über 1.000 echten PDFs verschiedener Hersteller (nur gelesen): ganzes Dokument speichern wie die
      App, schützen, ohne Passwort abgelehnt, mit Passwort gleiche Seitenzahl und gleicher Text der ersten drei Seiten:
      alle in Ordnung (schon verschlüsselte übersprungen). Das Ausgabeformat ist unverändert (nur weniger Objekte), die Prüfung mit qpdf aus Entscheidung 94
      gilt daher weiter.
    - **Ursache Öffnen:** Kein Fehler im Ablauf: PDFium meldet „Passwort nötig“, `SessionFactory` fing die
      `PdfOpenException` nach dem `await` und zeigte den Passwortdialog (geprüft mit der gemeldeten Datei, AES-256 von
      einem anderen Programm). Die Ausnahme wurde aber in einem `Task.Run` geworfen; mit „Nur mein Code“ hält der
      Debugger dort als „vom Benutzer nicht behandelt“ an, weil der Task (Framework-Code) sie fängt. Wer dann „Debuggen
      beenden“ wählt, sieht keinen Dialog. Dasselbe galt für die Prüfung „ohne Passwort abgelehnt“ in
      `DocumentSaver.Protect`.
    - **Lösung:** Ein Passwort abzufragen ist der normale Weg, keine Ausnahme. `PdfiumDocument.TryOpen` (Pfad oder Bytes)
      gibt ein `PdfOpenResult` zurück (Dokument oder Fehler, die `PdfOpenException` wird erzeugt, nicht geworfen);
      `Open` wirft wie bisher (`GetDocument`). `SessionFactory.Create` liefert Sitzung oder Fehler, `OpenAsync` fragt
      ohne Ausnahme nach dem Passwort; beschädigte und unlesbare Dateien laufen ebenfalls ohne Ausnahme im Worker zur
      `TabOpenException`. `DocumentSaver.Protect` prüft mit `TryOpen`. Auf dem Weg des Fehlers wird der native Puffer
      freigegeben, kein PDFium-Handle bleibt offen.
    - **Tests:** `PdfSecurityTests` (Reste weglassen, Ablehnung, wenn noch verwiesen wird), `PasswordProtectTests`
      (ganzes Dokument mit Objekt-/XRef-Streams über `DocumentSaver.Protect` und wie das Menü über
      `DocumentSaver.SaveAsync` mit Passwort), `PasswordOpenTests` (`TryOpen`: fehlendes, falsches, richtiges Passwort,
      unlesbar, leer; `SessionFactory.Create` ohne Ausnahme).
97. **Zoomfeld: erster Klick markiert nur die Zahl (Ergänzung zu Entscheidung 92).** Wunsch: Beim Klick ins Zoomfeld
    soll „ %“ nicht mitmarkiert werden. Erster Klick und Tab markieren jetzt nur die Zahl („100“ von „100 %“); Tippen
    ersetzt sie, „ %“ bleibt stehen („200 %“), Enter übernimmt wie bisher. Welcher Teil markiert wird, bestimmt
    `ToolbarInput.ZoomNumberRange` im Core (erste zusammenhängende Folge aus Ziffern, Komma, Punkt, Vorzeichen; ohne
    Zahl der ganze Text); `SelectAllOnFocus.Attach` nimmt diesen Bereich optional entgegen. Das Seitenfeld markiert
    weiter alles. Wer selbst „87,5 %“ tippt, bekommt „87,5 % %“ ins Feld; das liest sich trotzdem (alle „%“ werden
    ignoriert) und wird nach Enter wieder als „88 %“ angezeigt. Tests: `ToolbarInputTests`, UI-Szenario „inputselect“
    (Klick, Tippen, Tab).
98. **Fehlerkorrektur: Andocken unter dem Debugger (Ergänzung zu Entscheidungen 84 und 88).** Meldung: Seit den
    letzten Änderungen ließ sich ein Fenster nicht mehr an eine Tab-Leiste andocken. Ursache war nicht Phase L, sondern
    die Umgebung: Die App lief aus Visual Studio mit der XAML-Diagnose (`WpfTap`). Die legt über jedes WPF-Fenster ein
    eigenes Fenster im Prozess der App (`HwndWrapper`, dem Hauptfenster gehörend, genau dessen Rahmen, in der
    z-Reihenfolge direkt darüber, `WS_EX_LAYERED | WS_EX_NOACTIVATE`, ohne `WS_EX_TRANSPARENT`). Die Zielsuche sah es als
    fremdes Fenster über der Zielleiste; da es schon beim Beginn der Verschiebung mit demselben Rahmen da war, galt es
    auch nach `StableWindows` als Abdeckung. Das Protokoll zeigte es unter `tabs: windows at the release point` direkt
    vor dem Zielfenster. Dasselbe traf das Ziehen einzelner Tabs, das dieselbe Fensterliste nutzt. Korrektur: Welche
    Fenster verdecken, entscheidet jetzt `WindowCovers.IsCover` (Core) für `NativeWindows.WindowsAt` und
    `VisibleWindows`: durchklickbare Fenster (geschichtet und transparent) wie bisher nie; geschichtete, nicht
    aktivierbare Fenster des eigenen Prozesses (Overlays wie diese Diagnose-Ebene, QuickInfos) ebenfalls nie, denn
    Fenster der App selbst sind nie nicht aktivierbar. Nicht aktivierbare Fenster anderer Prozesse
    (Bildschirmtastatur) verdecken weiter, ebenso gewöhnliche Popups und Dialoge der App. Tests:
    `WindowDockPolicyTests` (Regel mit den gemessenen Stilen, Zielsuche mit einem Overlay genau über dem Ziel),
    UI-Szenario „windock“ (Fenster wie die Diagnose-Ebene über dem Zielfenster), Checkliste „Tabs und Fenster“
    Punkt 24.

99. **Phase M: Bestandsaufnahme M1–M6 und modernes Erscheinungsbild (M7).**
    - **Ausgangslage (M0):** Die Aufgaben M1–M6 decken sich mit Phase L1–L6 (Entscheidungen 91–97), die schon auf
      `origin/main` gemergt war (PR #7); der lokale `main` stand 13 Commits dahinter. Gearbeitet wurde deshalb auf einem
      neuen Branch `feature/modern-ui` ab `origin/main` (kein Commit auf `main`, nichts gepusht). Einen Stand „K8“ gibt es im
      Repository nicht (Phasen J und L); maßgeblich war der neueste gemergte Stand. Build ohne Warnungen, 1.283 Unit- und
      175 Integrationstests grün.
    - **M1–M6 geprüft, nichts zu ändern:** UI-Szenarien „searchmark“ (Text schwarz, kein Rahmen, nichts links vom Treffer,
      gedrehte Seiten, erster Frame ≤ 1,2 ms, danach ≤ 0,1 ms), „inputselect“, „password“, „toc“, „links“, „searchindex“ und
      alle Tests bestehen. Bewusste Abweichungen: Der erste Klick ins Zoomfeld markiert nur die Zahl (Entscheidung 97, ein
      späterer ausdrücklicher Wunsch); für M4c gibt es keine neue Bibliothek, die Verschlüsselung ist eigener Code
      (Entscheidung 94).
    - **Hell, ruhig, eine Quelle:** Die Oberfläche war ein Mix aus klassischen Systemsteuerelementen (graue Verläufe,
      Trennlinien, GroupBox-Rahmen), dunkler Seitenleiste (`#46494F`) und dunklem Dokumenthintergrund (`#5A5D63`), Farben
      in rund 20 Dateien verstreut, Dialoge mit Abständen von 14, 16 und 18 DIP, Schaltflächen ohne Primärfarbe, Fehler
      teils als zusätzliche Meldung. Neu: `Theme/DesignTokens.cs` (Farben, Schrift, Größen, Abstände, Radien),
      `ThemeResources` (Ressourcenschlüssel, dynamisch: ein Dunkelmodus braucht nur einen zweiten Wertesatz) und
      `Theme/Controls.xaml` (implizite Stile und die `ToolBar`-Stilschlüssel; keine Theming-Bibliothek, keine neue
      Abhängigkeit). Schaltflächen bekommen ihre Höhe (32 DIP) als `Height`, nicht als `MinHeight`, damit Schaltflächen mit
      eigener fester Größe (Tab-×, Farbfelder) sie behalten. Die Editoren für Formularfelder und Text-Boxen auf der Seite
      behalten das schlichte WPF-Aussehen (`UsePlainControls`), weil sie genau über dem Feld liegen müssen.
    - **Suchmarkierung:** Die Markerfarben stehen jetzt in den Tokens (gelb `#FFE45C`, orange `#FFA040`, leicht
      harmonischer als vorher); `SearchHighlight.Apply` im Core bekommt die Farbe als Parameter. Der Zähler heißt
      „3 / 27“ statt „3 von 27“; „+“ (Index läuft) und „ …“ (Suche läuft) bleiben der Fortschrittshinweis, die Prozentzahl
      des Index bleibt in der Statusleiste (Entscheidung 75). „Groß-/Kleinschreibung beachten“ ist ein kompakter Umschalter
      „Aa“ im Panel, Alt+G wirkt wie vorher.
    - **Werkzeugleiste und Seitenleiste:** Das Wort „Seite“ vor dem Seitenfeld entfällt („[3] von 500“), der Button
      „Seiten“ ist ein Symbol mit Tooltip. Neu ist nur der Umschalter Miniaturen/Inhaltsverzeichnis oben in der
      Seitenleiste; er nutzt dieselben Befehle wie Menü → „Anzeige“.
    - **Dialoge:** `Theme/DialogLayout` für Passwort, neues Passwort, Link-Rückfrage, ungespeicherte Änderungen,
      Druckfortschritt und die beiden Ja/Nein-Speicherfragen („Passwortschutz geht verloren“, „Original überschreiben?“,
      jetzt `ConfirmDialog` statt System-Meldung, Standard weiterhin „Nein“). Fehlermeldungen von Ausnahmen (Speichern,
      Drucken fehlgeschlagen) bleiben System-Meldungen: Sie sind selten und haben kein Feld, an dem sie stehen könnten.
    - **Einstellungen:** Kategorien „Allgemein“, „Anzeige“, „Suche“, „Links“ (nur Kategorien mit Einstellungen; „Drucken“
      hat keine bearbeitbare Option, der Hinweis auf den Druckdialog steht unter „Allgemein“). Fenster 820 × 620 DIP statt
      700 × 580. Verhalten unverändert (sofort wirksam, „Schließen“, Zurücksetzen pro Kategorie, Datei beim Schließen),
      Datei und Schlüssel unverändert; eine gespeicherte Kategorie „Allgemein“/„Anzeige“ bleibt gültig (`SettingsTests`:
      Datei der Vorversion behält jeden Wert und wird mit denselben Schlüsseln zurückgeschrieben).
    - **Drucken:** nur Anordnung und Aussehen; einen Zoom der Vorschau gab es nicht, er wurde nicht ergänzt (keine neuen
      Funktionen). Der Windows-Druckdialog wird nirgends nachgebaut.
    - **Qualität:** PerMonitorV2 (Manifest) wie bisher; das Szenario „design“ rendert alle Bereiche bei 100, 150 und
      200 % (Vektorinhalt bei der jeweiligen Skalierung). Kontrast: `DesignTokenTests` prüft alle Paare auf WCAG AA und
      sucht Farbliterale außerhalb der Tokens (erlaubt nur Dokumentinhalt: Papierweiß, Tinte, Feldfarben, Benutzerfarben
      der Werkzeuge, Diagnose-Overlays). Rendering-Pfad unverändert (UI-Test: schnelles Scrollen max. 5,2 ms pro Frame,
      Suchmarkierung ≤ 1,2 ms). Namen und Automation-Namen der Steuerelemente sind erhalten; alle UI-Szenarien laufen.
100. **Fehlerkorrektur: Bilder lassen sich wieder in die Seitenleiste ziehen (Phase O1).**
    - **Diagnose:** Neu `DropDiagnostics` (`PDFVIEWER_DROP_LOG=1`, Zeilen `drop:` im Log): DragEnter, DragOver, DragLeave
      und Drop des Fensters auf dem Hin- und Rückweg mit Zielelement und benannten Vorfahren, AllowDrop, Formaten,
      erlaubten und gewählten Effekten und Handled. Weil sich die OLE-Mausschleife des Explorers nicht skripten lässt,
      treibt `OleDropSimulator` WPFs eigenes OLE-Drop-Ziel des Fensters (dasselbe Objekt, das Windows beim echten Ziehen
      aufruft) mit einem echten `DataObject` an einem Bildschirmpunkt: Trefferprüfung, AllowDrop, Ereignisweg und der an
      den Explorer gemeldete Effekt sind die eines echten Ziehens.
    - **Ursache:** Über den Miniaturen funktionierte das Einfügen weiterhin (AllowDrop, Hintergrund, Dateifilter,
      Umwandlung und Undo waren in Ordnung; Groß-/Kleinschreibung der Endungen wurde schon ignoriert). Seit dem
      Inhaltsverzeichnis (L5, Entscheidung 95) und dem Kopf der Seitenleiste mit dem Umschalter (M7.4) ist aber nur noch
      ein Teil der Leiste die Miniaturansicht: Über dem Inhaltsverzeichnis – das bei Dokumenten mit Lesezeichen zu sehen
      ist, sobald es einmal gewählt wurde – und über dem Kopf hatte niemand das Ereignis behandelt, es stieg zum Fenster
      auf, und dessen Regel für die Hauptansicht öffnete Bilder als **neues Dokument in einem neuen Tab** statt Seiten
      einzufügen (Ursachen a/d/f der Aufgabe). Nebenbei meldete der Fenster-Drop den Effekt des Explorers unverändert
      zurück („Kopieren, Verschieben, Verknüpfen“) statt „Kopieren“, und Bilder neben PDFs wurden auf der Hauptansicht
      stillschweigend übergangen; Bilder auf der Tab-Leiste wurden als PDF geöffnet und scheiterten.
    - **Korrektur, eine Regel:** `DropRouter` (Core) entscheidet aus Zielbereich (Seitenleiste, Hauptansicht,
      Tab-Leiste), Dateiliste, Einstellung „Neuem Tab/Neuem Fenster“ und Dokumentzustand, was passiert, mit Listen der
      akzeptierten (natürliche Dateinamensfolge) und abgelehnten Dateien und einem kurzen Hinweis. Die ganze Seitenleiste
      ist Drop-Ziel: Über dem Kopf zeigt die Einfügemarke den ersten sichtbaren Platz (die Liste rollt nach oben), über
      dem Inhaltsverzeichnis wechselt die Leiste nach 400 ms auf „Miniaturen“ (wie der Umschalter, sie bleibt dort); wer
      vorher loslässt, fügt nach der aktuellen Seite ein und sieht danach die Miniaturen. Ohne Dokument und während
      Speichern, Export oder Druck zeigt der Cursor „nicht erlaubt“, die Statusleiste sagt warum. Auf Hauptansicht und
      Tab-Leiste öffnen PDFs als Tabs und Bilder zusammen als ein neues Dokument, auch wenn beides gemischt gezogen
      wird; der Effekt ist immer „Kopieren“.
    - **Nutzungsbeschränkungen:** Der Router kennt den Zustand „Dokument verbietet Änderungen“, die App setzt ihn aber
      nicht: Sie setzt Rechte-Bits nirgends durch (Seiten drehen, löschen, Annotationen gehen auch so), ein Verbot nur
      beim Hineinziehen wäre widersprüchlich.
    - **Bilddaten ohne Datei (O1.4):** Ein Bild, das aus einem Browser gezogen wird und nur als „PNG“ oder Bitmap
      ankommt, wird als PNG im Temp-Ordner der App gespeichert und wie eine Datei eingefügt bzw. geöffnet (dieselbe
      Hilfe wie Strg+V). Nicht im Umfang: „virtuelle“ Dateien ohne Pfad (`FileGroupDescriptor`/`FileContents`, z. B.
      Anhänge aus Outlook).
    - **Tests:** `DropRouterTests` (alle Bereiche, Endungen in Groß-/Kleinschreibung, gemischte und unbekannte Listen,
      kein Dokument, Speichern, Nutzungsbeschränkung, Inhaltsverzeichnis, Fenster-Einstellung), `SidebarDropTests`
      (echtes Fenster außerhalb des Bildschirms, PNG und JPG über das OLE-Drop-Ziel auf die Miniaturen: zwei Seiten mehr,
      ein Undo entfernt beide), UI-Szenario „sidebardrop“ (Miniaturen, Kopf, Inhaltsverzeichnis sofort und nach dem
      Wechsel, gemischte Liste, ohne Dokument, Hauptansicht, mit Drop-Protokoll im Bericht).
101. **Werkzeugleiste nur mit Symbolen, Seitenleiste über die volle Höhe, Rückgängig/Wiederherstellen (Phase O2).**
    - **Bestand:** Die Leiste war ein WPF-`ToolBar` mit Text neben den Symbolen (Drehen, Textmarker, Stift, Radieren,
      Textfeld, Felder, Zurücksetzen), einem Zahnrad und einem eigenen `ToolBar` für die Suche; die Seitenleiste begann
      unter der Werkzeugleiste. Der zentrale Undo-Stack (`PageListModel`) hatte schon Beschreibungen
      (`UndoDescription`), aber keine Schaltflächen und kein Ereignis für Änderungen der Historie.
    - **Kein `ToolBar` mehr:** Dessen Überlauf schiebt Elemente einzeln vom Ende her weg und kennt keine Prioritäten.
      Jetzt sind die Gruppen `StackPanel`s in einem Raster (links, „…“, Abstand, rechts) mit `FocusManager.IsFocusScope`
      wie beim `ToolBar`, damit Befehle der Schaltflächen weiter an das fokussierte Dokument gehen. Welche Gruppe in
      „…“ wandert, entscheidet `ToolbarOverflow` (Core) aus den gemessenen Breiten; verschoben werden die Elemente selbst
      (kein Nachbau als Menüeinträge), so funktionieren Split-Buttons, Felder und Zustände dort unverändert. Gemessen
      wird an der Innenbreite des Rahmens: Das Raster selbst wird von WPF so breit angeordnet wie sein Inhalt.
    - **Daten statt verstreuter Texte:** `ToolbarConfiguration` (Core) hält Reihenfolge, Prioritäten, Namen und
      Tooltips („Name (Kürzel)“, darunter optional ein Satz); die App setzt daraus `AutomationProperties.Name` und
      Tooltips, das UI-Szenario „toolbar“ vergleicht die echte Reihenfolge damit. Nicht genannte Elemente (Format der
      Text-Box, Formulare) stehen in ihrer bisherigen Reihenfolge hinter dem Seitenfeld.
    - **Ein Seitenleisten-Button:** Das Element wird beim Ein-/Ausblenden umgehängt (Werkzeugleiste ↔ Kopf der Leiste),
      Befehl, Zustand und Fokus bleiben. Die Seitenleiste reicht über alle Zeilen des Inhaltsrasters; die Statusleiste
      steht deshalb nur unter der Hauptansicht.
    - **Rückgängig/Wiederherstellen:** Neues Ereignis `PageListModel.HistoryChanged` (Seiten, Annotationen, Formulare,
      Undo, Redo, Laden); `UndoRedoState` (Core) liefert Zustand und Tooltip („Rückgängig: Seite 4 nach rechts gedreht
      (Strg+Z)“), deaktiviert ohne Dokument und während Speichern/Export/Druck. Die Schaltflächen rufen den Stack der
      aktiven Sitzung direkt auf, nicht `ApplicationCommands.Undo`: Hat ein Textfeld den Fokus, gilt Strg+Z weiter für
      das Feld, die Schaltfläche aber immer für das Dokument. Aktualisiert wird bei jeder Änderung, beim Tabwechsel
      (`AttachModel`) und bei Änderungen des Speicherzustands.
    - **Gestaltung:** Klickflächen mindestens 32 × 32 DIP (Pfeil eines Split-Buttons 20 × 32, zusammen 52), Symbole
      16 DIP, Umschalter und aktive Werkzeuge mit Akzent-Hintergrund, feine Trennlinien statt Abständen (nur Symbole
      brauchen eine sichtbare Gruppierung). Mindestbreite des Fensters 640 DIP. Hochkontrast: Die Werkzeugleiste nutzt
      dieselben Tokens wie der Rest der Oberfläche (Entscheidung 99), es gibt kein eigenes Kontrastdesign.
    - **Prüfung:** `ToolbarTests` (Reihenfolge, Prioritäten, Überlauf bei vielen Breiten, nichts geht verloren,
      Undo/Redo-Zustand, Sitzungswechsel, `HistoryChanged`), `IconGlyphTests` (jedes Symbol in beiden Schriften),
      UI-Szenario „toolbar“ (Reihenfolge über Automation-Namen, kein Einstellungs-Button, Undo/Redo-Klicks und Tabwechsel,
      Seitenleiste verschiebt die Leiste: 0,9 ms für das Umschalten, keine neu gerenderten Kacheln, Zoom und Position
      gleich; 640/760/1000 DIP mit und ohne Seitenleiste ohne abgeschnittene Elemente; Tab-Reihenfolge; Aufnahmen bei
      100/150/200 %). Regression (O3): Such-Popup 6 DIP unter der Werkzeugleiste an ihrem rechten Rand, Drehen-,
      Stift- und Textmarker-Menü unter ihrem Split-Button, jeweils mit und ohne Seitenleiste; voller UI-Lauf ohne Fehler.
102. **Textspalten: Auswahl und Kopieren folgen den Spalten.** Anlass: In einem gescannten Lehrbuch mit OCR-Textebene
     (eine Tabelle mit fünf schmalen Textspalten und senkrechten Linien) markierte die Auswahl ganze Zeilen über alle
     Spalten, kopiert kam der Text zeilenweise verschachtelt heraus („…hwester K, der⇥berauben. Zu die-⇥killer K …“).
     Ursache: Die Zeilenbildung (Entscheidung 24) clusterte einen ganzen Textstrom nach der Mittellinie. Weite
     Spaltenlücken teilten eine Zeile nur in Teile derselben Zeile (Tabulator), die Leseordnung blieb zeilenweise.
     - **Spaltenerkennung (`ColumnDetector`, Core):** rekursiver XY-Schnitt über die Zeichenboxen eines Stroms im
       Leserahmen, vor der Zeilenbildung, in drei Schritten:
       1. Text quer über den Spalten wird abgetrennt: Der Block wird an waagerechten Lücken von mindestens 0,8
          Zeichenhöhen in Bänder geteilt (`ColumnBlockGapFactor`). Ein Band, das über die Mitte einer Spaltenlücke des
          größten Bands hinwegläuft (Überschrift oder Einleitung über einer Tabelle, Fußzeile, Absatz zwischen zwei
          Spaltenblöcken), wird ein eigener Block; die Bänder dazwischen bleiben zusammen. Spaltenköpfe, die breiter
          als der Text darunter sind und nur in die Lücke hineinragen, bleiben bei ihrer Spalte.
       2. Spaltenlücken: senkrechte Streifen ohne Zeichen über die ganze Höhe des Blocks, mindestens eine Zeichenhöhe
          breit (`ColumnGutterFactor`). Ein Teil schmaler als 15 mittlere Zeichenbreiten (`ColumnMinChars`, 0 schaltet
          ab) wird mit dem Nachbarn verbunden (Nummernspalte, ein Wort an derselben Stelle jeder Zeile). Die Wortlücken
          von Blocksatz liegen nie über eine ganze Spalte untereinander.
       3. Die Teilung gilt nur, wenn jeder Teil Fließtext ist (oder selbst Spalten enthält): mindestens 3 Zeilen
          (`ColumnMinLines`), und mindestens die Hälfte der aufeinanderfolgenden Zeilen ist voll, das erste Wort der
          nächsten Zeile hätte also nicht mehr gepasst (`ColumnFlowRatio`, dieselbe Regel wie für Absätze,
          Entscheidung 34). Tabellen mit einem Eintrag pro Zeile (Nummern, Begriffe, kurze Zellen) bleiben zeilenweise
          mit Tabulator. Ohne Spaltenlücke über den ganzen Block werden die Bänder einzeln untersucht.
       Spaltenlücken haben Vorrang vor waagerechten Lücken: Spalten werden nacheinander gelesen, jede von oben nach
       unten, auch wenn Absatzlücken zufällig in allen Spalten auf gleicher Höhe liegen. Ohne Spalten ist der Strom ein
       Block und das Ergebnis bitgleich zu vorher (Test).
     - **Zeilen und Leseordnung:** Jeder Block bekommt eigene Zeilen (`TextLine.Block`, Zeilennummern durchgehend,
       Teile einer Zeile gibt es nur innerhalb eines Blocks). Leseordnung: Blöcke in Reihenfolge (Spalten in
       Leserichtung, also links nach rechts), darin Zeilen von oben nach unten. Ein Absatz endet am Blockende
       (`ParagraphDetector`). Damit liefern Strg+A und Kopieren Spalte für Spalte, und eine Auswahl von Spalte 1 nach
       Spalte 2 umfasst den Rest von Spalte 1 und den Anfang von Spalte 2. Gedrehte Seiten brauchen keinen Sonderfall.
     - **Hit-Test:** zuerst der nächste Block (Abstand zu seinem Rechteck, `TextFlow.Blocks`), darin wie bisher die
       Zeile per Binärsuche. Ein Strom ohne Spalten hat genau einen Block, der Hit-Test ist derselbe.
     - **Tabellenlinien:** Vektorlinien gehören nicht zur Textebene (und bei Scans zum Bild); maßgeblich ist der
       Weißraum, den eine Linie mit ihrem Zellenabstand ohnehin lässt. Senkrechte Striche als Zeichen (`|`, `¦`, `│`
       u. a., aus Linien gelesen oder getippt) versperren keine Lücke. Stehen sie in einer angenommenen Spaltenlücke,
       sind sie `CharClassification.TableRule` und wie Wasserzeichen ausgeschlossen (nie markiert, gesucht, kopiert).
     - **Suche:** Die Leseordnung ist auch der Suchtext. Suchtext aus Rohzeichen und aus `PageText` bleiben bitgleich
       (beide über `TextLayoutBuilder`); `SearchIndexStore.TextVersion` ist jetzt 2, alte Indexdateien gelten nicht
       mehr. Phrasen über einen Zeilenumbruch in einer Spalte werden jetzt gefunden, Phrasen quer über Spalten nicht
       mehr.
     - **Grenzen:** Eine Überschrift, die ohne zusätzlichen Abstand (unter 0,8 Zeichenhöhen) direkt über den Spalten
       steht, verhindert die Erkennung, dann bleibt es zeilenweise wie bisher. Tabellen mit mehreren Zeilengruppen
       untereinander werden Spalte für Spalte über alle Gruppen gelesen. Ein Absatz, der am Ende einer Spalte umbricht
       und in der nächsten weitergeht, wird mit Zeilenumbruch kopiert. Zwei Tabellenspalten aus gleich langen,
       breiten Einzeilern gelten als Textspalten. Lesefehler der OCR (im Beispiel „I“ statt „T“, „Splitzc“) stammen
       aus der Texterkennung, nicht aus der Auswahl (Entscheidung 33).
     - **Prüfung:** `ColumnLayoutTests` (fünf Spalten mit Überschrift und Fußzeile Spalte für Spalte, jede Zeile in
       ihrer Spalte, Ziehen von Spalte 1 nach 2 samt Markierungsrechtecken, Hit-Test in Spalte und Lücke,
       Spaltenköpfe breiter als der Text, Scan mit
       versetzten Grundlinien und Wortgrößen, schmaler Blocksatz mit weiten Wortlücken, Tabelle mit Einzeilern bleibt
       zeilenweise, einspaltiger Text unverändert, abschaltbar, gedrehte Seiten, Linien-Zeichen in der Lücke),
       `SearchIndexTests` („text columns“: Rohtext gleich `PageText`), Integrationstest `ColumnTextTests` (echte PDF
       `ColumnPdf`, auch 90° gedreht, Ziehen, Suchtext), UI-Szenario „columns“ (`samples/columns.pdf`: Strg+A mit allen
       Absätzen am Stück und in Spaltenfolge, Ziehen von Spalte 1 nach 2 ohne Wörter anderer Spalten, Markierung nur in
       diesen Spalten, Aufnahmen `columns-select-all`/`columns-drag`). Alle bisherigen Tests (Wasserzeichen, Randtext,
       Randbeschriftungen, OCR, Absätze) unverändert grün. Das Szenario „rotation“ zieht auf der gedrehten Seite jetzt
       erst, wenn beide Punkte im Bild sind: Vorher lag der Startpunkt außerhalb der Ansicht, die Autoscroll-Zeit
       bestimmte das Ergebnis, und die Gleichheit mit der aufrechten Auswahl war Zufall (beide falsch).
103. **Programmsymbol.** Ein eigenes Symbol (selbst gestaltet, keine fremde Grafik, keine Lizenzfrage) für Fenster,
     Taskleiste, Task-Manager und Explorer.
     - **Einbindung:** nur `<ApplicationIcon>Assets\AppIcon.ico</ApplicationIcon>` im App-Projekt. Fenster ohne eigenes
       `Icon` zeigen in WPF das Symbol der EXE; deshalb setzt kein Fenster `Icon`, und auch Dialoge und abgerissene
       Tab-Fenster bekommen es ohne weiteren Code. Windows wählt dabei selbst die passende Größe für Titelleiste
       (klein) und Taskleiste/Alt+Tab (groß); ein `Window.Icon` aus einer ICO-Datei nähme dagegen nur ein Bild und
       skalierte es.
     - **ICO-Datei:** zehn Größen (16, 20, 24, 32, 40, 48, 64, 96, 128, 256 px) für 100–200 % Anzeigeskalierung, alle
       als PNG-Einträge (ab Windows Vista). Erzeugt mit `Assets/New-AppIcon.ps1` aus `AppIcon.png` über GDI+
       (`System.Drawing`, Teil von Windows), ohne zusätzliches Werkzeug.
     - **Vorlage bereinigt:** Im gelieferten Bild war die rote Fläche nur zu 75 % deckend (auf dunkler Taskleiste wäre
       sie dunkler und der Hintergrund durchscheinend), um den Lupengriff lag ein halbtransparenter grauer Schatten,
       und außerhalb gab es fast unsichtbares Rauschen. `AppIcon.png` ist die Vorlage mit deckendem Rot im Farbton wie
       auf weißem Grund (`#FF524D`), ohne Schatten und Rauschen, quadratisch zugeschnitten mit der roten Fläche in der
       Mitte; der Griff ragt wie im Entwurf rechts unten heraus.
     - **Prüfung:** App gestartet, `WM_GETICON` (groß 56 px, klein 28 px bei 175 %) und das Symbol der EXE zeigen das
       neue Bild.
104. **Umstellung auf .NET 10 LTS.** Anlass: .NET 8 wird seit dem 10.11.2026 nicht mehr unterstützt.
     - **Zielframeworks:** `net10.0` für Core, Pdfium und `PdfViewer.Tests`, `net10.0-windows10.0.19041.0` für App und
       Integrationstests. `SupportedOSPlatformVersion` bleibt 10.0.17763.0 (Windows 10 1809), zur Laufzeit wird die
       .NET 10 Desktop Runtime gebraucht. C# bleibt 12 (`LangVersion` fest, Entscheidung 22): C# 14, der Standard von
       .NET 10, ändert Bedeutungen (`field` in Eigenschaften, Überladungsauflösung mit Spans) und ist ein eigener
       Schritt. Kein `global.json`: Jedes .NET SDK ab 10.0.100 baut das Projekt; gebaut und geprüft wurde mit SDK
       11.0.100 (Analyzer-Stufe `latest-recommended` = Regeln dieses SDK).
     - **Neue Analyzer-Meldungen behoben, nicht abgeschaltet:** CA2026 (neu mit .NET 10: `JsonElement.Parse` statt
       `JsonDocument.Parse(…).RootElement`, das ein `JsonDocument` mit Pool-Puffern nie freigibt) in `SettingsTests`.
       WFO0003 ist keine neue Regel, sondern WFAC010 unter neuem Namen (WinForms-Analyzer seit .NET 9, Entscheidung
       55): Sie verlangt, die DPI-Angabe aus `app.manifest` in `Application.SetHighDpiMode` bzw. die Eigenschaft
       `ApplicationHighDpiMode` zu verlegen. Beides wirkt nur über `ApplicationConfiguration.Initialize` einer
       WinForms-App; WPF liest die DPI-Angabe allein aus dem Manifest, ohne sie wäre die App nur noch
       System-DPI-fähig (unscharf auf dem zweiten Monitor). Die bestehende Ausnahme trägt deshalb den neuen Namen.
     - **Pakete:** PDFiumCore 157.0.8100 ist die neueste Version; das Paket enthält nur `lib/net8.0`, das `net10.0`
       unverändert nutzt (P/Invoke, kein Laufzeitcode, der sich mit .NET 10 ändert). Die Windows-SDK-Projektion wählt
       das SDK implizit: 10.0.19041.87 statt .57, `WinRT.Runtime` 2.3.1 statt 2.2.0; `Windows.Media.Ocr` läuft
       unverändert (OCR-Integrationstests grün). Test-Pakete: Microsoft.NET.Test.Sdk 17.12.0 → 18.12.0,
       xunit.runner.visualstudio 2.8.2 → 4.0.1 (beide für .NET 8 und neuer, Runner für xUnit v2 und v3). xunit bleibt
       2.9.3 (neueste 2.x, `netstandard`); xUnit v3 ist ein anderes Paket (`xunit.v3`) mit geänderter API und keine
       Voraussetzung für .NET 10. Lizenzen unverändert (THIRD-PARTY-LICENSES.md, Nachprüfung 2026-12-01).
     - **Verhalten:** Keine Codeänderung im Produkt nötig. Die bisher von .NET abhängigen Annahmen sind durch Tests
       gedeckt und unverändert: `Uri.AbsoluteUri` lässt internationale Hosts in Unicode (`LinkPolicyTests`),
       `System.Text.Json` liest und schreibt Einstellungen gleich (`SettingsTests`), Drucken über
       `System.Drawing.Printing` und der Spooler (`PrintJobTests`).
     - **Prüfung:** `dotnet build` ohne Warnungen, 1356 Core- und 212 Integrationstests grün (echtes PDFium, WIC,
       Windows-OCR, „Microsoft Print to PDF“). Vollständiger UI-Test (`Run-UiTest.ps1`) grün in 265 s; sein Bericht
       ist mit maskierten Zahlen zeilengleich mit dem letzten Lauf unter .NET 8 (517 Zeilen). Screenshots
       (Hauptfenster 100/150/200 %, Dialoge, Druckvorschau, Formulare, Suchmarkierung, Spalten, Andocken) zeigen keine
       Unterschiede; „windock“ wurde zusätzlich gegen einen .NET-8-Build von `main` verglichen (gleiche Aufnahme). Der
       erste Lauf direkt nach dem Build überschritt die 300-s-Grenze des Skripts (Virenscan der neuen Dateien, siehe
       CLAUDE.md) und brach im letzten Szenario ab; unter .NET 8 lag ein voller Lauf bei etwa 4 Minuten, die Grenze ist
       also knapp.
105. **Versionsnummer, Changelog, „Über PDF-Viewer“, MIT-Lizenz.** Anlass: Die App hatte keine Versionsnummer (es galt
     der SDK-Standard 1.0.0 ohne Festlegung), kein Copyright und keine Lizenz für den eigenen Code.
     - **Eine Stelle:** `Directory.Build.props` legt `Version` (1.0.0) fest; `AssemblyVersion` und `FileVersion` sind
       `$(Version).0`, `InformationalVersion` ist `$(Version)`. Der Git-Commit erscheint nicht in der Versionsnummer:
       Das SDK hängt sonst aus dem Git-Repository `+<commit>` an (Source Link); das ist mit
       `IncludeSourceRevisionInInformationalVersion = false` abgeschaltet (Entscheidung des Nutzers, eine erste Fassung
       zeigte „Version 1.0.0 (Commit 1a2b3c4)“). Dort stehen auch `Product` („PDF-Viewer“),
       `Authors`/`Company` und `Copyright`; das App-Projekt setzt nur `AssemblyTitle` (Beschreibung im Task-Manager).
       Die Version gilt für alle Projekte, es gibt nur ein Produkt. Erlaubt ist nur Major.Minor.Patch (Prüfung im
       Build): Ein Zusatz wie „-beta“ ergäbe keine gültige vierteilige Dateiversion.
     - **app.manifest widerspricht nicht:** Die Quelldatei trägt in `assemblyIdentity` nur den Platzhalter `0.0.0.0`.
       Das Ziel `StampManifestVersion` (App-Projekt, nach `PrepareForBuild`) schreibt eine Kopie mit `$(FileVersion)`
       nach `obj` und bettet diese ein; geschrieben wird nur bei Änderung, inkrementelle Builds bleiben inkrementell.
       Verworfen: die Version im Manifest von Hand pflegen (zweite Stelle) oder per Build-Prüfung erzwingen (weiterhin
       zwei Stellen); `assemblyIdentity` ganz weglassen (für Anwendungen erlaubt, aber ohne Not vom gewohnten Aufbau
       abweichend). Fehlt der Platzhalter, bricht der Build mit einer Meldung ab. Zuerst hing das Ziel vor
       `SetWin32ManifestProperties`; MSBuild führt aber dessen Abhängigkeiten (die das Manifest schon festlegen) vor den
       `BeforeTargets` aus, und eingebettet war weiter der Platzhalter. Deshalb prüft `VersionTests` die fertige DLL
       und EXE, nicht die Projektdatei.
     - **Changelog:** `CHANGELOG.md` nach „Keep a Changelog“ 1.1.0 auf Deutsch mit Semantic Versioning, Abschnitt
       „Unreleased“ oben. 1.0.0 fasst die Hauptfunktionen der README zusammen (alles bis Entscheidung 105); die Links
       unten verweisen auf den Tag `v1.0.0`, der beim Veröffentlichen gesetzt wird.
     - **„Über PDF-Viewer“** (Menü, unter „Einstellungen“ nach einer Trennlinie, Symbol Info `E946`): Programmsymbol
       (Bild aus der eingebetteten `AppIcon.ico`, das 128-px-Bild für 64 DIP, scharf bis 200 %), Name, „Version 1.0.0“
       (`ProductVersion` im Core schneidet Build-Metadaten nach „+“ ab, falls doch welche in der Version stehen),
       Copyright, Abschnitt „Lizenzen“ mit Link auf die MIT-Lizenz und „Lizenzen
       von Drittanbietern“. Alle Angaben kommen aus den Assembly-Attributen, nichts steht doppelt im Code. Aufbau nach
       `DialogLayout` (Text, Fußleiste mit „Schließen“ als Primärschaltfläche, Esc schließt), Farben und Abstände aus den
       Tokens, Links in der Akzentfarbe.
     - **Platz für die Lizenzen:** Die Links öffnen `LICENSE` bzw. `THIRD-PARTY-LICENSES.md`, die der Build neben die
       EXE kopiert (auch beim Veröffentlichen; die MIT- und BSD-Lizenzen verlangen ohnehin, dass der Hinweis mit dem
       Programm weitergegeben wird), im Windows-Editor: Für `.md` ist oft kein Programm zugeordnet, Notepad gibt es auf
       Windows 10 und 11. Fehlt eine Datei, ist der Link deaktiviert. Die Lizenztexte in der App anzuzeigen folgt in
       einem späteren Schritt und ersetzt nur das Ziel der Links.
     - **Lizenz:** eigener Code unter MIT (`LICENSE`, „Copyright (c) 2026 mori9ge“ seit Entscheidung 127; gleicher
       Inhaber und gleiches Jahr wie `Copyright` in `Directory.Build.props`, `VersionTests` vergleicht beide). Keine
       neue Abhängigkeit.
     - **Prüfung:** `ProductVersionTests` (Core), `VersionTests` (Integration: Datei- und Produktversion der gebauten
       DLL ohne Commit, eingebettetes Manifest in DLL und EXE, Platzhalter in der Quelle, Changelog-Eintrag zur Version, LICENSE und
       Copyright, Dialog mit Klick auf beide Links), UI-Szenario „design“ (Aufnahme `16-ueber` bei 100 und 150 %,
       Angaben des Dialogs im Bericht). `dotnet build` ohne Warnungen, 1366 Core- und 219 Integrationstests grün,
       vollständiger UI-Test grün; Aufnahmen von Dialog und Menü bei 100 und 150 % angesehen. Der Link „Lizenzen von
       Drittanbietern“ steht in einer eigenen Zeile, weil er im Fließtext umbrach.
106. **Lizenztexte mitliefern und anzeigen, nur Windows-PDFium in der Ausgabe.** Anlass: THIRD-PARTY-LICENSES.md
     verlangt, die Lizenztexte von PDFium und seinen Bibliotheken mitzuliefern; in Build und Veröffentlichung lag aber
     keiner (nur die Übersicht `THIRD-PARTY-LICENSES.md`).
     - **Ordner `licenses/`:** vollständige, unveränderte Originaltexte, Quelle, Version und SHA-256 je Datei in
       `licenses/README.md`. Für PDFium und die in `pdfium.dll` gelinkten Bibliotheken ist die Quelle der Ordner
       `licenses/` des offiziellen Release-Archivs von pdfium-binaries zum Tag `chromium/8100`: Dessen `pdfium.dll` ist
       byte-gleich mit der aus dem NuGet-Paket (x64, x86, arm64 geprüft), die Texte gehören also genau zu diesem Build.
       Er nennt mehr Bibliotheken als die bisherige Liste (zusätzlich Anti-Grain Geometry, Dragonbox, fast_float,
       HarfBuzz, ICU, LLVM libc, simdutf); mitgeliefert wird der ganze Satz. `pdfium.txt` ist PDFiums `LICENSE` ohne
       Kommentarzeichen (gegen den Zweig `chromium/8100` verglichen). PDFiumCore und C#/WinRT kommen aus `LICENSE` des
       Repositorys zum Commit, den `.nuspec` bzw. die Produktversion von `WinRT.Runtime.dll` nennen; pdfium-binaries aus
       demselben Archiv. Die Windows-SDK-Lizenz ist die RTF-Datei, auf die `licenseUrl` des Pakets zeigt, dazu ein Auszug
       der REDIST.TXT-Liste (Abschnitt „Microsoft.Windows.SDK.NET.Ref“). Keine der Apache-Komponenten (PDFium, Abseil,
       PDFiumCore) hat eine NOTICE-Datei. `.gitattributes` nimmt den Ordner von der Zeilenende-Umwandlung aus (`-text`),
       damit die Prüfsummen stimmen; `freetype.txt` ist Latin-1 und wird so angezeigt.
     - **Weitergabe der Windows-SDK-Projektion:** erlaubt. Die REDIST.TXT-Liste erklärt die Dateien des Pakets
       Microsoft.Windows.SDK.NET.Ref, ausdrücklich `Microsoft.Windows.SDK.NET.dll` und `WinRT.Runtime.dll`, zu
       „Distributable Code“, unverändert als Teil eines Programms, das WinRT-APIs aufruft. Die Bedingungen und wie die
       App sie erfüllt stehen in THIRD-PARTY-LICENSES.md; offen bleibt die Pflicht, Endnutzer Bedingungen zustimmen zu
       lassen, die die Dateien mindestens so schützen wie die SDK-Lizenz (die MIT-Lizenz des eigenen Codes tut das
       nicht). Das ist eine rechtliche Frage vor einer öffentlichen Weitergabe, keine des Codes.
     - **Build und Veröffentlichung:** Das App-Projekt kopiert `licenses/**` als `None` mit `CopyToOutputDirectory`
       nach `licenses/` neben die EXE; das gilt auch für `dotnet publish` und für die Ausgabe der Integrationstests.
     - **Anzeige:** „Über PDF-Viewer“ zeigt die Hinweise, die FreeType („Portions of this software are copyright ©
       2026 The FreeType Project …“, Jahr der FreeType-Version 2.14.3 in PDFium) und die IJG-Lizenz („This software is
       based in part on the work of the Independent JPEG Group.“) in der Dokumentation verlangen, immer sichtbar unter
       der Liste der Komponenten. Der Link „Lizenzen von Drittanbietern“ öffnet jetzt statt der Markdown-Übersicht im
       Editor das Fenster `LicensesWindow`: links die Dateien in drei Gruppen (PDFium und enthaltene Bibliotheken,
       weitere Komponenten, Windows-SDK-Projektion) mit Lizenzname, rechts Name, Version, Lizenz, Dateipfad und der Text
       in Festbreitenschrift (neues Token `MonoFont`, Cascadia Mono, Rückfall Consolas: die FreeType- und andere Texte
       sind mit Leerzeichen gesetzt); „Lizenzordner öffnen“ zeigt den Ordner im Explorer. Gelesen wird im Hintergrund
       (UTF-8, sonst Latin-1, `ThirdPartyLicenses.Decode`), die RTF-Datei über WPFs RTF-Leser als reiner Text. Welche
       Dateien es gibt, steht in `ThirdPartyLicenses` (Core); Tests vergleichen diese Liste mit dem Ordner und dem Index.
     - **Nur Windows-PDFium:** PDFiumCore hängt von bblanchon.PDFium.Linux und .macOS ab; deren `runtimes/linux-*`
       und `runtimes/osx-*` (128 MB zusammen mit Windows, davon rund 107 MB Linux/macOS) lagen in jedem Build und in
       jeder Veröffentlichung ohne `-r`. Mit `-r win-x64` wählt NuGet schon bisher nur die x64-Datei (verglichen mit
       `origin/main`: keine `.so`/`.dylib`). `ExcludeAssets` an einer eigenen Paketreferenz wirkt nicht über die
       Projektreferenz Pdfium → App hinweg (ausprobiert: `deps.json` der App führte die Dateien weiter); deshalb entfernt
       `Directory.Build.targets` die Dateien beider Pakete nach `ResolvePackageAssets` aus den Kopierlisten. Sie werden
       weder kopiert noch in `deps.json` eingetragen; `runtimes/` enthält nur noch win-arm64, win-x64 und win-x86
       (21 MB).
     - **Prüfung:** `ThirdPartyLicensesTests` (Core: Liste vollständig und eindeutig, Pflichthinweise wörtlich, Gruppen,
       Dekodierung UTF-8/BOM/Latin-1), `LicenseFileTests` (Integration: Repository und Ausgabe enthalten genau die
       gelisteten Dateien und den Index, Ausgabe byte-gleich, Index nennt jede Datei mit richtiger Prüfsumme,
       Pflichthinweise stehen so in den Lizenztexten, alle Texte ohne Ersatzzeichen lesbar, nur Windows-Laufzeitdateien
       und keine Linux/macOS-Einträge in `deps.json`, Dialog zeigt beide Hinweise und öffnet die Texte, Fenster zeigt
       jede Datei mit ihrem Text und die SDK-Lizenz aus der RTF-Datei, fehlender Ordner), `VersionTests` angepasst
       (Link öffnet das Fenster), UI-Szenario „design“ (Aufnahme `17-lizenzen`, Hinweise sichtbar im Bericht).
       `dotnet publish -r win-x64`: 15 Dateien plus `licenses/` (23 Dateien, Prüfsummen gleich dem Repository), keine
       Linux/macOS-Dateien. `dotnet build` ohne Warnungen, 1373 Core- und 228 Integrationstests grün, vollständiger UI-Test grün;
       Aufnahmen von „Über PDF-Viewer“ und dem Lizenzfenster bei 100 und 150 % angesehen.
107. **Übergroße und präparierte Dateien: Bestandsaufnahme (Phase P1).** Ziel der Phase P: Keine Datei darf den Prozess
     beenden (alle Tabs und ungespeicherten Änderungen wären verloren). Zuerst wurde erhoben, wo Dateien gelesen und
     Bilder dekodiert werden und was synthetische, auf der Platte kleine Dateien kosten.
     - **Stellen, an denen gelesen oder dekodiert wird (Stand vor P2):**

       | Stelle | Was passiert | Thread |
       |---|---|---|
       | `PdfiumDocument.TryOpen(path)` (Öffnen-Dialog, Drop auf Ansicht/Tab-Leiste, Befehlszeile, Einzelinstanz-Pipe, zuletzt geöffnete Dateien: alle über `SessionFactory.Create`; Seiten einfügen über `SourceLoader.Load`) | `File.ReadAllBytes`, dann Kopie in `Marshal.AllocHGlobal`: die Datei liegt zweimal im Speicher, der `byte[]` bis zur nächsten GC; `FPDF_LoadMemDocument64`, danach `FPDF_GetPageSizeByIndexF` für jede Seite | Worker (`Task.Run`) |
       | `PdfiumDocument.TryOpen(byte[])` (Bild-Import, Prüfung nach dem Schützen, Neuladen nach dem Speichern) | Kopie in den nativen Puffer | Worker |
       | `OpenWorkingCopy`, `VerifyOwnerPassword` | zweites PDFium-Dokument auf demselben Puffer, keine Kopie | Worker |
       | `ImageImporter.ConvertToPdf` (Bilder öffnen und einfügen, auch aus Zwischenablage und Drop) | `File.ReadAllBytes`; `BitmapDecoder.Create(…, BitmapCacheOption.OnLoad)` dekodiert sofort alle TIFF-Frames (sonst den ersten), bevor ein Maß geprüft wird; je Frame BGRA-Array; `PdfiumPdfBuilder.AddImage`: PDFium hält jedes Bild unkomprimiert (RGB) bis zum Speichern | Worker (`SourceLoader` in `Task.Run`) |
       | Einfügen aus der Zwischenablage (`MainWindow.PasteAsync`) | `Clipboard.GetImage()` dekodiert das Bild vollständig, `DroppedData.SaveAsPng` kodiert es als PNG | **UI-Thread** |
       | Hineingezogene Bilddaten ohne Datei (`DroppedData.SaveImageData`) | `BitmapFrame.Create(…, OnLoad)` bzw. `GetData(Bitmap)`, PNG-Kodierung | **UI-Thread** (Drop-Handler) |
       | Rendern: Kacheln, Miniaturen, Druckvorschau (`RenderTile`), OCR (`OcrTextProvider`, schon auf `MaxPixels` begrenzt), Druck (Bänder ≤ 8 MB) | PDFium dekodiert eingebettete Bilder dabei verkleinert | Worker |
       | `SettingsStore.Load` | `File.ReadAllText` ohne Größengrenze, `LastOpenFiles` ohne Obergrenze | UI-Thread beim Start |
       | `SearchIndexStore.TryLoad` (nur mit `CacheSearchIndex`) | Seitenzahl und Textlängen aus der Datei ungeprüft als Arraygröße | Worker |
       | Einzelinstanz-Pipe | nur Pfade (höchstens 1000), geöffnet wie oben | Pipe-Thread, dann UI |

       Tabs herausziehen und Fenster andocken öffnen nichts neu (die Sitzung wechselt das Fenster); Speichern lädt die
       eigene, eben geschriebene Datei neu.
     - **Messung:** neuer Diagnosemodus `PdfViewer.exe --loadprobe datei bericht.txt` (`Diagnostics/LoadProbe`): öffnet
       wie die App (Bilder über `SourceLoader`, PDFs über `SessionFactory.Create` samt Sitzung), rendert von Seite 1 eine
       Kachel bei 100 % und 400 %, die auf 1000 DIP eingepasste Seite und die Miniatur, liest ihren Text und schreibt
       nach jedem Schritt Zeit und Prozessspeicher (Arbeitssatz, privat, jeweils mit Spitze). Jede Datei lief in einem
       eigenen Prozess; ein Wächter beendete ihn über 4 GB privatem Speicher oder nach 120 s. Die Fälle, die den Wächter
       auslösten, liefen zusätzlich in einem Job-Objekt mit 2 GB Speichergrenze, also wie auf einem Rechner mit wenig
       freiem Speicher. Die Dateien erzeugt `OversizedFiles` (Integrationstests): Nullen bzw. weiße Pixel, Deflate bzw.
       CCITT G4, eine Zeile ASCII-Text. Rechner: Windows 11, 7,8 GB RAM, Debug-Build.

       | Datei (Größe auf der Platte) | Ergebnis | Spitze privat | Zeit |
       |---|---|---|---|
       | PNG 5000 × 5000, 8 Bit grau (237 KB) | geöffnet | 300 MB | 1,9 s |
       | PNG 10.000 × 10.000, 8 Bit grau (958 KB) | geöffnet | 1166 MB | 3,3 s |
       | PNG 20.000 × 20.000, 8 Bit grau (3,8 MB) | > 4 GB nach 8 s; mit 2 GB Grenze: `SEHException` aus PDFium (`FPDFImageObj_SetBitmap`) | – | – |
       | PNG 30.000 × 30.000, 8 Bit grau (8,7 MB) | „Das Bild ist zu groß.“ – erst nach dem Dekodieren | 883 MB | 1,1 s |
       | PNG 60.000 × 60.000, 1 Bit (4,3 MB) | „Das Bild ist zu groß.“ – erst nach dem Dekodieren | 450 MB | 0,5 s |
       | TIFF 100 Seiten A4 300 dpi, 1 Bit (162 KB) | geöffnet | 3582 MB | 50,9 s |
       | TIFF 1000 Seiten A4 300 dpi, 1 Bit (1,6 MB) | > 4 GB nach 8 s; mit 2 GB Grenze: `SEHException` aus PDFium | – | – |
       | PDF 10.000 Seiten (1,6 MB) | geöffnet | 39 MB | 0,4 s |
       | PDF 100.000 Seiten (16 MB) | geöffnet | 247 MB | 1,4 s |
       | PDF 1.000.000 Seiten (164 MB) | geöffnet; mit 2 GB Grenze: **Prozess beendet** (0xC00000FD, Stapelüberlauf beim Laden) | 2328 MB | 15,6 s |
       | PDF 600 MB (eine Seite, ungenutzter Datenstrom) | geöffnet, Datei liegt doppelt im Speicher | 1223 MB | 1,2 s |
       | PDF MediaBox 14.400 / 200.000 / 10⁷ pt | geöffnet | 15–17 MB | < 1 s |
       | PDF MediaBox 10⁹ pt | geöffnet, Kachel bei 400 % leer, Textkoordinaten falsch (Überläufe, siehe unten) | 253 MB | 0,9 s |
       | PDF MediaBox 3·10³⁸ pt | PDFium ersetzt die Box durch 612 × 792 pt | 16 MB | 0,7 s |
       | PDF MediaBox 0,001 pt bzw. 1 × 10⁶ pt | geöffnet | 15–16 MB | < 1 s |
       | PDF mit eingebettetem Bild 30.000² grau bzw. 60.000² 1 Bit | geöffnet, PDFium dekodiert verkleinert | 52 bzw. 38 MB | < 2 s |

     - **Wo es scheitert:**
       - *Bild-Import:* rund 4 Byte je Pixel aller Frames (Cache von `OnLoad`, BGRA-Array, unkomprimiertes RGB in
         PDFium bis zum Speichern). Ein 3,8 MB großes PNG braucht damit über 4 GB. Geht der Speicher aus, bricht PDFium
         mit einem nativen Fehler ab (`SEHException`; PDFium beendet sich bei fehlgeschlagener Speicheranforderung
         absichtlich), danach ist PDFium in einem undefinierten Zustand. Die vorhandene Grenze (BGRA-Array ≤ 2 GB)
         greift erst nach dem vollständigen Dekodieren.
       - *Mehrseitige TIFFs:* alle Frames werden vorab dekodiert und alle Bilder bis zum Schluss gehalten; schon
         100 gescannte Seiten (162 KB Datei) brauchen 3,5 GB und 51 s.
       - *Seitenzahl:* PDFium braucht beim Lesen der Seitenmaße rund 2,3 KB je Seite; eine Million Seiten kosten 2,3 GB
         und 15 s, bei knappem Speicher endet der Prozess.
       - *Dateigröße:* die Datei liegt zweimal im Speicher (verwaltet und nativ).
       - *Seitenmaße:* kein Absturz im Messlauf, aber Überläufe: `RenderTile` rechnet die Seitengröße in Pixeln mit
         `(int)Math.Round(pageSize.Width * scale)` (Zeile 296); ab rund 2,1·10⁹ Pixeln wird daraus `int.MinValue`, und
         PDFium bekommt eine negative Seitengröße (leere Kachel). `GetPageToDisplayMatrix` multipliziert die Seitengröße
         mit 64 und läuft schon ab 3,4·10⁷ pt über (falsche Zeichenkoordinaten). WPF rechnet in der Darstellung mit
         `float` (24 Bit Mantisse): Über rund 1,7·10⁷ Gerätepixel werden Positionen ungenau.
       - *Eingebettete Riesenbilder in PDFs* sind unkritisch: PDFium dekodiert sie verkleinert.
       - *Einstellungen und Suchindex:* ein absichtlich riesiger oder beschädigter `settings.json` bzw. Indexeintrag
         würde ungeprüft gelesen bzw. als Arraygröße benutzt.
     Folgerungen: Grenzwerte als reine Logik im Core (P2), Maße vor dem Dekodieren prüfen (P3), PDF-Prüfung und eine
     einzige Kopie im Speicher (P4).
108. **Grenzwerte für Dateien als reine Logik (Phase P2).** `ResourceLimits` (Core, `PdfViewer.Core.Limits`, ohne WPF und
     PDFium) prüft nur Metadaten, die vor dem Entpacken bekannt sind, und liefert ein `ResourceVerdict`: *erlaubt*,
     *nachfragen* mit Grund oder *abgelehnt* mit Grund (ein ganzer deutscher Satz mit Größe und erwartetem
     Speicherbedarf). `ResourceVerdict.Combine` nimmt das strengere Urteil und fasst zwei Fragen zu einer zusammen.
     `ResourceConsent` macht daraus eine Entscheidung (*weiter*, *abgelehnt* oder *vom Benutzer abgelehnt*): Nur Fragen
     gehen an den Rückruf, der den Benutzer fragt; die Antwort gilt pro Grund für den ganzen Vorgang, ein Wiederholen
     nach der Passwortabfrage fragt also nicht erneut. Der Rückruf läuft im Worker und darf blockieren; die PDFium-Sperre
     ist dabei nie gehalten. Produkte und Summen werden in `long` mit `checked` gerechnet, ein Überlauf gilt als „zu
     groß“; null, negative Werte, NaN und Unendlich sind ungültig.

     | Prüfung | Erlaubt | Nachfrage | Abgelehnt | Begründung |
     |---|---|---|---|---|
     | Dateigröße (`CheckFileSize`) | < 512 MB | 512 MB – 4 GB | > 4 GB, negativ | Die ganze Datei liegt im Speicher (auch nach P4 einmal); über 4 GB reicht der freie Speicher typischer Rechner (8–16 GB) nicht sicher. |
     | Bildgröße pro Bild bzw. TIFF-Seite | ≤ 100 Megapixel | – | > 100 Megapixel, Seite ≤ 0 | 10.000 × 10.000 Pixel brauchten beim Import 1,2 GB; das ist mehr als jede Kamera und jeder Scan einer Seite (A4 mit 600 dpi: 35 Megapixel). |
     | Seiten pro Bild (TIFF) | ≤ 500 | – | > 500, ≤ 0 | Vorgabe; der Import macht aus jeder Seite eine PDF-Seite. Die Seitenzahl wird vor dem Lesen der einzelnen Seiten geprüft. |
     | Pixel aller Seiten eines Bilds | ≤ 250 Megapixel | 250–1000 Megapixel | > 1000 Megapixel | Gemessen rund 4 Byte je Pixel (`ImportBytesPerPixel`): 250 Megapixel ≈ 1 GB, 1000 Megapixel ≈ 4 GB. 100 Seiten A4 mit 300 dpi (870 Megapixel) fragen also; ohne diese Summe erlaubten 500 Seiten zu je 100 Megapixeln 200 GB. |
     | PDF-Seitenzahl (`CheckPageCount`) | ≤ 100.000 | 100.001 – 1.000.000 | > 1.000.000, negativ | Gemessen rund 2,5 KB je Seite (`BytesPerPage`): 100.000 Seiten 250 MB und 1,4 s, eine Million 2,3 GB und 15 s, bei knappem Speicher Absturz. Die Zahl wird vor dem Lesen der Seiten geprüft. |
     | PDF-Seitenmaß je Seite (`CheckPageSize(s)`) | 1 – 14.400 pt | < 1 pt oder 14.400 – 200.000 pt | > 200.000 pt, ≤ 0, NaN, ∞ | 14.400 pt (200 Zoll) ist die Grenze des PDF-Formats (ISO 32000, Anhang C); Rollenplots darüber gibt es, sie sind aber selten, ebenso Seiten unter 1/72 Zoll. 200.000 pt (70,6 m) bei 800 % Zoom und 300 % Anzeigeskalierung sind 6,4 Millionen Gerätepixel, sicher innerhalb von `int` und der `float`-Genauigkeit von WPF (16,7 Millionen). |

     Die Prüfung der Seitenmaße nennt die erste Seite mit dem strengsten Urteil und die Zahl der betroffenen Seiten. Für
     PDF-Seiten gilt keine Pixelgrenze: Seiten werden in Kacheln gerendert, ganze Seiten nur verkleinert (Miniatur,
     Vorschau, OCR mit `MaxPixels`, Druck in Bändern); eingebettete Riesenbilder dekodiert PDFium verkleinert
     (Entscheidung 107). Die Grenzen sind Konstanten, die Oberfläche bietet keine Einstellung dafür (nicht im Umfang).
     - **Prüfung:** `ResourceLimitsTests` (80 Fälle: jede Grenze genau und um eins daneben, null, negative Werte,
       `long.MinValue`/`long.MaxValue`, Überlauf des Pixelprodukts, NaN und Unendlich, Frame-Zahl über der Grenze ohne
       Lesen der Frames, Summe über 500 Frames ohne Überlauf, strengste Seite mit Seitenzahl, Zusammenfassen von Fragen,
       gemerkte Antworten).
109. **Bild-Import und Zwischenablage: Maße vor dem Dekodieren (Phase P3).**
     - **Bild-Import (`ImageImporter`):** zuerst die Dateigröße (`CheckFileSize`, vor dem Lesen), dann der Decoder mit
       `BitmapCacheOption.None` statt `OnLoad`: Seitenzahl, Pixelmaße, DPI und EXIF-Ausrichtung kommen aus dem
       Decoder, ohne Pixel zu dekodieren. `decoder.Frames` legt die einzelnen Frames erst beim Zugriff an, eine TIFF mit
       zu vielen Seiten wird also allein an ihrer Zahl abgelehnt. Danach `CheckImage` über alle Frames; erst nach
       „erlaubt“ oder „Ja“ wird Frame für Frame dekodiert, jeweils beim Kopieren seiner Pixel. Das erzeugte PDF ist
       dasselbe wie vorher (Seitengröße, JPEG unverändert, Pixel auf Weiß).
     - **Zwischenablage und hineingezogene Bilddaten:** Vorher dekodierte `Clipboard.GetImage()` das Bild auf dem
       UI-Thread und kodierte es als PNG neu (ebenso `BitmapFrame.Create(…, OnLoad)` im Drop-Handler). Jetzt kopiert der
       UI-Thread nur die angebotenen Bytes (OLE verlangt den STA-Thread): das Format „PNG“ (komprimiert, bevorzugt),
       sonst das DIB (`RawImageData`). Im Hintergrund liest `ReadSize` die Maße aus dem PNG-Kopf (IHDR) bzw. dem
       DIB-Kopf (`BITMAPCOREHEADER`, `BITMAPINFOHEADER` und V4/V5, negative Höhe für Zeilen von oben, Bitmasken,
       Farbtabelle), prüft sie und schreibt erst dann die Datei in den Temp-Ordner: PNG unverändert, DIB mit
       vorangestelltem `BITMAPFILEHEADER` als BMP. Diese Datei geht durch denselben Import (mit denselben Prüfungen).
       Nur wenn weder PNG noch DIB angeboten wird (Daten aus demselben Prozess), bleibt WPFs bereits dekodiertes
       Bitmap; es wird eingefroren und im Hintergrund als PNG geschrieben. Beim Ziehen wird bis zum Loslassen mit dem
       Platzhalternamen „Bild.png“ entschieden (`DroppedItems.Names`), danach mit der echten Datei erneut.
     - **Rückfrage und Meldungen:** Die Frage stellt `MainWindow.CreateConsent(dateiname)`: Der prüfende Worker wartet,
       der UI-Thread des Fensters zeigt „Große Datei öffnen?“ (`ConfirmDialog`, Standard „Nein“) mit dem Grund aus
       `ResourceLimits`. Ein Fenster, das gerade schließt, antwortet „Nein“. „Nein“ bricht ohne Fehlermeldung ab
       (Statusleiste „Einfügen abgebrochen“ bzw. „Öffnen abgebrochen“), Ablehnungen erscheinen je Datei mit Grund in
       der Sammelmeldung („Nicht alle Dateien konnten eingefügt werden“, „Bild kann nicht eingefügt werden“). Frage und
       Meldung sind über `AskOversized`/`ShowWarning` ersetzbar (UI-Test). Eingefügt wird wie bisher nur, was geladen
       wurde, in einem Schritt: Bei Ablehnung oder „Nein“ bleiben Tabs, Seitenliste und Undo-Stack unverändert.
     - **Gemessen** (`--loadprobe`, vorher siehe Entscheidung 107): PNG 20.000², 30.000² und 60.000² sowie die TIFF mit
       1000 Seiten werden in 0,1–0,3 s mit 16–22 MB abgelehnt (vorher über 4 GB bzw. 450–883 MB). PNG 10.000²
       (100 Megapixel) öffnet weiterhin ohne Frage. Die TIFF mit 100 Seiten A4 300 dpi fragt; nach „Ja“ braucht sie wie
       vorher rund 3,5 GB (34 s), weil PDFium die Bilder bis zum Speichern unkomprimiert hält; die Frage nennt diesen
       Bedarf.
     - **Grenze:** Die Bytes der Zwischenablage bzw. des Drops werden auf dem UI-Thread kopiert, bevor die Maße bekannt
       sind; das kostet so viel, wie die Quelle anbietet (ein DIB mit 100 Megapixeln sind 400 MB), dekodiert wird dort
       aber nichts.
     - **Prüfung:** `ImageLimitTests` (Integration, echtes WIC: PNG 20.000²/30.000²/60.000² abgelehnt ohne Frage und
       ohne Speicherspitze, PNG mit genau 100 Megapixeln ohne Frage, TIFF mit 501 Seiten abgelehnt, mit 500 Seiten
       eingefügt, 30 Seiten zu 9 Megapixeln fragen und „Nein“ bricht ohne Dekodieren ab, `SourceLoader` meldet
       Ablehnung und „Nein“ getrennt und lädt die übrigen Dateien, PNG-Daten: Maße aus dem Kopf, Ablehnung ohne Datei,
       Datei unverändert geschrieben; DIB mit 8, 24 und 32 Bit wird BMP mit denselben Pixeln, gefälschter DIB-Kopf
       60.000² ohne Pixel abgelehnt, beschädigte Daten gemeldet statt geworfen, Drop mit PNG-Daten kopiert und
       dekodiert nicht, DIB vor dem dekodierten Bitmap, Dateien unverändert), `ImageImportTests` mit einer Zustimmung,
       die bei jeder Frage den Test scheitern lässt (normale Bilder fragen nie).
110. **PDFs laden: Prüfung, eine Kopie im Speicher, Überläufe (Phase P4).**
     - **Prüfung beim Öffnen:** `PdfiumDocument.TryOpen(pfad, passwort, consent)` prüft mit einer `ResourceConsent` in
       dieser Reihenfolge: Dateigröße vor dem Lesen; Seitenzahl direkt nach `FPDF_LoadMemDocument64` (vor dem Lesen der
       Seitenmaße, die bei einer Million Seiten 15 s und 2,3 GB kosten); Seitenmaße aller Seiten, bevor das
       `PdfiumDocument` (mit Formular-Umgebung) entsteht. Gefragt wird nie unter der PDFium-Sperre; die Seitenmaße
       werden in Blöcken zu 4096 Seiten gelesen, damit andere Tabs dazwischen rendern. Bei „Nein“ oder Ablehnung
       schließt `OpenBuffer` das native Dokument und gibt den Puffer frei (`NativeDocumentCount` im Test). Ohne Consent
       wird nichts geprüft: das Neuladen nach dem Speichern, die Prüfung nach „Mit Passwort schützen“, aus Bildern
       erzeugte PDFs (höchstens 500 Seiten A4) und die Diagnosemodi öffnen eigene oder schon geprüfte Daten.
     - **Öffnungswege:** Über `SessionFactory` (eine Consent für den ganzen Vorgang, auch über die Passwortabfrage
       hinweg) laufen der Öffnen-Dialog, das Ziehen auf Ansicht und Tab-Leiste, die Befehlszeile, die
       Einzelinstanz-Pipe, „Neues Fenster“ und die zuletzt geöffneten Dateien; über `SourceLoader` (eine Consent je
       Datei) das Einfügen aus Dialog, Seitenleiste, Zwischenablage (Dateiliste) und das Öffnen von Bildern. Tabs
       herausziehen, Fenster andocken, Speichern, Drucken und Ziehen von Seiten öffnen keine Benutzerdatei neu.
     - **Eine Kopie im Speicher:** Vorher `File.ReadAllBytes` plus Kopie in `Marshal.AllocHGlobal`; die Datei lag bis
       zur nächsten GC zweimal im Speicher (600 MB-PDF: 1223 MB). Abgewogen:

       | Möglichkeit | Speicher | Lebensdauer | Atomares Speichern | Verschlüsselung | Ergebnis |
       |---|---|---|---|---|---|
       | Datei direkt in einen nativen Puffer lesen (`NativeMemory.Alloc`, `RandomAccess.Read` in Stücken ≤ 1 GB) | 1 × Dateigröße, privat | gehört dem `PdfiumDocument`, frei in `Dispose`; Datei nur während des Lesens offen (`FileShare.ReadWrite \| Delete`) | Datei nie gesperrt, `File.Replace` auf die offene Datei klappt | Puffer hält die verschlüsselten Bytes; Arbeitskopie und Besitzer-Passwort-Prüfung öffnen ein zweites PDFium-Dokument auf demselben Puffer | **gewählt** |
       | `MemoryMappedFile` auf die Datei | 0 privat (Dateicache) | Datei bleibt für die ganze Sitzung geöffnet und abgebildet | `File.Replace` schlägt fehl, USB-Stick lässt sich nicht auswerfen | – | verworfen: verletzt „keine Dateisperre“; ändert ein anderes Programm die Datei oder fällt ein Netzlaufwerk aus, löst ein Seitenfehler in PDFium einen Absturz aus (`EXCEPTION_IN_PAGE_ERROR`) |
       | Auslagerungsdatei-gestützte `MemoryMappedFile` (Kopie) | 1 × Dateigröße | wie gewählt, plus Ansichts-Handles | wie gewählt | wie gewählt | kein Vorteil, mehr Handles |
       | `FPDF_LoadCustomDocument` mit Lese-Rückruf auf offenem Handle | 0 | Handle offen für die ganze Sitzung | Sperre aus Sicht des Benutzers (Ordner löschen, Auswerfen); Plattenzugriffe beim Rendern unter der PDFium-Sperre | Lesefehler mitten im Rendern | verworfen |
       | verwalteter, angehefteter `byte[]` (POH) | 1 × Dateigröße | zählt zum verwalteten Heap, GC-Druck | wie gewählt | wie gewählt | kein Vorteil |

       Dateien über 2 GB lassen sich damit grundsätzlich lesen (vorher scheiterte `ReadAllBytes`); die Grenze bleibt
       4 GB (Entscheidung 108). Scheitert die eine große Anforderung, meldet das Öffnen „Für die Datei ist nicht genug
       Arbeitsspeicher frei.“ (nichts sonst ist betroffen). `TryOpen(byte[])` (Bild-Import, Prüfung nach dem Schützen)
       kopiert wie bisher einmal in den nativen Puffer; das Array gehört dem Aufrufer und ist kurzlebig. Gemessen
       (`--loadprobe`): 600 MB-PDF 614 MB privat statt 1223 MB, eine Million Seiten 2,16 statt 2,33 GB; kein verwalteter
       Speicher für die Datei (Test: weniger als 4 MB verwaltete Zuweisungen für eine 64 MB-Datei).
     - **Überläufe:** Gerätekoordinaten für PDFium entstehen nur noch über `ToDevicePixels` (gerundet, höchstens ±2³⁰,
       damit Summen und Differenzen in `int` passen; sonst `ArgumentOutOfRangeException`). Eine Kachel einer zu großen
       Seite scheitert damit sichtbar als fehlerhafte Kachel, statt PDFium `int.MinValue` als Seitengröße zu geben.
       `GetPageToDisplayMatrix` tastet zu große Seiten mit kleinerem Maßstab ab (vorher 64-fach mit Überlauf ab 3,4·10⁷
       pt): Text einer 10⁹-pt-Seite liegt an der richtigen Stelle. Nicht endliche Seitenmaße werden wie ungültige
       behandelt (US Letter). Mit den Grenzen (≤ 200.000 pt) werden diese Pfade nur noch ohne Consent erreicht.
     - **Zusammenspiel:** *Tabs:* „Nein“ entfernt den ladenden Tab ohne Meldung, wie das Abbrechen der Passwortabfrage
       (der zuvor aktive Tab wird wieder aktiv und zeigt seine Statuszeile), Ablehnung zeigt „PDF kann nicht geöffnet
       werden“ mit dem Grund. *Mehrere
       Fenster:* Jedes Fenster fragt selbst; Fragen eines Fensters kommen nacheinander (mehrere gezogene Dateien), der
       Worker wartet ohne PDFium-Sperre, andere Tabs rendern weiter. *Einzelinstanz:* Dateien einer zweiten Instanz
       öffnet das aktivierte Zielfenster, dort erscheint auch die Frage. *Passwort:* Dateigröße vor, Seitenzahl und
       -maße nach der Passwortabfrage; die Antwort gilt für alle Versuche desselben Öffnens. *Speichern:* die gespeicherte
       Datei wird ohne Prüfung neu geladen; die Datei ist nie gesperrt.
     - **Einstellungen und Suchindex:** `settings.json` über 1 MB (`SettingsStore.MaxFileBytes`) wird nicht gelesen, es
       gelten die Standardwerte, das nächste Speichern ersetzt die Datei; `LastOpenFiles` hat höchstens 100 Einträge
       (`AppSettings.MaxLastOpenFiles`, Korrektur in `Normalize`). Ein gespeicherter Suchindex mit Seitenzahl über
       einer Million oder Seitentext über einer Million Zeichen (`SearchIndexStore.MaxPageChars`) gilt als beschädigt
       und wird gelöscht, statt die Zahl als Arraygröße zu nehmen. Die Einzelinstanz-Pipe nimmt wie bisher höchstens
       1000 Pfade an.
     - **Prüfung:** `PdfLimitTests` (Integration, echtes PDFium: MediaBox 10⁷, 10⁹ und 1 × 10⁶ pt abgelehnt mit allen
       Handles geschlossen; 20.000 × 30.000 pt fragt, „Nein“ schließt alles, „Ja“ öffnet; 100.001 Seiten fragen vor dem
       Lesen der Seiten; 10.000 Seiten ohne Frage; 512 MB fragt vor dem Lesen (dünn belegte Datei, keine Zuweisung);
       eine Kopie ohne verwalteten Puffer, `File.Replace` bei offener Datei; ohne Consent keine Prüfung; Kachel einer
       10⁹-pt-Seite bei 400 % scheitert statt überzulaufen, Text an der richtigen Stelle; `ToDevicePixels` an den
       Grenzen; Passwort-Wiederholung fragt nicht erneut; `SourceLoader` trennt Ablehnung und „Nein“),
       `SettingsTests` (Datei über 1 MB ignoriert und beim Speichern ersetzt, 5000 → 100 Dateien, genau 100 bleiben),
       `SearchIndexStoreTests` (erfundene Seitenzahl und Textlänge abgelehnt, ohne zu allozieren).
111. **Tests, Beispieldateien und Doku zu großen Dateien (Phase P5).**
     - **Integrationstests** mit den synthetischen Dateien aus Entscheidung 107 (`OversizedFiles`: PNG mit großen
       Pixelmaßen, mehrseitige TIFF, PDF mit riesiger MediaBox, vielen Seiten und großer Datei): `ImageLimitTests` und
       `PdfLimitTests` (Entscheidungen 109, 110) laufen in der Sammlung `TimingTestGroup`, weil sie Speicherspitzen,
       verwaltete Zuweisungen und offene PDFium-Dokumente zählen. Dateien über 512 MB entstehen im Test nur dünn belegt
       (`SetLength`), die Ablehnung über 4 GB und über einer Million Seiten prüfen die Core-Tests an den Zahlen.
       Bestehende Tests öffnen normale Dateien mit `TestConsent.NoQuestions()`: Jede Rückfrage lässt sie scheitern.
     - **UI-Szenario „limits“** (`UiTest.Limits`, im vollständigen Lauf nach „sidebardrop“): erzeugt seine Dateien
       selbst, ersetzt Rückfrage und Meldung durch Aufzeichnungen und prüft im echten Fenster: PNG mit 144 Megapixeln
       auf die Miniaturen gezogen und als Zwischenablage-Daten eingefügt (3 ms auf dem UI-Thread), TIFF mit 501 Seiten
       eingefügt, PDF mit MediaBox 10⁹ pt geöffnet: jeweils Meldung mit Grund, Seiten, Tabs und Undo unverändert; PDF mit
       20.000 × 30.000 pt fragt, „Nein“ öffnet keinen Tab, „Ja“ öffnet ihn; ein kleines Bild fügt ohne Frage ein; nach
       dem Schließen aller Tabs ist kein PDFium-Dokument mehr offen. Aufnahmen `P-limits-question` (Rückfrage) und
       `P-limits-large-mediabox`.
     - **Beispieldateien:** `New-SamplePdfs.ps1 -Oversized` schreibt die Dateien der manuellen Prüfliste nach
       `samples/oversized` (reines ASCII im Skript, alles selbst erzeugt: PNG mit eigenem zlib-Rahmen und CRC, TIFF über
       WPF, PDFs über `Write-Pdf`, 600 MB-PDF mit ungenutztem Datenstrom; rund 13 s). Der Ordner ist in `.gitignore`, die
       normalen Beispiele bleiben unverändert. `-ClipboardImage` legt das große PNG für die Strg+V-Prüfung in die
       Zwischenablage. Die Dateien wurden mit `--loadprobe` geprüft: jede erreicht das vorgesehene Urteil.
     - **Fehlerkorrektur am Rande:** `PdfiumDocument.LiveCount` sinkt erst, wenn Handles und Puffer freigegeben sind
       (vorher zu Beginn von `Dispose`); damit zeigt `--loadprobe` nach dem Schließen den freigegebenen Speicher
       (600 MB-PDF: 617 → 15 MB privat).
     - **Bekannt, nicht Teil dieser Phase:** `SidebarDropTests` scheitert im vollständigen Testlauf gelegentlich (schon vor
       Phase P beobachtet): `MainWindow.BeforeWindowTabsClose` liest `Application.Current.Windows` von einem
       `WpfHost`-Thread, dem die prozessweite `Application` nicht gehört. Einzeln läuft der Test grün.

112. **Geschützte Dokumente: Bestandsaufnahme aller Schreibwege (Phase Q1).** Ziel der Phase Q: Geschützter Inhalt gelangt
     nie ohne bewusste Entscheidung und ohne Besitzer-Rechte ungeschützt auf die Platte, und für geschützte Quellen liegt
     kein Klartext in `%TEMP%`. Erhoben am Stand nach Phase P (Code gelesen, Verhalten an Testdateien nachvollzogen).
     - **Schreibwege und Temp-Dateien (Stand vor Q2):**

       | Weg | Code | Ausgabe verschlüsselt? | Temp-Datei (Inhalt) | gelöscht |
       |---|---|---|---|---|
       | Strg+S, Speichern unter, „Speichern“ beim Schließen eines Tabs oder Fensters | `MainWindow.SaveSessionAsync` → `DocumentSaver.SaveAsync` → `AtomicFileWriter.Write` | nein (PDFium schreibt mit `FPDF_REMOVE_SECURITY`); bei geschützter Datei nur die Frage „Passwortschutz geht verloren … ohne Passwortschutz speichern?“, „Ja“ schreibt Klartext | `<Ziel>.~pdfviewer-xxxxxxxx.tmp` im Zielordner (Klartext) | beim Ersetzen bzw. sofort bei Fehler/Abbruch; Reste eines Absturzes beim nächsten Speichern ins selbe Ziel (älter als 1 h) |
       | „Passwortschutz entfernen …“ | `RemoveProtectionAsync` → `EnsureOwnerRightsAsync` → `SaveSessionAsync(allowUnprotected: true)` | nein, gewollt; Besitzer-Rechte werden geprüft | wie oben (Klartext) | wie oben |
       | „Mit Passwort schützen …“ | `ProtectAsync` → `SaveSessionAsync(password)` → `DocumentSaver.Protect` | ja (AES-256); Klartext nur im `MemoryStream` | wie oben (Chiffrat) | wie oben |
       | „Seiten extrahieren“ (Strg+Umschalt+E) | `ExtractToAsync` → `AtomicFileWriter.Write` | **nein, ohne Rückfrage und ohne Rechteprüfung** | wie oben (Klartext) | wie oben |
       | Seiten in den Explorer ziehen | `ThumbnailPanel.StartPageDrag` → `PageDragData` (FileDrop, beim ersten `GetData`) → `MainWindow.CreateDragExportFile` → `DragExport.Create` | **nein, ohne Rückfrage** | `%TEMP%\PdfViewer\Work\drag-…\Name_Seiten_3-5.pdf` (Klartext) | **erst beim Programmende oder nächsten Start** (`AppTempFolder.CleanUp`) |
       | Seiten in ein anderes Fenster der App ziehen | dieselbe Datei, im Zielfenster über `SourceLoader` als neue Quelle eingefügt | **nein**: die Seiten sind dort eine ungeschützte Quelle, Strg+S des Zielfensters speichert sie ohne jede Frage | wie Explorer | wie Explorer |
       | Drucken | `PrintJob.Assemble` → `PrintAssembly.Create`, gelesen von `PdfiumPrintDocument` | nein | `%TEMP%\PdfViewer\Work\print-…\Druck.pdf` (**Klartext**) | `PrintJob.Dispose` nach Auftrag/Abbruch, sonst Ende/Start |
       | Zeichentabelle (Umschalt+F4, Diagnose) | `MainWindow.OnExportCharTable` | Textinhalt der Seite als CSV, ohne Prüfung | – | – |
       | Bilder aus Zwischenablage/Drop | `DroppedData.SaveAsPng` | – (fremde Daten, nie Inhalt einer Quelle) | `clipboard-…\*.png` | Ende/Start |
       | Suchindex | `SearchIndexStore` (nur mit `CacheSearchIndex`) | für verschlüsselte Quellen nie geschrieben (Entscheidung 93) | – | – |

       Log und Einstellungen sind nicht Teil dieser Phase (sie enthalten keine Passwörter, Entscheidung 93).
     - **Besitzer- oder Benutzer-Passwort:** `PdfiumDocument.ReadSecurity` setzt `IsEncrypted` aus
       `FPDF_GetSecurityHandlerRevision` (≥ 0) und `HasOwnerRights`, wenn `FPDF_GetDocPermissions` alle Rechte-Bits meldet.
       PDFium prüft zuerst das Besitzer-Passwort und meldet danach `0xFFFFFFFC` (nicht das dokumentierte `0xFFFFFFFF`),
       mit dem Benutzer-Passwort den Wert `/P` der Datei. Das ist zuverlässig, solange `/P` etwas einschränkt. Nicht
       unterscheidbar sind Dateien, deren `/P` ohnehin alle Rechte gewährt (auch mit leerem Benutzer-Passwort): Sie gelten
       als „mit Besitzer-Rechten geöffnet“. Das ist vertretbar, denn die Datei erlaubt dem Benutzer dann ausdrücklich
       alles; PDFium bietet keine andere Auskunft (`FPDF_GetDocUserPermissions` liefert ebenfalls `/P`). Sind Benutzer-
       und Besitzer-Passwort gleich, gilt das Öffnen immer als Besitzer. `VerifyOwnerPassword` öffnet ein zweites
       PDFium-Dokument auf demselben Puffer und wertet dieselben Bits aus. Die Sitzung kennt den Schutz nur über ihre
       Hauptquelle (`DocumentSession.IsEncrypted` = `FileDocument`, die Quelle mit dem Dateipfad der Sitzung);
       eingefügte geschützte PDFs lehnt `SourceLoader` ab (er öffnet ohne Passwort).
     - **Bestätigte Lücken:**
       1. „Seiten extrahieren“ und Ziehen schreiben Klartext, ohne Warnung und ohne Rechteprüfung (Tabelle).
       2. Strg+S bietet kein geschütztes Speichern: Die einzige Frage ist „ohne Passwortschutz speichern?“ mit dem Hinweis
          auf „Mit Passwort schützen …“.
       3. „Passwortschutz entfernen“ verlangt ohne Besitzer-Rechte das Besitzer-Passwort, Strg+S mit „Ja“ schreibt
          dieselbe Datei aber ungeschützt ohne diese Prüfung: Umgehung bestätigt (geöffnet mit dem Benutzer-Passwort einer
          Datei mit Besitzer-Passwort, Strg+S, „Ja“).
       4. Zusätzlich gefunden: Ziehen in ein anderes Fenster macht die Seiten dort zu einer ungeschützten Quelle (Weg ohne
          jede Rückfrage); die Druck-PDF liegt als Klartext in `%TEMP%`; die Diagnose-Zeichentabelle schreibt Seitentext.
     - **Aufräumen von `AppTempFolder`:** `CleanUp` zählt mit `Directory.EnumerateFiles(…, AllDirectories)` auf, setzt
       jede Datei auf `Normal` und löscht sie. Gemessen (.NET 10, Windows 11): Die Aufzählung **folgt Junctions**; eine
       Junction unter `Work` auf einen fremden Ordner führt dazu, dass dessen Dateien (auch schreibgeschützte, das Attribut
       wird vorher entfernt) gelöscht werden. Ist `Work` selbst eine Junction, trifft es den ganzen Zielordner.
       `File.SetAttributes` folgt außerdem symbolischen Links auf Dateien (ändert das Ziel). `PrintTempFile.Dispose`
       löscht mit `Directory.Delete(…, recursive: true)` (entfernt Links, ohne ihnen zu folgen).
     Folgerungen: eine reine Entscheidungsregel im Core (Q2), alle Schreibwege über sie (Q3), kein Klartext geschützter
     Quellen in `%TEMP%` und Aufräumen ohne Reparse Points (Q4).

113. **Richtlinie für geschützte Ausgaben (Phase Q2).** `ProtectionPolicy` (Core, `PdfViewer.Core.Security`, ohne WPF und
     PDFium) entscheidet für jeden Schreibweg; die App fragt nur und schreibt. Eingaben: `ProtectionState` (Quelle
     geschützt, Besitzer-Rechte, Passwort bekannt), `ProtectionOperation` (`Save` = Strg+S und „Speichern“ beim Schließen,
     `SaveAs`, `Extract`, `Drag`, `TextExport` = Zeichentabelle) und die gewünschte Ausgabe (`Protected`/`Unprotected`).
     Ergebnis (`ProtectionVerdict`):

     | Quelle | Besitzer-Rechte | geschützt gewünscht (Standard) | ungeschützt gewünscht |
     |---|---|---|---|
     | ungeschützt | – | `SaveProtected` (nur „Mit Passwort schützen“) | `NotProtected`: wie bisher, ohne Frage |
     | geschützt | ja | `SaveProtected` („Geschützt speichern“) | `AskUnprotected` („Nachfragen: ungeschützt“, deutlicher Hinweis) |
     | geschützt | nein | `AskRightsLost` („Nachfragen: Rechte gehen verloren“) | `Blocked` („Blockiert“) |

     - **Ziehen** kann während der Geste weder fragen noch ein Passwort verlangen: nur `SaveProtected` (Besitzer-Rechte
       und bekanntes Passwort), sonst `Blocked` mit Hinweis auf „Seiten extrahieren“; ungeschützt nie.
     - **Passwort bekannt** heißt: die Hauptquelle wurde mit einem nicht leeren Passwort geöffnet (sie hält es nur im
       Speicher). Sonst (leeres Benutzer-Passwort, geschützte Nebenquelle) braucht geschützte Ausgabe ein neues Passwort
       (`NeedsNewPassword`).
     - **Rechte gehen verloren:** Die eigene AES-256-Verschlüsselung (Entscheidung 94) setzt `/P = -4` und das
       Besitzer-Passwort gleich dem Benutzer-Passwort; Einschränkungen (Drucken, Kopieren, Ändern) und ein abweichendes
       Besitzer-Passwort der Quelle gehen verloren, und wer das Passwort kennt, hat in der neuen Datei alle Rechte (auch
       den Schutz zu entfernen). Deshalb fragt die App ohne Besitzer-Rechte auch beim geschützten Speichern. Rechte der
       Quelle zu übernehmen (eigenes `/P`, unbekanntes Besitzer-Passwort) wäre möglich, ist aber nicht Teil dieser Phase.
     - **Besitzer-Passwort hebt die Sperre:** Ungeschützt ohne Besitzer-Rechte (`Blocked`, `CanUnlockWithOwnerPassword`)
       fragt die App nach dem Besitzer-Passwort, dieselbe Prüfung wie „Passwortschutz entfernen“, und entscheidet danach
       mit `ProtectionState.WithOwnerRights()` neu (`AskUnprotected`).
     - **Auswahl beim Speichern** (`OffersChoice`): „Speichern unter“ und „Seiten extrahieren“ geschützter Quellen bieten
       immer „geschützt / ohne Passwortschutz“ (Vorgabe geschützt); Strg+S nur, wenn der Standard eine Frage oder ein
       neues Passwort braucht, sonst speichert Strg+S einfach geschützt.
     - **Mehrere Quellen** (`ProtectionState.Of`), konservativ: Die Ausgabe gilt als geschützt, wenn die Hauptquelle
       (die Datei des Tabs) **oder irgendeine** andere Quelle des Dokuments verschlüsselt ist, unabhängig davon, welche
       Seiten geschrieben werden (eine Quelle bleibt bis zum Speichern Teil des Dokuments, ihre Seiten können überall in
       der Seitenliste stehen). Besitzer-Rechte nur, wenn jede verschlüsselte Quelle sie hat. Wiederverwendet wird nur
       das Passwort der Hauptquelle. Heute kommen geschützte Nebenquellen nicht vor (`SourceLoader` lehnt geschützte PDFs
       ab), die Regel gilt trotzdem.
     - **Tests:** `ProtectionPolicyTests` mit der Tabelle und Regeln über alle 160 Kombinationen (nie ungeschützt ohne
       Besitzer-Rechte, ungeschützt immer mit Frage, Ziehen fragt nie, Sperrgrund genau bei `Blocked`, ungeschützte
       Quellen wie bisher).
114. **Speichern, Extrahieren und Ziehen geschützter Dokumente (Phase Q3).**
     - **Ein Weg für alle Schreibvorgänge:** `MainWindow.ResolveProtectionAsync(session, operation, target, requested)`
       fragt in dieser Reihenfolge und nur, wo nötig: die Auswahl geschützt/ungeschützt (`ProtectionDialog`, wo
       `OffersChoice` es vorsieht), das Besitzer-Passwort (`EnsureOwnerRightsAsync`, dieselbe Prüfung wie „Passwortschutz
       entfernen“), ein Ja/Nein für eine Frage, die nicht schon in der Auswahl stand, und ein neues Passwort
       (`NewPasswordDialog` mit eigenem Text), falls die Sitzung keines kennt. Ergebnis ist eine `OutputSecurity`, die nur
       aus einem Urteil der Richtlinie entsteht (`ToString` ohne Passwort). Abbruch an jeder Stelle ändert nichts: Bis
       dahin ist weder das Dokument noch das Dirty-Flag noch der Rückgängig-Verlauf berührt.
     - **Strg+S** (auch „Speichern“ beim Schließen eines Tabs oder Fensters, für jede Sitzung, nicht nur die aktive):
       mit Besitzer-Rechten und bekanntem Passwort geschützt mit dem Öffnungspasswort, ohne Frage; Statusleiste
       „passwortgeschützt (AES-256)“. Sonst die Auswahl. Die alte Frage „Passwortschutz geht verloren … ohne
       Passwortschutz speichern?“ entfällt. Folge der eigenen Verschlüsselung: Wurde mit dem Besitzer-Passwort geöffnet,
       schützt danach dieses Passwort die Datei; das bisherige Benutzer-Passwort öffnet sie nicht mehr.
     - **Speichern unter** und **Seiten extrahieren**: erst der Dateidialog, dann immer die Auswahl (Vorgabe geschützt;
       Hinweis, wenn das geschützte Original überschrieben würde). Extrahieren meldet Fehler jetzt über `ShowWarning`.
     - **Der Auswahl-Dialog** („Geschütztes Dokument speichern“): zwei Optionsfelder mit Erklärung darunter – geschützt
       (mit dem Öffnungspasswort bzw. „Im nächsten Schritt legen Sie ein Passwort fest“; ohne Besitzer-Rechte in
       Warnfarbe: Einschränkungen gehen verloren, wer das Passwort kennt, hat alle Rechte) und ohne Passwortschutz
       („Jeder kann die Datei ohne Passwort öffnen“ bzw. „Nur mit dem Besitzer-Passwort möglich; es wird danach
       abgefragt“). Tastatur: Fokus auf „geschützt“, Pfeiltasten wechseln, Enter speichert, Esc bricht ab, Zugriffstasten
       P, O, S. Geprüft im UI-Test (Auswahl und Tastaturfokus, Aufnahme `Q-protection-dialog`).
     - **Ziehen:** Beim Start der Geste entscheidet `CanExportDraggedPages`; ohne Besitzer-Rechte oder ohne bekanntes
       Passwort bietet der Drag keine Datei an (Hinweis in der Statusleiste, Umsortieren in der Leiste geht weiter), sonst
       entsteht die Datei verschlüsselt mit dem Öffnungspasswort. In ein anderes Fenster gezogene Seiten eines
       geschützten Dokuments kommen dort als geschützte Datei an und werden wie jede geschützte PDF nicht eingefügt
       („passwortgeschützt und kann nicht eingefügt werden“); bisher wurden sie still zu einer ungeschützten Quelle.
     - **Zeichentabelle** (Umschalt+F4): Text eines geschützten Dokuments nur mit Besitzer-Rechten und nach „Ja“.
     - **„Passwortschutz entfernen“** läuft über denselben Weg (gewünscht: ungeschützt); die Umgehung über Strg+S und
       „Ja“ ist geschlossen. „Mit Passwort schützen“ bleibt wie bisher (ohne Besitzer-Rechte erst das Besitzer-Passwort).
     - **Letzte Prüfung beim Schreiben:** `DocumentSaver.SaveAsync`, `ExtractToAsync` und `DragExport` rufen
       `OutputSecurity.EnsureFits(session.Protection)`: Ein geschütztes Dokument ohne Entscheidung wird nie ungeschützt
       geschrieben (Fehler statt Datei). Verschlüsselte Ausgaben werden im Speicher zusammengesetzt, verschlüsselt und mit
       PDFium geprüft (ohne Passwort abgelehnt, mit Passwort gleiche Seitenzahl), bevor sie das Ziel ersetzen.
     - **Das Öffnungspasswort** hält nur das `PdfiumDocument` (`OpenPassword`, `internal`; die App sieht es über
       `InternalsVisibleTo`), solange das Dokument offen ist; nie in Einstellungen, Log oder Temp. Nach dem Speichern
       öffnet die Sitzung die gespeicherte Datei mit dem verwendeten Passwort, Strg+S bleibt danach geschützt.
     - **Tabs, Fenster, Seiten:** Die Entscheidung gilt pro Sitzung (`session.Protection`), unabhängig vom aktiven Tab
       oder Fenster. Gedrehte, gelöschte und umsortierte Seiten werden wie bisher als Schnappschuss der Seitenliste
       geschrieben. Bei einem Schreibfehler löscht `AtomicFileWriter` seine Temp-Datei, das Ziel bleibt unverändert.
     - **Bewusst in Kauf genommen:** Nach „Rechte gehen verloren“ hat die neue Datei alle Rechte, ihr Schutz lässt sich
       danach mit ihrem Passwort entfernen. Das ist die im Dialog bestätigte Entscheidung (Entscheidung 113).
115. **Kein Klartext geschützter Quellen in `%TEMP%` (Phase Q4).** Für ein Dokument mit geschützter Quelle
     (`session.Protection.IsProtected`) schreibt die App nichts Lesbares mehr nach `AppTempFolder`:
     - **Ziehen:** `DragExport` setzt die Seiten im Speicher zusammen, verschlüsselt sie mit dem Öffnungspasswort und
       schreibt erst dann (`DocumentSaver.Assemble`, dieselbe Prüfung wie beim Speichern). Ein halb geschriebener Ordner
       wird bei einem Fehler sofort gelöscht.
     - **Löschen nach dem Ziehen** (`DragExportCleanup`, für alle Dokumente): nimmt keiner die Datei (Abbruch, Ablage
       ohne Anforderung der Datei), sofort; sonst nach 60 s, weil der Explorer die Datei nach dem Loslassen auf eigenem
       Thread kopiert (bis zu fünf Versuche, solange sie noch offen ist); spätestens beim Schließen des Dokuments
       (`DocumentSession.DisposeCore`). Was dann noch in Benutzung ist, räumen Ende und nächster Start auf.
     - (Seit Entscheidung 175 schreibt das Drucken keine Datei mehr; der folgende Punkt ist Geschichte.)
     - **Drucken:** Die Druck-PDF wird im Speicher zusammengesetzt und mit einem zufälligen Einmal-Passwort (192 Bit,
       hexadezimal, nur im Speicher von `PrintTempFile`) verschlüsselt geschrieben; `PdfiumPrintDocument.Open(pfad,
       passwort)` übergibt es PDFium nur beim Laden (`FPDF_LoadCustomDocument`, danach genullt freigegeben).
       Ungeschützte Dokumente drucken wie bisher unverschlüsselt.
     - **Unvermeidbar und deshalb im Speicher:** Die unverschlüsselten Bytes entstehen beim Zusammensetzen
       (PDFium schreibt nur ohne Verschlüsselung) und liegen kurz als `MemoryStream`/`byte[]` im Prozess; sie gelangen nie
       in eine Datei. Auslagerungsdatei und Speicherabbilder sind nicht Teil dieser Phase (Schlüsselpuffer nullen ebenso).
       Die Temp-Datei von `AtomicFileWriter` liegt neben dem Ziel, nicht in `%TEMP%`, und enthält für geschützte Ausgaben
       nur das Chiffrat.
     - **Unverändert:** Bilder aus Zwischenablage/Drop (fremde Daten, nie Inhalt einer Quelle); der Suchindex wird für
       verschlüsselte Quellen weiterhin nie geschrieben.
     - **Geprüft:** Integrationstests (Druck-PDF verlangt ein Passwort, das Einmal-Passwort steht nicht im Log; Ziehen und
       Druck hinterlassen keine ohne Passwort lesbare PDF), UI-Szenario „password“ (`readable PDFs in temp 0`).
116. **Aufräumen von `AppTempFolder` ohne Junctions und Links (Phase Q4).** Entscheidung 112 hat gemessen, dass
     `CleanUp` durch eine Junction unter `Work` die Dateien ihres Ziels löschte. Jetzt:
     - **Entscheidung im Core:** `AppTempFolder.Classify(attribute)` → `DeleteFile`, `Descend` oder `Skip`; jeder
       Reparse Point (Junction, symbolischer Link auf Datei oder Ordner, Bereitstellungspunkt, Cloud-Platzhalter) wird
       übersprungen: nicht betreten, nicht gelöscht, keine Attribute gesetzt (das würde das Ziel ändern).
       `MayClean` verweigert das Aufräumen ganz, wenn der Ordner selbst oder ein Ordner der App darüber (`Work`,
       `PdfViewer`) ein Reparse Point ist.
     - **Durchlauf:** Ebene für Ebene mit `EnumerationOptions` ohne Rekursion; jede Angabe nach den Attributen des
       Eintrags selbst; ein Ordner wird unmittelbar vor dem Betreten noch einmal geprüft (verkleinert das Zeitfenster,
       falls er währenddessen durch einen Link ersetzt wird; ganz schließen lässt sich das ohne Handle-basiertes Löschen
       nicht, und im eigenen `%TEMP%` des Benutzers ist es kein Rechtegewinn). Ordner werden nur leer und nicht rekursiv
       entfernt. Dieselbe Logik nutzt `TryDeleteFolder` (Drag-Export, Druck-PDF).
     - **Folge:** Ein übersprungener Link bleibt mit seinem Ordner liegen, bis der Benutzer ihn entfernt; im Log steht
       eine Warnung.
     - **Tests:** `AppTempFolderTests` (Core: Entscheidung für alle Attribut-Kombinationen, schreibgeschützte Dateien,
       einzelne Unterordner, Dateien in Benutzung) und `TempCleanupTests` (Integration, echte Junctions über
       `mklink /J`: unter dem Ordner, als Ordner selbst, als Ordner darüber, in einem Druck-Ordner; symbolische Links nur,
       wo Windows sie ohne Entwicklermodus erlaubt): Das Ziel bleibt samt schreibgeschützter Datei unverändert.
117. **Tests und Doku zu geschützten Ausgaben (Phase Q5).**
     - **Integrationstests** (echte Dateien, im Test verschlüsselt, nichts eingecheckt): `ProtectedSaveTests` – mit
       Besitzer- bzw. Benutzer-Passwort geöffnet, gedrehte/verschobene/gelöschte Seiten geschützt gespeichert, danach nur
       mit dem Öffnungspasswort lesbar (das zweite Passwort öffnet nicht mehr) und in der Sitzung weiter geschützt; ohne
       Besitzer-Rechte `AskRightsLost` und das Ergebnis mit allen Rechten; ohne Entscheidung kein ungeschütztes
       Speichern (Datei, Dirty-Flag, Undo unverändert, keine Temp-Reste); ungeschützt nur mit `AskUnprotected`;
       extrahierte Seiten geschützt samt Drehung; abgebrochenes geschütztes Speichern ohne Reste; eingefügte
       ungeschützte Seiten lassen das Dokument geschützt; ungeschützte Dokumente unverändert (`NotProtected`, keine
       Auswahl). `ProtectedTempTests` – Drag-Export verschlüsselt und ohne Besitzer-Rechte gesperrt (auch die letzte
       Prüfung in `DragExport`), Löschen nach dem Ziehen und beim Schließen, Druck-PDF verschlüsselt und mit dem Auftrag
       gelöscht, ungeschützte Druck-PDF wie bisher; nirgends eine ohne Passwort lesbare PDF im Temp-Ordner.
       `PasswordOpenTests` prüft jetzt die verschlüsselte Druck-PDF und dass ihr Einmal-Passwort nicht im Log steht.
       `TempCleanupTests` und `AppTempFolderTests` zu Entscheidung 116.
     - **UI-Szenario „password“** erweitert: Strg+S ohne Frage geschützt, „Speichern unter“ mit Auswahl und Abbruch,
       Extrahieren und Drag-Export geschützt, Drag-Datei nach dem Ziehen gelöscht, Umgehung geschlossen (Besitzer-Passwort
       verlangt, Abbruch lässt Datei, Dirty-Flag und Undo stehen), Ziehen ohne Besitzer-Rechte gesperrt, „Rechte gehen
       verloren“ geschützt gespeichert, Auswahl-Dialog mit Fokus auf „geschützt“ (`Q-protection-dialog`), keine lesbare
       PDF in `%TEMP%\PdfViewer\Work`. Zusätzlich legt es `manuell-geschuetzt.pdf` und `manuell-besitzer.pdf` für die
       manuelle Prüfung ab (README „Prüfung: Geschützte Dokumente (Phase Q)“). `New-SamplePdfs.ps1` bleibt
       unverändert: verschlüsselte Dateien entstehen nur in Tests (CLAUDE.md), und der UI-Test erzeugt sie mit der
       eigenen AES-256-Umsetzung.
     - **Nicht im Umfang** (wie vorgegeben): Log und Einstellungen, Passwörter über 127 Byte, Prüfung mit
       Fremdwerkzeugen, Schlüsselpuffer nullen, Sandbox, neue Verschlüsselungsverfahren.
118. **Diagnose: Log, zuletzt geöffnete Dateien und Diagnosecode im Release-Build (Phase R1).** Anlass: Das Log, die
     Einstellungsdatei und die Release-EXE sollen keine Inhalte verraten. Bestandsaufnahme vor jeder Änderung (Stand
     nach Entscheidung 106, vor den Phasen P und Q; deren neue Log-Aufrufe sind beim Zusammenführen ebenso umgestellt):
     - **Wie geloggt wird:** Es gibt keine eigene Log-Klasse. `App.OnStartup` hängt einen
       `TextWriterTraceListener` auf `%TEMP%\PdfViewer.log` an `Trace.Listeners` (`TraceOptions.DateTime`,
       `Trace.AutoFlush = true`); alle Teile (Core, Pdfium, App) schreiben mit `Trace.TraceInformation`,
       `TraceWarning` und `TraceError`, insgesamt 92 Aufrufstellen (davon 4 im Diagnosecode). Debug und Release loggen
       gleich viel, auch alle Informationen.
     - **Größe:** unbegrenzt. Die Datei wird nur angehängt, nie gekürzt oder rotiert; auf der Entwicklungsmaschine wuchs
       sie auf mehrere MB.
     - **Schreiben:** synchron auf dem aufrufenden Thread, also auch auf dem UI-Thread (Tabwechsel, langsame Frames,
       Fehlerdialog, F4), unter der globalen Sperre von `Trace` und mit einem Flush je Zeile. Der Listener hält die
       Datei für die Lebensdauer des Prozesses offen (Lesen erlaubt, Schreiben nicht geteilt).
     - **Fehlerfall:** Kann die Datei nicht geöffnet werden (zweiter Prozess, z. B. der Start, der Dateien an die
       laufende Instanz übergibt, oder `PDFVIEWER_MULTI_INSTANCE=1`), weicht der Listener auf eine neue Datei
       `<GUID>PdfViewer.log` im selben Ordner aus; solche Dateien bleiben liegen und werden nie aufgeräumt. Gelingt
       auch das nicht, gehen die Zeilen still verloren. Ein Schreibfehler nach dem Öffnen (Datenträger voll) würde als
       `IOException` an den Aufrufer durchgereicht.
     - **Suchbegriffe:** `SearchController` schreibt jede Suche mit Begriff (`search: "begriff" N hits …`, Information)
       und jede fehlgeschlagene Suche mit Begriff (Warnung); im Debug-Code zusätzlich der UI-Test-Bericht.
     - **Volle Pfade:** Laden fehlgeschlagen (`SourceLoader`, Warnung mit Pfad und Stacktrace), Extrahieren und
       Speichern (`save <Pfad>: …` als Information, `save <Pfad> failed` und `extract <Pfad> failed` als Fehler mit
       Stacktrace), Drag-Export und Druckzusammenstellung (Temp-Pfade unter `%TEMP%` mit Benutzername, Information),
       Temp-Ordner des Drucks (Warnung), Einstellungsdatei (`settings: cannot read/write <Pfad>` mit Benutzerordner,
       Warnung). `ex.Message` vieler Warnungen (Speichern, Einfügen, Laden) enthält ebenfalls Pfade.
     - **Dateinamen (auch geschützter Dokumente):** Öffnen (`perf: open <Datei>`), Tabwechsel (`tabs: switched to
       <Name>`), Tabs ziehen und Fenster andocken (Tab-Namen, Fenstertitel), Suchindex (`search index <Datei>`),
       Formulare (`forms: <Name>`), Inhaltsverzeichnis (Warnung mit Dateiname), Leistungszusammenfassung beim Schließen,
       Druckauftrag (`print <Auftragsname>`, enthält den Dokumentnamen). Ein passwortgeschütztes Dokument wird dabei
       wie jedes andere mit Namen geloggt; Passwörter selbst erscheinen nirgends (Entscheidung 93).
     - **Stacktraces mit Pfaden:** `ex.ToString()` in `OnDispatcherUnhandledException`, Laden, Extrahieren,
       Drag-Export, Drucken, Druckerliste und Speichern. Der Release-Build hat ein portables PDB, die Stacktraces
       enthalten also die Quellpfade der Build-Maschine (mit deren Benutzerordner).
     - **Seitentext:** F4 (`PdfCanvas.TextDebug`) schreibt die vollständige Zeichentabelle jeder Seite unter dem
       Mauszeiger ins Log, also den ganzen Seitentext, in jedem Build.
     - **Weiteres:** Druckernamen (bei Netzwerkdruckern UNC-Namen mit Servernamen), Link-Ziel nur als Schema und Host,
       Eingabe- und Drop-Diagnose (nur mit `PDFVIEWER_INPUT_LOG`/`PDFVIEWER_DROP_LOG`).
     - **settings.json und zuletzt geöffnete Dateien:** `LastOpenFiles`/`LastActiveFile` schreibt
       `MainWindow.BeforeWindowTabsClose`, wenn das letzte Fenster schließt, **immer**, auch wenn „Beim Start die
       zuletzt geöffneten Dateien wieder öffnen“ (`RestoreOpenFiles`) aus ist, und auch für passwortgeschützte Dateien;
       die Option entscheidet nur, ob beim Start wiederhergestellt wird. Jedes spätere `SettingsService.Save()`
       (Seitenleiste, Farben, Drucken, Links, Einstellungsfenster) schreibt die geladene Liste erneut; eine einmal
       gespeicherte Liste verschwindet also nie. Die Liste wird geschrieben, bevor die Rückfragen zu ungespeicherten
       Änderungen kommen (auch wenn das Schließen danach abgebrochen wird). Fenster, die nur durch Abgabe ihres letzten
       Tabs schließen (`CloseAfterLastTabLeft`), schreiben nichts. Dateiversion 3, Migration nur für
       `ConfirmBeforeOpeningLinks`.
     - **Diagnose- und Testcode im Release:** Der Ordner `src/PdfViewer.App/Diagnostics` (36 Dateien, rund 5.800
       Zeilen) wird in jeder Konfiguration einkompiliert: `UiTest` mit 33 Szenario-Partials (`--uitest`), `SelfTest`
       (`--selftest`), `SearchBench` (`--searchbench`, nutzt `SearchBenchmark` aus Pdfium), `OleDropSimulator` (echtes
       OLE-Drop-Ziel, auch von `SidebarDropTests` der Integrationstests genutzt), `InputDiagnostics` (Aufrufe aus
       `PdfCanvas.Input`/`HorizontalScroll`, `PDFVIEWER_INPUT_LOG`) und `DropDiagnostics` (`MainWindow`-Konstruktor,
       `PDFVIEWER_DROP_LOG`). Die drei Startparameter wertet `App.OnStartup` in jedem Build aus; der Release-Build führt
       also den UI-Test aus. Startet man ihn mit einem unbekannten Schalter, öffnet er die folgenden Argumente als
       Dateien. Daneben gibt es in 37 Produktionsdateien rund 130 interne Testzugänge (`…ForTest`,
       `PersistSettings`, `KeepWindowsOnScreen`), die der UI-Test und einige Integrationstests aufrufen.
       `samples/Run-UiTest.ps1` nimmt die zuletzt geschriebene `PdfViewer.exe` unter `bin` (Debug oder Release) und baut
       nicht selbst. Die Projektdatei kennt keine konfigurationsabhängigen Compile-Items.
119. **Log-Regeln als reine Logik im Core (Phase R2).** Was ins Log darf, entscheidet Code ohne WPF, PDFium und Datei-I/O
     in `PdfViewer.Core.Diagnostics`, getestet in `LogSanitizerTests`:
     - **Kategorien statt Textsuche:** Jede Zeile trägt eine `LogCategory`, die sagt, welche Inhalte sie haben darf:
       `General` (Zahlen, Zeiten, Zustände), `Document` (Datei- und Dokumentnamen, Pfade, Tab- und Fenstertitel,
       Druckernamen), `Exception` (Ausnahmetexte, Stacktraces), `SearchTerm`, `PageText` und `InputTrace`.
       `LogSanitizer.IsReleaseSafe` lässt im Release nur die ersten drei zu; Suchbegriffe, Seitentext und
       Eingabe-Protokolle lassen sich in einem beliebigen Text nicht zuverlässig erkennen, deshalb entscheidet die
       Aufrufstelle über die Kategorie, und der Release-Build schreibt solche Zeilen gar nicht. `LogLevel` kennt
       `Information`, `Warning`, `Error`; `LogPolicy.Release` schreibt ab `Warning`, `LogPolicy.Debug` alles.
     - **Pfade:** `LogSanitizer.RemoveDirectories` entfernt in jedem Text (Meldung, `ex.Message`, `ex.ToString()`) den
       Verzeichnisteil aller absoluten Pfade: Laufwerkspfade mit `\` oder `/` (auch in `file:///`), UNC-Pfade
       (`\\server\share\…`, auch Netzwerkdrucker) und Gerätepfade (`\\?\…`, `\\?\UNC\…`). Ein Pfad reicht bis zu einem
       Zeichen, das Windows in Namen verbietet (`:` `"` `|` `<` `>` `?` `*`, Zeilenumbruch) oder bis zum nächsten
       UNC-Pfad; entfernt wird alles bis zu seinem letzten Trennzeichen. So bleiben Dateinamen mit Leerzeichen an ihrer
       Stelle stehen (`Could not find file 'Akte 2026.pdf'.`), und Verzeichnisse mit Leerzeichen gehen vollständig
       weg, ohne dass das Ende eines ungequoteten Pfads geraten werden muss. Stackframes werden zu
       `in SourceLoader.cs:line 28`. Die Regel gilt im Release für **jede** Zeile, unabhängig von der Kategorie: Eine
       falsch eingeordnete Meldung verrät so höchstens einen Dateinamen. Ohne `:` und `\\` im Text läuft kein Regex.
     - **Geschützte Dokumente:** `ProtectedDocuments` (eine Registratur pro Prozess, `Shared`) vergibt jeder
       passwortgeschützten Datei eine Kennung `protected document #N`, die für die Laufzeit des Prozesses gleich bleibt
       (die Sitzungs-Kennung im Log). `LogSanitizer.Redact` ersetzt vollen Pfad (auch mit `/`), Dateinamen und den
       Namen ohne Endung (ab vier Zeichen, wegen Fenster- und Tabtiteln; kürzere Stämme kämen in normalen Wörtern vor)
       ohne Rücksicht auf Groß- und Kleinschreibung. Das gilt in Debug und Release.
     - **Größe:** `LogRotation` entscheidet, wann gedreht wird, und liefert die Schritte (ältestes Archiv löschen,
       `.1` → `.2`, aktuelle Datei → `.1`). Werte: **1 MiB je Datei** (`MaxFileBytes`): Eine Warnung ist einige hundert
       Byte lang, das Release-Log fasst also Tausende Einträge; das Debug-Log (jede Suche, Kachel, jeder Tabwechsel)
       füllt es in einer langen Sitzung. **Zwei Archive** (`MaxArchives`): Nach einem Neustart ist der Lauf davor noch
       da, insgesamt höchstens drei Dateien und 3 MiB. **16.384 Zeichen je Eintrag** (`MaxEntryChars`, höchstens 48 KiB
       in UTF-8): Ein vollständiger Stacktrace passt, ein einzelner Eintrag kann eine Datei nie allein füllen; längere
       Einträge kürzt `LogSanitizer.Truncate` (nie mitten in einem Surrogatpaar). Eine leere Datei wird nie gedreht.
     - **Tests:** Windows-, UNC- und Gerätepfade, `/` als Trennzeichen, Leerzeichen und Sonderzeichen (`'`, `#`, `%`,
       `&`, `$`, Umlaute, CJK, Emoji), mehrere Pfade in einem Text, ein UNC-Pfad direkt nach einem Pfad, echte
       Stacktraces (Englisch und Deutsch) und eine echte `FileNotFoundException`, Texte ohne Pfad (Uhrzeiten,
       Verhältnisse, URLs, Backslashes) bleiben gleich, leere und `null`-Eingaben, Kennungen geschützter Dokumente,
       Kürzen, Rotationsgrenzen (leere Datei, genau am Limit, ein Byte darüber), Dateinamen und Rotationsplan
       (simuliert: nie mehr als drei Dateien).
120. **Log umgesetzt: Release nur Warnungen und Fehler, Rotation, nie blockierend (Phase R3).**
     - **Eine Schnittstelle:** `AppLog` (Core) ersetzt `Trace` an allen Stellen (92 vor den Phasen P und Q, nach dem
       Zusammenführen mit ihnen 103; Core, Pdfium, App); jede Stelle
       nennt Stufe und Kategorie (Zuordnung nach der Liste aus Entscheidung 118). `App.StartLog` startet es als erstes
       mit `LogPolicy.Release` oder `LogPolicy.Debug` (`#if DEBUG`), `OnExit` schreibt den Rest (höchstens 1 s). Der
       `TextWriterTraceListener` ist entfernt; nichts anderes schreibt mehr in die Datei. Ohne `AppLog.Start` (Unit-Tests,
       Bibliotheksnutzung) wird nichts geschrieben.
     - **Release:** nur `Warning`/`Error` der Kategorien `General`, `Document`, `Exception`; jede Zeile ohne
       Verzeichnisse, geschützte Dokumente nur als `protected document #N`. Suchbegriffe, Seitentext (F4) und
       Eingabe-Protokolle schreibt der Release-Build nie. Die fehlgeschlagene Suche loggt jetzt nur Seitenzahl und Fehler
       als Warnung, den Begriff getrennt als Information (`SearchTerm`, nur Debug). F4 baut die Zeichentabelle nur, wenn
       `AppLog.IsEnabled(Information, PageText)` gilt, im Release also gar nicht; die Anzeige und der CSV-Export
       (Umschalt+F4, vom Nutzer gewählte Datei) bleiben. Leistungsmeldungen, die bisher Warnungen waren (langsamer Frame
       der Hauptansicht und der Seitenleiste, Zwischenablage belegt und erneuter Versuch), sind jetzt Informationen:
       Sie sind kein Fehler und würden das Release-Log füllen.
     - **Debug:** alles, mit vollen Pfaden, Suchbegriffen und F4-Tabellen wie bisher, aber auch hier geschützte
       Dokumente nur mit Kennung. Passwörter werden nie an das Log gegeben (Entscheidung 93, unverändert; Test mit der
       Debug-Regel). Mit angehängtem Debugger erscheinen die Zeilen wie bisher im Ausgabefenster (`Debugger.Log`).
     - **Geschützte Dokumente** werden registriert, sobald feststeht, dass sie ein Passwort brauchen, und bevor etwas über
       sie geloggt wird: `SessionFactory.OpenAsync` (Passwort nötig oder falsch), `SessionFactory.Create` (verschlüsselt,
       auch mit leerem Benutzerpasswort), `SourceLoader` (Einfügen, auch abgelehnt) und `SaveSessionAsync` mit Passwort
       (das Ziel von „Mit Passwort schützen …“). Die Registrierung gilt bis zum Prozessende.
     - **Schreiben (`LogFile`):** `Enqueue` prüft nur die Regel und legt den Eintrag in eine `ConcurrentQueue` (kein I/O,
       keine Sperre, keine Ausnahme); bei mehr als 10.000 wartenden Einträgen wird verworfen und gezählt. Ein eigener
       Hintergrund-Thread (`BelowNormal`) bereinigt (`LogPolicy.Prepare`) und schreibt in Blöcken bis 256 Zeilen. Auch
       `ex.ToString()` entsteht erst dort (`AppLog.Error(message, ex)`): Der erste Stacktrace mit Zeilennummern liest das
       PDB und kann auf dem UI-Thread mehr als 16 ms kosten. Zeilenformat `yyyy-MM-dd HH:mm:ss.fff STUFE [PID] Text`
       (UTF-8 ohne BOM, Prozess-ID für mehrere Prozesse).
     - **Mehrere Prozesse:** Die Datei ist nur während eines Blocks offen (`FileShare.ReadWrite | Delete`); ein benannter
       Mutex je Log-Pfad (`Local\PdfViewer.Log.<SHA-256>`, 2 s Wartezeit) ordnet Anhängen und Drehen zwischen Prozessen
       (zweiter Start, der Dateien übergibt; `PDFVIEWER_MULTI_INSTANCE=1`). Ein aufgegebener Mutex gilt als übernommen.
       Damit entstehen keine `<GUID>PdfViewer.log`-Dateien mehr; die alten und ein Log im alten Format (es kann
       Suchbegriffe, Seitentext und volle Pfade enthalten) löscht der Schreiber einmal beim Start, bevor er schreibt
       (`LogFile.RemoveLegacyFiles`, erkannt am Zeitstempel am Dateianfang).
     - **Fehlerfall:** Ist die Datei gesperrt (anderes Programm ohne Freigabe), der Ordner nicht beschreibbar oder der
       Datenträger voll, geht der Block verloren (`Failed`), danach wird es erneut versucht. Lässt sich die Datei nicht
       wegdrehen, wird nichts mehr an sie angehängt, damit das Limit gilt. Nichts davon erreicht den Aufrufer.
     - **Größe:** vor jeder Zeile `LogRotation.ShouldRotate` gegen die Dateilänge; eine Datei über dem Limit (auch eine
       alte) wird vor der ersten neuen Zeile gedreht. Höchstens drei Dateien zu je 1 MiB.
     - **Tests:** `LogFileTests` (Core, echte Dateien in einem Temp-Ordner): Format, Filter und Bereinigung im Release,
       Ausnahme auf dem Schreib-Thread ohne Verzeichnisse, 2.000 Einträge bei 4 KiB Limit (genau drei Dateien, jede
       unter dem Limit, neueste Einträge vorn), alte große Datei, gesperrte Datei (1.000 Einträge in unter 500 ms
       eingereiht, verloren ohne Ausnahme, danach wieder geschrieben), von einem Leser geöffnete Datei wird gedreht,
       zwei Schreiber auf einer Datei (keine gemischten Zeilen, alle 2.000 Zeilen, Limit eingehalten), volle Warteschlange,
       nach `Dispose`, nicht beschreibbarer Ordner, Altdateien. `PasswordOpenTests` prüft „Passwort nie im Log“ jetzt
       über `AppLog` mit der Debug-Regel (die mehr schreibt als Release).
121. **Zuletzt geöffnete Dateien nur mit Erlaubnis, nie geschützte (Phase R4).**
     - **Regel (Core):** `AppSettings.RememberOpenFiles` nimmt beim Schließen des letzten Fensters dessen Dateien nur,
       wenn „Beim Start die zuletzt geöffneten Dateien wieder öffnen“ (`RestoreOpenFiles`) an ist, und ohne Dateien, die
       `ProtectedDocuments` kennt oder deren Sitzung verschlüsselt ist; war ein geschützter Tab aktiv, ist kein Tab aktiv
       (`LastActiveFile = -1`); höchstens `MaxLastOpenFiles` Einträge (Entscheidung 110). `AppSettings.PrepareForSave` läuft in `SettingsStore.Save` vor **jedem** Schreiben: Ist
       die Option aus, werden `LastOpenFiles` geleert und `LastActiveFile` auf −1 gesetzt; ist sie an, fallen Dateien
       heraus, die inzwischen als geschützt bekannt sind. `SettingsStore.IsProtected` ist standardmäßig
       `ProtectedDocuments.Shared.Contains` (Tests geben eine eigene Prüfung).
     - **Migration:** Das Dateiformat bleibt Version 3. Dateien aller Versionen (1 ohne `SettingsVersion`, 2, 3), die mit
       ausgeschalteter Option Pfade enthalten, verlieren sie beim nächsten Speichern (Seitenleiste, Farben, Drucken,
       Einstellungsfenster, spätestens beim Schließen des letzten Fensters); geladen wird die Liste weiterhin, aber ohne
       Option nie verwendet. Eine Versionsnummer brauchte es dafür nicht, weil keine gespeicherte Bedeutung wechselt.
     - **Mehrere Fenster und Tabs:** unverändert merkt sich nur das zuletzt geschlossene Fenster seine Tabs; ein Fenster,
       das schließt, während andere offen sind, lässt die Liste stehen, ebenso eines, das nur durch Abgabe seines letzten
       Tabs schließt. Die Entscheidung „letztes Fenster“ (`MainWindow.RememberOpenFiles(isLastWindow)`) ist vom Schließen
       getrennt, damit der UI-Test sie bei offenem Testfenster prüfen kann. Ausschalten und wieder Einschalten der Option
       beginnt mit einer leeren Liste. Unverändert wird die Liste vor den Rückfragen zu ungespeicherten Änderungen
       bestimmt; bricht der Nutzer das Schließen ab, bleibt das Fenster offen und bestimmt sie beim nächsten Schließen neu.
     - **Nebenbei behoben:** `BeforeWindowTabsClose` las `Application.Windows` auch von einem fremden Dispatcher-Thread
       (Integrationstests mit eigenem STA-Thread je Test); das warf je nach Testreihenfolge in `SidebarDropTests`.
     - **Tests:** `RecentFilesSettingsTests` (Option aus: nichts gemerkt, Datei ohne Pfade; Dateien der Versionen 1–3
       verlieren ihre Pfade beim Speichern; Option an: Reihenfolge, ohne geschützte, aktiver geschützter Tab, später als
       geschützt erkannte Datei, Aus/Ein, Standardprüfung über die Registratur), UI-Szenario „privacy“ (zweites Fenster
       mit normalem und geschütztem Tab, Option aus/an, nicht letztes/letztes Fenster, geschriebene Einstellungsdatei im
       Ausgabeordner, Log ohne Namen und Passwort).
122. **Diagnose- und Testcode nur im Debug-Build (Phase R4).** Optionen und Kriterien:
     - **A: bedingte Kompilierung im App-Projekt** (gewählt). Der Ordner `Diagnostics/` bleibt, wo er ist, und wird nur
       mit `PdfViewerDiagnostics=true` kompiliert. Kriterien: kein Umbau der rund 130 internen Testzugänge und der
       `UiTest`-Partials, die `MainWindow`, `PdfCanvas` und die Sitzungen direkt benutzen; dieselbe EXE und dieselben
       Startparameter im Debug-Build; `Run-UiTest.ps1` muss nur Debug bauen; die Integrationstests behalten
       `InternalsVisibleTo` auf die App.
     - **B: eigenes Projekt** (z. B. `PdfViewer.UiTest.exe` mit Projektverweis auf die App). Sauberere Trennung, aber
       eine zweite WPF-Anwendung mit eigener `App`, `InternalsVisibleTo` für ein weiteres Projekt, die Eingabe- und
       Drop-Diagnose müssten als Hooks aus der App heraus, und `Run-UiTest.ps1` sowie die Integrationstests
       (`OleDropSimulator`) hingen an einem weiteren Build. Mehr Umbau ohne Gewinn für die Release-EXE, die in beiden
       Fällen nichts davon enthält.
     - **Umsetzung:** `Directory.Build.targets` setzt `PdfViewerDiagnostics` für `Debug` auf `true`, sonst auf `false`
       (überschreibbar mit `-p:PdfViewerDiagnostics=true`), und definiert dann `PDFVIEWER_DIAGNOSTICS` für alle Projekte
       (in `.targets`, weil `Configuration` erst nach der Projektdatei ihren Standardwert hat). Das App-Projekt entfernt
       sonst `Diagnostics\**` aus `Compile`: `UiTest` mit allen Szenarien, `SelfTest`, `SearchBench`, `LoadProbe`
       (Entscheidung 107), `OleDropSimulator`, `InputDiagnostics`, `DropDiagnostics` und das neue `DiagnosticModes`, das
       die vier Startparameter (`--uitest`, `--selftest`, `--searchbench`, `--loadprobe`) aus `App.OnStartup` übernimmt. Die wenigen Aufrufe außerhalb (`MainWindow`-Konstruktor,
       `PdfCanvas.Input`, `PdfCanvas.HorizontalScroll`) stehen in `#if PDFVIEWER_DIAGNOSTICS`. `PDFVIEWER_INPUT_LOG` und
       `PDFVIEWER_DROP_LOG` wirken damit nur noch im Debug-Build (ihre Zeilen sind Kategorie `InputTrace`, die Release
       ohnehin nicht schreibt).
     - **Startparameter im Release:** `StartArguments` (Core) liest die Kommandozeile eines normalen Starts. Beginnt sie
       mit einer Option (`-…`), gehört alles ihr, und es wird nichts geöffnet: `PdfViewer.exe --uitest a.pdf ausgabe`
       startet im Release ganz normal, ohne Testlauf und ohne den Ausgabeordner als Dokument zu öffnen; das Log notiert
       nur „options on the command line ignored“ (ohne Wert). Optionen hinter Dateien werden übersprungen wie bisher.
     - **Bewusst geblieben:** die internen Testzugänge in Produktionsklassen (`…ForTest`, `PersistSettings`,
       `KeepWindowsOnScreen`, `AskPassword`): ohne Einstiegspunkt nicht erreichbar, teils von Integrationstests im
       Release-Lauf benutzt (`OpenFileForTestAsync`, `PipeNameForTest`), und 37 Dateien mit `#if` zu zerteilen wäre
       riskanter als ihr Nutzen. `SearchBenchmark` in Pdfium bleibt: eine Bibliotheksklasse ohne Einstiegspunkt, die
       Integrationstests (`SearchRegression`) nutzen und deren `DefaultIndexWorkers` die App verwendet. Die F4- und
       F12-Anzeigen bleiben Funktionen der App (F4 loggt im Release nichts, Entscheidung 120).
     - **Skript und Tests:** `samples/Run-UiTest.ps1` baut die App explizit mit `-c Debug` und startet genau diese EXE
       (vorher: die zuletzt geschriebene unter `bin`, auch eine Release-EXE); `-NoBuild` nimmt den vorhandenen
       Debug-Build. `WpfHost` steht jetzt in einer eigenen Datei; `SidebarDropTests` (braucht `OleDropSimulator`) steht
       in `#if PDFVIEWER_DIAGNOSTICS`, sodass `dotnet test -c Release` baut und läuft. `ReleaseBuildTests` prüft per
       Reflection (Typen im Namensraum `PdfViewer.App.Diagnostics`) und über die String-Konstanten der Assemblies
       (`#US`-Heap mit `System.Reflection.Metadata`), dass Debug alles enthält und Release nichts davon, und wertet in
       jedem Lauf das App-Projekt für Release und Debug mit `dotnet msbuild -getProperty/-getItem` aus (Release: Schalter
       aus, Konstante fehlt, kein `Diagnostics\`-Eintrag in `Compile`). `StartArgumentsTests` (Core) deckt die
       Kommandozeile ab.
123. **Tests und Prüfung der Phase R (R5).**
     - **Integrationstest mit echtem Fenster** (`LogPrivacyTests`): Ein Dokument aus einem Ordner mit sprechendem Namen
       öffnen, suchen, F4 einschalten, ein passwortgeschütztes Dokument als zweiten Tab öffnen, Tabs wechseln, zwei
       Fehlerpfade mit vollen Pfaden (beschädigte und fehlende Datei beim Einfügen). Derselbe Ablauf läuft einmal mit der
       Release- und einmal mit der Debug-Regel: Das Debug-Log enthält Suchbegriff, Ordnernamen, F4-Tabelle und
       Tabwechsel (die Release-Prüfung ist also nicht leer erfüllt), das Release-Log nichts davon, keine `INFO`-Zeile und
       kein `:\`, aber beide Warnungen mit Dateinamen. Keines der beiden Logs nennt das geschützte Dokument oder ein
       Passwort. Ein zweiter Test füllt das Log über `AppLog` mit 3.000 Warnungen bei 8 KiB Limit: drei Dateien, jede
       unter dem Limit, neueste Zeile erhalten, keine Verzeichnisse.
     - **Einstellungen:** `RecentFilesSettingsTests` schreibt echte `settings.json`-Dateien (Option aus: keine Pfade, auch
       aus älteren Versionen); UI-Szenario „privacy“ mit zwei Fenstern.
     - **Release-Build:** `ReleaseBuildTests` (Reflection, String-Konstanten, MSBuild-Auswertung) und ein vollständiger
       Lauf `dotnet test -c Release`.
     - **Nachtrag zu Entscheidung 120:** Eine unerwartete Ausnahme beim Schreiben eines Blocks (nicht nur I/O-Fehler)
       fängt jetzt der Schreib-Thread selbst und zählt den Block als verloren. Vorher hätte sie den Thread beendet, und
       eine unbehandelte Ausnahme auf einem eigenen Thread beendet den ganzen Prozess.
     - **Ergebnis:** Debug und Release ohne Warnungen; nach dem Zusammenführen mit den Phasen P und Q Core 2194
       Tests, Integration 292 (Debug) bzw. 291 (Release, ohne `SidebarDropTests`), vollständiger UI-Test grün. Das Debug-Log eines vollständigen UI-Testlaufs nennt keines der
       geschützten Testdokumente und kein Passwort. Der erste Start des neuen Builds hat das alte Log und seine
       `<GUID>`-Nebendateien entfernt.
124. **Getrennte Logs für Debug und Release (Nachtrag zu Entscheidung 120).** Anlass: manuelle Prüfung. Debug- und
     Release-Build schrieben beide nach `%TEMP%\PdfViewer.log`; der Release-Build hängte nur an. Ein Debug-Log im neuen
     Format (mit Suchbegriffen, F4-Zeichentabelle und vollen Pfaden) galt beim Aufräumen nicht als Altlast und blieb im
     Release-Log stehen. Auf einem Rechner nur mit dem Release-Build tritt das nicht auf, auf einem Entwicklungsrechner
     schon.
     - **Eigene Datei je Build:** `LogPolicy.FileName`; Release schreibt `PdfViewer.log`, Debug `PdfViewer.debug.log`
       (Archive `PdfViewer.debug.1.log`/`.2.log`, eigener Mutex über den Pfad). `LogFile.DefaultPathFor(policy)`
       ersetzt `DefaultPath`.
     - **Aufräumen:** Beim Start löscht der Schreiber zusätzlich jede Datei seines Logs (aktuelle und Archive), die eine
       Zeile enthält, die seine Regel nie schreiben würde (`LogPolicy.CouldHaveWritten`, `LogFile.RemoveForeignFiles`):
       für Release jede `INFO`-Zeile und jede Zeile mit einem Verzeichnis (geprüft mit `LogSanitizer.RemoveDirectories`:
       eine bereinigte Zeile ändert sich nicht mehr). Fortsetzungszeilen (Stacktraces, Tabellen) haben keine Stufe und
       werden nur auf Verzeichnisse geprüft. Der Debug-Build löscht nichts davon. Gelesen wird im Hintergrund vor dem
       ersten Eintrag, höchstens dreimal 1 MiB; eine Datei, die sich nicht lesen oder löschen lässt, bleibt.
     - **Tests:** `LogFileTests` (Dateinamen je Build, Release-Start mit gemischtem Log: Datei mit Debug-Zeilen und Datei
       mit vollem Pfad gelöscht, saubere Archivdatei bleibt; Debug löscht nichts; Stufe einer Zeile lesen; welche
       Zeilen Release geschrieben haben kann).
125. **Diagnose: Fremdmaterial und private Angaben im Repository (Phase S1).** Anlass: Vor einer Veröffentlichung soll
     das Repository kein fremdes, urheberrechtlich geschütztes Material und keine privaten Angaben enthalten.
     - **`samples/watermark-problem.pdf`** ist der Scan einer Seite aus kommerziellem Lehrmaterial (Verlagslogo als
       graues Wasserzeichen, Copyright-Vermerk am Rand und in der Fußzeile): eindeutig Fremdmaterial. Metadaten (XMP):
       Scannermodell, Scan-Datum, Producer der Scannersoftware; keine Personennamen. Genutzt von:
       `RealWatermarkFileTests` (Integration, 10 Tests: Zeilenbänder ohne Überlappung trotz Schriftgröße pro Wort,
       Zeilenauswahl, OCR-Rauschen des gedrehten Randtexts in eigenen Zeilen, Erkennung als Scan mit Textebene, Windows-OCR
       füllt die Wörter unter dem Wasserzeichen, ersetzt Lesefehler der Textebene, kopiert Absätze am Stück und stellt
       „§“ wieder her, Randbeschriftungen nicht im Absatz, Zeilen ohne Löcher markiert, Ziehen über zwei Zeilen),
       `SearchIndexRegressionTests` (Index = alte Suche), UI-Szenarien `rotatedink` (zweite Datei mit `/Rotate 270`) und
       `tabs` (Ladeliste), README (manuelle Prüfungen „Textauswahl bei Wasserzeichen“ Punkt 9 und „Seitenleiste …“
       Punkt 9, Entscheidungen 23, 33, 69). `New-SamplePdfs.ps1` und `Run-UiTest.ps1` nennen sie nicht.
     - **`samples/form-real.pdf`** (Anmeldeformular, 16 Felder mit 18 Widgets, eingebettete Schrift „OpenSans“, keine
       Info- oder XMP-Metadaten): Herkunft unklar, kein erkennbares Fremdmaterial. Genutzt von `FormDisplayTests`
       (`Real_form_file_is_read`), `PasswordProtectTests` (Schützen einer gespeicherten echten Datei),
       `SearchIndexRegressionTests`, UI-Szenario `tabs` und README (manuelle Prüfung „Formulare“ Punkt 7, Entscheidungen
       42, 46, 69, 83).
     - **Warum versioniert trotz `samples/*.pdf` in `.gitignore`:** Beide kamen über die GitHub-Weboberfläche („Add files
       via upload“) ins Repository; der Upload kennt `.gitignore` nicht. `.gitignore` wirkt nur auf unversionierte
       Dateien, eine einmal versionierte Datei bleibt versioniert (`git check-ignore --no-index` zeigt die Regel, ohne
       `--no-index` nichts).
     - **Weitere Binärdateien:** 58 Screenshots unter `docs/screenshots` (alle vom UI-Test mit erzeugten Beispielen,
       example.org-Adressen, Drucker „Microsoft Print to PDF“, ausgedachte Dateinamen; keine Pfade, keine Namen; keine
       PNG-Textblöcke oder EXIF-Daten), `AppIcon.png`/`.ico` (vom Skript `New-AppIcon.ps1` erzeugt, Entscheidung 103),
       `licenses/` (Originaltexte, Entscheidung 106). Unauffällig.
     - **Git-Identität:** Es gibt keine repo-lokale Einstellung; `user.name` und `user.email` kommen aus der globalen
       `~/.gitconfig` (Vorname und Konto@Rechnername). 117 Commits tragen diese Identität, 14 Merge- und Upload-Commits
       der GitHub-Weboberfläche den Klarnamen mit einer Adresse der privaten Domain (die E-Mail des GitHub-Kontos), 17
       Commits die von Claude. Die Historie bleibt unverändert (Entscheidung 126).
     - **Metadaten:** `Authors` (und damit `Company` und `Copyright`) in `Directory.Build.props`, `LICENSE`,
       THIRD-PARTY-LICENSES.md (erfüllte Pflicht „Copyright-Hinweis“) und README (Entscheidung 105) nennen den Vornamen
       als Inhaber; „Über PDF-Viewer“ liest ihn aus den Assembly-Attributen. Keine E-Mail, keine Domain, kein
       Rechnername im Arbeitsstand. Vereinheitlicht auf den GitHub-Benutzernamen in Entscheidung 127.
126. **Eigene Beispiele statt Fremdmaterial, keine PDFs mehr im Repository (Phase S2).**
     - **`watermark-scan.pdf`** (neu in `New-SamplePdfs.ps1`) stellt die Fehler der früheren Scan-Datei mit selbst
       geschriebenem Text nach (ein Arbeitsblatt zur Fahrradtechnik, frei erfunden, reines ASCII, kein
       Copyright-Vermerk): Das Skript zeichnet die Seite mit System.Drawing bei 300 dpi (Times New Roman, Arial; die
       Windows-Schriften werden nur gerastert, nicht eingebettet) und bettet sie als JPEG (Qualität 85, ca. 0,9 MB) ein.
       Im Bild: Fließtext im Blocksatz, Überschriften, Beschriftungen in Kästen links vom Text, ein um 90° gedrehter
       grauer Randvermerk, ein Verweis „§ 12“ und ein großes diagonales, halbtransparentes Wasserzeichen „MUSTER“ über
       dem Fließtext. Die Seite liegt wie beim Scanner quer (`/MediaBox` 842 × 595) mit `/Rotate 270`; Bild und Text
       stehen in einer Drehmatrix. Darüber eine unsichtbare Textebene (Render-Modus 3, Helvetica) wie aus einer
       Scannersoftware: ein Textobjekt pro Wort mit eigener Schriftgröße (8–11 pt) und auf die Wortbreite im Bild
       gestaucht, Wörter unter dem Wasserzeichen fehlen, andere sind falsch gelesen („verrutschK“, „ausgeraeurnt“,
       „Montagesfaender“, „$“ statt „§“), der Randvermerk wird zu Rauschzeichen „E“, „{}“, „C“ bei x ≈ 10 pt.
       Metadaten neutral (nur `/Title` und `/Producer` = Skriptname). Ein Lauf ergibt auf einem Rechner byte-gleiche
       Dateien; auf anderen Windows-Versionen können Schriftmetriken die Wortpositionen leicht verschieben, die Textebene
       wird aber aus denselben Maßen gebaut und passt immer zum Bild.
     - **Gleiches Verhalten:** Die Windows-OCR liest die Seite wie die echte: 418 Wörter, die fehlenden Wörter werden
       ergänzt, Lesefehler ersetzt, das Randrauschen entfällt; sie überspringt sogar „Rn“ in einem Verweis, das aus
       der Textebene in seiner Lücke bleibt, und liest das „§“ gar nicht, sodass „$“ der Ebene zu „§“ wird. Die zehn
       Tests von `RealWatermarkFileTests` heißen jetzt `WatermarkScanTests` und prüfen dasselbe mit den Texten des
       neuen Beispiels; zusätzlich, dass die ergänzten Wörter in der Textebene wirklich fehlen und dass es Randrauschen
       gibt. Sie werden nicht mehr übersprungen, wenn die Datei fehlt: Die Testhilfe `SampleScript` ruft
       `New-SamplePdfs.ps1 -OutDir <Temp> -Only <Datei>` einmal pro Testlauf auf (ca. 2 s), die Tests prüfen also genau,
       was das Skript erzeugt. Nur die OCR-Tests entfallen weiter ohne installierte OCR-Sprache.
     - **`form-registration.pdf`** ersetzt `form-real.pdf`: Anmeldeformular mit eigenem Text und derselben Feldstruktur
       (16 Felder, 18 Widgets: Pflichtfelder, Combobox „1“–„5“, Optionsgruppe mit drei Feldern, drei Checkboxen,
       mehrzeiliges Feld, Einverständnis, Signatur). `FormDisplayTests` (`Registration_form_of_the_sample_script_is_read`),
       `PasswordProtectTests` (`Protecting_a_saved_form_file_keeps_pages_text_and_links`) und
       `SearchIndexRegressionTests` nutzen es über `SampleScript`. Nicht mehr automatisch abgedeckt: eine eingebettete
       Schrift im Formular (Standardschriften erzeugt das Skript; eine Schrift einzubetten hieße, eine Schriftdatei
       weiterzugeben). Das prüft die manuelle Liste „Formulare und Textfelder“ Punkt 7 mit einem eigenen Formular.
     - **Skript:** neuer Parameter `-Only` (Dateinamen mit Komma); jede Erzeugung fragt `Test-Wanted`. Die Datei bleibt
       reines ASCII (ein doppelt kodierter Umlaut im Kopf ist korrigiert). `Run-UiTest.ps1` erzeugt fehlende
       Beispiele vor dem Start; das UI-Szenario `rotatedink` nutzt den Scan als Datei mit `/Rotate 270`, `tabs` beide
       neuen Dateien in seiner Ladeliste. `.gitignore` deckt beide über `samples/*.pdf` ab.
     - **Entfernt:** `samples/watermark-problem.pdf` mit `git rm` aus dem Arbeitsstand. `samples/form-real.pdf` (Herkunft
       unklar) mit `git rm --cached` nur aus der Versionierung: Die lokale Kopie bleibt liegen und ist ignoriert. Kein
       Test, kein Skript und keine Anleitung nennt die beiden Dateien noch (nur Entscheidung 125 als Befund und dieser
       Punkt).
     - **Historie** (gilt für das frühere Repository, siehe Entscheidung 153): Beide Dateien bleiben in der Git-Historie (Commits „Add files via upload“) und sind dort für jeden
       mit Zugriff auf das Repository abrufbar. Die Historie wird hier nicht umgeschrieben. Das Entfernen (z. B. `git
       filter-repo --invert-paths --path samples/watermark-problem.pdf --path samples/form-real.pdf`, danach
       Force-Push aller Zweige und Tags, alle Klone neu klonen, bei GitHub zwischengespeicherte Ansichten alter Commits
       und Pull Requests ggf. über den GitHub-Support entfernen lassen) sollte nur auf ausdrücklichen Wunsch des
       Besitzers und **vor** dem Öffentlichmachen des Repositorys geschehen; es ändert alle Commit-IDs ab dem ersten
       Upload. Dabei ließen sich auch die Autorenangaben alter Commits ersetzen (Entscheidung 127).
     - **README:** Zitate aus dem fremden Scan (Sätze, Kopfzeile, Randvermerk mit Verlagsmarke) sind in den
       Entscheidungen 23 und 33 und in den manuellen Prüfungen durch neutrale Beschreibungen oder Stellen des neuen
       Beispiels ersetzt.
     - **Unklar, belassen (zur Entscheidung des Besitzers):** einzelne Fachbegriffe und Lesefehler-Beispiele aus dem
       alten Scan in Kommentaren und synthetischen Testdaten (`OcrTextMerger`, `PageText`, `OcrTextMergerTests`,
       `PageTextTests`, Entscheidung 33: z. B. „Tä+er“, „fiemden“, „StR 373/14 Rn 4“, „SB-Märkten“, „Gewahrsam“).
       Es sind Wortfragmente ohne eigene Gestaltung, keine Auszüge des Werks; sie zu ändern hätte Tests geändert, die
       nichts mit der Datei zu tun haben.
127. **Commit-Identität ohne private Angaben (Phase S3).** Künftige Commits tragen den GitHub-Benutzernamen und die
     noreply-Adresse von GitHub statt Klarname, privater Domain oder Konto@Rechnername.
     - **Repo-lokal gesetzt** (`git config --local`, steht in `.git/config`, wird nicht versioniert; die globale
       Konfiguration bleibt unverändert): `user.name` = `mori9ge`, `user.email` =
       `320282890+mori9ge@users.noreply.github.com`. Die Konto-ID 320282890 stammt aus der öffentlichen GitHub-API zum
       Benutzernamen; GitHub ordnet Commits mit dieser Adresse dem Konto zu. Schon die Commits von S1 und S2 dieses
       Laufs wurden mit dieser Identität erstellt (einmalig über `git -c user.name=… -c user.email=…`, ohne die
       Konfiguration zu ändern), damit kein neuer Commit die alte trägt.
     - **Metadaten:** `Authors` in `Directory.Build.props` (daraus `Company` und `Copyright` und damit Dateieigenschaften
       und „Über PDF-Viewer“), `LICENSE`, THIRD-PARTY-LICENSES.md und Entscheidung 105 nennen jetzt `mori9ge` statt des
       Vornamens. Der MIT-Lizenzvermerk bleibt gültig: gleicher Inhaber unter seinem Benutzernamen, gleiches Jahr;
       `VersionTests` prüft weiter, dass `LICENSE` und Assembly-Copyright übereinstimmen.
     - **Was lokal nicht geht:** Commits, die GitHub selbst erstellt (Merge eines Pull Requests, Upload und Bearbeiten
       im Browser), tragen die primäre E-Mail des Kontos. Damit auch sie die noreply-Adresse nutzen, in den
       GitHub-Einstellungen unter „Emails“ **„Keep my email addresses private“** und **„Block command line pushes that
       expose my email“** einschalten. Ein neuer Klon hat die lokale Einstellung nicht; dafür steht im Abschnitt
       „Entwicklung“, wie man sie setzt und prüft.
     - **Historie:** Ältere Commits behalten ihre Angaben (Entscheidung 126, kein Umschreiben). Eine `.mailmap` würde die
       alten Adressen im Repository wiederholen und ist deshalb nicht angelegt.
128. **Prüfung der Bereinigung (Phase S4).**
     - **`SampleFilesTests`** (Integration): Unter `samples/` ist kein PDF versioniert (`git ls-files`; Ausnahmen nur
       über die Liste `AllowedCheckedInPdfs`, leer; ohne Git, etwa in einem Quellarchiv, gibt es nichts zu prüfen).
       Gegenprobe: Mit einem per `git add -f` aufgenommenen Beispiel schlägt der Test fehl und nennt die Datei. Die
       erzeugten neuen Beispiele sind von `.gitignore` erfasst (`git check-ignore --no-index`). `New-SamplePdfs.ps1`
       erzeugt `watermark-scan.pdf`, die Datei öffnet sich (eine Seite, `/Rotate 270`, Scan mit Textebene), der Text
       ist lesbar und reines ASCII, die Metadaten sind neutral (Producer = Skript, kein Author/Creator, kein XMP). Das
       Skript selbst ist reines ASCII (BOM erlaubt). Formular und OCR-Verhalten prüfen `FormDisplayTests`,
       `PasswordProtectTests`, `SearchIndexRegressionTests` und `WatermarkScanTests` (Entscheidung 126).
     - **Unverändert:** Die Wasserzeichen-Tests auf synthetischen Seiten und `watermark.pdf` (Entscheidungen 23–24,
       `WatermarkLayoutTests`, `TextClassifierTests`, `WatermarkTextLayerTests`) sind nicht angefasst und grün.
     - **Durchsuchter Arbeitsstand:** Alle versionierten Dateien außer `licenses/` enthalten weder Klarname noch private
       Domain, E-Mail, Konto- oder Rechnername. Binärdateien sind nur noch die Screenshots und das Programmsymbol
       (Entscheidung 125).
     - **Ergebnis:** `dotnet build` ohne Warnungen, 1373 Core- und 233 Integrationstests grün (nach dem Zusammenführen
       mit `main`, Phasen P–R: 2211 und 297), vollständiger UI-Test
       grün (`rotatedink` und `tabs` mit dem Scan und dem Formular, „Über PDF-Viewer“ mit „mori9ge“ angesehen).
       `SidebarDropTests.PngAndJpgDroppedOntoTheSidebar_BecomeTwoNewPages` schlägt im vollen Lauf gelegentlich fehl,
       schon vor dieser Phase und einzeln immer grün; einmal ebenso `TileSchedulerTests.Concurrency_limit_is_respected`
       (Core, während beide Testprojekte parallel liefen; danach dreimal grün). Beide sind zeitabhängig und nicht Teil
       dieser Arbeit (kein Core-Code geändert).

129. **Diagnose: Passwörter als Bytes, Schlüssel- und Hash-Puffer (Phase T1).** Anlass: Die eigene AES-256-Umsetzung
     (Entscheidung 94) wurde bisher nur über PDFium gegengeprüft; Passwörter über 127 Byte wurden still gekürzt;
     Schlüsselmaterial blieb nach Gebrauch im Speicher. Bestandsaufnahme am Code und gemessen mit echtem PDFium
     (vorübergehender Integrationstest, Ergebnisse unten):
     - **Wo ein Passwort zu Bytes wird:**
       1. `Aes256Encryption.PreparePassword` (Core, Verschlüsseln): ersetzt Nicht-ASCII-Leerzeichen durch ein
          Leerzeichen, lässt die Zeichen der RFC-3454-Tabelle B.1 weg (weiches Trennzeichen, Null-Breite-Zeichen,
          Variantenwähler), normalisiert NFKC, kodiert UTF-8 und **kürzt still auf 127 Byte** (an einer Zeichengrenze,
          64 Umlaute = 128 Byte werden 63 Umlaute = 126 Byte). Das ist SASLprep ohne die Verbotsprüfungen (Tabellen
          C.x) und ohne Bidi-Prüfung; ISO 32000-2, 7.6.4.3.3 (Algorithmus 2.A) verlangt SASLprep, UTF-8 und das Kürzen auf
          127 Byte (ohne Rücksicht auf Zeichengrenzen).
       2. `PasswordRules.Validate` (Dialog „Mit Passwort schützen“) zählt UTF-8-Bytes der NFKC-Form, aber vor dem
          Weglassen der B.1-Zeichen: Zählung und Verschlüsselung weichen bei solchen Zeichen voneinander ab. Der Dialog
          lehnt über 127 Byte ab; Wege ohne Dialog kürzen still: Speichern mit dem Öffnungspasswort einer geschützten
          Datei (`DocumentSession.ProtectionPassword`, Strg+S, Speichern unter, Extrahieren, Ziehen) und das
          Einmal-Passwort der Druckdatei (48 Hex-Zeichen, passt immer).
       3. `PdfiumDocument` (Öffnen `OpenBuffer`, Arbeitskopie `OpenWorkingCopy`, `VerifyOwnerPassword`): Der String geht
          über PDFiumCore an `FPDF_LoadMemDocument64`. Gemessen: Die Marshalling-Kodierung ist UTF-8 (ein Passwort mit
          Emoji öffnet; in der ANSI-Codepage gäbe es kein Emoji). Der native Puffer des Marshallers wird nicht
          überschrieben. **PDFium kürzt Revision-6-Passwörter nicht** (eine mit 127 × „x“ verschlüsselte Datei öffnet
          mit 127 × „x“, nicht mit 128 oder 200 × „x“) und **macht kein SASLprep** (mit „u“ + U+0308 oder mit weichem
          Trennzeichen geschützt: öffnet nur mit der vorbereiteten Form „ü“ bzw. ohne das Trennzeichen). Folgen: (a) Eine
          Datei, die die App mit einem solchen Passwort schützt, besteht die eigene Prüfung in `DocumentSaver.Protect`
          nicht (dort wird das Passwort ungeprüft an PDFium gegeben) – es wird nichts geschrieben, aber das Passwort ist
          unbrauchbar. (b) Eine Datei, die ein anderes Programm nach der Spezifikation mit einem längeren Passwort
          geschützt (also auf 127 Byte gekürzt) hat, öffnet die App mit dem eingetippten Passwort nicht. Revision 2–4:
          PDFium kürzt auf 32 Byte (gemessen: 40 × „y“ und 32 × „y“ öffnen dieselbe Datei) und wandelt UTF-8 selbst in
          Latin-1.
       4. `PdfiumPrintDocument.Open`: das Einmal-Passwort ausdrücklich als UTF-8 (`Marshal.StringToCoTaskMemUTF8`),
          danach mit `ZeroFreeCoTaskMemUTF8` überschrieben.
       5. Testhilfe `LegacyEncryption` (RC4/AES-128, nur Tests): Latin-1, 32 Byte.
     - **Passwörter als Strings** (lassen sich nicht überschreiben): Felder der Dialoge (`PasswordBox` hält das Passwort
       verschlüsselt, `.Password` und das Klartextfeld „Passwort anzeigen“ liefern Strings), Rückgabewerte von
       `AskPassword`/`AskNewPassword`, `PdfiumDocument._password` (so lange das Dokument offen ist, für Arbeitskopie und
       erneutes Schützen), `OutputSecurity.Password`, `PrintTempFile.Password`, Zwischenstrings von `PreparePassword`
       (`StringBuilder`, NFKC-Form).
     - **Schlüssel-, Hash- und Salt-Arrays** (alle in `Aes256Encryption`, alle nur vom Garbage Collector freigegeben,
       nie überschrieben):
       | Array | Inhalt | geheim | lebt bis |
       |---|---|---|---|
       | `_fileKey` (32 Byte) | Dateischlüssel | ja | Ende des `Aes256Encryption`-Objekts (ein Speichern, ein Druck) |
       | `user`, `owner` | vorbereitete Passwörter (UTF-8) | ja | Ende von `Create` |
       | Ergebnis `Hash(…, Schlüssel-Salt)` | Zwischenschlüssel für /UE und /OE | ja | Ende von `Create` |
       | in `Hash`: `k`, `block` (Passwort + k + /U), `k1` (64 × block, bis 15 KB), `e`, `k[..16]` als AES-Schlüssel | Runden des Algorithmus 2.B | ja | je Runde neu, mindestens 64 Runden |
       | `perms` (16 Byte) | Klartext von /Perms | nein (steht verschlüsselt in der Datei, ist aber aus dem Schlüssel ableitbar) | Ende von `Create` |
       | Salts (4 × 8 Byte), Hash für /U und /O, IVs | öffentlich (stehen in der Datei) | nein | – |
       | `Aes`-Objekte | Kopie des Schlüssels | ja | `Dispose` (.NET löscht den Schlüssel dabei) |
       Die Prüfung von /U beim Öffnen, die Schlüsselableitung zum Lesen und alle Daten des Dokuments erledigt PDFium
       (nativ, nicht im Umfang).
     - **Folgerungen für T2–T4:** Länge immer in UTF-8-Bytes der vorbereiteten Form; zu lange Passwörter beim Setzen
       ablehnen statt kürzen; beim Öffnen die Fassungen nach der Spezifikation selbst an PDFium geben (vorbereitet,
       gekürzt), weil PDFium das nicht tut; Passwort-Bytes für PDFium selbst kodieren und überschreiben; alle geheimen
       Arrays in `Aes256Encryption` nach Gebrauch mit `CryptographicOperations.ZeroMemory` überschreiben.
130. **Diagnose: Fehler aus Hintergrund-Tasks (Phase T1).** Bestandsaufnahme der Handler und der nicht abgewarteten
     Tasks (ohne den Diagnosecode des Debug-Builds):
     - **Handler:** `Application.DispatcherUnhandledException` (App.xaml.cs) schreibt `AppLog.Error("unhandled
       exception", ex)` mit Stacktrace (im Release ohne Verzeichnisse), zeigt die Meldung in einer MessageBox und läuft
       weiter (`Handled = true`). `AppDomain.UnhandledException` schreibt und leert das Log, dann endet der Prozess
       (Fehler auf eigenen Threads). **`TaskScheduler.UnobservedTaskException` hat keinen Handler:** Ein Task, dessen
       Fehler niemand abfragt, löst das Ereignis erst bei seiner Finalisierung aus; .NET beendet den Prozess deswegen
       nicht, der Fehler verschwindet spurlos.
     - **Bereits abgesichert** (Fehler landen im Log oder in einer Meldung): Kacheln, Miniaturen, Texte, Links und
       OCR laufen über `JobScheduler` (fängt jede Ausnahme, `OnFailed` schreibt eine Warnung, Abbruch ohne Eintrag);
       Suchindex-Seiten (`PageFailed`, Abbruch still), Suche (`SearchController.RunAsync` fängt), Druckauftrag (Thread
       übergibt den Fehler an die wartende Oberfläche), Druckvorschau (`OnFailed`), Messung des Druckbereichs
       (`ContinueWith` mit Warnung), Einzelinstanz-Pipe (`ServeAsync` fängt E/A-Fehler), Inhaltsverzeichnis
       (`LoadOutlineAsync` fängt die erwarteten Fehler), `async void`-Handler (`OnExportCharTable`, `OnPrinterChanged`:
       Fehler gehen an `DispatcherUnhandledException`), Speichern, Export und Druck selbst (`SaveSessionAsync` &
       Co. fangen und melden).
     - **Fire-and-forget, deren Fehler heute verloren gehen** (`_ = …`, kein `await`, kein Fang aller Fehler):
       | Stelle | Was | Folge eines Fehlers |
       |---|---|---|
       | `App.OnStartup` | `AppTempFolder.CleanUp`, `PdfiumLibrary.EnsureInitialized` (`Task.Run`) | Aufräumen/Vorladen fehlt, nichts im Log (PDFium fällt erst beim Öffnen auf) |
       | `DocumentSession` | Suchindex von der Platte laden (`Task.Run`), Index speichern (`ContinueWith`, nur Abbruch gefangen), offene Seiten freigeben (`Deactivate`), Quellen schließen (`DisposeCore`) | Index fehlt bzw. wird nicht gespeichert, ein Schließen scheitert unbemerkt |
       | `PdfiumSources.Remove` | Dokument schließen (`Task.Run`) | Handle bleibt offen, unbemerkt |
       | `TextBoxVisuals.EnsureLoading` | Glyphen-Umrisse lesen | Text-Boxen bleiben leer |
       | `SettingsWindow` | gespeicherten Suchindex löschen | Index bleibt auf der Platte |
       | `DragExportCleanup` | verspätetes Löschen (`DeleteLaterAsync`) | Ordner bleibt bis zum Start |
       | `InstanceChannel.StartServer` | Pipe-Server (`Task.Run(ServeAsync)`, nur E/A gefangen) | zweite Starts öffnen nichts mehr |
       | `PrintDialogWindow` | Druckerstatus (`LoadStatusAsync`) | Status bleibt leer |
       | `MainWindow` (UI-Thread, `async Task` ohne `await`) | Dateien öffnen (`OpenFilesAsync`/`OpenFilesHereAsync` aus Start, zweiter Instanz, Dialog, Drop, neuem Fenster), Textmarker, Inhaltsverzeichnis-Sprung, interne Links, Tabs schließen, Fenster schließen, Speichern/Schützen/Entfernen/Extrahieren/Einfügen/Einfügen aus Zwischenablage/Kopieren über Befehle | Unerwartete Fehler nach dem ersten `await` stecken im Task; keine Meldung, kein Log |
       Eine Ausnahme in einer `async Task`-Methode erreicht `DispatcherUnhandledException` nie, auch nicht vor dem ersten
       `await`. Die erwarteten Fehler fangen diese Methoden selbst (Meldungen an den Benutzer), verloren gehen nur
       unerwartete.
     - **Bewusst verschluckt** (bleibt so, kein Logeintrag): `OperationCanceledException` bei Suche, Kacheln, Texten,
       Index und Schließen einer Sitzung; `ObjectDisposedException` beim Freigeben der Seiten eines geschlossenen Tabs.
     - **Folgerungen für T5:** ein gemeinsamer Hilfsaufruf im Core, der den Fehler eines nicht abgewarteten Tasks ins Log
       schreibt (Abbruch nicht); `TaskScheduler.UnobservedTaskException` als Netz für alles andere; im Release nur Typ
       und bereinigte Meldung.

131. **Passwortlänge in UTF-8-Bytes, kein stilles Kürzen (Phase T2).**
     - **Regeln im Core:** `PasswordRules` zählt die UTF-8-Bytes des vorbereiteten Passworts (`Prepare`: die
       SASLprep-artige Vorbereitung aus `Aes256Encryption`, jetzt an einer Stelle; `ByteCount`), nicht Zeichen, und
       liefert `Check` → `PasswordProblem` (`None`, `Empty`, `OnlyInvisible`, `TooLong`). Grenze bleibt 127 Byte
       (`MaxBytes`, ISO 32000-2, 7.6.4.3.3). `Aes256Encryption.PreparePassword` kürzt nicht mehr, sondern wirft
       `PasswordTooLongException` (deutsche Meldung mit Grenze, ohne Passwort, `ByteCount`); damit kann kein Weg mehr
       still gekürzt verschlüsseln.
     - **Setzen:** „Mit Passwort schützen“ und die Passwortabfrage beim geschützten Speichern zeigen am Feld „Das
       Passwort ist zu lang: 128 Bytes, erlaubt sind höchstens 127 Bytes. Buchstaben ohne Umlaute zählen 1 Byte,
       Umlaute und ß 2, € 3, Emoji 4 Bytes.“, „Schützen“ bleibt gesperrt, nichts wird gespeichert. Die Zählung ist jetzt
       dieselbe wie beim Verschlüsseln (vorher NFKC ohne das Weglassen der B.1-Zeichen).
     - **Öffnen – Entscheidung: nicht ablehnen, nach der Spezifikation kürzen, aber sichtbar.** Die Spezifikation
       sieht das Kürzen auch beim Öffnen vor (Algorithmus 2.A: SASLprep, UTF-8, „truncated to 127 bytes“, für Öffnen und
       Setzen gleich), und andere Programme (z. B. pdf.js und qpdf) kürzen beim Setzen und Öffnen. Eine Ablehnung
       beim Öffnen machte Dateien unlesbar, die ein solches Programm mit einem längeren Passwort geschützt hat; ohne
       Kürzen öffnete PDFium sie bisher ohnehin nicht (Entscheidung 129). Deshalb probiert `PdfiumPasswords` (Pdfium)
       nacheinander die Fassungen aus `PasswordRules.OpenEncodings`: wie eingetippt (bisheriges Verhalten; richtig auch
       für Revision 2–4, deren Latin-1-Passwörter nicht normalisiert werden dürfen), vorbereitet (wie die Spezifikation
       und diese App verschlüsseln), bei mehr als 127 Byte nach Byte 127 gekürzt (wie andere Programme, auch mitten in
       einem Zeichen) und an der letzten Zeichengrenze (wie diese App vor dieser Entscheidung verschlüsselte), zuletzt die
       ungekürzte Eingabe nach Byte 127 gekürzt. Doppelte Fassungen fallen weg; nach einem Fehler, der kein
       Passwortfehler ist, wird nicht weiter probiert. Nicht still: Der Passwortdialog zeigt ab 128 Byte beim Tippen
       „Das Passwort ist 128 Bytes lang. Nach dem PDF-Standard zählen beim Öffnen nur die ersten 127 Bytes, so lesen es
       auch andere Programme. Zum Schützen einer Datei sind höchstens 127 Bytes erlaubt.“ (`PasswordRules.OpenHint`).
       Kosten: Jede weitere Fassung lädt das Dokument erneut (nur bei falschem Passwort und nur, wenn sich die Fassungen
       unterscheiden).
     - **Erneutes Schützen:** Ein Öffnungspasswort über 127 Byte wird nie zum Verschlüsseln benutzt
       (`PdfiumDocument.OpenPasswordTooLong`, `HasOpenPassword` dann false): Die Sitzung gilt als „Passwort unbekannt“,
       geschütztes Speichern fragt nach einem neuen Passwort und sagt warum; Ziehen in den Explorer bietet wie ohne
       bekanntes Passwort keine Datei an.
     - **Passwort-Bytes für PDFium** kodiert die App jetzt selbst (`NativeMethods.FPDFLoadMemDocument64` mit Zeiger statt
       String) und überschreibt sie nach dem Aufruf, nativ und verwaltet (Entscheidung 133). Den Wrapper des Dokuments
       erzeugt PDFiumCores eigene, dort interne Fabrik (`UnsafeAccessor` auf `FpdfDocumentT.__CreateInstance`, ohne
       Reflection; jeder Integrationstest mit geschützter Datei benutzt ihn).
     - **Behobener Fehler nebenbei:** Passwörter, die die Vorbereitung ändert (weiches Trennzeichen, zerlegter Umlaut,
       Vollbreitenzeichen), ließen sich nicht setzen: `DocumentSaver.Protect` gab PDFium zur Prüfung das unvorbereitete
       Passwort, die Prüfung schlug fehl. Jetzt öffnet die Prüfung wie jedes Öffnen.
     - **Tests:** `PasswordRulesTests` (Core: 126/127/128 Byte mit ASCII, Umlauten, € und Emoji; Zeichen sind keine
       Bytes; Zählung nach der Vorbereitung; leeres und unsichtbares Passwort; Hinweis beim Öffnen; Reihenfolge und
       Kürzung der Öffnungsfassungen; Zeichengrenze), `PdfSecurityTests` (Vorbereitung, Ablehnung statt Kürzen),
       `PasswordLengthTests` (Integration, echtes PDFium: Schützen und Öffnen mit SASLprep-Passwörtern und Emoji, 126/127
       Byte voll benutzt, 128 Byte abgelehnt, nach Spezifikation gekürzte Datei und Datei früherer Versionen öffnen mit
       dem ganzen Passwort, langes Öffnungspasswort wird nicht wiederverwendet, Revision 2–4 unverändert). In
       `PasswordProtectTests` ist das „falsche“ Passwort für 127 × „x“ jetzt `"!" + passwort` statt `passwort + "x"`:
       128 × „x“ wird beim Öffnen wie in jedem Reader auf das richtige Passwort gekürzt. UI-Test „password“: Hinweis im
       Öffnen-Dialog bei 64 Umlauten, „Schützen“ gesperrt mit Meldung (Aufnahmen `T2-password-long-hint`,
       `T2-new-password-too-long`).

132. **Verschlüsselung unabhängig von PDFium prüfen (Phase T3).** Bisher bewies nur PDFium, dass die eigene
     AES-256-Umsetzung stimmt; ein Fehler, den PDFium und die App gemeinsam hätten (etwa beim Hash 2.B), fiele nicht
     auf. Drei unabhängige Prüfungen:
     - **Referenzwerte im Core** (`EncryptionReferenceTests`, ohne PDFium): SHA-256/384/512 mit den Beispielen aus NIST
       FIPS 180-2 („abc“, die Zwei-Block-Nachrichten, leere Nachricht), AES-128/256 mit FIPS 197 (Anhang C.1, C.3),
       AES-CBC mit SP 800-38A (F.2.1, F.2.5), die Objektverschlüsselung (IV vorn, PKCS#7) mit dem AES von .NET allein.
       Für Algorithmus 2.B und das Wörterbuch der Revision 6 gibt es in der Norm keine Testwerte; genommen sind die
       Werte der pdf.js-Unit-Tests (eine von PDFium und dieser App unabhängige Umsetzung, Apache-2.0, nur Bytewerte):
       /U und /O für „user“/„owner“, der Dateischlüssel aus /UE und aus /OE, /Perms, das leere Benutzer-Passwort, ein
       SASLprep-Passwort („S“ + ª + „SL“ + weiches Trennzeichen + „prep“ → „SaSLprep“) und ein ohne Vorbereitung gesetztes
       Besitzer-Passwort („pass“ + weiches Trennzeichen + „word“, öffnet nur in der eingetippten Form – der Grund,
       warum beim Öffnen diese Form zuerst probiert wird, Entscheidung 131). Beobachtet: In zwei pdf.js-Wörterbüchern
       steht /P −1084, /Perms enthält aber −4 (pdf.js prüft /Perms nicht), und das Wörterbuch ohne Vorbereitung ist
       teils künstlich (/Perms entschlüsselt zu „…True“ statt „…Tadb“); die Tests prüfen den Inhalt von /Perms. Dazu
       eine Fassung von 2.B, direkt aus dem Normtext geschrieben (Modulo über `BigInteger` statt Bytesumme, andere
       Schleife), gegen `Aes256Encryption.Hash` für zufällige Eingaben, und ein selbst geschriebenes Wörterbuch, das
       alle Prüfungen eines Readers besteht (Algorithmen 11–13 mit dieser Fassung: /U, /O, Schlüssel aus /UE und /OE,
       /Perms). Quellen und Lizenzen im Kopf des Tests und in THIRD-PARTY-LICENSES.md („Testdaten“).
     - **Fremdwerkzeug** (`samples/Verify-Encryption.ps1`): Der Integrationstest `EncryptionSampleTests` schreibt mit
       `DocumentSaver.Protect` vier verschlüsselte Beispiele (selbst erzeugte Seiten mit reinem ASCII-Text; Passwörter:
       ASCII, 20 Zeichen, Umlaute, 127 Byte) nach `%TEMP%\PdfViewer-encryption`, dazu `samples.txt` mit Datei und
       Test-Passwort. Ist qpdf vorhanden (`-Qpdf`, PATH oder `C:\Program Files\qpdf*`), prüft das Skript jede Datei mit
       `--check` (Exit-Code 0, also ohne Fehler und Warnung), `--show-encryption` (R = 6, AESv3), einem falschen
       Passwort (muss scheitern) und `--decrypt`; danach liest der Integrationstest die von qpdf entschlüsselten Dateien
       ohne Passwort mit PDFium und vergleicht den Text. Ohne qpdf: Hinweis, Exit-Code 0. qpdf ist nur Testwerkzeug: nicht
       mitgeliefert, nicht im Repository, keine Abhängigkeit der App. Die Steuerung über eine Umgebungsvariable
       (`PDFVIEWER_ENCRYPTION_SAMPLES`) statt eines Startparameters, weil Startparameter nur der Debug-Build kennt
       (Entscheidung 122) und der Test in beiden Konfigurationen läuft; ohne Variable ist er ein gewöhnlicher Test, der
       einen eigenen Temp-Ordner benutzt und wieder löscht. Ohne qpdf auf dem Entwicklungsrechner geprüft: Beispiele
       entstehen, Hinweis, Exit-Code 0; der qpdf-Zweig mit einer Attrappe (Ablauf, Auswertung, Exit-Code 1, wenn die
       entschlüsselten Dateien nicht stimmen). Mit echtem qpdf unter Windows zu prüfen (Prüfliste).
     - **Reader von Hand:** Firefox (pdf.js) und Acrobat Reader, siehe „Manuelle Prüfung: Verschlüsselung, Passwörter
       und Hintergrundfehler“.

133. **Schlüsselpuffer nach Gebrauch überschreiben (Phase T4).** Alle geheimen Arrays aus Entscheidung 129 werden mit
     `CryptographicOperations.ZeroMemory` überschrieben, sobald sie nicht mehr gebraucht werden, auch wenn eine
     Ausnahme die Arbeit beendet (try/finally). Ohne Umbau: dieselben Klassen, dieselben Aufrufe.
     - **`Aes256Encryption.Create`:** vorbereitete Passwörter (Benutzer, Besitzer), die vier Ergebnisse von 2.B (davon
       zwei Zwischenschlüssel für /UE und /OE), der Klartext von /Perms; schlägt `Create` fehl (z. B. ein zu langes
       Besitzer-Passwort nach dem schon vorbereiteten Benutzer-Passwort, ein Fehler der Zufallsquelle), auch der
       Dateischlüssel. Salts, /U, /O und IVs sind öffentlich (stehen in der Datei) und bleiben.
     - **Algorithmus 2.B (`Hash`):** K, K1 (64 Wiederholungen von Passwort, K und /U), E und der AES-Schlüssel jeder Runde
       liegen jetzt einmal in der größten nötigen Länge vor und werden am Ende überschrieben, statt je Runde neue Arrays
       anzulegen, die nur der Garbage Collector wegräumt (mindestens 64 Runden). Den Schlüssel einer Runde bekommt ein
       eigenes `Aes`-Objekt, dessen `Dispose` seine Kopie löscht. Ergebnis und Laufzeit bleiben gleich (Referenztests,
       Entscheidung 132).
     - **Dateischlüssel:** `Aes256Encryption` ist jetzt `IDisposable`; `Dispose` überschreibt den Schlüssel, danach
       wirft `Encrypt` `ObjectDisposedException`. `DocumentSaver.Protect` und `PrintAssembly` benutzen sie mit `using`,
       der Schlüssel lebt also nur, solange eine Datei verschlüsselt wird.
     - **PDFium:** Die Fassungen des Passworts für PDFium (`PasswordRules.OpenEncodings`) und ihre nativen Kopien
       überschreibt `PdfiumPasswords` direkt nach dem Aufruf (Entscheidung 131); das Einmal-Passwort der Druckdatei wurde
       schon mit `ZeroFreeCoTaskMemUTF8` überschrieben.
     - **Grenzen (bewusst nicht geändert):** Passwörter sind in der App Strings und lassen sich nicht überschreiben:
       `PasswordBox.Password` liefert einen String, das Klartextfeld „Passwort anzeigen“ ist ein `TextBox`, die Abfragen
       `AskPassword`/`AskNewPassword` geben Strings zurück, `PdfiumDocument` hält das Öffnungspasswort als String, solange
       das Dokument offen ist (Arbeitskopie, erneutes Schützen), ebenso `OutputSecurity` und `PrintTempFile`; die
       Vorbereitung (`PasswordRules.Prepare`) erzeugt Zwischenstrings. `SecureString` ist in .NET nicht mehr empfohlen
       und hülfe hier nicht, weil PDFium und die Verschlüsselung das Passwort als Bytes brauchen. Was PDFium nativ
       ableitet (Schlüssel beim Lesen), liegt außerhalb der App. Kopien, die der Garbage Collector beim Verschieben von
       Objekten hinterlässt, und ausgelagerter Speicher lassen sich aus .NET nicht erfassen. Ziel ist, die Lebensdauer
       der Bytes zu verkürzen, nicht ein Schutz gegen jemanden, der den Speicher des laufenden Prozesses liest.
     - **Tests:** `KeyBufferTests` (Core): Dateischlüssel bis `Dispose` erhalten, danach Nullen und
       `ObjectDisposedException`; nach `Create` sind Passwörter, Zwischenschlüssel, /Perms und alle Rundenpuffer Nullen,
       der Dateischlüssel nicht; scheitert `Create` (Zufallsquelle nach allen Hashes, zu langes Besitzer-Passwort), sind
       auch Dateischlüssel und schon vorbereitete Passwörter Nullen; ein zu langes Passwort ist schon vor der Ausnahme
       überschrieben; `Hash` überschreibt seine vier Puffer und liefert weiter das Ergebnis der Referenz. Beobachtet über
       die Zufallsquelle und einen Test-Haken (`Aes256Encryption.ClearedForTest`, threadlokal, nur im Test gesetzt).
       Den ganzen Weg (verschlüsseln, speichern, mit Passwort wieder öffnen) prüft `ProtectedRoundTripTests` (Entscheidung
       134).

134. **Fehler aus Hintergrund-Tasks ins Log (Phase T5).**
     - **Gemeinsamer Hilfsaufruf** (Core, `Diagnostics/BackgroundTasks`): `task.Forget("label")` hängt an einen nicht
       abgewarteten Task eine Fortsetzung (synchron, auf dem Standard-Scheduler, nie auf dem UI-Thread), die einen Fehler
       mit `AppLog.Unhandled` schreibt; `BackgroundTasks.Run(aktion, "label")` ist `Task.Run` damit. Abbruch
       (`OperationCanceledException`, auch in einer `AggregateException`, `BackgroundTasks.IsCancellation`) schreibt
       nichts, ein abgebrochener Task ebenso. Der Fehler wird nur protokolliert: keine Meldung, kein erneutes Werfen, die
       App läuft weiter wie bisher. Das Label ist ein fester englischer Text der Arbeit („open files“, „search index
       load“), nie ein Dateiname oder eine Eingabe.
     - **Umgestellt** sind alle Stellen aus Entscheidung 130: Start (Temp-Aufräumen, PDFium vorladen, Dateien der
       Kommandozeile und einer zweiten Instanz), Sitzung (Index laden und speichern, Seiten freigeben, Quellen
       schließen), `PdfiumSources.Remove`, Glyphen-Umrisse, Suchindex löschen, Drag-Export aufräumen, Pipe-Server,
       Druckerliste und -status, alle `async Task`-Befehle des Fensters und des Canvas ohne `await` (öffnen, einfügen,
       einfügen aus der Zwischenablage, extrahieren, speichern, schützen, Schutz entfernen, Textmarker, kopieren, Links,
       Inhaltsverzeichnis, Tabs und Fenster schließen) und der Job-Start im `JobScheduler` (dessen Aufgabe fing schon alle
       Fehler, ein Fehler in einem Rückruf an die Ansicht ging aber verloren). Bewusst gefangene Fehler und Abbrüche
       bleiben, wie sie waren.
     - **Netz für den Rest:** `TaskScheduler.UnobservedTaskException` → `BackgroundTasks.OnUnobservedTaskException`
       (Abbruch nicht, sonst `AppLog.Unhandled("unobserved task exception", …)`, danach `SetObserved`). Das Ereignis kommt
       erst, wenn der Garbage Collector den Task finalisiert, also verspätet; deshalb der Hilfsaufruf an jeder bekannten
       Stelle. `DispatcherUnhandledException` (Meldung, App läuft weiter) und `AppDomain.UnhandledException` (Prozess
       endet) schreiben jetzt ebenfalls über `AppLog.Unhandled`.
     - **Was ins Log kommt** (Regeln aus Phase R unverändert, `LogPolicy`): Debug schreibt die ganze Ausnahme mit
       Stacktrace. Release schreibt für diese unbehandelten Fehler nur Typ und bereinigte Meldung
       (`LogSanitizer.Summarize`: `Typ: Meldung`, Zeilenumbrüche entfernt, innere Ausnahmen höchstens drei, Ketten
       höchstens drei tief; danach wie jede Zeile ohne Verzeichnisse und mit dem Etikett geschützter Dokumente statt
       ihres Namens, `LogPolicy.FullUnhandledExceptions` = false). Kein Stacktrace im Release, weil er für die Diagnose
       eines Hintergrundfehlers in Rückmeldungen selten gebraucht wird und das Release-Log klein bleiben soll; die
       ausdrücklichen `AppLog.Error(meldung, ausnahme)` der Phase R behalten ihren Stacktrace (ohne Verzeichnisse).
       Passwörter erreichen das Log weiterhin nie: Kein Label und keine Meldung der Verschlüsselung enthält eines
       (`PasswordTooLongException` nennt nur die Länge).
     - **Debug-Hilfe:** Im Debug-Build löst Strg+Alt+Umschalt+F12 (`Diagnostics/FaultInjection`, nur mit
       `PDFVIEWER_DIAGNOSTICS`) einen Fehler in einem Hintergrund-Task (`IOException` mit einem erfundenen Pfad) und einen
       unbeobachteten Task aus. Beide landen im Debug-Log; damit man die Release-Regel ohne Release-Build sieht, schreibt
       die Hilfe zusätzlich, was das Release-Log schriebe („release log would write: …“, mit `LogPolicy.Release.Prepare`).
     - **Tests:** `BackgroundTasksTests` (Core, mit Log in eigenem Ordner, nicht parallel): Fehler eines vergessenen Tasks
       steht im Log (Release: nur Typ und Meldung, kein Pfad, kein Stacktrace; Debug: mit Stacktrace), auch für schon
       beendete Tasks und `BackgroundTasks.Run`; Abbruch, abgebrochener Task und `AggregateException` nur aus Abbrüchen
       schreiben nichts; der Handler für unbeobachtete Ausnahmen schreibt und markiert beobachtet, Abbruch nicht;
       `LogSanitizerTests` für `Summarize`. Integration: `ProtectedRoundTripTests` (mit dem Weg der App schützen,
       speichern, mit Passwort öffnen, ohne und mit falschem Passwort abgelehnt, Inhalt gleich; erneut geschützt speichern
       mit dem Öffnungspasswort), `BackgroundTaskLogTests` (echtes `TaskScheduler.UnobservedTaskException` nach
       Garbage Collection im Release-Log, ohne Verzeichnis; ein vergessener Task blockiert den Aufrufer nicht und steht
       im Log); ein langes Öffnungspasswort wird in der Sitzung nicht wiederverwendet. UI-Test „privacy“: die Debug-Hilfe
       in der echten App (beide Fehler im Log, Release-Form ohne Verzeichnis, Fenster offen).

135. **„Passwort anzeigen“ beim Schützen, Debug-Hilfe ohne Anhalten des Debuggers.** Beides fiel bei der manuellen
     Prüfung auf.
     - **Dialog „Mit Passwort schützen“:** Bisher blendete „Passwort anzeigen“ die Bestätigung aus (sichtbar getippt
       galt das Passwort als bestätigt). Beim Ausblenden blieb das Klartextfeld über dem maskierten Feld liegen: Was man
       dann eintippte, war lesbar und kam nicht im Passwort an, und die Bestätigung war geleert. Jetzt schaltet das
       Kästchen nur zwischen verdeckt und lesbar um: Beide Zeilen bleiben stehen, behalten ihre Eingabe, und die
       Bestätigung ist immer nötig. Tests: `NewPasswordDialogTests` (Integration), UI-Test „password“.
     - **Strg+Alt+Umschalt+F12** (Entscheidung 134) erzeugt die gescheiterten Tasks jetzt ohne `throw`
       (`Task.FromException` mit gesetztem Stacktrace). Eine in `Task.Run` geworfene Ausnahme hält den Debugger von
       Visual Studio an (Entscheidung 96); solange die App steht, kommt nichts ins Log.

136. **Diagnose: Abhängigkeiten und Integrationstests vor der Einführung von CI (Phase U1).** Anlass: Bisher gab es
     weder `.github/` noch automatische Prüfungen; Builds, Tests und Updates hingen an einem Rechner.
     - **Pakete** (keine zentrale Paketverwaltung, Versionen stehen in den `csproj`; Core und App haben keine direkten
       Pakete):

       | Paket | Version | benutzt von | Stand 2026-12-17 |
       |---|---|---|---|
       | PDFiumCore | 157.0.8100 | Pdfium direkt, App und IntegrationTests transitiv | neueste Version auf NuGet |
       | bblanchon.PDFium.Win32 / Linux / macOS | 157.0.8100 | transitiv über PDFiumCore (Linux/macOS nicht ausgeliefert, Entscheidung 106) | – |
       | Microsoft.NET.Test.Sdk | 18.12.0 | Tests, IntegrationTests | 18.13.0 verfügbar |
       | xunit | 2.9.3 | Tests, IntegrationTests | neueste 2.x, auf NuGet als „Legacy“ markiert (Nachfolger `xunit.v3`) |
       | xunit.runner.visualstudio | 4.0.1 | Tests, IntegrationTests | 4.0.2 verfügbar |

       `dotnet list package --vulnerable --include-transitive` meldet in keinem Projekt ein anfälliges Paket. Die beiden
       verfügbaren Test-Updates bleiben dem ersten Dependabot-PR überlassen.
     - **PDFium-Version:** PDFiumCore trägt Chromiums Hauptversion und den PDFium-Build (`157.0.8100` = PDFium
       157.0.8100.0, Zweig `chromium/8100`) und verlangt dieselbe Version der Pakete `bblanchon.PDFium.*`. Der dritte
       Teil ist also die Build-Nummer der Releases von bblanchon/pdfium-binaries (`chromium/<Build>`). Deren neuester
       Release ist `chromium/8206` (2026-12-09), die mitgelieferte Bibliothek also 106 Builds älter. PDFiumCore gibt es
       auf GitHub schon bis v161.0.8206.0, auf NuGet aber nur bis 157.0.8100: Ein Update kommt erst mit dem NuGet-Paket.
       Falle: Auf NuGet liegen noch alte, nicht mehr gelistete Versionen `4270.0.0` bis `4688.0.0` (Build vorn), die als
       Zahl größer, als PDFium aber Jahre älter sind (Folge für Dependabot: Entscheidung 139).
     - **NuGet-Audit:** NU1901 bis NU1904 waren über `WarningsNotAsErrors` in jeder Konfiguration nur Warnungen.
     - **SDK:** kein `global.json`; gebaut wird mit dem neuesten installierten SDK (hier und auf dem Runner-Image
       11.0.100, obwohl .NET 10 das Ziel ist).
     - **Integrationstests** (44 Klassen, 317 Testfälle im Release-Build) nach Voraussetzung:

       | Voraussetzung | Tests | bisher ohne die Voraussetzung |
       |---|---|---|
       | Drucker „Microsoft Print to PDF“ und Spooler | `PrintJobTests`: `Printed_pdf_through_the_spooler_…`, `Cancel_after_the_first_page_…`, `Four_pages_per_sheet_…`; in `TabTransferTests` je ein Abschnitt von `After_the_move_…` und `A_window_of_three_docked_…` | grün ohne Prüfung (`return`), Hinweis nur in der Testausgabe |
       | OCR-Sprache von Windows (für drei der Tests Deutsch, Entscheidung 141) | `WatermarkScanTests`: `Ocr_fills_…`, `Misreadings_…`, `Copied_paragraphs_…`, `Margin_labels_…`, `Body_lines_highlight_…` | grün ohne Prüfung, ohne Hinweis |
       | Fenster (interaktive Sitzung) | `LicenseFileTests` (`About_dialog_…`, `License_window_…` ×2), `VersionTests.About_dialog_…`, `NewPasswordDialogTests` (3), `LogPrivacyTests.Release_log_after_open_…`, `SidebarDropTests` (nur Debug) | Fehler |
       | erzeugte Beispiele in `samples/` | `SearchIndexRegressionTests.Hits_on_…` (4 von 7 Dateien), `FormDisplayTests.Sample_script_form_…`, `LinkProviderTests.The_sample_file_…`, `OutlineTests.The_sample_file_…` | grün ohne Prüfung |
       | Git und Arbeitskopie | `SampleFilesTests.No_pdf_under_samples_…`, `Generated_samples_are_ignored_…` (2) | grün ohne Prüfung |
       | Recht auf symbolische Links | `TempCleanupTests.Cleanup_skips_symbolic_links_…` | grün ohne Prüfung |
       | nur auf Anforderung (Umgebungsvariable) | `PdfiumThreadSafetyTests.Unsynchronized_…`, `EncryptionSampleTests.Files_decrypted_…` | grün ohne Prüfung |
       | nur Windows: PDFium, WIC, WPF ohne Fenster, Windows PowerShell, `mklink /J`, Icon-Schriften, Named Pipes | alle übrigen: `AnnotationTests`, `AssemblerTests`, `BackgroundTaskLogTests`, `ColumnTextTests`, `DesignTokenTests`, `DragExportTests`, `FormSaveTests`, `IconGlyphTests`, `ImageImportTests`, `ImageLimitTests`, `InstanceChannelTests`, `LinkSaveTests`, `MultiDocumentTests`, `PasswordLengthTests`, `PasswordOpenTests`, `PasswordProtectTests`, `PdfLimitTests`, `PdfiumFormCapabilityTests`, `PdfiumSourcesTests`, `PrintAssemblyTests`, `PrintPathTests`, `ProtectedRoundTripTests`, `ProtectedSaveTests`, `ProtectedTempTests`, `ReleaseBuildTests`, `RotationTests`, `SearchHitPdfTests`, `TextBoxSaveTests`, `WatermarkTextLayerTests` und die oben nicht genannten Tests der übrigen Klassen | – (laufen auf jedem Windows) |

       „Grün ohne Prüfung“ ist das eigentliche Problem: Der Lauf sagt „bestanden“, obwohl nichts geprüft wurde. Was davon
       auf dem Runner tatsächlich läuft, steht nach dem ersten CI-Lauf in Entscheidung 141.

137. **Sporadisch rote Tests unter Last (Phase U1).** Schon der unveränderte Stand von `main` war beim ersten vollständigen Lauf
     rot (danach sechsmal grün); auf einem Runner mit wenigen Kernen wäre das häufiger. Acht Ursachen, alle im
     Testcode, die App ist unverändert:
     - `LogCapture.Text` las das Log mit `File.ReadAllText`. Das verbietet anderen das Schreiben; schrieb
       Hintergrundarbeit nach dem `Flush` weiter, scheiterte das Öffnen („used by another process“, gesehen in
       `PasswordOpenTests`). Jetzt wird mit `FileShare.ReadWrite | FileShare.Delete` gelesen.
     - `TwoWriters…` in `LogFileTests`: Ein Schreiber wartet höchstens 2 s auf den Mutex und gibt sein Paket (256 Zeilen)
       dann absichtlich auf. Unter Last (Virenscanner, parallele Tests) hielt der andere ihn so lange. Die Tests, die jede
       Zeile zählen, warten jetzt bis zu 60 s.
     - `Flush(10 s)`/`Flush(20 s)` in `LogFileTests`: Der Schreib-Thread hat niedrige Priorität; unter Last reichte das
       nicht. Ebenfalls 60 s, ein bestandener Test wartet nie so lange.
     - `DocumentLayoutTests.Large_documents_are_built_and_queried_quickly` maß eine Sekunde Höchstzeit an einem einzigen
       Durchlauf. Die Grenze bleibt, es zählt der beste von bis zu fünf Durchläufen.
     - `TileSchedulerTests.Concurrency_limit_is_respected` gab die Arbeit frei, sobald drei Jobs als laufend zählten; der
       Thread-Pool hatte sie dann womöglich noch nicht gestartet. Jetzt wartet der Test, bis alle drei arbeiten, und am
       Ende auf den letzten Rückruf (er kommt nach „untätig“).
     - `AtomicFileWriterTests.Retries_while_…` gab die Datei über den Thread-Pool frei, bei vollem Pool erst nach dem
       letzten Versuch des Schreibers (rund 1,5 s). Jetzt übernimmt das ein eigener Thread.
     - `AtomicFileWriterTests.Concurrent_writers_…`: Verliert ein Schreiber gegen die anderen, meldet Windows statt einer Sperre
       selten „Zugriff verweigert“ (nachgestellt: 16 von 12.000 Schreibvorgängen, die Datei war nie beschädigt). Der Test
       ließ nur `IOException` gelten, jetzt auch `UnauthorizedAccessException`.
     - `ProtectedTempTests.Drag_exports_go_…` prüfte den Ordner, sobald die Datei weg war; gelöscht wird er einen Moment
       später. Jetzt wartet der Test, bis der Export ausgetragen ist.

     Geprüft mit Dauerläufen von `LogFileTests` in mehreren gleichzeitigen Prozessen: ohne die Änderungen 2 von 32 Läufen
     rot, nur mit dem längeren Mutex-Warten 4 von 40 (dann am `Flush`), mit allen Änderungen keiner von 40. Die ganze Core-Suite
     in sechs gleichzeitigen Prozessen: 60 Läufe grün.

138. **Tests ohne ihre Voraussetzung werden übersprungen, mit Grund (Phase U2).** Optionen und Kriterien (meldet
     „übersprungen“ statt „bestanden“, Grund lesbar in `dotnet test`, Test Explorer und trx, Aufwand, Lizenz, gleiches
     Verhalten auf dem eigenen Rechner):

     | Option | Bewertung |
     |---|---|
     | `return` wie bisher | zählt als bestanden, der Grund steht höchstens in der Testausgabe |
     | `Trait` und `dotnet test --filter` in CI | feste Liste statt Prüfung; was fehlt, taucht nirgends auf |
     | Paket `Xunit.SkippableFact` | Ms-PL, nicht auf der Liste erlaubter Lizenzen (MIT, BSD, Apache-2.0); eine Abhängigkeit für wenige Zeilen |
     | Umstieg auf `xunit.v3` (`Assert.Skip`) | Apache-2.0 und langfristig der Weg (xunit 2.x ist „Legacy“), aber ein eigener Umbau beider Testprojekte, nicht Teil dieser Phase |
     | **eigene Attribute über `FactAttribute.Skip`** | gewählt: Mittel von xUnit 2, kein Paket, der Grund steht überall |

     - **Attribute** (`RequirementAttributes.cs`): `[RequiresFact(TestRequirement.PdfPrinter, …)]` und
       `[RequiresTheory(…)]`, `[SampleFact("form.pdf")]`, `[SampleData("sample-500.pdf")]` (nur diese Zeile einer Theorie)
       und `[OnRequestFact("VARIABLE", "Zweck")]`. Ausgewertet wird beim Entdecken der Tests auf dem Rechner, auf dem sie
       laufen.
     - **Logik und Prüfung getrennt:** `TestRequirements` entscheidet nur (Voraussetzung, vorhanden ja/nein, GitHub-Runner
       ja/nein → Grund oder `null`) und hat Unit-Tests (`TestRequirementsTests`). `TestMachine` fragt den Rechner, jede
       Frage höchstens einmal und nur, wenn ein Test sie braucht: Druckerliste und Treiber, OCR-Engine der App,
       `Environment.UserInteractive` (sichtbare Window Station), `git rev-parse`, Probe-Link im Temp-Ordner. Eine
       gescheiterte Frage heißt „nicht vorhanden“. Beides liegt im Testprojekt, nicht im Core: Es ist kein Produktcode.
     - **`GITHUB_ACTIONS`** ergänzt den Grund um „(GitHub-Runner)“. Die Prüfung zur Laufzeit geht vor: Was der Runner kann,
       läuft dort auch (Ergebnis: Entscheidung 141).
     - **Umgestellt** sind alle Tests aus der Tabelle in Entscheidung 136. Ausnahme: In zwei Tests von `TabTransferTests`
       ist der Druck nur einer von vielen Schritten; dort entfällt ohne Drucker weiterhin nur dieser Abschnitt (Hinweis in
       der Ausgabe), denselben Weg melden die drei `PrintJobTests` als übersprungen.
     - **Auf dem Entwicklungsrechner** laufen alle Tests wie vorher. Übersprungen gemeldet werden jetzt die, die auch
       bisher nichts geprüft haben: die beiden „nur auf Anforderung“ und, ohne Entwicklermodus, der Test mit symbolischen
       Links.

139. **Dependabot, NuGet-Audit und PDFium-Prüfung (Phase U3).**
     - **Dependabot** (`.github/dependabot.yml`, montags, gemergt wird nie automatisch): Ein `nuget`-Eintrag im
       Wurzelverzeichnis findet über `PdfViewer.sln` alle Projekte, auch künftige. Die Gruppe „xunit-testing“ (`xunit*`,
       `Microsoft.NET.Test.Sdk`, `coverlet*`) fasst die Testpakete in einem PR zusammen. PDFiumCore ist dort ausgenommen und
       hat einen eigenen Eintrag für `src/PdfViewer.Pdfium` mit Label „pdfium“: immer ein eigener PR, weil nur er die
       manuelle Prüfung braucht. Dritter Eintrag: `github-actions`. Höchstens 5, 2 und 3 offene PRs.
     - **Falle bei PDFiumCore:** Die alten NuGet-Versionen `4270.0.0` bis `4688.0.0` (Entscheidung 136) sind als Zahl
       größer als `157.0.8100`. Sie sind nicht gelistet, ein Update darauf wäre aber ein Rückschritt um Jahre; der
       Eintrag ignoriert deshalb Versionen ab 4000.
     - **Keine zentrale Paketverwaltung** (`Directory.Packages.props`): Es gibt vier direkte Pakete, drei davon stehen
       gleich in zwei Testprojekten, und Dependabot ändert beide im selben PR. Der Umbau brächte hier nichts.
     - **NuGet-Audit:** In Release sind NU1901 bis NU1904 ausdrücklich Fehler (`WarningsAsErrors`), für direkte und
       transitive Pakete (`NuGetAuditMode=all`) und ab der niedrigsten Stufe. In Debug bleiben sie Warnungen, damit ein
       neuer Hinweis niemanden mitten in der Arbeit aufhält. NU1900 (Datenbank nicht erreichbar, z. B. offline) ist
       überall nur eine Warnung. Geprüft in einem Wegwerf-Klon mit Newtonsoft.Json 12.0.1 (bekannte Lücke): Release
       bricht beim Wiederherstellen und auch bei `--no-restore` ab, direkt wie transitiv; Debug warnt und baut.
     - **`samples/Check-PdfiumVersion.ps1`** liest den Build aus der PDFiumCore-Referenz und vergleicht ihn mit den Releases
       von bblanchon/pdfium-binaries (öffentliche GitHub-API): „aktuell“, „veraltet um n Builds“ oder „nicht ermittelbar“
       mit Grund, Exit-Code immer 0. Bei „veraltet“ nennt es die neueste PDFiumCore-Version auf NuGet. Heute: veraltet um
       106 Builds (8 Veröffentlichungen), auf NuGet aber nichts Neueres. Tests ohne Netz: `PdfiumVersionScriptTests`.
     - **Eigener wöchentlicher Workflow** (`pdfium-check.yml`): ja. Dependabot sieht nur NuGet und meldet gar nichts, solange
       PDFiumCore hinterherhängt, also genau im heutigen Fall. Der Workflow macht die Lücke sichtbar
       (Job-Zusammenfassung und Hinweis am Lauf), wird nie rot und kostet auf Linux rund eine Minute pro Woche.

140. **CI-Workflow (Phase U4).** `.github/workflows/ci.yml` baut und testet jeden Pull Request und jeden Push auf `main` auf
     `windows-latest` in Release.
     - **SDK festgelegt** (`global.json`: ab 10.0.100, `rollForward: latestFeature`, also immer das neueste installierte
       SDK 10.0.x). Auf dem Runner-Image liegt auch SDK 11, und ohne `global.json` gewinnt das neueste, egal was
       `setup-dotnet` installiert. Ein neues Image brächte dann neue Analyzer-Regeln (`latest-recommended`), und CI
       würde ohne Änderung am Code rot. Folge: Auch lokal und in Visual Studio baut jetzt das SDK 10.0.x statt 11; es
       muss installiert sein. Geprüft mit 10.0.404: 0 Warnungen, alle Tests grün.
     - **Ablauf:** Wiederherstellen mit `-p:Configuration=Release` (damit das Audit dort schon Fehler meldet,
       Entscheidung 139), bauen, Beispiel-PDFs erzeugen, beide Testprojekte nacheinander (gleichzeitig stören sie sich
       auf wenigen Kernen, Entscheidung 137), trx als Artefakt (14 Tage). Die Job-Zusammenfassung nennt die Zahlen je
       Projekt, gescheiterte Tests und jeden übersprungenen mit Grund. Das zweite Testprojekt läuft auch, wenn das erste
       rot ist.
     - **Beispiel-PDFs:** Sieben Testfälle brauchen sie. Das Skript läuft über anderthalb Minuten, deshalb liegen die
       Dateien in einem Cache, dessen Schlüssel der Hash des Skripts ist.
     - **Rechte und Sicherheit:** `permissions: contents: read`, kein Secret, `persist-credentials: false`, nur Actions von
       GitHub (`actions/…`) mit gepinnter Hauptversion, Aktualisierung über Dependabot.
     - **Abbruch:** Ein neuer Push auf einen PR beendet dessen älteren Lauf, Läufe auf `main` laufen zu Ende. Zeitlimit
       30 Minuten, ein hängender Integrationstest wird nach 10 Minuten abgebrochen und benannt.
     - **Kein Pfadfilter** (z. B. „nur Doku geändert“): Ein Pflicht-Check, der nicht läuft, bleibt in GitHub ewig offen.
     - **Nicht in CI:** `Run-UiTest.ps1` (Fenster, Eingaben, Minuten an Laufzeit) und der Debug-Build; beides bleibt vor
       dem Commit lokal zu prüfen.

141. **CI-Läufe auf dem Pull Request: was auf dem Runner läuft (Phase U5).** `windows-latest` (Windows Server 2025).
     - **Läuft dort:** alle Core-Tests; PDFium, WIC, WPF, auch die Tests mit Fenster (`Environment.UserInteractive` ist
       wahr) und der Druck über den Spooler: „Microsoft Print to PDF“ ist eingerichtet. Git, symbolische Links (der
       Runner arbeitet mit erhöhten Rechten) und die erzeugten Beispiele sind da. Eine pauschale Ausnahme für
       `GITHUB_ACTIONS` ist deshalb nicht nötig und hätte Tests abgeschaltet, die dort gehen.
     - **Übersprungen** werden fünf Tests: die zwei „nur auf Anforderung“ und drei OCR-Tests, die Deutsch brauchen.

       | Lauf | Ergebnis | Integrationstests (bestanden / übersprungen / rot) | Dauer |
       |---|---|---|---|
       | 1 | rot | 334 / 2 / 4 | 5 min |
       | 2 | rot | 335 / 6 / 1 | 8 min |
       | 3 | grün | 336 / 6 / 0 | 6 min |

       Core in jedem Lauf 2280 bestanden. Rund zwei bis dreieinhalb Minuten davon kostet das Erzeugen der Beispiele; nach
       einem grünen Lauf kommen sie aus dem Cache.
     - **Ursache 1, OCR-Sprache:** Auf dem Runner gibt es eine OCR-Engine, aber nur für Englisch (`en-US`). Drei Tests in
       `WatermarkScanTests` vergleichen erkannten deutschen Text Wort für Wort. Belegt in einem Wegwerf-Lauf: Mit
       nachinstalliertem deutschem OCR-Paket bestehen dort alle Tests der Klasse. Umgekehrt liest die deutsche OCR den auf
       dem Runner erzeugten Scan fehlerfrei, an Schriften oder Skript liegt es also nicht. Behoben mit der genaueren
       Voraussetzung `TestRequirement.GermanOcr`; `Ocr_fills_…` und `Body_lines_…` bestehen auch auf Englisch und brauchen
       nur `OcrLanguage`. Dafür nennt `WindowsOcr.LanguageTag` die Sprache der Engine, am Verhalten der App ändert das
       nichts. Das Sprachpaket in CI zu installieren, ist verworfen: Es dauerte über eine Viertelstunde.
     - **Ursache 2, offen:** In den Läufen 1 und 2 lieferte die jeweils erste OCR gar nichts, die App fiel wie vorgesehen auf
       die Textebene der Datei zurück, und ein Test wurde rot. In 16 Wiederholungen auf demselben Runner-Image mit
       Diagnoseausgabe trat das nicht auf, **der Grund ist nicht gefunden**. Die App fängt jeden OCR-Fehler ab und schreibt
       ihn nur ins Log; der Test hat dieses Log bisher verworfen. Jetzt laufen die OCR-Tests ohne parallele Tests, und
       bei null erkannten Wörtern steht das Log der App in der Fehlermeldung. Kommt der Fehler wieder, dort nachsehen,
       nicht überspringen.
     - **Ursache 3, zwei seltene Wettläufe im Testcode** (gefunden bei diesen Wiederholungen): siehe Entscheidung 137.

142. **Release von Hand über GitHub Actions.** Vorgaben des Nutzers: Ein Release hat immer einen Tag `vX.Y.Z` und eine
     Beschreibung; Version und Text kommen aus `CHANGELOG.md`; `Directory.Build.props` nennt die zuletzt veröffentlichte
     Version und wird nur noch von der CI geändert. Ersetzt die Anleitung „Zahl von Hand ändern“ aus Entscheidung 105.
     **Geändert durch Entscheidung 155:** Die Versionsüberschrift legt jetzt der Workflow an, die Stufe wird beim Start gewählt.
     - **Was veröffentlicht wird**, bestimmt `.github/scripts/Prepare-Release.ps1`: neue Version = oberste
       Versionsüberschrift im Changelog, Text = alles zwischen ihr und der Überschrift der Version aus
       `Directory.Build.props`, auch über mehrere Versionen. Abbruch mit Meldung und ohne Änderung bei: keine neuere
       Version, falsch geformte Überschrift oder fehlendes Datum, leerer Abschnitt, fehlender Link am Dateiende, noch
       Einträge unter „Unreleased“ (sie wären im Programm, aber nicht im Text). Tests: `ReleaseScriptTests`.
     - **Die Versionsnummer legt ein Mensch fest** (Überschrift im Changelog), nicht das Datum oder die Art der Commits:
       Ob etwas ein Patch oder ein Minor ist, entscheidet der Inhalt.
     - **Ablauf** (`release.yml`, nur `workflow_dispatch`, nur von `main`): Version eintragen, bauen, beide Testprojekte,
       `win-x64` veröffentlichen und packen, Entwurf des Release mit der Datei anlegen, Commit „Release vX.Y.Z“ und Tag mit
       `git push --atomic`, Entwurf veröffentlichen. Getestet wird der Stand mit der neuen Nummer. Ein Entwurf ist nicht
       öffentlich und legt keinen Tag an; scheitert etwas bis zum Push, bleiben `main` und Tags unverändert, und der
       Entwurf wird gelöscht. „Probelauf“ macht alles bis zum Packen und legt die Datei als Artefakt ab.
     - **ZIP am Release:** Ein Release ohne Programm nützt niemandem; gepackt wird die Ausgabe des schon dokumentierten
       `dotnet publish` (x64, braucht die .NET 10 Desktop Runtime). Nicht signiert, kein Installer.
     - **Rechte:** `contents: write` nur in diesem Job. Verbietet der Branch-Schutz direkte Pushes auf `main`, darf auch das
       Token des Laufs nicht pushen; dann benutzt der Workflow einen Deploy-Schlüssel aus dem Secret `RELEASE_DEPLOY_KEY`,
       der im Ruleset als Ausnahme steht. Verworfen: ein PR für die Versionsnummer (zweiter Handgriff je Release, der Tag
       zeigte auf einen Stand vor dem Merge) und ein persönliches Token (gilt für mehr als dieses Repository und läuft ab).
     - Commits tragen die Identität aus Entscheidung 127.

143. **Installer und Updates mit Velopack: Plan für das Gesamtvorhaben (Phase V).** Ziel: PDF-Viewer lässt sich ohne
     Admin-Rechte installieren und hält sich selbst aktuell. Werkzeug: Velopack (MIT, https://github.com/velopack/velopack),
     Bibliothek `Velopack` 1.2.161 nur im App-Projekt, Paketierer `vpk` 1.2.161 als lokales dotnet-Tool; Update-Quelle sind
     die GitHub Releases dieses Repositorys. Geprüft am Paket und am Quelltext zum Commit `92d6a1c91716` der Version.
     - **Teil 1 (diese Phase, V1–V4): Einbindung und Paketierung.**
       - Eigene `Program.Main` statt des von WPF erzeugten Einstiegspunkts. Ihre erste Anweisung ist der Velopack-Start
         (`VelopackApp.Build()…Run()`), vor Log, Einzelinstanz-Pipe, Einstellungen, Theme und Fenstern. Die Hooks
         (nach Installation, nach Update, vor Deinstallation) sind registriert, aber leer.
       - Velopack-Zugriffe nur hinter einer kleinen Schnittstelle im App-Projekt („installiert?“, „welche Version?“).
         Ohne Installation (Debug, ZIP, Tests) gilt „nicht installiert“, ohne Fehler und ohne Nebenwirkung.
       - Installation mit `…-win-Setup.exe` pro Benutzer nach `%LOCALAPPDATA%\<Paket-ID>` (Programm in `current\`,
         daneben `Update.exe`), ohne Admin-Abfrage, mit Eintrag im Startmenü, deinstallierbar unter Windows-Einstellungen →
         Apps. Kein Desktop-Symbol, kein MSI, kein Store.
       - Der Workflow „Release“ (Entscheidung 142) ruft nach `dotnet publish` zusätzlich `vpk pack` auf und hängt Setup,
         Pakete und Release-Index an dasselbe GitHub Release. Das ZIP bleibt.
     - **Teil 2: Dateizuordnung.** In den Install-Hooks (nach Installation und nach jedem Update neu, vor Deinstallation
       entfernt) unter `HKCU\Software\Classes`: eigene ProgID für `.pdf`, Eintrag in „Öffnen mit“ und unter
       „Standard-Apps“ (`RegisteredApplications`, Capabilities), Befehl auf `current\PdfViewer.exe` (der Pfad bleibt über
       Updates gleich), danach `SHChangeNotify`. Die Standard-App für PDF wählt unter Windows 10/11 nur der Benutzer selbst;
       die App setzt sie nicht still. Welche Schlüssel und Werte geschrieben werden, entscheidet Core-Logik (testbar), die
       App schreibt nur.
     - **Teil 3: Update-Prüfung.** Neue Einstellung (Schlüssel mit Standardwert, `Normalize`, `SettingsTests`), Prüfung mit
       `UpdateManager` und `GithubSource` nur bei installierter App, im Hintergrund nach dem Start (`BackgroundTasks`),
       Herunterladen im Hintergrund, Hinweis in der Statusleiste. Angewendet wird nur auf Wunsch und nur, wenn in keinem
       Fenster ein Dokument ungespeichert ist oder arbeitet (Dirty-Flag der Sitzungen über alle `TabManager`,
       `session.Tasks`, `IsSaving`), sonst beim Beenden. Nach dem Neustart öffnet die vorhandene Einstellung „zuletzt
       geöffnete Dateien wieder öffnen“ die Dateien, keine eigene Logik. An GitHub geht nur die Abfrage der Releases.
     - **Risiken und Optionen** (Wahl mit Kriterium):
       - *Einstiegspunkt:* (a) `App.xaml` als `Page`, eigene `Program.Main` (gewählt: ein einziges `Main`, so von
         Velopack für WPF beschrieben, die Reihenfolge steht sichtbar in einer Methode); (b) `StartupObject` neben dem
         erzeugten `Main` (zwei Einstiegspunkte, leicht zu verwechseln); (c) Aufruf in `App.OnStartup` (zu spät: die
         WPF-Anwendung und ihr Dispatcher existieren schon, ein Hook-Prozess erzeugte unnötig WPF-Zustand).
       - *Einzelinstanz und mehrere Fenster:* Velopack startet die App für jeden Hook als eigenen Kurzprozess
         (`--veloapp-install <Version>` usw., höchstens 30 s, danach `Environment.Exit`). Weil der Velopack-Start vor
         der Pipe liegt, schickt ein Hook-Prozess nie Dateien an eine laufende Instanz und öffnet kein Fenster. Hooks
         dürfen deshalb weder Fenster, Pipe, Einstellungen noch den Log-Thread brauchen (Teil 2). Größte Gefahr:
         Velopack würde ein heruntergeladenes Update **beim Start** sofort anwenden; beim Anwenden (und beim
         Deinstallieren) beendet `Update.exe` laufende Prozesse aus dem Installationsordner. Ein Doppelklick auf eine
         PDF (zweiter Start, der nur an die Pipe übergeben sollte) könnte so die erste Instanz mit ungespeicherten Tabs
         beenden. Deshalb `SetAutoApplyOnStartup(false)`: Updates wendet nur Teil 3 bewusst an (Entscheidung 151).
       - *Nebenwirkungen ohne Installation:* Velopacks `Run()` legt bei **jedem** Aufruf ein Log unter
         `%LOCALAPPDATA%\velopack` an, auch wenn die App gar nicht installiert ist, mit vollständigen Pfaden. Deshalb ruft
         die App Velopack nur auf, wenn sie im Velopack-Layout liegt (`..\Update.exe` neben dem Programmordner) oder die
         Kommandozeile ein Velopack-Hook ist; sonst bleibt alles wie bisher. Die Entscheidung trifft Core
         (`InstallLayout`, getestet). Installiert schreibt Velopack sein Log weiter, nur über Installation und Updates,
         ohne Dokumentdaten.
       - *Runner und Plattform:* `windows-latest` wie der bestehende Workflow; das Paket wird dort gebaut, gepackt und
         veröffentlicht, wo auch getestet wird. Linux kann Windows-Pakete nur eingeschränkt packen (Icon, Setup-Stub),
         ohne Vorteil.
       - *Versionsquelle:* unverändert das Changelog (Entscheidung 142): `Prepare-Release.ps1` liefert die Version,
         `vpk pack --packVersion` bekommt dieselbe Ausgabe, und der Workflow prüft wie bisher, dass `PdfViewer.exe`
         diese Produktversion trägt. `<Version>` ändert weiter nur der Workflow.
       - *Delta-Pakete:* Vor dem Packen lädt `vpk download github` das letzte veröffentlichte Velopack-Release in den
         Ausgabeordner; `vpk pack` erzeugt dann neben dem Vollpaket ein Delta. Hat das letzte Release noch keine
         Velopack-Dateien (1.1.0 hat nur das ZIP), entsteht nur das Vollpaket, ohne Fehler.
       - *Signierung:* Ein Code-Signing-Zertifikat gibt es nicht kostenlos (Kauf oder Abo; kostenlose Programme für Open
         Source nur auf Antrag mit Bedingungen). Ohne Signatur zeigt Windows SmartScreen beim ersten Setup „Der Computer
         wurde durch Windows geschützt“ („Weitere Informationen“ → „Trotzdem ausführen“). Das wird dokumentiert, nicht
         umgangen. Updates prüft Velopack über die SHA-Prüfsummen im Release-Index: Schutz vor Übertragungsfehlern, nicht
         vor einem kompromittierten Repository.
       - *Kanal und Dateinamen:* Standardkanal `win` (`releases.win.json`), Dateien `<Paket-ID>-win-Setup.exe`,
         `<Paket-ID>-X.Y.Z-full.nupkg`, `<Paket-ID>-X.Y.Z-delta.nupkg`, `releases.win.json`, `assets.win.json` und wie
         bisher `PdfViewer-X.Y.Z-win-x64.zip`. Kein zweiter portabler Weg von Velopack (`--noPortable`): Das ZIP bleibt die
         Ausgabe ohne Installation und ohne Updates. Ein Vorabkanal (`--channel`) ist später möglich.
       - *Paket-ID:* Sie ist der Installationsordner und darf sich nie mehr ändern (sonst kein Update). „PdfViewer“ wäre
         `%LOCALAPPDATA%\PdfViewer`, wo schon der Suchindex liegt (Entscheidung 72); Setup und Deinstallation dürften
         diesen Ordner nicht anfassen. Deshalb eine eigene ID (Entscheidung im Schritt V2).
       - *.NET-Laufzeit:* framework-abhängig wie das ZIP, Setup mit `--framework net10.0-x64-desktop`: Fehlt die .NET 10
         Desktop Runtime, installiert Setup sie (Installer von Microsoft, dann einmal mit Admin-Abfrage), die App selbst
         nie. Verworfen: selbst-enthaltend (keine Abfrage, aber etwa dreimal so groß, Sicherheitsupdates der Laufzeit nur
         über eigene Releases).
       - *Paketinhalt:* gepackt wird der Ordner aus `dotnet publish -r win-x64`: `pdfium.dll`, `licenses\`,
         `LICENSE`, `THIRD-PARTY-LICENSES.md`; Linux- und macOS-PDFium entfernt `Directory.Build.targets`, `samples\` ist
         nicht Teil des Projekts. Geprüft mit einem Skript, das lokal packt und den Inhalt des Pakets vergleicht.
       - *Benutzerdaten:* Einstellungen (`%APPDATA%\PdfViewer`), Suchindex (`%LOCALAPPDATA%\PdfViewer\SearchIndex`), Log
         und Temp-Ordner (`%TEMP%`) liegen außerhalb des Installationsordners und bleiben bei Update und Deinstallation
         erhalten.
     - **Nicht im Umfang:** Code-Signierung, MSI, Microsoft Store, Desktop-Verknüpfung, Updates ohne Installation.

144. **Einstiegspunkt und Velopack-Start (Phase V2).**
     - **`Program.Main`** (`src/PdfViewer.App/Program.cs`) ist der einzige Einstiegspunkt: `App.xaml` wird als Page
       übersetzt (`EnableDefaultApplicationDefinition=false`, `StartupObject`), WPF erzeugt kein eigenes `Main` mehr.
       Reihenfolge: Velopack-Start (siehe unten), dann `new App()`, `InitializeComponent()`, `Run()`. Alles Übrige
       (Log, Theme, Temp-Aufräumen, PDFium vorladen, Diagnose-Schalter, Einzelinstanz-Pipe, Fenster) bleibt unverändert
       in `App.OnStartup`; `StartupEventArgs.Args` liest WPF wie bisher aus der Kommandozeile.
     - **Wann Velopack gerufen wird**, entscheidet `InstallLayout` (Core): wenn `Update.exe` im Ordner über dem Programm
       liegt (dieselbe erste Prüfung wie Velopacks `WindowsVelopackLocator`) oder die Kommandozeile ein Hook ist (Schalter
       wie `--veloapp-install` mit Version). Sonst wird keine Velopack-Methode aufgerufen. Gemessen mit 1.2.161: `Run()`
       ohne Installation legt `%LOCALAPPDATA%\velopack\velopack.log` an und schreibt Pfade hinein; ein normaler Start des
       Debug-Builds legt jetzt nichts an. Installiert schreibt Velopack nach `velopack_PDF-Viewer.log` im selben Ordner
       (nur Installation und Updates).
     - **Aufruf direkt in `Main`:** `if (AppInstallation.ShouldStartVelopack(args))` umschließt
       `VelopackApp.Build().SetArgs(args).SetAutoApplyOnStartup(false)` mit den drei Hooks und `.Run()`, danach liest
       `AppInstallation.ReadFromVelopack()` Version und Kanal aus Velopacks Locator. Zuerst steckte der Aufruf in einer
       Hilfsklasse; `vpk pack` prüft aber im IL, ob `VelopackApp.Run()` in der Einstiegsmethode selbst steht, und warnt
       sonst bei jedem Release. Jetzt meldet es „Verified VelopackApp.Run() in Program::Main“.
     - **Kapselung:** Velopack kennen nur `Program.Main` und `src/PdfViewer.App/Setup`. Der Rest der App fragt
       `AppInstallation.Current` (`IAppInstallation`: `IsInstalled`, `InstalledVersion`, `Channel`); ohne Installation ist
       das `InstallationState.NotInstalled`. Die Hooks (`InstallHooks.AfterInstall`, `AfterUpdate`, `BeforeUninstall`)
       sind hier noch leer, Teil 2 füllt sie (Entscheidung 149).
     - **Fehler:** Eine Ausnahme aus Velopack hält den Start nie auf: Die App läuft als „nicht installiert“ und schreibt
       den Fehler nach dem Start des Logs (`AppInstallation.LogState`, im Release Typ und Meldung ohne Verzeichnisse).
       Fehler in einem Hook behandelt Velopack selbst (Exit-Code −1). Das Log nennt beim Start „installed version …,
       channel …“ bzw. „not installed“ (nur Debug, Stufe Info).
     - **Kein Auto-Apply beim Start** (Entscheidung 143). Installiert setzt Velopack beim Start die AppUserModelID des
       Prozesses auf die der Startmenü-Verknüpfung (Taskleiste gruppiert Verknüpfung und Fenster).
     - **Tests:** `InstallLayoutTests` (Core: Hook-Schalter, Layout, Paket-ID gegen Datenordner); `VelopackStartTests`
       (Integration): `Program.Main` ist der Einstiegspunkt, `App` hat kein `Main`; im IL von `Main` kommt zuerst
       `ShouldStartVelopack`, dann `VelopackApp.Run`, erst danach `new App()`, und weder Pipe noch Log; ohne Installation
       kein Velopack-Aufruf und kein Velopack-Ordner; ein echter Prozess mit `--veloapp-install 1.0.0` endet mit 0 durch
       Velopack (laut dessen Log), statt ein Fenster zu öffnen; Core und Pdfium ohne Velopack, in der App nur `Main` und
       `Setup` mit Velopack-Aufrufen.

145. **Paket-ID und Installation (Phase V2/V3).**
     - **Paket-ID `PDF-Viewer`** (`InstallLayout.PackageId`), gleich dem Produktnamen. Sie ist der Name des
       Installationsordners, steht in jedem Paketnamen und in der AppUserModelID (`velopack.PDF-Viewer`) und darf sich nie
       mehr ändern: Eine Installation nimmt nur Pakete mit ihrer eigenen ID an. Verworfen: `PdfViewer` (Ordner des
       Suchindex, siehe unten) und IDs mit Kontonamen.
     - **Ordner:** `%LOCALAPPDATA%\PDF-Viewer\Update.exe`, Programm in `%LOCALAPPDATA%\PDF-Viewer\current\`, heruntergeladene
       Pakete in `packages\`. Pro Benutzer, ohne Admin-Rechte, ohne Dienst. Setup legt eine Verknüpfung „PDF-Viewer“ im
       Startmenü an (nur dort, `--shortcuts StartMenuRoot`) und trägt die App unter Windows-Einstellungen → Apps ein; dort
       deinstalliert `Update.exe` Programm, Verknüpfung und Eintrag.
     - **Benutzerdaten bleiben:** Einstellungen `%APPDATA%\PdfViewer\settings.json`, Suchindex
       `%LOCALAPPDATA%\PdfViewer\SearchIndex`, Log und Arbeitsordner unter `%TEMP%` liegen außerhalb von
       `%LOCALAPPDATA%\PDF-Viewer` und überstehen Updates und Deinstallation. Hieße die ID `PdfViewer`, wäre der
       Suchindex-Ordner zugleich der Installationsordner (Windows unterscheidet keine Groß-/Kleinschreibung) und ginge bei
       der Deinstallation mit verloren; `InstallLayoutTests` prüft den Unterschied. Daten des Programms selbst gibt es im
       Installationsordner nicht.
     - **.NET-Laufzeit:** framework-abhängig (`win-x64`), Setup mit `--framework net10.0-x64-desktop` (Entscheidung 143).

146. **Paketierung im Workflow „Release“ (Phase V3).**
     - **vpk** ist ein lokales dotnet-Tool (`.config/dotnet-tools.json`, Version 1.2.161 fest, `rollForward: false`), geholt
       mit `dotnet tool restore`; das Paket enthält einen Build für .NET 10 und braucht kein weiteres SDK. Aufrufe immer
       mit `--skip-updates` (keine Abfrage nach neueren vpk-Versionen, gleiches Ergebnis offline). Bibliothek und Werkzeug
       haben dieselbe Version; Dependabot fasst beide in der Gruppe „velopack“ zu einem PR zusammen (`VelopackVersionTests`
       prüft die Gleichheit). Das NuGet-Audit (Entscheidung 139) prüft `Velopack` wie jedes Paket; für `net10.0` bringt es
       keine weiteren Pakete mit. Dotnet-Tools prüft das Audit nicht, sie werden aber nicht ausgeliefert.
     - **Ein Ort für die Argumente:** `.github/scripts/Pack-Release.ps1` (Workflow und lokale Prüfung): `--packId PDF-Viewer
       --packVersion X.Y.Z --packDir <publish> --mainExe PdfViewer.exe --packTitle PDF-Viewer --packAuthors mori9ge --icon
       src/PdfViewer.App/Assets/AppIcon.ico --runtime win-x64 --channel win --framework net10.0-x64-desktop --shortcuts
       StartMenuRoot --noPortable --releaseNotes <Text aus dem Changelog>`. Das Skript bricht ab, wenn `PdfViewer.exe` eine
       andere Produktversion trägt. Die Release-Notizen landen im Paket (Teil 3 kann sie beim Update zeigen).
     - **Ablauf im Workflow** (nach Bauen und beiden Testprojekten, wie bisher): `dotnet publish` und ZIP unverändert, das
       ZIP liegt jetzt in `$RUNNER_TEMP/upload`. Dann „Letztes Velopack-Release holen“: das neueste veröffentlichte Release
       (ohne Entwürfe und Vorabversionen) über `gh release list`; nur wenn es `releases.win.json` trägt, lädt
       `vpk download github` sein Vollpaket und den Index in den Ausgabeordner, sonst ein Hinweis am Lauf und nur ein
       Vollpaket. Die Vorprüfung ist nötig: Ohne passendes Release bricht `vpk download github` mit einer Ausnahme ab
       (geprüft gegen dieses Repository, das noch kein Release hat). Danach `Pack-Release.ps1`, `Test-ReleasePackage.ps1`
       (mit Delta-Pflicht, wenn ein Vorgänger geladen wurde) und das Kopieren der Dateien dieses Release nach `upload`:
       was `assets.win.json` nennt (Setup, Vollpaket, Delta) sowie `releases.win.json` und `RELEASES`. Das geladene
       Vollpaket des Vorgängers bleibt draußen. Der Entwurf des Release bekommt alle Dateien aus `upload`, der Probelauf
       legt denselben Ordner als Artefakt `probelauf` ab, die Zusammenfassung listet die Dateien mit Größe. Commit, Tag,
       Veröffentlichen und das Löschen des Entwurfs bei einem gescheiterten Push bleiben wie in Entscheidung 142.
     - **Dateien am Release:** `PDF-Viewer-win-Setup.exe` (bei jedem Release gleich benannt, also dauerhaft unter
       `releases/latest/download/PDF-Viewer-win-Setup.exe`), `PDF-Viewer-X.Y.Z-full.nupkg`, ab dem zweiten
       Velopack-Release `PDF-Viewer-X.Y.Z-delta.nupkg`, `releases.win.json` (Index mit SHA-1/SHA-256 und Größe, enthält
       auch den Vorgänger), `RELEASES` (Index im alten Squirrel-Format) und wie bisher `PdfViewer-X.Y.Z-win-x64.zip`.
       `assets.win.json` ist nur die Liste des Laufs und wird nicht hochgeladen.
     - **Paketprüfung** (`Test-ReleasePackage.ps1`): Dateinamen, kein Velopack-Portable, Index nennt Voll- und ggf.
       Delta-Paket mit Paket-ID und Version, das Vollpaket enthält genau die Dateien aus `dotnet publish` ohne `.pdb`
       (die lässt vpk standardmäßig weg, das ZIP behält sie) plus `sq.version`, `Squirrel.exe` und
       `PDF-Viewer_ExecutionStub.exe` von vpk; Pflichtdateien `PdfViewer.exe`, `pdfium.dll`, `Velopack.dll`, `LICENSE`,
       `THIRD-PARTY-LICENSES.md`, `licenses/` genau wie im Repository; keine PDFs, kein `samples/`, keine PDFium-Dateien
       für Linux oder macOS.
     - **Lokal geprüft** mit `samples/Test-Package.ps1` (Windows 11, vpk 1.2.161, ohne Netz außer dem ersten
       `dotnet tool restore`): 1.0.0 gepackt (Vollpaket 13,9 MB, Setup 21,4 MB, 40 Dateien samt `licenses/velopack`, vpk meldet „Verified
       VelopackApp.Run() in Program::Main“, „Runtime Dependency: net10-x64-desktop“, „Shortcuts: StartMenuRoot“), danach
       1.0.1 in einen Ordner mit dem Vollpaket von 1.0.0: Delta 94 KB, Index mit beiden Versionen. Der Prüf- und
       Kopierschritt des Workflows lief lokal mit und ohne Vorgänger durch. Dabei gefunden: Ein Skript, das ohne `exit`
       endet, setzt `$LASTEXITCODE` nicht; beide Skripte enden deshalb mit `exit 0`.
     - **Workflow-Struktur:** `actionlint` 1.7.12 (offizielles Release, Prüfsumme verglichen, nicht im Repository) findet in
       allen drei Workflows nichts; die 16 `run`-Blöcke von `release.yml` und alle Skripte parst der PowerShell-Parser
       fehlerfrei. **Nur auf GitHub prüfbar:** `gh release` und `vpk download github` mit dem Token des Laufs, das
       Hochladen an den Entwurf und das erste echte Delta (README, Manuelle Prüfung „Installer und Updates“).
     - `<Version>` ändert weiterhin nur der Workflow über `Prepare-Release.ps1`; `vpk pack` bekommt dieselbe Version.

147. **Keine Code-Signierung, SmartScreen-Hinweis (Phase V4).** Weder `PdfViewer.exe` noch Setup, `Update.exe` oder Stub
     sind signiert; vpk meldet beim Packen „No signing parameters provided“.
     - **Warum:** Ein Zertifikat, dem Windows vertraut, gibt es nicht kostenlos. OV/EV-Zertifikate kosten jährlich und
       brauchen heute ein Hardware-Token oder einen Cloud-Schlüsselspeicher; Microsofts Signierdienst (Trusted/Artifact
       Signing) ist ein Abo; kostenlose Angebote für Open Source (z. B. SignPath Foundation) gibt es nur auf Antrag mit
       Bedingungen an Projekt und Build. Ein selbst ausgestelltes Zertifikat hilft nicht (SmartScreen kennt es nicht).
       Nichts davon ist Teil dieser Phase.
     - **Folge für Benutzer:** Beim ersten Ausführen des heruntergeladenen Setups zeigt Windows SmartScreen „Der Computer
       wurde durch Windows geschützt“ mit „Unbekannter Herausgeber“. Weiter über „Weitere Informationen“ → „Trotzdem
       ausführen“. Browser können den Download zusätzlich als „selten heruntergeladen“ markieren. Die Warnung wird nicht
       umgangen (kein Entfernen des Mark-of-the-Web, kein Umweg über Skripte) und steht in Changelog und README.
       Updates lädt `Update.exe` selbst, nicht der Browser; ob dabei eine Warnung erscheint, zeigt erst ein echtes
       Update (README, Manuelle Prüfung „Installer und Updates“).
     - **Was trotzdem schützt:** HTTPS von GitHub, die SHA-1/SHA-256-Prüfsummen im Release-Index (Velopack prüft jedes
       Paket vor dem Anwenden), Releases nur über den Workflow von `main` (Entscheidung 142). Nicht abgedeckt: ein
       kompromittiertes GitHub-Konto oder Repository, denn Index und Pakete kämen dann aus derselben Quelle.
     - **Später:** `Pack-Release.ps1` nimmt `--signParams` oder `--azureTrustedSignFile` an einer Stelle auf; das Secret
       käme nur in den Job „Release“ (CI bleibt ohne Secrets, Entscheidung 140).

148. **Dateizuordnung für .pdf: der Plan (Phase V5).** Was bei Windows eingetragen und wieder entfernt wird, entscheidet
     `FileAssociationPlan` (Core, nach dem Muster von `LinkPolicy` und `ProtectionPolicy`: Eingabe, Urteil, reine Daten).
     Core liest und schreibt keine Registry; die Schritte (`RegistryOperation`: Wert setzen, Wert löschen, eigenen
     Schlüssel mit Inhalt löschen, leeren Schlüssel löschen) führt erst das App-Projekt aus (Entscheidung 149).
     - **Eingetragen** wird nur unter `HKCU\Software`, also ohne Admin-Rechte und nur für den Benutzer:

       | Schlüssel | Wert | Inhalt |
       |---|---|---|
       | `Classes\PdfViewer.Document.1` | Standard | „PDF-Dokument“ (Spalte „Typ“ im Explorer) |
       | `Classes\PdfViewer.Document.1\DefaultIcon` | Standard | `"<exe>",0` |
       | `Classes\PdfViewer.Document.1\shell\open\command` | Standard | `"<exe>" "%1"` |
       | `PDF-Viewer\Capabilities` | `ApplicationName`, `ApplicationDescription`, `ApplicationIcon` | Name, ein Satz, Icon |
       | `PDF-Viewer\Capabilities\FileAssociations` | `.pdf` | `PdfViewer.Document.1` |
       | `Classes\.pdf\OpenWithProgids` | `PdfViewer.Document.1` | leer (nur der eigene Wert) |
       | `RegisteredApplications` | `PDF-Viewer` | `Software\PDF-Viewer\Capabilities` (nur der eigene Wert) |

     - **Entfernt** wird spiegelbildlich und in umgekehrter Reihenfolge: in den gemeinsamen Schlüsseln (`.pdf`,
       `RegisteredApplications`) nur der eigene Wert, ganz gelöscht nur die ProgID und `Capabilities`. Danach verschwinden
       Schlüssel, in denen gar nichts mehr steht (kein Wert, kein Unterschlüssel), denn die legt sonst erst die Registrierung
       an. Ein fremder, vorher schon leerer Schlüssel ginge dabei mit; er hat keine Wirkung. Alles mit Inhalt bleibt.
     - **Nie angefasst:** `UserChoice`, der Standardwert von `.pdf` und Einträge anderer Programme. Die App macht sich nicht
       selbst zum Standard; das lässt Windows nur den Benutzer (README, „PDF-Viewer als Standard für PDF-Dateien“).
     - **ProgID `PdfViewer.Document.1`** und App-Name `PDF-Viewer` (= Paket-ID) ändern sich nie mehr: Windows merkt sich die
       Wahl des Benutzers unter dem Namen der ProgID, ein neuer Name hieße nach dem Update „kein Standard“. Der Bindestrich
       des Produktnamens ist in einer ProgID nicht erlaubt.
     - **Stabiler Pfad:** Eingetragen wird `%LOCALAPPDATA%\PDF-Viewer\current\PdfViewer.exe`. Geprüft im Quelltext von
       Velopack 1.2.161: Ein Update benennt den alten Ordner `current` weg und den neuen nach `current` um
       (`apply_windows_impl.rs`); Verknüpfungen und Hooks benutzen denselben Pfad. Einen Ordner je Version gibt es nur noch
       bei Installationen des Vorgängers Squirrel. Ein Umweg über `Update.exe` oder den Stub im Wurzelordner ist deshalb
       unnötig und würde den Start verlangsamen. `InstallLayout.IsStableProgramPath` hält die Annahme fest: Liegt die EXE
       nicht direkt in `current`, wird nichts eingetragen.
     - **Passt zur Kommandozeile:** `"%1"` ergibt genau ein Argument mit dem vollen Pfad, auch mit Leerzeichen, Umlauten oder
       als `\\server\freigabe\…`. `StartArguments` liest es als Datei (ein voller Pfad beginnt nie mit „-“), bei laufender App
       geht es wie bisher per Pipe ins vorhandene Fenster.
     - **Geprüfte Eingaben:** ProgID (Name.Teil, Buchstaben, Ziffern, Punkte, höchstens 39 Zeichen), App-Schlüssel ohne
       Backslash, Endung in Kleinbuchstaben, Texte ohne Steuerzeichen und ohne „@“ am Anfang (Windows lüde sie als
       Ressource), Pfad absolut und normalisiert. Ein `%` im Programmpfad wird abgelehnt, weil die Shell es im Befehl als
       Platzhalter läse. Falsche Namen ergeben auch keinen Löschplan (sonst könnte aus einem leeren Namen „`Classes` ganz
       löschen“ werden); ein unbrauchbarer Programmpfad verhindert das Entfernen dagegen nicht.
     - **Tests** (`FileAssociationPlanTests`): beide Pläne Schritt für Schritt, zweiter Lauf ohne Änderung, Reparatur nach
       einem anderen Pfad, Registrieren und Entfernen ergibt an einer nachgebildeten Registry wieder den Anfang (leer und mit
       fremden Einträgen, auch mit ähnlichen Namen), ungewöhnliche Pfade, ungültige Eingaben.

149. **Dateizuordnung für .pdf: Hooks und Ausführung (Phase V6).**
     - **Wann:** nach der Installation und nach jedem Update eintragen (dieselben Schritte, das repariert Pfad und Icon), vor
       der Deinstallation entfernen. `InstallHooks` holt den Plan (Entscheidung 148), `RegistryPlanRunner` führt ihn unter
       `HKEY_CURRENT_USER` aus und entscheidet selbst nichts. Werte, die schon stimmen, schreibt er nicht neu.
     - **Nur installiert:** Jeder Hook fragt zuerst Velopack, ob es eine echte Installation ist (`AppInstallation`; ein
       portabler Velopack-Ordner zählt nicht). Debug-Build, ZIP, Tests und ein von Hand eingetippter Hook-Schalter ändern
       nichts, auch nicht an den Einträgen einer daneben vorhandenen Installation.
     - **Zeitgrenzen** (Quelltext von Velopack 1.2.161): 30 s nach der Installation, 15 s nach einem Update, 60 s vor der
       Deinstallation, danach beendet Velopack den Prozess. Ein ganzer Hook-Prozess dauerte hier 0,3–0,4 s. Er lädt weder
       WPF-Fenster noch Einstellungen, Pipe oder PDFium.
     - **Fehler** halten nichts auf: Jeder Schritt wird einzeln abgefangen, die übrigen laufen weiter, und kein Hook wirft
       (bei einem Fehlercode zeigte das Setup sonst eine Warnung). Ins Log kommen nur Nummer und Art des Schritts und der
       Typ der Ausnahme, nie Schlüssel, Pfade oder Meldungstexte. Ein Hook endet, bevor die App ihr Log startet; deshalb
       öffnet erst ein Fehler die Logdatei (`ProcessLog`) und schließt sie nach höchstens einer Sekunde. Ohne Fehler
       bleibt der Hook ohne Log.
     - **Shell benachrichtigen:** am Ende `SHChangeNotify(SHCNE_ASSOCCHANGED)`, auch wenn kein Eintrag sich geändert hat (nach
       einem Update kann dasselbe Icon anders aussehen). Mit `SHCNF_FLUSHNOWAIT`: Der Prozess endet gleich danach, die
       Zustellung muss also begonnen haben, soll aber nicht auf ein hängendes Fenster warten.
     - **Tests** (`FileAssociationTests`, Voraussetzung `TestRequirement.UserRegistry`): Der Plan läuft unter einem eigenen
       Schlüssel `HKCU\Software\PdfViewer.Tests\<zufällig>` mit eigener ProgID und eigenem App-Namen, dort liegen auch
       nachgebildete fremde Einträge. So öffnen die Tests nicht einmal das echte `.pdf` oder `RegisteredApplications`.
       Eintragen, noch einmal eintragen, entfernen, Vergleich mit vorher; Reparatur; ein scheiternder Schritt; Log ohne
       Inhalte. Außerdem zerlegt Windows selbst Befehl (`CommandLineToArgvW`) und Icon-Angabe (`PathParseIconLocation`), und
       der Dateipfad läuft durch `StartArguments` und die Pipe (Leerzeichen, Umlaute, Netzwerkpfad). `VelopackStartTests`
       startet die drei Hooks als echte Prozesse und prüft, dass sie ohne Installation keinen echten Eintrag ändern.
     - **Einmal von Hand geprüft:** der Hook-Prozess in einem nachgestellten Velopack-Ordner, dessen Programmordner nicht
       `current` heißt: Velopack ruft den Hook, er erkennt die Installation, trägt nichts ein, nennt den Grund im Log und
       endet mit 0. **Nur mit einer echten Installation prüfbar:** die Anzeige in den Windows-Einstellungen (Manuelle
       Prüfung „Installer und Updates“, Dateizuordnung).

150. **Updates: wann gesucht und wann installiert wird (Phase V7).** Entschieden wird nur in `UpdatePolicy` (Core, ohne
     Velopack, nach dem Muster von `LinkPolicy` und `ProtectionPolicy`): Aus der Lage (`UpdateSituation`) folgt, ob gesucht
     werden darf und was mit einem geladenen Update geschieht.

     | Lage | Suche | geladenes Update |
     |---|---|---|
     | nicht installiert (Debug-Build, ZIP) | nie | nie |
     | Programm läuft, nichts in Gefahr | Einstellung an oder Schaltfläche | darf auf Klick sofort installiert werden |
     | ungespeichertes Dokument, laufendes Speichern, Exportieren, Drucken oder Öffnen, offener Dialog, zweiter Prozess | wie oben | erst beim Beenden |
     | Programm endet (nach der Schließen-Rückfrage) | nein | wird jetzt installiert, außer nach „Später erinnern“ (Entscheidung 157) |
     | Programm endet, aber Windows meldet ab, ein zweiter Prozess läuft oder es gibt wider Erwarten noch Arbeit | nein | bleibt liegen, nächstes Mal |

     - **„Sofort“ heißt immer: nach einem Klick.** Von selbst startet das Programm nie neu. Im Zweifel gewinnt die Arbeit.
     - **Ungespeichert** sind auch neue Dokumente ohne Datei (aus Bildern), selbst wenn nichts geändert wurde. **Zweiter
       Prozess:** `Update.exe` beendet beim Installieren jeden Prozess aus dem Installationsordner; ohne Einzelinstanz-Pipe
       (`PDFVIEWER_MULTI_INSTANCE=1`) träfe das ein fremdes Fenster mit Arbeit.
     - **Einstellung** „Automatisch nach Updates suchen“ (`CheckForUpdates`, Kategorie „Allgemein“), Annahme: **an**, auch
       für Dateien älterer Versionen ohne den Schlüssel. Begründung: Das Programm öffnet fremde Dateien, Sicherheitsupdates
       (PDFium) sollen ankommen. Ausgeschaltet sucht es nicht mehr von selbst; die Schaltfläche geht weiter, und ein schon
       geladenes Update wird noch installiert.
     - **Prüftakt** (`UpdateSchedule`), Annahme: erste Suche 30 s nach dem Start, danach alle 6 Stunden, nach einem Fehler
       nach 12, dann 24 Stunden. Der Zeitpunkt der letzten Suche wird nicht gespeichert; jeder Programmstart sucht einmal.
       Geprüft sind auch Ruhezustand (sofort fällig) und eine zurückgestellte Uhr (nie länger als ein Takt). Liegt ein
       Update bereit, wird nicht weiter gesucht.
     - **Tests** (`UpdatePolicyTests`): alle 6.912 Kombinationen der Eingaben gegen einzeln formulierte Regeln, darunter: bei
       ungespeicherten Dokumenten, laufender Arbeit oder offenem Dialog nie „sofort“.

151. **Updates: Suche, Hinweis und Installation in der App (Phase V8).** Ergänzt durch Entscheidung 157 (Fenster beim Start).
     - **Aufbau:** `UpdateService` (Zustand, Takt, Fehler; ohne Velopack) → `IUpdateClient` → `VelopackUpdateClient` in
       `Setup/` (`UpdateManager` mit `GithubSource`) oder ein Fake. `UpdateCenter` verbindet den Dienst mit den Fenstern.
       Gesucht wird nur in der Instanz, die Fenster und Pipe hat; mit `PDFVIEWER_MULTI_INSTANCE=1` gar nicht.
     - **Nie auf dem UI-Thread:** Suche, Download und das Lesen der Pakete laufen in `Task.Run`; die Fenster bekommen nur
       fertige Zustände über den Dispatcher.
     - **Die Lage über alle Fenster und Tabs** zählt `UpdateCenter.CurrentWork`: ungespeichert, Vorgänge der Sitzungen und
       ladende Tabs, offener Dialog. Ein Dialog ist offen, wenn WPF modal läuft (eigene Dialoge, Dateidialoge) oder ein
       Fenster für Eingaben gesperrt ist (Meldungsfenster, Dialoge des Druckertreibers); so muss kein Dialog sich anmelden.
     - **Statusleiste** aller Fenster: „Update wird heruntergeladen“, „Update bereit, wird beim Beenden installiert“ und nur
       ohne Arbeit in Gefahr „Jetzt neu starten“ (mit Tab erreichbar, nimmt nie den Fokus). Die Suche selbst und Fehler
       erscheinen dort nicht. Beim Klick wird neu entschieden, nachdem eine offene Eingabe (Formularfeld, Textfeld) übernommen
       ist: Was sich seit der Anzeige geändert hat, zählt.
     - **Beenden:** Installiert wird erst in `App.OnExit`, also nachdem jedes Fenster geschlossen und gefragt hat; „Abbrechen“
       lässt Programm und Update, wie sie sind. Der letzte Schritt muss es sein, weil `Update.exe` höchstens 60 s auf das Ende
       wartet und dann beendet. Beim normalen Beenden läuft die Installation ohne Fenster, nach „Jetzt neu starten“ mit
       Velopacks Fortschritt. Meldet Windows ab, wird nicht installiert (ein halber Austausch könnte das Programm
       beschädigen). Ein liegen gebliebenes Paket ist beim nächsten Start sofort „bereit“.
     - **Neustart und geöffnete Dateien:** Es gilt die vorhandene Einstellung „zuletzt geöffnete Dateien wieder öffnen“. Ist
       sie an, kommen die Dateien **aller** Fenster wieder (als Tabs in einem Fenster), geschützte nie; ist sie aus, startet
       das Programm leer, und der Tooltip der Schaltfläche sagt das vorher. Nicht gewählt: die Pfade als Argumente
       mitgeben, denn dann stünden sie in Velopacks Log, auch die geschützter Dateien (Entscheidung 121).
     - **„Jetzt nach Updates suchen“** (Einstellungen → Allgemein) geht auch bei ausgeschalteter Automatik und nennt das
       Ergebnis daneben: aktuell, gefunden und wird geladen, bereit, fehlgeschlagen. Ohne Installation ist sie gesperrt, mit
       Begründung.
     - **Fehler sind still:** keine Meldung, nur eine Zeile im Log mit Schritt, Ausnahmetyp und HTTP-Status
       („update: check failed: HttpRequestException (HTTP 403)“), dann ein längerer Abstand. Das Programm merkt davon nichts.
       Beim Beenden wartet es höchstens 2 s auf einen abgebrochenen Download.
     - **Ausprobieren im Debug-Build:** `PDFVIEWER_FAKE_UPDATE=ready|pending|none|error` ersetzt die Quelle durch einen Fake (Suche
       1 s, „Download“ 5 s), der nichts lädt und nichts installiert.
     - **Tests:** `UpdateServiceTests` (Fake und eigene Uhr, kein Netz: gefunden, nichts gefunden, Fehler, abgebrochener und
       hängender Download, Takt, Einstellung; Installation genau dann, wenn die Regel sie erlaubt, über alle Kombinationen
       am Ende), `UpdateHintTests` (zwei echte Fenster: Schaltfläche verschwindet bei Änderung, Vorgang, neuem Dokument,
       Dialog; Neustart schließt beide), `UpdateRequestTests` (Entscheidung 152). **Nur mit echten Releases prüfbar:** der
       Austausch durch `Update.exe` (Manuelle Prüfung „Installer und Updates“).

152. **Updates: Quelle und Datenschutz der Abfrage (Phase V9).**
     - **Quelle:** GitHub Releases von `mori9ge/PDF-Viewer` (`InstallLayout.RepositoryUrl`), Kanal `win`, keine Vorabversionen.
     - **Das Repository muss öffentlich sein** (ist es seit 2026-12-18, Entscheidung 153). Bei einem privaten
       beantwortet GitHub Anfragen ohne Anmeldung mit 404, jede Suche schlägt still fehl, und auch der feste Link auf das Setup geht nur mit Anmeldung.
       Ein Zugangstoken in der App ist ausgeschlossen: Jeder könnte es auslesen. Andere Wege (eigener Server, eigenes
       öffentliches Repository nur für Releases) wären eine neue Entscheidung; im Code änderte sich nur die Adresse.
     - **Was übertragen wird**, geprüft im Quelltext von Velopack 1.2.161 und mitgeschnitten gegen einen Server auf dem
       eigenen Rechner (`UpdateRequestTests`): 1. `GET api.github.com/repos/mori9ge/PDF-Viewer/releases?per_page=10&page=1`;
       2. für jedes dieser höchstens zehn Releases die kleine Datei `releases.win.json`; 3. nur bei einem Fund das Paket
       (Delta oder Vollpaket). Header: `Accept`, `Accept-Encoding`, `Host` und `User-Agent: Velopack/1.2.161`. Kein Token,
       keine eigenen Header, keine Cookies, keine Kennung, auch nicht die installierte Version. GitHub sieht wie bei
       jedem Aufruf IP-Adresse und Zeitpunkt; aus dem geladenen Delta lässt sich die vorherige Version ablesen.
     - **Kennung auf der Platte:** Velopack legt im Paketordner die Datei `.betaId` mit einer Zufallszahl an (für gestaffelte
       Freigaben anderer Quellen). `GithubSource` sendet sie nicht; der Test prüft, dass sie in keiner Anfrage steht.
     - **Rate-Limit:** GitHub erlaubt ohne Anmeldung 60 API-Abfragen je Stunde und IP-Adresse. Eine Suche braucht eine davon
       (die Dateien der Releases zählen nicht mit); hinter einer gemeinsamen Adresse kann es trotzdem knapp werden und gilt
       dann als Fehler mit längerem Abstand.
     - **Echtheit:** SHA-256 aus dem Release-Index, über HTTPS; ein beschädigtes Paket wird abgelehnt und gelöscht (Test).
       Nicht signiert (Entscheidung 147): Wer Releases dieses Repositorys veröffentlichen kann, kann Programme verteilen. Das
       GitHub-Konto braucht deshalb Zwei-Faktor-Anmeldung.

153. **Öffentliches Repository mit neuer Historie (2026-12-18).** Das Repository beginnt mit einem einzigen Commit, der dem
     Stand von `main` nach Phase V entspricht (gleicher Git-Baum). Die Entwicklung davor liegt in einem privaten Archiv,
     weil ihre Historie Fremdmaterial und persönliche Autorenangaben enthält (Entscheidungen 125–127). Verworfen: die alte
     Historie umschreiben (GitHub behält alte Commits und Pull Requests noch zwischengespeichert). Aussagen früherer
     Entscheidungen zu Commits, Pull Requests und Historie beziehen sich auf das Archiv. Aus dem Archiv wird nie in dieses
     Repository gepusht oder gemergt. Name und Adresse sind gleich geblieben, deshalb gelten Update-Quelle
     (Entscheidung 152), Workflows und Links unverändert.
154. **Vollständige Lizenzhinweise für alle ausgelieferten Dateien.** Anlass: Das Programm soll weitergegeben werden. Geprüft
     wurde jede Datei aus ZIP, Vollpaket und Setup, auch einkompilierter Fremdcode (Ergebnis je Fund in
     THIRD-PARTY-LICENSES.md, Nachprüfung 2026-12-19).
     - **Ergänzt:** .NET (Startprogramm in `PdfViewer.exe`), CppSharp (in `PDFiumCore.dll`), die Rust-Bibliotheken in
       Velopacks `Update.exe`, Setup und Stub (bisher offener Punkt), WebView2 Loader, vbAccelerator und Reactive
       Extensions (in `Velopack.dll`). Sichtbar in „Über PDF-Viewer“ kommen zwei Hinweise dazu: vbAccelerator (verlangt die
       Lizenz) und die Geltung der Microsoft-Bedingungen für `Microsoft.Windows.SDK.NET.dll`.
     - **Rust-Texte erzeugt statt von Hand gesammelt:** `samples/New-VelopackLicenses.ps1` löst `Cargo.lock` von Velopack für
       das ausgelieferte Ziel samt Features auf, prüft die Pakete von crates.io gegen ihre SHA-256 und bricht ab, wenn ein
       Text fehlt, eine Copyleft-Lizenz ohne Alternative auftaucht oder die Programme eine Bibliothek nennen, die nicht in
       der Liste steht. Verworfen: `cargo about` (braucht eine Rust-Toolchain und den Quelltext, sonst hier unnötig) und nur die
       Namen aus den Programmen (unvollständig: nicht jede Bibliothek hinterlässt einen).
     - **Windows-SDK-Projektion festgelegt** (`WindowsSdkPackageVersion` 10.0.19041.57 in `Directory.Build.props`): Das .NET SDK
       wählte sie bisher selbst; seit `global.json` (SDK 10.0) war es eine andere als dokumentiert.
     - **Absicherung:** `LicenseFileTests` vergleicht Pakete und Versionen aus `PdfViewer.deps.json` mit der Liste in
       `ThirdPartyLicenses`: Ein neues oder aktualisiertes Paket macht den Test rot, bis Texte, Index und Liste stimmen.
     - **Nicht entschieden:** ob der Hinweis auf die Microsoft-Bedingungen ohne Zustimmung per Klick genügt. Das ist eine
       rechtliche Frage. **Geändert durch Entscheidung 156:** Beim ersten Start wird jetzt ausdrücklich zugestimmt.

155. **Patch, Minor oder Major beim Start des Release wählen.** Vorgabe des Nutzers: Der Workflow „Release“ fragt nach der Art
     des Release und schreibt alles unter „Unreleased“ unter die neue Version. Ersetzt in Entscheidung 142 die von Hand
     angelegte Versionsüberschrift samt eigenem PR; Ablauf, Rechte und Rückfall bleiben.
     - **Auswahl:** Feld `stufe` (`patch`, `minor`, `major`). Vorgabe ist `patch`, die kleinste Stufe: GitHub wählt in einer
       Auswahlliste immer etwas vor. Die neue Version ist `<Version>` aus `Directory.Build.props`, um diese Stufe erhöht.
       Welche Stufe passt, entscheidet weiterhin ein Mensch.
     - **Changelog:** `Prepare-Release.ps1 -Bump <stufe> -Apply` setzt unter das leere „Unreleased“ die Überschrift mit
       Version und Datum (deutsche Zeit, die Uhr des Runners läuft in UTC), ergänzt den Link der Version und stellt den Link von
       „Unreleased“ um. Der Commit „Release vX.Y.Z“ enthält jetzt `CHANGELOG.md` und `Directory.Build.props`; gebaut und
       getestet wird mit beiden. Im Probelauf ändern sich die Dateien nur auf dem Runner.
     - **Abbruch** mit Meldung und ohne Änderung: keine Einträge unter „Unreleased“, unter „Unreleased“ folgt nicht die
       zuletzt veröffentlichte Version (zum Beispiel eine von Hand angelegte neuere), fehlender Link `[Unreleased]`. Den alten
       Weg daneben zu erlauben, wurde verworfen: Stufe und Überschrift könnten sich widersprechen.
     - **Tests:** `ReleaseScriptTests` führt eine Kopie des Skripts in einem eigenen Ordner aus, also mit denselben Pfaden wie der
       Workflow. Anlass: In Windows PowerShell 5.1 ist `$PSScriptRoot` in Parameter-Standardwerten leer, sobald ein Parameter
       `Mandatory` ist; Tests mit übergebenen Pfaden fanden das nicht.

156. **Zustimmung zu den Lizenzbedingungen beim ersten Start.** Vorgabe des Nutzers: Die Forderung der Windows-SDK-Lizenz
     (Abschnitt 2.a(ii)), dass Weitergebende und Endnutzer Bedingungen zustimmen, die `Microsoft.Windows.SDK.NET.dll`
     mindestens so schützen wie Microsofts Lizenz, wird durch eine echte Zustimmung erfüllt, nicht nur durch einen Hinweis.
     Schließt die offene Frage aus Entscheidung 154.
     - **Wo:** im Programm selbst, vor dem ersten Fenster (`App.OnStartup` → `LicenseAgreementDialog`). Das Setup von Velopack
       hat keine Lizenzseite (`vpk pack --instLicense` gilt nur für das MSI, das wir nicht bauen), das ZIP hat gar keine
       Installation, und eine weitergegebene Kopie erreicht den Empfänger ohne Setup. Nur der Start erreicht jeden Nutzer.
     - **Wie:** Der Dialog zeigt die Bedingungen (`LicenseAgreement`, Core) vollständig in einem Textfeld, dazu einen Link auf
       den Originaltext von Microsoft (Lizenzfenster mit `windows-sdk/sdk_license.rtf`). „Zustimmen und starten“ ist erst nach
       dem Häkchen „Ich habe die Lizenzbedingungen gelesen und stimme ihnen zu.“ aktiv (bewusste Handlung, kein vorbelegtes
       Ja). „Ablehnen und beenden“, Esc und das Schließen-Kreuz beenden das Programm ohne Fenster (Exitcode 1); nichts wird
       gespeichert.
     - **Inhalt:** Die Bedingungen übernehmen, was die SDK-Lizenz für die Datei schützt: Umfang der Lizenz (nur als Teil von
       PDF-Viewer, nur unter Windows, keine Veränderung, kein Umgehen technischer Beschränkungen, kein Zurückentwickeln über das
       gesetzlich Erlaubte hinaus, nicht einzeln veröffentlichen, vermieten, verleihen oder für Hosting nutzen), die
       Weitergabe-Beschränkungen (Hinweise nicht ändern, nur unverändert mit diesen Bedingungen weitergeben, Empfänger müssen
       ebenfalls zustimmen), Ausfuhrbestimmungen sowie Gewährleistung und Haftung. Microsofts Bedingungen gelten zusätzlich.
     - **Gespeichert:** `AppSettings.AcceptedLicenseTerms` (Version, 0 = nie) in `settings.json`, je Windows-Benutzer, sofort
       nach der Zustimmung geschrieben, von keinem „Auf Standard zurücksetzen“ berührt. Ändert sich der Text, steigt
       `LicenseAgreement.CurrentVersion` und jeder wird beim nächsten Start erneut gefragt; `LicenseAgreementTests` hält dafür
       eine Prüfsumme des Textes fest. Eine neue Windows-SDK-Version mit anderen Microsoft-Bedingungen erhöht die Version ebenfalls.
     - **Ablauf beim Start:** Velopack, Log und Pipe wie bisher; ein zweiter Start während der Frage gibt seine Dateien an die
       erste Instanz, die sie erst nach der Zustimmung öffnet (bei Ablehnung verworfen). Bis zum ersten Fenster gilt
       `ShutdownMode.OnExplicitShutdown`, sonst würde das Schließen des Dialogs den Prozess beenden. Install-Hooks und die
       Diagnose-Startparameter fragen nicht (sie enden vorher), der UI-Test fotografiert den Dialog nur („design“).
     - **Weiterhin nicht im Code abbildbar:** die Freistellung Microsofts (Abschnitt 2.a(ii), letzter Punkt) ist eine Pflicht
       dessen, der das Programm weitergibt. Ob die Bedingungen rechtlich genügen, entscheidet kein Test.

157. **Fenster „Update verfügbar“ beim Start.** Vorgabe des Nutzers: Ein neues Update meldet ein eigenes Fenster mit „Beenden
     und jetzt updaten“ und „Später erinnern“; nach „Später“ bleibt der Hinweis unten rechts, und bei jedem neuen Start fragt
     das Fenster wieder. Ändert Entscheidung 151 (bisher kein Fenster).
     - **„Später“ gilt auch beim Beenden:** Bisher wurde ein bereites Update beim Beenden immer installiert; der nächste Start
       hätte dann nichts mehr zu fragen. Nach „Später erinnern“ bleibt das Paket deshalb liegen (`UpdateAnswer.Later` →
       `Postpone`), und die Texte versprechen die Installation beim Beenden nicht mehr. Folge: Wer immer „Später“ wählt,
       bleibt bei seiner Version, und solange ein Paket bereitliegt, wird nicht nach einer noch neueren gesucht. Wer noch nicht
       gefragt wurde, bekommt das Update weiter beim Beenden.
     - **Einmal je Programmstart**, die Antwort wird nicht gespeichert. Eine weitere Datei im laufenden Programm (auch aus
       dem Explorer) ist kein neuer Start.
     - **„Beenden und jetzt updaten“** ist derselbe Weg wie „Jetzt neu starten“ (`UpdateCenter.TryRestart`), startet also danach
       neu (Annahme) und entscheidet beim Klick neu. Kam inzwischen Arbeit dazu, sagt das eine Meldung, und installiert wird beim
       Beenden.
     - **Wann gefragt wird:** `UpdateDecision.Offer` (Core): nur wenn sofort installiert werden dürfte, sonst könnte die
       Schaltfläche ihr Versprechen nicht halten. Dazu in der App (`UpdateCenter.OfferOwner`): nur über dem aktiven Fenster (nie
       den Fokus eines anderen Programms nehmen, nie hinter einem minimierten Fenster warten), nicht bei Fokus in einem
       Textfeld, gedrückter Maustaste oder offenem Menü. Solange die Frage aussteht, prüft ein Timer das jede Sekunde; ohne
       bereites Update läuft er nicht.
     - **Tasten:** Das Fenster erscheint ungefragt, eine Taste für etwas anderes darf das Programm nicht beenden. Deshalb hat
       „Später erinnern“ den Fokus und Esc, und „Beenden und jetzt updaten“ trägt die Akzentfarbe, ohne `IsDefault` zu sein.
     - **Tests:** `UpdatePolicyTests`, `UpdateServiceTests` (nächster Start fragt wieder), `UpdateHintTests` (Moment, beide
       Antworten, echter modaler Dialog, dazwischengekommene Arbeit); Aufnahme `15b-update` im UI-Test „design“.

158. **„§§“ erscheint als „SS“: Ursache (Diagnose, 2026-12-21).** Gemeldet: In Scans kopiert die App „SS“ statt „§§“.
     - **Zwei Quellen:** Text eines Scans kommt aus der unsichtbaren Textebene der Datei oder aus der Windows-OCR der App. Liest
       Windows eine OCR-Sprache, ersetzt die OCR die Ebene (Entscheidung 33); aus der Ebene bleiben nur Wörter, die die OCR
       nicht gelesen hat. Ohne OCR-Sprache und bis die OCR fertig ist (vorläufige Treffer, Entscheidung 75) gilt die Ebene.
       Sichtbarer Text (keine Scans) ist nicht betroffen: PDFium liefert dort das richtige Zeichen.
     - **Hauptursache Windows-OCR:** Sie kennt „§“ nicht. Gemessen mit `SectionSignOcrMeasurement` an § 1, §§ 3 ff.,
       § 433 Abs. 1 BGB, §§ 280, 281 BGB, § 8 StVO, § 242 StGB und §§ 929 ff. BGB, 11 pt schwarz auf weiß, 8 Schriften, 150 bis
       400 dpi, dazu Schwelle und Weichzeichner: Von 336 Zeichen kam **keines** als „§“ zurück.

       | Schrift | als S, SS (auch s, ssss) | als 5, 55 | ausgelassen | nicht zuzuordnen |
       |---|---|---|---|---|
       | Times New Roman | 9 | 0 | 33 | 0 |
       | Georgia | 1 | 0 | 41 | 0 |
       | Cambria | 9 | 2 | 31 | 0 |
       | Arial | 36 | 0 | 6 | 0 |
       | Verdana | 22 | 14 | 6 | 0 |
       | Calibri | 0 | 42 | 0 | 0 |
       | Segoe UI | 0 | 39 | 1 | 2 |
       | Courier New | 35 | 0 | 0 | 7 |

       Die Schrift entscheidet, nicht die Auflösung oder die Vorverarbeitung. „$“, „8“ und „6“ kamen hier nicht vor, aber in
       früheren Scans (Entscheidung 33) und in fremden Textebenen. „SS 2026“ und „S. 12“ las die OCR richtig, nur in Courier New
       geht der Punkt von „S.“ verloren. Aus „§ 1“ wird oft „I“ statt „1“.
     - **Zweite Ursache, die App selbst:** Hatte die Ebene ein richtiges „§“ und die Windows-OCR las an derselben Stelle „S“,
       gewann das „S“, weil die OCR die Ebene ersetzt. Die Korrektur aus Entscheidung 33 kannte nur „$“ und „g“.
     - **Dritte Ursache:** Auch Scannersoftware schreibt „SS“, „S“ oder „$“ in die Ebene.
     - **OCR-Sprachen:** Auf dem Messrechner ist nur `de-DE` installiert, andere Sprachen sind nicht gemessen (ein Sprachpaket
       ändert Windows und braucht Administratorrechte). Die Messung läuft über alle installierten Sprachen und lässt sich
       wiederholen (README, „Diagnose“, `PDFVIEWER_OCR_MEASURE`).

159. **Paragrafenzeichen in Scans wiederherstellen.** Gewählt: Nachkorrektur im Core aus zwei Belegen, dem Verweis im Text und der
     Form der Tinte; dazu eine Suche nach Zeichen, die die OCR ausgelassen hat. Gleiche Messung wie in Entscheidung 158:

     | | richtig | Fehlkorrekturen | Größe | Zeit je Seite |
     |---|---|---|---|---|
     | bisher | 0 von 336 | 0 | – | – |
     | andere Auflösung, Schwelle, Weichzeichner | 0 von 336 | 0 | – | 26 ms (150 dpi) bis 76 ms (400 dpi), bisher 54 ms (300 dpi) |
     | **Nachkorrektur (gewählt)** | **329 von 336 (98 %)** | **0** | kein neues Paket | einmal über die Wörter und die Lücken vor Zahlen |

     Gegenprobe mit zehn Schriften, die nicht zum Einstellen dienten (Garamond, Tahoma, Trebuchet MS …), teils um 0,8° schief, mit
     sechs Zeilen Gegenbeispielen je Bild: 264 von 280 richtig (94 %). Die einzige Fehlkorrektur war „250 g 3 Eier“ aus der alten Regel
     für „g“; sie ist behoben.
     - **Verworfen:** *Tesseract* (Apache-2.0, kennt „§“): neue native Bibliotheken samt Leptonica und Sprachmodell, laut
       Entscheidung 33 rund 30 MB, eine zweite OCR neben der von Windows und weitere Lizenztexte. Trefferquote und Zeit sind nicht
       gemessen, weil die Nachkorrektur ohne neue Abhängigkeit genügt. *Andere OCR-Sprache:* nicht installiert, und Deutsch
       ist für den übrigen Text richtig.
     - **Verweis (`SectionSignRules`, Core):** Ein Wort aus „S“, „SS“, „s“, „ssss“, „5“, „55“, „6“, „8“ direkt vor einer
       Paragrafenzahl wird zu „§“ oder „§§“, wenn „Abs.“, „Satz“, „Nr.“, „lit.“, „ff.“ oder ein Gesetz aus einer festen Liste folgt,
       auch hinter Aufzählungen („SS 280, 281 BGB“), Absätzen in römischen Zahlen („S 433 I 1 BGB“) und am Zeilenanfang danach.
       Aus „§ I“ wird „§ 1“; „Abs. I“ und „§ 433 I“ bleiben.
     - **Form:** „§“ reicht unter die Grundlinie (gemessen 10 bis 42 % der Ziffernhöhe), „S“, „5“ und „8“ nicht (höchstens 4 %). Reicht
       ein „S“ der eigenen OCR darunter, genügt die Zahl dahinter („§ 12“). Steht es auf der Grundlinie, muss ein Gesetz folgen:
       „S 12 Abs. 2“ kann eine Seite sein, deren Punkt die OCR verloren hat. Die Grundlinie kommt von den Nachbarwörtern auf
       beiden Seiten, damit Schieflage sich aufhebt.
     - **Strenger bei Zweifel:** Zahlen von 1900 bis 2099 brauchen immer „Abs.“ dahinter oder „ff.“ mit Gesetz („SS 2026 BGB AT“ bleibt,
       „SS 1922 ff. BGB“ wird zu „§§ 1922 ff. BGB“). „S 12 ff.“ allein bleibt. Eine Ziffer wird nie am Zeilenanfang ersetzt (Randnummer), nie nach
       Zahlen, „Rn.“, „Seite“ oder „Art.“ und nur mit normalem Wortabstand (Tabellen). „$“ und „g“ gelten wie in
       Entscheidung 33, nach einer Zahl aber nur noch mit Verweis.
     - **Ausgelassene Zeichen (`UnreadSignFinder`, Core):** Ist die Lücke vor einer Zahl breiter als ein Wortabstand, werden ihre
       Pixel im schon gerenderten Bild geprüft. Ein oder zwei aufrechte Zeichen in Ziffernhöhe werden zum Kandidaten,
       über den dieselben Regeln entscheiden.
     - **Ort:** Die Ebene der Datei wird direkt nach dem Auslesen korrigiert (`PdfiumDocument.GetRawPageText`, außerhalb der
       PDFium-Sperre), die OCR-Wörter in `OcrTextMerger`. Auswahl, Kopieren, Suchindex und vorläufige Treffer lesen danach
       dieselben Zeichen. Ein „§“ der Ebene gewinnt jetzt gegen das „S“ der OCR. Korrigiert werden nur Scans mit
       Textebene: Sichtbarer Text ist schon richtig.
     - **Positionen:** „§“ übernimmt die Box des ersetzten Zeichens; stehen mehrere Zeichen für eines („ssss“), werden ihre Boxen
       vereint. Die Datei bleibt unverändert, geändert wird nur der Text im Speicher. `SearchIndexStore.TextVersion` ist 3.
     - **Grenzen:** In „§ 5“ kann die OCR beide Zeichen zu „55“ verschmelzen; das bleibt. In Schriften, deren „§“ auf der Grundlinie steht
       (Trebuchet MS), bleibt „S 1 Satz 2“ ohne Gesetz stehen. Gesetze außerhalb der Liste zählen nicht als Beleg.
     - **Tests:** `SectionSignTests` (Positiv- und Negativfälle, Form, Positionen, Index gleich Seitentext), `SectionSignScanTests`
       mit `section-scan.pdf` aus `New-SamplePdfs.ps1`.

160. **Dunkles Design: eigene Paletten.** Einstellungen → Anzeige → „Erscheinungsbild“: Wie Windows (Standard), Hell, Dunkel.
     - **Gewählt:** eigene Farbpaletten (`ThemePalette`: Hell, Dunkel, hoher Kontrast) unter den vorhandenen Schlüsseln der
       Design-Tokens. Die Oberfläche nahm ihre Farben schon überall über dynamische Verweise (Entscheidung 99), ein zweiter Satz Werte
       genügt also. Hell ist Wert für Wert das bisherige Aussehen.
     - **Verworfen: WPF `ThemeMode`.** Die Schnittstelle ist noch als experimentell markiert (`WPF0001`), legt eigene Fluent-Stile über alle
       Steuerelemente und nimmt die Windows-Akzentfarbe. Die Stile aus `Theme/Controls.xaml` und die getesteten Maße und
       Kontraste gälten dann nicht mehr, und selbst gezeichnete Bereiche (Hauptansicht, Miniaturen, Druckvorschau) brauchten
       trotzdem eigene Farben.
     - **Auflösung (`ThemeResolver`, Core):** Hoher Kontrast hat immer Vorrang, dann die Einstellung, dann der App-Modus von
       Windows (`AppsUseLightTheme`; fehlt der Wert, gilt Hell). Ein unbekannter Wert in `settings.json` wird zu „Wie Windows“;
       Dateien älterer Versionen haben den Schlüssel nicht und folgen damit Windows.
     - **Hoher Kontrast:** Die Palette entsteht aus den Systemfarben des gewählten Kontrastdesigns: Fenster- und Textfarbe überall,
       Linien statt Graustufen, die Auswahlfarbe als Akzent, keine Schatten. Bisher blieb die App dort hell.
     - **Was zur Seite gehört,** ist in jedem Design gleich und steht getrennt in `DesignTokens`: Papier, Platzhalter, Textauswahl,
       Suchmarker, Griffe und Rahmen auf der Seite.
     - **Tests:** `ThemeResolverTests`, `DesignTokenTests` (WCAG AA für Hell und Dunkel, deaktivierter Text im dunklen Design ab 3:1,
       die vier Kontrastdesigns von Windows 11).

161. **Umschalten zur Laufzeit.** Eine Änderung in den Einstellungen oder in Windows wirkt sofort in allen Fenstern und Tabs.
     - **Weg:** Die Farben bilden ein eigenes Ressourcen-Wörterbuch der Anwendung, `ThemeResources.Apply` tauscht es in einem Schritt aus.
       Jedes Element mit dynamischem Verweis folgt von selbst, auch in Fenstern, die später entstehen oder aus einem gezogenen
       Tab. Selbst gezeichnete Bereiche haben einen Verweis auf die Palette (`ThemeResources.Follow`) und zeichnen sich dann neu;
       Kacheln und Miniaturen bleiben im Cache.
     - **„Wie Windows“ live:** `ThemeService` hört auf `SystemEvents.UserPreferenceChanged` und liest App-Modus und hohen Kontrast neu,
       gebündelt und nachdem WPF die Systemfarben übernommen hat.
     - **Kein Speicherleck:** Statische Ereignisse halten ihre Abonnenten am Leben. Deshalb abonniert nur der statische
       `ThemeService`, einmal je Prozess, und meldet sich beim Beenden ab. Fenster und Steuerelemente abonnieren nichts.
     - **Zustand:** Ausgetauscht werden nur Farben, kein Element entsteht neu. Zoom, Position, Auswahl, ungespeicherte
       Änderungen und Undo bleiben.
     - **Gemessen** (UI-Szenario „theme“, 2 Fenster, 500 Seiten): 28 bis 50 ms bis zum nächsten Bild, 240 ms mit zwei weiteren
       Testläufen daneben; Zeichnen der Hauptansicht danach 0,1 ms.
     - **Tests:** `ThemeSwitchTests` (echte Windows-Nachricht nur an den eigenen Prozess, Titelleiste, geschlossene Fenster werden
       freigegeben), UI-Szenario „theme“ (zwei Tabs, zwei Fenster, neues und herausgezogenes Fenster, Zustand, Seitenpixel).
162. **Dunkle Oberfläche vollständig.**
     - **Titelleiste (`TitleBar`):** Attribut 20 des Desktop Window Manager, vor Windows 10 2004 Attribut 19. Kennt Windows beide nicht,
       bleibt die Titelleiste hell, ohne Fehler. In hohem Kontrast zeichnet Windows sie selbst.
     - **Meldungen im Aufbau der App:** Meldungsfenster von Windows kennen kein dunkles Design. `MessageDialog` und `ConfirmDialog` ersetzen
       sie, mit gleichem Text, gleicher Vorgabe und dem Windows-Ton. Nur die Meldung über einen unerwarteten Fehler bleibt ein
       Meldungsfenster: Sie muss auch erscheinen, wenn die Oberfläche selbst defekt ist.
     - **Seiten bleiben hell:** Hauptansicht, Miniaturen, Druckvorschau, Druck und Export sind unverändert; nur der Hintergrund um
       die Seiten wechselt. Editoren auf der Seite (Formularfelder, Text-Boxen) gehören zur Seite und bleiben hell.
     - **Gefunden beim Prüfen der echten Elemente:** `Label` und die Ecke zwischen zwei Bildlaufleisten nahmen Systemfarben, die Stiftfarbe
       Schwarz verschwand auf der dunklen Werkzeugleiste (jetzt mit Umriss). Im leeren Fenster stand „Datei öffnen“ auch im
       hellen Design dunkel auf der Akzentfarbe (2,7:1), jetzt weiß.
     - **Hoher Kontrast:** Seiten und Miniaturen bekommen einen Rand, weil Papier und Hintergrund dort gleich hell sein können.
     - **Tests:** Das UI-Szenario „design“ läuft hell und dunkel. Es vergleicht bei jedem sichtbaren Text die Farbe mit dem, was
       wirklich dahinter liegt (4,5:1, Symbole 3:1), in Fenstern, Dialogen, Menüs, Popups und Druckdialog.
     - **Helles Design unverändert:** 18 Aufnahmen des Szenarios „design“ gegen den Stand davor: 13 pixelgleich, fünf weichen nur an der
       Ecke der Bildlaufleisten, in der Farbe von zwei Beschriftungen und durch die neue Karte „Erscheinungsbild“ ab.

163. **Ruhigere Felder und Miniaturen (Vorgabe des Nutzers).** Der blaue Balken unter einem Feld mit Tastaturfokus und der gestrichelte
     Rahmen um die Miniatur mit Fokus entfallen, in jedem Design. Den Fokus eines Eingabefelds zeigt die Schreibmarke. In der Seitenleiste
     bleiben die Auswahlfläche und der Akzentrand der aktuellen Seite; mit den Pfeiltasten wandern beide mit. Einschränkung:
     Hebt Strg+Klick die Auswahl einer Seite auf, ist nicht mehr zu sehen, dass die Tastatur dort weitermacht. Schaltflächen,
     Listen und Tabs behalten ihren Fokusrahmen.

164. **PDFium in einem eigenen Prozess mit minimalen Rechten: Bestandsaufnahme und Entwurf (Phase W1).** Ziel der Phase W: Fremde
     Dateien liest nicht mehr das Programm selbst, sondern ein abgeschotteter Hilfsprozess. Teil 1 von 2: Öffnen, Rendern, Lesen. Teil 2
     (Speichern, Seitenimport, Extrahieren, Verschlüsselung prüfen, Drucken) folgt.
     - **Bedrohungsmodell:** Der Angreifer liefert eine präparierte PDF, die einen Fehler in PDFium oder seinen Bibliotheken (Schriften,
       JPEG 2000, JBIG2, ICC) ausnutzt. Bisher liefe sein Code mit allen Rechten des Benutzers, und schon ein Absturz beendete
       alle Tabs samt ungespeicherter Arbeit. Künftig gilt der Hilfsprozess nach dem Öffnen als übernommen: Er darf nichts
       erreichen als seine eigene Datei, und keine seiner Antworten wird geglaubt. Nicht im Modell: ein Angreifer, der schon mit den
       Rechten des Benutzers läuft, Lücken im Windows-Kernel, OCR und Bilddecoder von Windows (nicht im Umfang).
     - **Lesende PDFium-Aufrufe** (Teil 1): `PdfiumDocument` mit `PdfiumPasswords` (Laden, Seitenzahl, Seitenmaße, Sicherheit,
       Besitzer-Passwort, Seiten laden, Kacheln, `FPDF_FFLDraw`, Text und Zeichenpositionen, Scan-Erkennung), `PdfiumLinks`,
       `PdfiumOutline`, `PdfiumForms.ReadPage`, `PdfiumAnnotations.ReadAndRemove`. Dazu zwei Fälle, die zum Anzeigen ändern:
       `PdfiumForms.SetValue` (ungespeicherte Formularwerte) und das Entfernen übernommener Annotationen, beide nur an der Kopie
       im Arbeitsspeicher.
     - **Schreibende PDFium-Aufrufe** (Teil 2, bleiben im Programm): `PdfiumAssembler` (Seitenimport, Arbeitskopie, Drehen,
       Speichern), `PdfiumFlattener`, `PdfiumAnnotations.Replace`, `PdfiumStreamWriter`, `PdfiumPrintDocument` (Drucken) und die Prüfung der
       eigenen Verschlüsselung in `DocumentSaver`. Ohne fremde Datei und deshalb unkritisch: `PdfiumPdfBuilder` (Bilder als
       Seiten) und `PdfiumGlyphOutlines` (eingebaute Schrift für Textfelder).
     - **Optionen**, die ersten beiden an einem Prototyp gemessen (.NET-Prozess, PDFium, Windows 11), das Token nach Dokumentation:

       | | AppContainer ohne Fähigkeiten | LPAC (AppContainer mit noch weniger Rechten) | Eingeschränktes Token, niedrige Integrität |
       |---|---|---|---|
       | Dateien des Benutzers lesen | gesperrt | gesperrt | offen; gesperrt erst mit einschränkenden SIDs, dann startet .NET nicht |
       | Netzwerk | gesperrt (`WSAEACCES`, Loopback verworfen) | gesperrt, schon das Anlegen eines Sockets scheitert | offen |
       | Registry des Benutzers | in Teilen lesbar | gesperrt | offen |
       | Schreiben | nur eigener Profilordner | nur eigener Profilordner | nur Orte mit niedriger Integrität |
       | Windows 10 1809 | ja (ab Windows 8) | ja (ab 1703), hier nicht prüfbar | ja |
       | Startet .NET | ja | ja, mit dem Pfad der Laufzeit in der Umgebung | ja, solange fast alles lesbar bleibt |
       | Bis `Main` | 95–200 ms | 75–135 ms | 80–120 ms (gemessen ohne jede Einschränkung) |
       | Aufwand | Profil, Leserecht auf den Programmordner | wie links, dazu ein Startattribut | Token umschalten wie Chromium |
       | Testbar | mit jedem Programm aus `System32` | wie links | wie links |

     - **Entscheidung:** LPAC ohne jede Fähigkeit. Startet er auf einer Windows-Version nicht, gilt der normale AppContainer ohne
       Fähigkeiten, nie ein ungeschützter Weg. Dazu ein Job Object (Speichergrenze, höchstens ein Prozess, Ende mit dem Programm,
       keine Zwischenablage, keine fremden Fenster), das Verbot von Kindprozessen, ein eigener unsichtbarer Desktop und Prozess-Mitigations (DEP,
       ASLR, Heap-Abbruch, strenge Handle-Prüfung, keine Erweiterungspunkte, keine DLLs vom Netz). Verworfen: das eingeschränkte Token
       (schützt weder Dateien noch Netz).
     - **Ein Prozess je Quelldokument.** Kriterien: Eine Datei soll keine andere lesen können, ein Absturz soll nur einen Tab treffen, die
       Speichergrenze soll je Datei gelten. Alles drei leistet ein gemeinsamer Prozess nicht. Preis: rund 14 MB privater Speicher und
       100–200 ms Start je Dokument; beides ist vertretbar. Nebeneffekt: Dokumente rendern nebeneinander, weil die
       PDFium-Sperre nur noch je Prozess gilt. Aus Bildern erzeugte Seiten sind eigene Daten und bekommen keinen Prozess.
     - **Restrisiken:** Der Prozess kann lesen, was Windows allen App-Containern erlaubt (Windows- und Programmordner), hat
       aber keinen Weg, es weiterzugeben. GDI bleibt erreichbar, weil PDFium darüber nicht eingebettete Schriften findet; eine Sperre
       (`Win32k`) änderte das Schriftbild. Die .NET-Laufzeit braucht ausführbaren Speicher, „kein dynamischer Code“ ist
       daher nicht möglich. Bis Teil 2 öffnen Speichern, Extrahieren, Ziehen und Drucken die Datei weiterhin im Programm (seit
       Entscheidung 171 nur noch Drucken, seit Entscheidung 176 nichts mehr).

165. **Worker und Protokoll (Phase W2).** Neues Projekt `src/PdfViewer.Worker` (`PdfViewer.Worker.exe`, ohne WPF, ohne weitere Pakete). Es
     bedient genau ein Dokument.
     - **Übertragung:** zwei anonyme Pipes, die nur der eigene Worker erbt; sie haben keinen Namen, niemand sonst kann sich
       verbinden. Jede Nachricht hat Länge, Art und Auftragsnummer, danach feste Felder in Little Endian. Keine Typnamen, keine
       Objektgraphen, kein JSON. Verworfen: benannte Pipe (Zugriffsliste nötig), COM und RPC (viel mehr Angriffsfläche).
     - **Datei und Kacheln** liegen in gemeinsamem Speicher ohne Namen. Der Worker bekommt für die Datei nur ein Lese-Handle; so liegt sie
       weiterhin einmal im Speicher (Entscheidung 110), und er kann nicht ändern, was das Programm später speichert. Dafür trägt der Speicher
       eine leere Zugriffsliste; ohne sie könnte er sein Handle zum Schreiben hochstufen. Kacheln schreibt er in
       einen Puffer, dessen Größe und Aufteilung das Programm selbst bestimmt. Das WPF-Bild entsteht ohne Zwischenkopie daraus.
     - **Der Worker gilt als nicht vertrauenswürdig.** `WorkerResponse` (Core) prüft jede Antwort gegen das, was das Programm selbst
       weiß: Länge vor dem Reservieren von Speicher, Anzahl, Seitenindex, Seitenmaße, Koordinaten (endlich, höchstens 10⁹ pt), Aufzählungen,
       Rechtecke, Verschachtelung des Inhaltsverzeichnisses, überzählige Bytes. Jeder Verstoß beendet den Worker. Er schickt nie
       Fehlertexte, nur eine Fehlerart; Links gehen durch `LinkPolicy` wie bisher. Werte, die eine beschädigte Datei liefert (keine Zahl, zu
       groß), macht schon der Worker unschädlich, damit solche Dateien weiter aufgehen.
     - **Reihenfolge:** sichtbare Kacheln, dann Text und Links, dann Miniaturen, zuletzt der Suchindex (`PendingWork`). Ein Abbruch entfernt
       wartende Aufträge sofort; laufende enden, wo PDFium es zulässt (Text). Formularfelder werden Seite für Seite gelesen, damit
       dazwischen Kacheln entstehen.
     - **Zeitlimits** (`WorkerWatchdog`): 60 s für den Start, 180 s fürs Öffnen, sonst 60 s ohne irgendeine Antwort, während etwas wartet.
       Gezählt wird ab der letzten Antwort, weil der Worker Aufträge nacheinander abarbeitet; Standby des Rechners zählt nicht mit.
     - **Tests** (`SandboxProtocolTests`): jede Nachricht hin und zurück, an jeder Stelle abgeschnitten, 48.000 veränderte und zufällige
       Nachrichten. Dabei gefunden und behoben: `LinkPolicy` warf bei Hostnamen mit unzulässigen Unicode-Zeichen eine Ausnahme; eine solche
       Adresse in einer PDF ließ bisher alle Links ihrer Seite ausfallen.

166. **Rechte des Workers (Phase W3).** Alles gilt, bevor seine erste Anweisung läuft (`SandboxedProcess`): LPAC ohne Fähigkeiten, Job Object,
     Verbot von Kindprozessen, eigener Desktop, Mitigations, genau zwei geerbte Handles, eine eigene kleine Umgebung und eine Zugriffsliste,
     mit der auch andere Worker den Prozess nicht öffnen können.
     - **Speicher:** halber Arbeitsspeicher des Rechners, mindestens 1 GB, höchstens 4 GB je Worker. Datei und Kacheln zählen nicht mit.
     - **Leserecht auf die Programmdateien:** Ein App-Container liest nur, was ihn nennt. Liegt das Programm im Benutzerprofil (Setup,
       entpacktes ZIP), bekommen beim ersten Start die acht Dateien des Workers einen Eintrag „Lesen und Ausführen“ für genau diesen Container.
       Der Ordner selbst nicht: Wer das ZIP direkt in „Downloads“ entpackt, gäbe sonst alles darin frei. Darf das Programm die Rechte
       nicht ändern (Ordner eines Administrators, Netzlaufwerk), kopiert es die Dateien nach
       `%LOCALAPPDATA%\PdfViewer\Worker`. Unter „Programme“ ist nichts nötig. Verworfen: immer kopieren (doppelte Dateien, zweiter
       Stand nach Updates).
     - **Profil:** Windows verlangt einmal je Benutzer ein registriertes Container-Profil (leerer Ordner in `%LOCALAPPDATA%\Packages`). Die
       Deinstallation entfernt Profil und Kopien.
     - **Passwörter** gehen nur durch die Pipe, nie über Befehlszeile oder Umgebung. Beide Seiten überschreiben ihre Puffer nach
       Gebrauch; der Worker bekommt nur die Byte-Formen und behält keine. Nicht überschreibbar bleiben der Puffer der Pipe im Kernel und
       der .NET-String im Programm (Entscheidung 133).
     - **Kein stiller Rückfall:** Startet der Worker nicht, erscheint eine Meldung mit Ursache und Abhilfe, und die Datei wird nicht geöffnet.
       Der einzige Ersatz ist der normale App-Container statt LPAC, auch er ohne Netz und Benutzerdateien; das steht als Warnung im Log.
     - **LPAC und Abstürze:** Nach einem Absturz wartete der Prozess über eine Minute auf Dienste von Windows, die er nicht erreicht
       (Ereignisprotokoll, Fehlerberichterstattung). Das Protokoll ist abgeschaltet, und die Fehlerausgabe liegt auf der Antwort-Pipe: Der erste
       Text der Laufzeit („Fatal error“) meldet den Absturz sofort. Fehlerberichte mit Teilen des Dokuments entstehen so auch nicht.
     - **Tests** (`SandboxRightsTests`): `cmd`, `curl` und `reg` von Windows laufen in derselben Sandbox und scheitern an Benutzerdateien,
       Schreiben, Registry, Netz und Kindprozessen, jeweils mit Gegenprobe. Der ausgelieferte Worker braucht dafür keinen Prüfcode.

167. **Lesende Funktionen im Worker (Phase W4).** `ISourceDocument` ist jetzt die Sicht des Programms auf ein Quelldokument. Dateien des
     Benutzers sind ein `SandboxedDocument` (Worker), `PdfiumDocument` ist PDFium im eigenen Prozess: im Worker, für Seiten aus Bildern und in
     Tests.
     - **Über den Worker laufen:** Öffnen (auch mit Passwort und nach dem Speichern), Seitenmaße, Kacheln, Miniaturen, Druckvorschau, Text mit
       Zeichenpositionen, Suchindex, OCR-Vorlage, Inhaltsverzeichnis, Links und ihre Ziele, Formularfelder, übernommene Annotationen und die
       Prüfung des Besitzer-Passworts.
     - **Formulare:** Das Programm liest die Felder und gibt sie dem Worker zurück, weil er sie zum Setzen von Werten braucht. Ungespeicherte
       Werte reisen vor dem Kachelauftrag durch dieselbe Pipe; so zeigt eine Kachel genau den Stand, für den sie angefordert wurde, auch
       nach Rückgängig. Drehen, Umsortieren und Einfügen betreffen nur die Seitenliste und bleiben unverändert.
     - **Außerhalb des Workers bleibt nur die Logik auf geprüften Daten:** Textlayout, Paragrafenzeichen, Markierungen, OCR.
     - **Ausnahmen, in denen PDFium im Programm noch eine fremde Datei öffnet** (Teil 2; seit Entscheidung 176 gibt es
       keine mehr), jeweils nur für die Dauer des Vorgangs und aus
       demselben gemeinsamen Speicher:
       1. Speichern und Speichern unter (auch mit und ohne Passwortschutz),
       2. Seiten extrahieren und Seiten in den Explorer ziehen,
       3. Zusammensetzen der Druckdatei und das Drucken selbst,
       4. Prüfen einer gerade verschlüsselten Datei.
     - **Keine Ausnahme, weil nichts Fremdes gelesen wird:** aus Bildern erzeugte Seiten (nur vom Programm geschriebene Pixel) und die
       eingebaute Schrift für Textfelder. Die Diagnosemodi `--selftest` und `--searchbench` des Debug-Builds messen PDFium selbst und öffnen
       ihre Datei direkt.
     - **Tests** (`SandboxedDocumentTests`, `SandboxSessionTests`): für zwölf Beispiele und bearbeitete Dokumente sind Pixel, Zeichen,
       Boxen, Links, Gliederung, Felder und gespeicherte Dateien gleich wie beim bisherigen Weg; beim Lesen öffnet das Programm selbst
       kein natives Dokument. Tests, die den Worker brauchen, tragen `TestRequirement.Sandbox`.

168. **Absturz und Lebenszyklus des Workers (Phase W5).** Was nach einem Ausfall geschieht, entscheidet `WorkerRestartPolicy` (Core).
     - **Ausfallarten:** abgestürzt, hängt (Zeitlimit), Speichergrenze erreicht, ungültige Antwort, Start gescheitert. Ins Log kommt nur
       die Art, nie Name, Inhalt oder Fehlertext des Workers.
     - **Ein automatischer Neustart:** Beim ersten Ausfall übernimmt ein neuer Worker unbemerkt und wiederholt die wartenden Aufträge; er
       bekommt dieselben Bytes aus dem gemeinsamen Speicher, nicht die womöglich geänderte Datei. Danach zeigt der Tab die Ursache
       mit „Neu laden“. Erst „Neu laden“ erlaubt wieder einen automatischen Neustart. Nach einer ungültigen Antwort gibt es keinen: Eine
       Datei, die den Worker übernimmt, bekommt ungefragt keinen zweiten Versuch.
     - **Änderungen bleiben erhalten,** weil Seitenliste, Annotationen, Formularwerte und Rückgängig im Programm liegen. Der Suchindex
       wartet und macht nach „Neu laden“ weiter. Eine Seite, deren Annotationen noch unbekannt sind, lässt sich in dieser Zeit nicht
       bearbeiten; sonst gingen vorhandene Markierungen beim Speichern verloren.
     - **Schreiben nach einem Absturz** (seit Entscheidung 171 nur noch beim Drucken, seit Entscheidung 176 gar nicht mehr): Bis Teil 2 öffnet das Programm die Datei zum Speichern, Extrahieren und Drucken selbst. Hat sie schon einen
       Worker beendet, fragt es deshalb vorher (Vorgabe „Nein“). Seiten in den Explorer ziehen geht dann nicht, weil beim Ziehen keine Frage möglich ist.
     - **Ende:** Der Worker gehört zum Dokument, nicht zum Fenster; Herausziehen und Andocken ändern an ihm nichts. Beim Schließen des
       Tabs wird er sofort beendet, mit dem Programm auch dann, wenn dieses selbst abstürzt (Job Object). Eine zweite Instanz, die nur
       ihre Dateien übergibt, startet keinen.
     - **Vorbereiteter Worker:** Einer startet mit dem Programm und gehört dem ersten geöffneten Dokument; das spart dort rund 50 ms.
       Weitere laufen nicht auf Vorrat, damit nach dem Schließen des letzten Tabs keiner übrig ist.
     - **Tests** (`SandboxLifecycleTests`, `SandboxCrashTests`, UI-Szenario „worker“): Worker abschießen, anhalten, bei der Arbeit schließen, echter
       Zugriffsfehler in PDFium, 50-mal öffnen und schließen ohne übrige Prozesse, Handles oder Speicher.

169. **Auslieferung, Tests und Messung der Abschottung (Phase W6).**
     - **Build und Release:** Das App-Projekt verweist auf `PdfViewer.Worker`; dadurch liegt der Worker nach jedem Build und jeder Veröffentlichung neben
       `PdfViewer.exe`. Der Workflow „Release“ und `Test-ReleasePackage.ps1` verlangen seine Dateien, dieselbe Version und dass er startet. Neue
       Abhängigkeiten gibt es nicht; das .NET-Startprogramm steckt jetzt in zwei EXE (Lizenzhinweise ergänzt).
     - **CI:** Tests mit Worker tragen `TestRequirement.Sandbox` und werden mit Grund übersprungen, wo Windows ihn nicht startet. Die Protokolltests
       im Core laufen überall.
     - **Gemessen** auf dem Entwicklungsrechner (`--sandboxbench`, Release, Windows 11, PDFium vorher im Programm gegen Worker):

       | | vorher | nachher | Vorgabe |
       |---|---|---|---|
       | Öffnen bis zur ersten Kachel (`sample-500.pdf`) | 9 ms | 87 ms, erstes Dokument 36 ms | höchstens +300 ms |
       | Kachel 256 px (fünf Beispiele) | 0,21–2,97 ms | 0,22–3,00 ms (−6 bis +11 %) | höchstens +20 % |
       | Kachel 512 px | 0,45–4,31 ms | 0,34–4,05 ms (−27 bis −5 %) | höchstens +20 % |
       | Seitentext | 1,96 ms | 2,68 ms (+36 %) | – |
       | 30 Dateien auf einmal | 0,1 s | 1,6 s | – |
       | Tabwechsel, UI-Zeit im Mittel | 8,4 ms | 7,3 ms | 16 ms |

       Der Seitentext kostet rund 0,7 ms mehr je Seite (Übertragen und Prüfen); der Suchindex braucht für 500 Seiten etwa 0,3 s länger.
     - **Messfalle:** Im Testläufer schien der Worker 25–40 % langsamer. Ursache war nicht die Abschottung: .NET markiert eigene EXE seit Version 9 für
       Hardware-Schattenstapel (CET), den Testläufer nicht, und PDFium zeichnet mit ihnen langsamer (nachgemessen: dasselbe Programm ohne die
       Markierung 0,79 statt 1,08 ms je Kachel). `PdfViewer.exe` lief seit der Umstellung auf .NET 10 damit. Gemessen wird deshalb nur im Programm selbst. Der Schutz bleibt in beiden Programmen eingeschaltet.
     - **Verworfen:** Kacheln aus dem gemeinsamen Speicher erst umkopieren (bei großen Kacheln langsamer), zwei PDFium-Threads im Worker (langsamer).
     - **Offen:** Die Installation über das Setup und der Start von einem Netzlaufwerk sind nur von Hand zu prüfen (Liste
       „Manuelle Prüfung: Abschottung“).

170. **Windows 11 als Voraussetzung.** Bisher galten Windows 10 ab 1809 und Windows 11, ab jetzt gilt Windows 11 (x64).
     - **Grund:** Microsoft unterstützt Windows 10 seit dem 14. Oktober 2025 nicht mehr (nur noch mit bezahlten Sicherheitsupdates). Die
       Abschottung (Entscheidungen 164–169) ist nur unter Windows 11 und Windows Server 2025 (CI) geprüft; ob der Worker unter Windows 10 als LPAC
       startet, hängt von der Version ab und wurde nie gemessen. Ein Programm, das PDFs aus dem Netz liest, soll auf einem System laufen, das
       noch Sicherheitsupdates bekommt.
     - **Was sich ändert:** Dokumentation und Prüfung. Getestet, gemessen und von Hand geprüft wird nur unter Windows 11; Fehler, die nur unter
       Windows 10 auftreten, werden nicht mehr behoben.
     - **Was bleibt:** Das Programm sperrt Windows 10 nicht. Setup, `SupportedOSPlatformVersion` (10.0.17763.0) und die Zielplattform
       `net10.0-windows10.0.19041.0` (Windows-SDK-Projektion für die OCR, Entscheidung 33) bleiben, ebenso die Rückfälle im Code (Segoe MDL2
       Assets statt Segoe Fluent Icons, Attribut 19 der Titelleiste, normaler App-Container statt LPAC). Sie kosten nichts und werden nicht
       entfernt, aber auch nicht mehr geprüft.
     - **Verworfen:** eine Sperre im Setup oder beim Start. Sie nähme Benutzern, bei denen das Programm heute läuft, ohne Not den Zugang; sie
       bleibt möglich, falls Windows 10 später Probleme macht.

171. **Schreiben im Worker (Phase X, Teil 2a).** Alles, was Seiten fremder Dateien zu einer neuen Datei zusammensetzt, läuft in einem
     eigenen, kurzlebigen Worker: Speichern, Speichern unter, Extrahieren, Ziehen in den Explorer, das Setzen und Entfernen des
     Passwortschutzes und das Zusammensetzen der Druckdatei.
     - **Bestandsaufnahme.** Im Programm riefen bisher PDFium für fremde Dateien auf: `PdfiumAssembler` mit `PdfiumFlattener`,
       `PdfiumAnnotations.Replace` und `PdfiumStreamWriter` (alle oben genannten Wege), die Prüfung in `DocumentSaver.Protect` und
       `PdfiumPrintDocument`. Löschen, Drehen, Umsortieren und Einfügen ändern nur die Seitenliste (`PageListModel`) und brauchen erst beim
       Schreiben PDFium; eingefügte PDFs las schon Teil 1 im Worker.
     - **Aufteilung.** Im Programm bleiben die Entscheidungen (Formular erhalten oder einbrennen, ganze Datei oder Import), alle Dateizugriffe
       (`AtomicFileWriter`, `AppTempFolder`) und die Verschlüsselung (Entscheidung 172). Im Worker läuft `PageAssembly`, der unveränderte
       PDFium-Teil. Das Programm schickt je Quelle ein Lese-Handle auf den gemeinsamen Speicher, die Passwort-Bytes, Formularfelder
       und geänderte Werte, dann die Annotationen und die Seitenliste.
     - **Ein Worker je Vorgang, nicht der des Tabs.** Ein Dokument mit eingefügten PDFs braucht beim Schreiben alle Quellen in einem Prozess; die
       Leseprozesse kennen je nur eine. Der eigene Prozess hält sie getrennt, und ein Absturz beim Speichern lässt die Anzeige
       unberührt. Restrisiko: In einem Dokument aus mehreren Dateien kann eine präparierte die Seiten der anderen in der neuen Datei
       verändern. Nach außen kommt sie auch dort nicht.
     - **Das Ergebnis** kommt in Stücken von höchstens 64 KB durch die Pipe und geht gleich in die temporäre Datei. `OutputGuard` (Core) verlangt
       Anfang und Ende einer PDF und eine Obergrenze (512 MB plus das Zwanzigfache der Quellen, höchstens 8 GB), damit ein übernommener
       Worker nicht die Platte füllt. Danach öffnet `SandboxedDocument.OpenWritten` die temporäre Datei in einem weiteren Worker: gleiche
       Seitenzahl, mit Passwort nur mit Passwort. Erst dann ersetzt sie das Ziel. Beim Speichern zeigt dieser Worker danach das
       Dokument, die Prüfung kostet dort also nichts. Beim Ziehen wird nur bei geschützten Dokumenten so geprüft, weil das Fenster wartet.
     - **Fehler:** kein zweiter Versuch von selbst und kein anderer Weg. Es gibt eine Meldung mit der Ursache (`WritingFailedException`), Ziel,
       Änderungen, Rückgängig und Tab bleiben, und der Vorgang lässt sich wiederholen. „Abbrechen“ beendet den Worker sofort. Die Rückfrage
       nach einem Absturz (Entscheidung 168) entfällt außer beim Drucken; Ziehen geht auch danach. Unbekannte Formularfelder verhindern das
       Schreiben weiterhin, sonst gingen sie verloren.
     - **Grenzen:** Speicher wie beim Lesen, für große Quellen bis zum Doppelten ihrer Größe mehr, weil PDFium die Seiten kopiert
       (`WorkerMemory.LimitForWriting`). Zeit: 300 s ohne Lebenszeichen; jedes Stück und jeder Fortschritt zählt. Ziehen: 30 s insgesamt.
     - **PDFium im Programm** bleibt für Seiten aus Bildern und die eingebaute Schrift der Textfelder. Beides sind eigene Daten. Besteht ein Dokument
       nur aus solchen Seiten, setzt es das Programm selbst zusammen. Ein `SandboxedDocument` lässt sich im Programm gar nicht mehr öffnen; ein
       Test durchsucht den Quelltext danach, ein anderer zählt jeden Aufruf (`PdfiumPasswords.LoadCount`). Bilder dekodiert
       weiterhin Windows (WIC) im Programm; dieses Restrisiko besteht, begrenzt durch die Prüfung vor dem Dekodieren (Entscheidungen 108, 109).
     - **Verworfen:** Schreiben im Leseprozess des Tabs (andere Quellen kämen zur Datei, ein Absturz träfe die Anzeige), das Ergebnis in
       gemeinsamem Speicher (seine Größe ist vorher unbekannt), ein vorgehaltener Schreib-Worker (14 MB je Fenster für 90 ms).

172. **Verschlüsselung im Programm, Prüfung im Worker (Phase X).** Die eigene AES-256-Umsetzung bleibt im Programm.
     - **Grund:** Sie ist verwalteter Code ohne Zeigerzugriffe. Im Worker könnte eine präparierte Datei, die ihn übernommen hat, die Datei
       unverschlüsselt oder mit anderem Schlüssel zurückgeben und bekäme ein neu gesetztes Passwort zu sehen. So sieht der Schreib-Worker nur die
       Passwörter, mit denen seine Quellen aufgehen.
     - **Folge:** `PdfEncryptor` liest jetzt Bytes, denen nicht zu trauen ist. Dabei gefunden und behoben: Eine Objektnummer nahe zwei Milliarden hätte
       eine Tabelle dieser Länge erzeugt, ineinander liegende Streams quadratisch viel Speicher belegt, übergroße Zahlen eine andere
       Ausnahme als `PdfSyntaxException` geworfen. 20.000 veränderte Dateien führen im Test nur noch zu Erfolg oder dieser Ausnahme.
     - **Passwörter** gehen wie in Entscheidung 166 nur durch die Pipe, je Quelle unmittelbar vor dem Senden erzeugt und danach überschrieben;
       im Worker nach dem Zusammensetzen. `ProtectionPolicy` ist unverändert.

173. **Tests und Messung des Schreibens (Phase X, Teil 2a).**
     - **Gleichwertig:** acht Fälle (ganze Datei, umsortiert mit Lesezeichen, Formular erhalten und eingebrannt, Teilmenge, geschützt, mehrere
       Quellen mit Bild) im Worker und mit PDFium im Testprozess geschrieben: Pixel, Text, Links, Annotationen, Felder sind gleich (`SandboxWritingTests`).
     - **Ausfälle:** Worker vorher, mitten im Schreiben beendet, angehalten, mit falschen Bytes und falschem Fortschritt, nicht startbar,
       Ziel nicht beschreibbar, Abbruch: Original unverändert, nichts bleibt liegen, Wiederholen klappt. 50 Speichervorgänge ohne
       übrige Prozesse, Handles oder Speicher.
     - **Präparierte Dateien** erzeugt `New-SamplePdfs.ps1 -Hostile` (acht Stück, nicht eingecheckt). Eine, deren Inhalt sich selbst zeichnet, füllte
       beim Speichern jede Speichergrenze; vorher hätte das das Programm getroffen. Seit Build 8244 erkennt PDFium das selbst (Entscheidung 193).
     - **Gemessen** wie in Entscheidung 169 (`--sandboxbench`, Debug-Build; Speichern samt Prüfung und Wiederöffnen):

       | | vorher | nachher |
       |---|---|---|
       | 100 von 500 Seiten | 86 ms | 179 ms |
       | 500 Seiten | 106 ms | 193 ms |
       | eine Seite, 120 MB | 823 ms | 1079 ms |

       Vorgabe: höchstens 300 ms länger. Fast alles davon ist der Start des Prozesses; ein Prozentwert wäre bei so kurzen Zeiten nicht einzuhalten.
     - **Offen (Teil 2b, inzwischen erledigt, Entscheidungen 174–177):** das Drucken. PDFium zeichnet dabei Vektoren direkt auf den Drucker
       (Entscheidung 51), das kann ein Worker nicht.

174. **Drucken aus dem Worker: Prototyp und Entscheidung (Phase Y, Teil 2b).** Ein Worker erreicht keinen Drucker. Er zeichnet die Seite deshalb
     in eine EMF im Speicher, und das Programm gibt sie auf dem Drucker aus. Der Weg trägt; Vektoren bleiben Vektoren.
     - **Maßstab ohne Drucker:** Die EMF hat den unsichtbaren Desktop des Workers als Bezug (1920 × 1080 Pixel). Setzt man ihre Einheiten auf die
       Druckerpixel (`MM_ANISOTROPIC`, Fenstergröße = bedruckbarer Bereich), zeichnet PDFium in voller Druckerauflösung und
       beschneidet auf das Blatt. Die Kacheln der bisherigen EMF-Tests (Entscheidung 53) sind nicht nötig. Rechte des Workers und
       nicht eingebettete Schriften sind unverändert: Beides ging schon beim Anzeigen durch dieselbe Sandbox.
     - **Windows spielt die EMF nicht ab.** Sie gilt als präpariert. `PageRecording` (Core) liest sie Satz für Satz nach einer Positivliste, und
       `RecordingPlayer` (Programm) ruft für jeden Satz genau eine GDI-Funktion auf dem Drucker auf. Das sind dieselben Aufrufe, die PDFium
       dort bisher selbst machte. Damit entfällt auch die Abweichung bei Clip-Regionen aus Entscheidung 53, die beim Abspielen durch
       Windows entsteht.
     - **Positivliste** (25 Satzarten, dazu Kopf, Einheiten und Ende), aus dem Quelltext von PDFium 8100 abgeleitet: Pfade (Linien, Kurven, Füllen, Umranden,
       Verbreitern), Clip als Rechteck oder Pfad (nur verkleinernd), einfarbige Pinsel und Stifte, Zustand sichern und wiederherstellen,
       gefüllte Rechtecke, unkomprimierte Bitmaps mit 1, 8, 24 oder 32 Bit. Alles andere wird abgelehnt: Escape-Sätze, Kommentare (EMF+), Text und
       Schriften, Regionen, Transformationen, Farbprofile, JPEG und PNG.
     - **Geprüft wird** vor dem ersten Aufruf die ganze Seite: Kopf, Gesamtgröße und Zahl der Sätze, jede Satzlänge genau, Einheiten, Nummern der
       Stifte und Pinsel (nur vorhandene, nie ein benutzter gelöscht), Reihenfolge der Pfade, Tiefe der gesicherten Zustände, bei Bitmaps Maße, Offsets und
       Länge gegeneinander. Koordinaten jenseits von 27 Bit werden begrenzt. Obergrenze je Seite: 256 MB und zwei volle Seitenbilder, höchstens 1 GB.
     - **Ohne GDI+.** Gestrichelte und halbtransparente Pfade zeichnet PDFium über GDI+, das in einer EMF mit der Auflösung des Bildschirms
       rechnet, Regionen in Gerätepunkten schreibt und Transparenz mit einem 8 × 8-Muster annähert. PDFium hat einen Weg ohne GDI+: gestrichelte
       GDI-Stifte und fertig gemischte Bitmaps. Einen Schalter dafür gibt es nicht. Der Druck-Worker nimmt seinem Thread deshalb für die Dauer von
       `FPDF_InitLibrary` alle Rechte (`ImpersonateAnonymousToken`); PDFium findet GDI+ dann nicht. Gelänge das auf einem künftigen Windows nicht, würden
       Seiten mit solchen Pfaden als Bild gedruckt, nie falsch. Der Druck-Worker prüft seine EMF selbst mit derselben Klasse; so
       wird eine solche Seite als Bild gedruckt, statt die Datei für präpariert zu halten.
     - **Verglichen** über „Microsoft Print to PDF“ (600 dpi), alter und neuer Weg, ganze Seiten bei 150 dpi:

       | Seite | Abweichung |
       |---|---|
       | Text, Striche, Textfelder, Formular (eingebrannt), gedreht, vier je Blatt, Scan, Clip-Pfade, gedrehte Bilder | keine, jedes Byte gleich |
       | „Als Bild“, farbig und grau | keine |
       | Textmarker | im Mittel 0,01 von 255 (nur Kanten) |
       | halbtransparente Flächen und Linien | im Mittel 0,05 von 255 (nur Kanten) |
       | gestrichelte Linien | im Mittel 0,14 von 255 (Lage der Striche an Ecken) |

     - **Größe:** Formularseite 90 KB, dichte Textseite 1,8–3 MB, eine Seite mit Mischmodus im Inhalt 136 MB, weil PDFium sie dann auch bisher
       ganz als Bild ausgibt (Entscheidung 51). Der Spooler bekommt sonst dieselben Aufrufe wie vorher, also gleich viele Daten.
     - **Zeit:** acht dichte Seiten 11,0 s vorher, 12,4 s nachher (+13 %, Debug-Build); leichte Seiten gleich. Messung mit 100 Seiten in Entscheidung 177.
     - **Strichelung zeichnet das Programm selbst** (`DashingTarget`, Core). Beim Vergleich fiel auf, dass der Treiber „Microsoft Print to PDF“ von einem gestrichelten
       Windows-Stift nur den ersten Strich und die erste Lücke behält: Aus Strich-Punkt-Linien wurden einfache Striche. Jetzt werden
       gestrichelte Pfade in einzelne Striche zerlegt, bevor der Drucker sie sieht (Kurven auf ein Viertel Pixel genau, Teile weit
       außerhalb der Seite übersprungen). Mehr als 16 Strichlängen kennt Windows nicht; eine solche Seite (und jede andere, deren Aufzeichnung der
       Worker selbst nicht bestehen ließe) rendert derselbe Worker in Bändern als Bild.
     - **Unterschiede:** Ein Strichmuster beginnt immer am Anfang der Linie (PDFs dürfen es versetzen) und läuft an Ecken etwas anders weiter. Textmarker und
       andere transparente Bereiche haben jetzt die volle Auflösung des Druckers statt höchstens 300 dpi: PDFium hält die EMF für ein Gerät mit
       Bildschirmauflösung und verkleinert nicht. Das ist schärfer, braucht für diese Bereiche bei 600 dpi aber die vierfache Datenmenge.
     - **Verworfen:** die EMF mit `PlayEnhMetaFile` abspielen (Windows müsste eine präparierte Datei lesen, Clip-Abweichung), GDI+-Sätze zulassen (Auflösung,
       viel größere Positivliste), nur noch Bitmaps drucken (133 MB je Seite, Entscheidung 51), Drucken als dauerhafte Ausnahme.
     - **Tests** (`PageRecordingTests`): jede erlaubte Satzart, jede unbekannte, jede Zahl einer Bitmap und eines Stifts einzeln verfälscht, an jeder
       Stelle abgeschnitten, 60.000 veränderte und 2.000 zufällige Aufzeichnungen; Strichmuster auf Geraden, Ecken, Kurven und weit außerhalb der Seite.

175. **Der Druck-Worker (Phase Y2).** Jeder Druckauftrag bekommt einen eigenen Worker mit denselben Rechten wie jeder andere (Entscheidung 166). Er setzt
     die Seiten zusammen, behält sie im Speicher und zeichnet sie einzeln auf Anforderung.
     - **Keine Druckdatei mehr.** Die temporäre Druck-PDF (Entscheidung 52) und ihr Einmal-Passwort (Entscheidung 115) entfallen: Zusammensetzen
       und Zeichnen laufen im selben Prozess, also muss dazwischen nichts auf die Platte. Damit liegt beim Drucken auch von geschützten
       Dokumenten nichts mehr im Temp-Ordner, auch nicht verschlüsselt. PDFium liest die Seiten wie bisher blockweise, jetzt aus dem Speicher des Workers
       (`MemoryFile`, Blöcke von 1 MB, kein Umkopieren beim Wachsen). Die Quelldateien gibt er nach dem Zusammensetzen frei.
     - **Speicher**, gemessen als Spitze des Workers: 500 Textseiten 11 MB nach dem Zusammensetzen und 29 MB beim Zeichnen, 500 Scanseiten 9 und
       188 MB, eine Seite voller Transparenz bei 600 dpi 549 MB. Die Grenze ist dieselbe wie beim Schreiben (Entscheidung 171), mindestens 1 GB.
     - **Nachrichten** (`PrintMessages`, Core; Protokoll 3): `PreparePrint` (wie `Assemble`, Antwort: Seitenzahl), `PrintPage` (die geprüfte Aufzeichnung aus
       Entscheidung 174 in Stücken von 64 KB) und `PrintBand` (Zeilen einer Seite in gemeinsamen Speicher). Platz, Größe, Clip, Drehung und
       Aufteilung der Bänder bestimmt das Programm; der Worker erfährt nichts über den Drucker außer der Größe des bedruckbaren Bereichs.
     - **Bänder** druckt das Programm direkt aus dem gemeinsamen Speicher. Der Worker könnte die Pixel dabei noch ändern, aber nichts sonst: Kopf und
       Größe des Bilds stammen vom Programm.
     - **Zeitlimit:** 180 s je Seite oder Band ohne Antwort, 300 s fürs Zusammensetzen. Gezählt wird nur, während der Worker etwas zu tun hat; wartet der
       Auftrag auf den Druckertreiber, läuft keine Frist.
     - **Tests** (`SandboxPrintTests` in beiden Projekten): Nachrichten hin und zurück, abgeschnitten, 18.000-mal verändert; Bänder gleich den Pixeln von PDFium im
       Testprozess; Aufzeichnungen in ein Bitmap gezeichnet; Auflösung; GDI+ nicht geladen; Dokument während des Drucks geschlossen.
     - **Verworfen:** Seiten schon im Voraus zeichnen lassen (spart höchstens die 5–9 % aus Entscheidung 177, braucht aber zwei Seiten im Speicher), die Aufzeichnung in gemeinsamem
       Speicher (müsste vor der Prüfung ohnehin kopiert werden, sonst ließe sie sich nach der Prüfung ändern).

176. **Druckweg umgestellt, alter Weg entfernt (Phasen Y3 und Y4).** `PrintJob` bezieht jede Seite vom Worker. Plan, Platzierung, Kopien, Duplex, mehrere
     Seiten je Blatt, Graustufen, „Anmerkungen mitdrucken“ und der Spooler-Teil (Entscheidung 56) sind unverändert.
     - **Reihenfolge je Seite:** ganz empfangen, ganz geprüft, dann auf den Drucker. Vom Beginn der Übertragung bis zum Ende der Prüfung erreicht nichts den Treiber.
     - **Fehler:** Endet der Worker, hängt er oder schickt er Ungültiges, setzt der Auftrag wie bisher `Cancel` (`AbortDoc`), und es erscheint eine Meldung mit
       der Ursache (`PrintingFailedException`). Kein zweiter Versuch von selbst und kein anderer Weg. Das Dokument und sein eigener Leseprozess
       merken davon nichts; erneutes Drucken ist sofort möglich. „Abbrechen“ beendet den Worker auf der Stelle, auch mitten in einer Seite.
     - **Entfernt:** `PdfiumPrintDocument`, die Druck-PDF mit `PrintTempFile` und die Rückfrage nach einem Absturz (Entscheidung 168); drucken geht dann
       ohne Frage. Die Sperre bei unbekannten Formularfeldern bleibt. Der alte Weg lebt nur im Testprojekt weiter (`DirectPrintDocument`), als Maßstab.
     - **PDFium im Programm** bleibt damit nur für Seiten aus Bildern und die eingebaute Schrift der Textfelder. Auch Dokumente nur aus Bildern druckt der
       Worker. Ein Test durchsucht den Quelltext nach jedem anderen Aufruf, auch nach dem Abspielen von Metafiles.
     - **Log:** Die Warnung über einen abgebrochenen Auftrag nennt nur noch die Zahl der Seiten und die Fehlerart, nicht mehr den Auftragsnamen (er enthält den
       Dateinamen). Ein Test druckt ein geschütztes Dokument mit und ohne Fehler und sucht Name, Pfad, Passwort und Text im Log.

177. **Tests und Messung des Druckens (Phase Y5).**
     - **Gleichwertig:** `PrintJobTests.The_paper_is_the_same_as_before` druckt über „Microsoft Print to PDF“ auf dem alten und dem neuen Weg und vergleicht jedes
       Blatt: Text, Striche, Textfelder, Formularwerte, Hoch- und Querformat gemischt, vier Seiten je Blatt, „Als Bild“ farbig und grau sind byte-gleich;
       Textmarker, Strichmuster und Halbtransparenz weichen nur an Kanten und Ecken ab (Entscheidung 174).
     - **Ausfälle:** Worker vorher und mitten im Auftrag beendet, angehalten, mit falschen Bytes, verändertem Satz, abgeschnittener Seite und falscher Nachrichtenart:
       kein halber Ausdruck, Meldung mit Ursache, Dokument unverändert, Wiederholen klappt. Abbruch eines hängenden Workers; ein Treiber, der länger
       braucht als das Zeitlimit; die präparierten Dateien aus `New-SamplePdfs.ps1 -Hostile`; 50 Aufträge ohne übrige Prozesse, Handles, GDI-Objekte oder Dateien.
     - **UI-Szenario „worker“:** Drucken nach einem Absturz ohne Rückfrage, beendeter Druck-Worker, Wiederholen.
     - **Gemessen** (Release, dichte Textseiten aus `sample-500.pdf`, 600 dpi, „Microsoft Print to PDF“):

       | | vorher | nachher | Vorgabe |
       |---|---|---|---|
       | 100 Seiten | 139,7 s | 146,6 s (+5 %) | höchstens +25 % |
       | 10 Seiten | 13,9 s | 15,1 s (+9 %) | – |
       | Zusammensetzen | 140–170 ms | 115–130 ms | – |

       Fast die ganze Zeit braucht der Druckertreiber.
     - **UI-Thread:** Er macht beim Drucken nur Fortschritt und Anzeige. Im einzelnen Lauf (12 Seiten, dabei dauernd gescrollt) dauerte kein Schritt länger als
       12 ms, „Abbrechen“ 1 ms. In langen UI-Test-Läufen kommen einzelne Schritte von 16 bis 63 ms vor, mit dem alten Druckweg genauso: Das sind ganze
       Zeitscheiben von Windows, in denen Treiber und Tests alle Kerne belegen, keine Arbeit des Programms (Speicherbereinigung: rund 4 ms je
       Durchgang). Nach dem Auftrag schließt WPF das Fortschrittsfenster; das belegt den Thread einmal 110–210 ms, vorher 145–160 ms. Das Beenden des
       Workers hat daran 2 ms Anteil. Der Empfangspuffer gilt für den ganzen Auftrag, damit nicht jede Seite mehrere MB Abfall hinterlässt.
     - **Nachtrag, vor dem Zusammenführen gefunden:** Eine einzelne gestrichelte Linie direkt nach einer gestrichelten Form (Rechteck, Kreis, Kurve) fehlte auf
       dem Papier, weil `DashingTarget` den gezeichneten Pfad noch für offen hielt. Aufgefallen ist es beim Probedruck einer Seite mit Zeichnungen. Jetzt prüfen es
       `PageRecordingTests` (jede Verwendung eines Pfads, danach eine Linie) und die schwierige Seite im Vergleich mit dem alten Weg.
     - **Kein Fehler: Knick an Bandnähten von „Als Bild“.** Öffnet man eine so auf „Microsoft Print to PDF“ gedruckte Datei, springt eine Kreiskante an der Naht zweier
       Bänder um höchstens etwa einen Bildschirmpixel. Das liegt am Ansehen: PDFium rundet jedes Bild auf ganze Pixel, der Sprung wird mit dem Zoom kleiner und ist ab 600 dpi
       nicht mehr messbar. Die Bänder im Ausdruck schließen lückenlos an, die Kante liegt rund 0,02 pt neben der am Stück gerenderten Seite. Der Druckweg vorher
       verhielt sich genauso. `SandboxPrintTests.Bands_fit_together_without_a_step` prüft, dass die Bänder zusammen die ganze Seite ergeben.
     - **Offen:** echte Drucker. Automatisch gedruckt wird nur in eine Datei; Druckbild und Linienmuster auf Papier stehen in der manuellen Liste
       im Abschnitt „Drucken“.

178. **Textfelder mit glatter Schrift (Phase Z1).** Nachgestellt im UI-Szenario „display“: Die Schrift eines Textfelds hatte bei jedem Zoom nur volle oder leere
     Pixel, keinen einzigen Zwischenton. Bei 100 % wirkte sie ausgefranst, herausgezoomt wurden Striche und Abstände ungleichmäßig.
     - **Ursache:** Die Hauptansicht zeichnete alles mit `EdgeMode.Aliased`, damit zwischen den Kacheln keine Nähte entstehen. Text-Boxen sind Vektorpfade
       (Entscheidung 44) in derselben Zeichnung und verloren damit ebenfalls die Kantenglättung. Umbruch und Position waren richtig, die gespeicherte
       und die gedruckte Datei nie betroffen. Miniaturen und Druckvorschau auch nicht: Sie setzen den Modus nicht.
     - **Lösung:** Kinder erben den Modus und können ihn nicht zurücknehmen. Er steht deshalb nicht mehr am `PdfCanvas`, sondern an einzelnen Ebenen
       (`AliasedVisual`): Seiten mit Kacheln und Strichen, darüber die Textfelder mit glatten Kanten, darüber Auswahl und Rahmen. In der Ebene des
       bearbeiteten Textfelds ist nur der Text glatt; Rahmen, Cursor und Markierung bleiben hart (`DrawAliased`).
       `RenderOptions.SetEdgeMode` wirkt nur auf `UIElement` und `DrawingGroup`, bei einem `DrawingVisual` bleibt es ohne Meldung wirkungslos; dort zählt `VisualEdgeMode`.
     - **Geprüft:** 25, 50, 100 und 200 %, während der Eingabe und danach, bei 100 und 150 % Anzeigeskalierung: Zwischentöne vorhanden, Text an derselben Stelle der
       Seite, Seitenkante weiterhin hart. Die Ansicht neben dem Textfeld ist im Vergleich mit dem Stand davor pixelgleich.
     - **Nicht geändert:** Striche des Stifts werden in der Hauptansicht weiterhin ohne Glättung gezeichnet (dieselbe Ursache, nicht Teil dieser Phase).

179. **Miniaturen passen sich der Breite der Seitenleiste an (Phase Z2).** Nachgestellt im UI-Szenario „display“: In der schmalsten Leiste (80 DIP, davon 66 sichtbar)
     blieb eine mittlere Miniatur 144 DIP breit und wurde rechts abgeschnitten, ihr Auswahlrahmen mit; die Seitenzahl stand mittig in der Leiste statt unter dem Bild.
     - **Ursache:** `ThumbnailLayout` bekam immer die feste Breite der gewählten Größe (96, 144, 200 DIP), die Breite der Leiste kam nirgends vor.
     - **Lösung:** `ThumbnailLayout.FitWidth` (Core): die gewählte Größe, höchstens aber der Platz in der Leiste abzüglich 12 DIP je Seite, in ganzen DIP. Die gewählte
       Größe ist damit eine Obergrenze; breiter als eingestellt wird eine Miniatur nie. In der schmalsten Leiste sind es 41 DIP. Höhe, Seitenzahl, Rahmen, Einfügemarke
       und Treffer beim Klicken folgen aus demselben Layout, Hoch- und Querformat behalten ihr Seitenverhältnis.
     - **Kein neues Rendern:** Gerendert und gecacht wird weiter in der gewählten Größe, eine schmale Leiste zeichnet dasselbe Bild kleiner. Beim Ziehen der Trennlinie
       entsteht deshalb kein Renderauftrag, nichts blitzt weiß auf, und nach dem Verbreitern ist die Miniatur sofort scharf.
     - **Bildlaufleiste:** Ihr Platz ist immer abgezogen, auch wenn sie fehlt. Sonst könnten kleinere Miniaturen sie überflüssig machen, dadurch wieder wachsen und sie
       zurückholen, ohne Ende. Gerechnet wird mit der Breite des `ScrollViewer`, nicht mit der des sichtbaren Bereichs.
     - **Position:** Oben bleibt beim Ziehen dieselbe Seite stehen (`ThumbnailAnchor`: Seite und Anteil der Zelle). Auch `SidebarState` merkt sich diese Stelle, weil
       die Leiste beim nächsten Anzeigen eines Tabs oder in einem anderen Fenster eine andere Breite haben kann.

180. **„Datei öffnen“ in der Startansicht ist neutral (Phase Z3).** Das Blau war kein automatisch gesetzter Fokus: Der Button trug ausdrücklich den Stil `AccentButton`.
     Er nimmt jetzt den Standardstil aller anderen Schaltflächen, an den Stilen selbst ändert sich nichts. Hover, Klick und der 2-px-Fokusring kommen aus diesem Stil, im
     Kontrastdesign gelten dessen Farben (Rand und Text in der Textfarbe). „Neu laden“ in der Fehleranzeige bleibt in der Akzentfarbe: Dort ist es die eine Handlung, die
     weiterhilft. Das UI-Szenario „display“ prüft Farben und Fokusring in Hell, Dunkel und hohem Kontrast.

181. **Ein Kommentar ist der Text einer Markierung (Phase AA1).** Kein neuer Annotationstyp, sondern `Annotation.Comment` (PDF `/Contents`) an den vorhandenen
     Markierungen und Strichen. Damit gelten Undo, Dirty-Flag, Sperre beim Speichern, Drehen, Umsortieren, Duplizieren, Schutz und Druck ohne Sonderfall.
     - **Bereich:** Auch der aufgezogene Bereich ist eine Highlight-Annotation mit einem Rechteck. Ein Rahmen (Square) hätte einen zweiten Weg für Darstellung,
       Treffer, Druck und Übernahme aus Dateien gebraucht; multipliziert bleibt auch ein Scan darunter lesbar.
     - **Entwurf:** Bis zum Übernehmen lebt der Kommentar nur in der Ansicht (`PdfCanvas.OpenComment`), die Markierung ist eine Vorschau. Abbruch und leerer Text
       haben deshalb nichts zurückzunehmen. Was beim Schließen geschieht, entscheidet `CommentPolicy.OnClose` (Core).
     - **Löschen** entfernt Kommentar und Markierung zusammen, wie in anderen Programmen; nach dem Laden ist nicht mehr zu erkennen, was zuerst da war. Wer nur den Text leert,
       behält die Markierung. Eine Zeichnung bleibt immer.
     - **Kürzel:** Strg+M und Strg+Umschalt+M waren frei. Strg+Alt+M wie in Textprogrammen ist auf deutschen Tastaturen AltGr+M (µ).
     - **Werkzeugleiste:** ein Symbol in der Gruppe der Werkzeuge; bei 1000 DIP Fensterbreite passt weiterhin alles ohne „…“.
     - **Text:** Zeilenumbruch in der App „\n“, in der Datei „\r“ (wie Textfelder); entfernt werden nur Steuerzeichen, denn ein Nullzeichen beendet in PDFium den Text.
     - **Strg+W** übernimmt jetzt, was gerade geschrieben wird, und fragt dann nach ungespeicherten Änderungen. Vorher ging auch ein gerade begonnenes Textfeld verloren.

182. **Kommentare anderer Programme (Phase AA3).** Beim ersten Laden einer Seite liest der Worker auch den Text von Notizen, Unterstrichenem, Durchgestrichenem, Formen,
     Stempeln, Einfügemarken und Dateianhängen (`ForeignComment`). Diese Annotationen bleiben auf der Seite, PDFium zeichnet sie weiter; die App zeigt nur den Text und ist
     nie ihr Schreiber.
     - **Bearbeitbar** (`CommentPolicy.CanEdit`) sind Kommentare an Markierungen und Strichen ohne die Merkmale ReadOnly, Locked oder LockedContents. Gesperrtes lehnt schon
       `PageListModel` ab, auch Farbe und Löschen.
     - **Versteckte Markierungen** (Hidden, NoView) wurden bisher übernommen und damit sichtbar. Sie bleiben jetzt, wo sie sind, und unsichtbar.
     - **Links** in einer fremden, kommentierten Form bleiben anklickbar; ihr Kommentar öffnet sich neben dem Link und über das Zeichen.
     - **Antworten** (`/IRT`) stehen in der Karte ihres Kommentars (Entscheidung 187). Wird der nicht angezeigt, sind sie einzelne Kommentare und liegen unter ihrem Bezug: Viele Programme legen sie
       genau darauf, ein Klick soll den ersten Kommentar öffnen.
     - **Worker:** Protokollversion 4. Das Programm nimmt höchstens 32.000 Zeichen je Kommentar an, entfernt Steuerzeichen selbst und setzt „schreibgeschützt“ bei
       fremden Arten selbst. `Annotation.ToString` nennt nie einen Text, damit keiner über eine Meldung ins Log gelangt.

183. **Speichern ändert nur, was der Benutzer geändert hat (Phase AA3).** Bisher ersetzte Speichern auf jeder einmal angezeigten Seite alle Markierungen, Striche und Textfelder durch
     eigene. Eine Markierung aus Acrobat verlor dabei Kommentar, Autor, Datum, Deckkraft und Popup, auch wenn niemand sie angefasst hatte.
     - **Lösung:** `PageAnnotations.File` behält, was die Datei hatte, `Annotation.FileIndex` die Stelle. `AnnotationEdit.ForSaving` (Core) macht daraus die Änderungen:
       hinzufügen, Farbe oder Kommentar setzen, entfernen. Nur sie gehen an den Worker; eine Seite ohne Änderung wird gar nicht angefasst. Geänderte Textfelder werden neu geschrieben,
       denn ihr Aussehen besteht aus dem Text.
     - **Zählung:** Formularfelder und Popup-Fenster zählen nicht mit. Beide können beim Schreiben schon fehlen, und die Änderung träfe die falsche Annotation (im Test aufgefallen).
     - **Formatierter Text** (`/RC`): Ändert sich der Kommentar, wird er mit ersetzt, sonst zeigten andere Programme den alten. Das Änderungsdatum (`/M`) wird nachgeführt, wenn es eines gibt.
     - **Aussehen:** PDFium ergänzt beim Zeichnen jeder Annotation ohne eigenes Aussehen eines und merkt sich das in der Datei. Fremde sind währenddessen ausgeblendet;
       fehlt einer das Feld `/F`, hat sie danach ein gleichbedeutendes `/F 0`.
     - **Seitenimport:** PDFium übernimmt `/Parent` eines Popups nicht; es zeigt in der neuen Datei auf ein beliebiges Objekt, und andere Programme könnten dessen Text anzeigen. Solche
       Fenster und der Verweis darauf fallen weg (`DetachLostPopups`, rund 0,3 ms je Seite).
     - **Kopien einer Seite** können sich in der neuen Datei eine Liste von Annotationen teilen. `ShareList` erkennt das, sonst würde jede Änderung zweimal ausgeführt.
     - **Drucken** bleibt, wie es war: `AnnotationEdit.ForPrinting` schreibt Markierungen, Striche und Textfelder weiterhin neu, damit das Papier zur Vorschau passt.
     - **Geprüft:** `CommentSaveTests` vergleicht jede fremde Annotation Schlüssel für Schlüssel vor und nach dem Speichern, gelesen ohne PDFium (`AnnotationDump`): nur angezeigt, mit eigenem
       Kommentar daneben, gedreht, umsortiert, zweimal gespeichert; dazu zusammengestellte Seiten, Kopien, Extrahieren und eine geschützte Datei.

184. **Die Karte (Phasen AA2 und AA4).** Ein Element über der Ansicht, kein Fenster: Scrollen und Zoomen gehen weiter, die Karte folgt der Stelle im selben Frame.
     - **Ort:** seit Entscheidung 188 in einer Leiste neben der Seite, nicht mehr darüber. Sie wächst nicht mit dem Zoom. Wird die Stelle weggescrollt, schließt eine nur gelesene Karte; eine angefangene bleibt sichtbar.
     - **Zeichen:** eine Sprechblase am rechten Seitenrand (Entscheidung 186). Sie gehört zur Ansicht, nicht zur Datei, und wird nicht gedruckt. Notizen haben ihr eigenes Symbol und
       bekommen kein zweites.
     - **Farben und Stile** der Karte kommen aus den Design-Tokens. Das UI-Szenario „comments“ prüft Lage bei 25, 100 und 600 % in allen vier Drehungen an allen Seitenrändern, den
       Kontrast in Hell und Dunkel und die Zeichenzeit (gemessen höchstens rund 3 ms je Frame).
     - **Nächster Kommentar** liest nie angezeigte Seiten im Hintergrund. Das ist nur ein Sprung für die Tastatur, keine Übersicht.
     - **Kacheln:** Ein anderer Kommentartext ändert kein Pixel der Seite; `PageAnnotations` behält dann die `HighlightRevision`, und nichts wird neu gerendert.

185. **Formatierter Text, Name und Datum in Kommentaren.** Der Besitzer hat das Aussehen der Karte mit zwei Bildern vorgegeben: Schreiben mit Name, „Entwurf“ und den Schaltflächen
     Fett, Kursiv, Unterstrichen; Lesen mit Name, Zeit, Text und „…“.
     - **Modell:** `Annotation.CommentContent` (Core) hält Text und Formate; für jedes Aussehen gibt es genau eine Form, sonst wäre schon das Anklicken eine Änderung. `Annotation.Comment` bleibt
       der reine Text.
     - **Datei:** `/Contents` enthält immer den reinen Text, `/RC` (XHTML) die Formate, nur wenn es welche gibt oder die Datei schon ein `/RC` hat. Gelesen wird `/RC` im Worker und nur
       angewendet, wenn es bis auf Leerraum denselben Text sagt wie `/Contents` (`CommentRichText`); ohne DTD und ohne Verweise nach außen. Protokollversion 5.
     - **Editor:** `CommentEditor`, ein `RichTextBox`, in dem alles abgeschaltet ist, was ein Kommentar nicht speichern kann (Listen, Ausrichtung, Schriftgrößen); eingefügt wird nur Text.
     - **Name** (`/T`): nur aus der Einstellung „Name in Kommentaren“, Standard leer. Der Name des Windows-Kontos wird nie von selbst genommen: Er stünde sonst unbemerkt in jeder
       weitergegebenen Datei. Ein fremder Kommentar behält seinen Autor auch nach einer Änderung. **Datum** (`/M`, bei neuen auch `/CreationDate`) in UTC, angezeigt in Ortszeit.
     - **Lesen und Schreiben sind getrennt:** Ein Klick zeigt nur, damit niemand beim Lesen versehentlich ändert.
     - **Nicht übernommen** aus den Bildern: Reaktionen, Erwähnungen, Anhänge und Schlagwörter (Antworten und Status: Entscheidung 187). Sie sind keine Formatierung, und Schaltflächen ohne Funktion
       gibt es nicht.

186. **Das Symbol steht am rechten Seitenrand, die Karte daneben.** Vorher saß es klein an der Ecke der Markierung und verdeckte Text.
     - **Symbol** (`CommentGeometry.Signs`, 20 DIP): am rechten Rand der Seite, wie sie auf dem Bildschirm steht, auf Höhe der Markierung; ist die Seite breiter als die Ansicht, am Rand
       der Ansicht. Symbole überdecken sich nicht, sie rücken nach unten, am Seitenende nach oben.
     - **Karte:** Bis Entscheidung 188 lag sie über der Seite, möglichst rechts neben dem Symbol.
     - **Linie** (`Connector`) vom Symbol oder von der Markierung zur Karte, wenn die Karte rechts davon steht.

187. **Antworten und „Als gelöst markieren“.** Vom Besitzer verlangt, ohne Reaktionen, Erwähnungen und Anhänge.
     - **Modell:** `Annotation.Thread` (`CommentThread`, Core) hält Antworten und Status. Sie gehören zum Kommentar; Undo, Duplizieren von Seiten und Löschen brauchen deshalb keinen Sonderfall.
       Gelöscht wird ein Kommentar immer mit seinen Antworten, eine Antwort mit den Antworten darauf: Sie hingen in der Datei sonst an nichts.
     - **Datei:** wie in PDF 32000-1, 12.5.6.2 und 12.5.6.3: je Antwort eine Text-Annotation mit `/IRT`, je Statuswechsel eine mit `/StateModel /Review` und `/State` „Completed“ oder „None“. Sie
       sind auf der Seite versteckt (`/F 30`), damit kein Notizsymbol den Text verdeckt oder gedruckt wird. Geschrieben wird ein Status nur, wenn er anders ist als in der Datei.
     - **Verweise:** PDFium kann `/IRT` lesen, aber keinen Verweis schreiben. Es schreibt deshalb einen Platzhalter, und `AnnotationLink` (Core) ersetzt ihn in der fertigen Datei durch den
       Verweis, mit genau gleich vielen Bytes: Alle anderen Bytes und Positionen bleiben, wie PDFium sie geschrieben hat. Das geschieht im Worker, nur wenn es neue Antworten gibt; die Datei
       liegt dann dort einmal zusätzlich im Speicher. Ist etwas nicht wie erwartet, scheitert das Speichern, und die alte Datei bleibt. Verworfen: ein zweiter Schreiber für ganze Dateien.
     - **Direkte Annotationen:** Steht der Kommentar einer Datei nicht als eigenes Objekt darin, macht PDFium beim Zeichnen eines daraus; vorher könnte kein Verweis ihn nennen.
     - **Fremdes bleibt:** Auch gesperrte Kommentare und Notizen anderer Programme lassen sich beantworten und abschließen. `PageListModel` lässt an ihnen nur `Thread` ändern, und
       `CommentSaveTests` vergleicht sie danach Schlüssel für Schlüssel.
     - **Reihenfolge** der Antworten ist die der Datei, nicht die des Datums: Eine geänderte Antwort rutschte sonst ans Ende (im UI-Test aufgefallen).
     - **Entwurf:** Eine nicht gesendete Antwort wird wie ein Kommentar übernommen, wenn die Karte zugeht; Esc verwirft sie. Protokollversion 6.

188. **Kommentare stehen in einer Leiste rechts neben der Seite, mit einer Liste aller Kommentare.** Vom Besitzer verlangt: Die Karte lag über der PDF und verdeckte Text, im normalen Fenster auch
     unter statt neben der Stelle.
     - **Eine Leiste, zwei Inhalte:** Ist ein Kommentar offen, steht seine Karte auf Höhe der Stelle (`CommentGeometry.PlaceCard`), sonst die Liste. Beides gleichzeitig hätte die Karte von
       ihrer Stelle getrennt.
     - **Sie bleibt offen,** bis der Benutzer sie schließt. Ginge sie mit jedem Kommentar auf und zu, spränge die Seite jedes Mal zur Seite.
     - **Zoom** (`ZoomBeside`): War die Seite ganz oder fast ganz zu sehen, passt sie auch neben der Leiste; beim Schließen kommt der alte Zoom zurück, wenn er nicht geändert wurde. Wer
       hineingezoomt hat, behält seinen Zoom. Maßgeblich ist die angezeigte Seite, nicht die breiteste des Dokuments.
     - **Liste** (`CommentList`, Core): Seite für Seite von oben nach unten, wie mit Strg+Umschalt+M. Nie angezeigte Seiten liest der Worker im Hintergrund (`ReadAnnotations`), solange die
       Leiste offen ist: nachrangig, erst wenn das Rendern Zeit lässt, und ohne die offenen Seiten der Ansicht zu verdrängen. Die Liste füllt sich dabei und nennt den Fortschritt.
     - **Datei:** Lesen ändert nichts. `CommentSaveTests` vergleicht eine so gelesene und dann gespeicherte Datei mit dem Original.
     - **F8** passt zu F9 für die linke Leiste; Strg+Umschalt+K gehört schon den Textfeldern. Bis Entscheidung 187 gab es keine Übersicht aller Kommentare.

189. **PDF/A-2b ist ohne neue Komponente machbar (Phase AB1).** Vor dem Bau geprüft, mit welchen Mitteln das Ziel zu erreichen ist.
     - **PDFium** kann kein PDF/A schreiben. Es liefert aber eine Datei in einfacher Form (eine Querverweistabelle, jedes Objekt einzeln), die `PdfEncryptor` schon vollständig liest. Derselbe
       Leser (`PdfObjects`) trägt jetzt auch die Umwandlung.
     - **Schriften werden nicht mitgeliefert.** PDFium gibt die Schrift heraus, mit der es einen nicht eingebetteten Text zeichnet (`FPDFFont_GetFontData`): unter Windows Arial, Times New Roman und
       Courier New, für Symbol und ZapfDingbats die eigenen in der `pdfium.dll`. Genau diese wird eingebettet, damit das Aussehen dieser App bleibt. Eine mitgelieferte
       Ersatzschrift sähe anders aus und wäre eine Abhängigkeit mehr. Beachtet wird das Einbettungsrecht der Schriftdatei (`fsType`): Ist es verweigert, gibt es keine Umwandlung.
     - **Farbprofile werden berechnet** (`IccProfile`), nicht mitgeliefert: sRGB aus den Zahlen der Norm, CMYK aus den Farben, die PDFium für 6.561 Mischungen zeigt. Damit sieht CMYK mit Profil in
       dieser App genauso aus wie ohne. Das CMYK-Profil gibt es nur in Dateien, die CMYK enthalten.
     - **Neue Lizenztexte** sind deshalb nicht nötig.
     - **Verworfen:** Ghostscript und iText (AGPL).

190. **Die Umwandlung ändert Objekte, nicht Seiteninhalte (Phase AB2).** `ArchiveConverter` (Core, reiner verwalteter Code) läuft im Schreib-Worker hinter `PageAssembly`; PDFium hilft über
     `IArchiveHelper` nur mit Schriften und Farben.
     - **Reihenfolge:** Seiten zusammensetzen wie beim Speichern, fehlendes Aussehen von PDFium ergänzen lassen, Verbotenes entfernen, alles Gezeichnete einmal durchgehen (`ContentScanner`: welche Schrift zeigt
       welche Zeichen, welche Farbräume und Bilder), Schriften und Farben ergänzen, Kennzeichnung schreiben, prüfen.
     - **Formularfelder** brennt die Umwandlung selbst ein, nicht `PdfiumFlattener`: Der braucht den Seitenimport und verlöre Lesezeichen, Linkziele und Dokumentangaben. Ausfüllbar bleiben sie
       nicht: Schon ein geänderter Wert bräche die Konformität.
     - **Ausgeblendete Kommentare** (Antworten und Status nach Entscheidung 187): PDF/A verbietet das Merkmal „versteckt“. Sie bekommen ein leeres Aussehen und bleiben mit ihrem Text erhalten.
     - **TrueType-Schriften** mit widersprüchlichen Angaben bekommen eine neue Zeichentabelle, die jeden Code auf das Zeichen führt, das PDFium heute zeigt, und die Breiten des Dokuments. Die Umrisse
       bleiben unverändert.
     - **Metadaten** werden immer neu geschrieben: Eigene XMP-Angaben fremder Programme bräuchten eine Beschreibung in der Datei.
     - **Schutz:** `ProtectionOperation.Archive` ist wie der Textexport nie verschlüsselt. Es entscheidet dieselbe `ProtectionPolicy`.
     - **Erst umwandeln, dann fragen:** Das Ergebnis liegt im Speicher des Programms, bis der Benutzer zustimmt und ein Ziel wählt. So zeigt der Dialog, was wirklich geschehen ist, und geschrieben
       wird genau das. Grenze: 1 GB je Dokument. Protokollversion 7.
     - **Zeit:** 500 Seiten in rund einer Sekunde. `sample-500.pdf` wächst von 815 auf 857 KB, weil Arial dazukommt.

191. **Was der Benutzer erfährt, entscheidet `ArchivePolicy` (Phase AB3).** Jeder Befund (`ArchiveIssue`) ist umgewandelt, geändert, entfernt oder blockiert und hat genau einen Satz.
     - **Nur echte Verluste fragen.** Eingebettete Schriften und Farbprofile ändern nichts, was jemand vermisst; eine Rückfrage dafür würde nur weggeklickt.
     - **Im Zweifel blockiert.** Passt etwas nicht sicher, wird nicht geraten: Eine Schrift mit anderen Breiten ist eine andere Schrift.
     - **Bilder als Ausweg** (`PageImageArchive`): 300 dpi, höchstens 40 Millionen Pixel je Seite, verlustfrei, Graustufen, wo die Seite keine Farbe hat. JPEG wäre kleiner, aber der Worker hat keinen
       Kodierer, und Schrift bekäme Schatten. Titel und Verfasser bleiben. Ein dynamisches XFA-Formular wird auch als Bild nicht angeboten: Zu sehen wäre nur der Hinweis „Bitte warten“.
     - **Zusammengestellte Dokumente:** Was schon der Seitenimport verliert, nennt der Dialog mit. Der Worker kann es nicht wissen, das Programm ergänzt es.

192. **Eine Datei heißt nur PDF/A, wenn sie die Prüfung besteht (Phase AB4).** Geprüft wird zweimal mit denselben Regeln (`ArchiveChecker`): im umwandelnden Worker, damit der Benutzer den Grund erfährt, und
     nach dem Schreiben in einem frischen Worker, der die Datei nur liest. Erst danach ersetzt `AtomicFileWriter` das Ziel.
     - **Nicht im Programm:** Die Datei kommt aus einem Worker, der als übernommen gilt. Ihre Schriften und Farbprofile zu zerlegen ist Arbeit an unvertrauten Bytes.
     - **Grenze des Selbsttests:** Umwandler und Prüfer teilen sich den Leser für Schriften und Inhalte. Ein Irrtum darin fiele beiden nicht auf. Deshalb zählt das Urteil von veraPDF.
     - **Mit veraPDF 1.30.4 geprüft** (2026-12-29): die neun Ausgaben von `Verify-PdfA.ps1`, die drei Dateien des UI-Szenarios, `sample-500.pdf` und das Lehrbuch mit 450 Seiten, dazu 23 PDFs aus installierten
       Programmen (nur lokal). Alle gültig. Zwei weitere lehnte die App wegen fehlender Zeichen ab; veraPDF beanstandet dort dasselbe.
     - **Tests:** `ArchiveConverterTests` und `ArchiveCheckerTests` (jede Regel mit einer verletzten Datei, 3.000 verfälschte Dateien), `ArchiveSaveTests` (Worker, Aussehen und Text wie beim normalen
       Speichern, Abbruch, Absturz, präparierte Dateien), UI-Szenario „archive“.
     - **Offen:** Anzeige in Adobe Reader und Prüfportale von Behörden; sie stehen in der manuellen Liste.
193. **PDFium direkt eingebunden, unabhängig von PDFiumCore (2026-12-30, ersetzt Teile von Entscheidung 139).**
     - **Anlass:** Mitgeliefert war Build 8100 vom Oktober. Chrome 159 hat im Dezember mehrere Lücken in PDFium geschlossen, die sich mit einer präparierten PDF ausnutzen lassen
       (CVE-2026-147868, -147964, -147995, -148027). Dependabot meldete nichts: PDFiumCore gibt es auf GitHub bis 161.0.8206, auf NuGet aber nur bis 157.0.8100, weil dort der
       API-Schlüssel des Projekts abgelaufen ist. Neue Pakete von `bblanchon.PDFium.Win32` erscheinen dagegen etwa wöchentlich.
     - **Lösung:** `PdfViewer.Pdfium` nennt `bblanchon.PDFium.Win32` selbst (jetzt 162.0.8244). PDFiumCore verlangt nur eine Mindestversion, NuGet nimmt die höhere; eine niedrigere wäre
       ein Fehler (NU1605). Der Wrapper ruft nur C-Funktionen auf, und deren Schnittstelle ändert PDFium kaum.
     - **Dependabot** beobachtet nur Paketquellen, keine GitHub-Releases. Mit der direkten Referenz sieht der vorhandene Eintrag für `src/PdfViewer.Pdfium` jeden Build von PDFium.
       `Check-PdfiumVersion.ps1` und der Lauf „PDFium-Version“ lesen dieselbe Referenz.
     - **Verworfen:** das Paket von PDFiumCore aus dessen GitHub-Release (eigene Paketquelle im Repository, von Dependabot nicht beobachtet) und ein eigener Workflow, der PRs öffnet (Schreibrechte).
     - **Verglichen (8100 und 8244):** In den Headern kamen nur `FPDF_SetEntropySource` und C++-Helfer dazu, keine Signatur hat sich geändert. Der Druckertreiber
       (`core/fxge/win32`) ruft keine neuen GDI-Funktionen auf, die Positivliste (Entscheidung 174) bleibt.
     - **Lizenzen:** neu Brotli, Highway und libyuv, entfallen libpng. PDFium braucht zum Bauen jetzt Rust, in dieser DLL steckt aber keiner: XFA, Skia, Fontations und die Rust-Decoder
       für BMP und JPEG sind abgeschaltet, und in keiner der drei DLLs stehen Spuren davon. `rust-library.html` aus dem Release-Archiv liegt deshalb nicht bei.
       Sobald sich das ändert, gehören die Texte der Rust-Bibliotheken dazu.
     - **Suchindex:** PDFium liest einige Texte jetzt anders (ToUnicode, `/ActualText`), daher `SearchIndexStore.TextVersion` 4.
     - **Inhalt, der sich selbst zeichnet** (`cyclic-form.pdf`): PDFium erkennt den Kreis jetzt, die Datei wird normal gespeichert statt die Speichergrenze zu füllen. Dass ein
       Schreib-Worker ohne Speicher nichts anrichtet, prüft seitdem `A_worker_out_of_memory_writes_nothing` mit 200.000 Seiten und 48 MB.

## Bekannte Einschränkungen

- Windows 10 wird nicht mehr unterstützt (Entscheidung 170): Das Programm startet dort weiterhin, wird aber weder getestet
  noch gemessen; Fehler, die nur dort auftreten, werden nicht behoben.

- Abschottung (Entscheidungen 164–177): Den Drucker selbst erreicht nur das Programm; Druckertreiber laufen daher weiterhin außerhalb der Abschottung und
  bekommen Vektoren und Bilder aus dem Dokument, wenn auch nur geprüfte. Speichern dauert rund eine Zehntelsekunde länger, weil
  dafür ein eigener Prozess startet. Beim Ziehen in den Explorer wartet das Fenster auf die Datei (höchstens 30 s). Je offenem Dokument läuft
  ein eigener Prozess (rund 10–20 MB eigener Speicher), auch für jede eingefügte PDF; das Öffnen dauert rund 80 ms länger, viele Dateien auf einmal
  entsprechend mehr. OCR und Bilddecoder von Windows laufen im Programm.

- Installer und Updates (Entscheidungen 143–152): Setup und Programm sind nicht signiert (SmartScreen-Warnung beim ersten
  Setup). Updates kommen nur an, solange das Repository öffentlich ist. Wird die App in den
  Sekunden gestartet, in denen nach dem Beenden gerade ein Update installiert wird, beendet `Update.exe` diesen Start; danach
  startet sie normal. Enthält der Installationspfad
  ein `%` (Benutzername), trägt sie sich nicht für PDF-Dateien ein.
  Nur x64.

- Geschützte Dokumente (Entscheidungen 112–117): Die eigene Verschlüsselung kennt nur ein Passwort mit allen Rechten.
  Geschützt gespeicherte Dateien verlieren deshalb Einschränkungen (Drucken, Kopieren, Ändern) und ein abweichendes
  Besitzer-Passwort; ohne Besitzer-Rechte fragt die App vorher. Dateien, deren Rechte ohnehin alles erlauben, gelten
  als mit Besitzer-Rechten geöffnet (PDFium unterscheidet das nicht). Seiten eines geschützten Dokuments lassen sich
  nicht in ein anderes Fenster ziehen (die verschlüsselte Datei wird dort wie jede geschützte PDF nicht eingefügt). Der
  unverschlüsselte Inhalt liegt beim Speichern kurz im Arbeitsspeicher (nie in einer Datei). Übersprungene Junctions im
  Temp-Ordner bleiben liegen, bis man sie selbst entfernt.
- Passwörter (Entscheidungen 131, 133): Schlüssel- und Hash-Puffer der eigenen Verschlüsselung und die Passwort-Bytes
  für PDFium werden nach Gebrauch überschrieben, das Passwort selbst nicht: In Eingabefeldern, Dialogergebnissen und
  im offenen Dokument ist es ein .NET-String, der bis zur Speicherbereinigung im Arbeitsspeicher bleibt. Die
  Vorbereitung nach SASLprep ist vereinfacht (Leerzeichen, Tabelle B.1, NFKC; keine Prüfung verbotener Zeichen).
  Ältere Verschlüsselungen (RC4, AES-128) kürzen Passwörter nach dem Standard auf 32 Bytes (PDFium).
- Große Dateien (Entscheidungen 107–110): Die Grenzwerte sind feste Konstanten, ohne Einstellung in der Oberfläche,
  und hängen nicht vom freien Speicher des Rechners ab. Nach „Ja“ braucht ein großer Bild-Import weiterhin rund 4 Byte
  je Pixel (PDFium hält die Bilder bis zum Speichern unkomprimiert). Bilddaten aus Zwischenablage und Drop werden auf
  dem UI-Thread kopiert, bevor ihre Maße bekannt sind (dekodiert wird dort nichts). Geprüft werden Metadaten vor dem
  Entpacken; was PDFium erst beim Rendern einer Seite anfordert (Inhalte einzelner Seiten), begrenzt der Speicher des Leseprozesses
  (Entscheidung 166): Er endet dann, das Programm läuft weiter. Eingebettete Riesenbilder dekodiert PDFium verkleinert (gemessen unkritisch).
- Gescannte Seiten **ohne** Textebene bekommen keine OCR und bieten keine Auswahl. OCR läuft nur auf Scans, die
  schon eine unsichtbare OCR-Ebene haben (Entscheidung 33).
- Spalten werden nur an Weißraum über die ganze Spaltenhöhe erkannt (Entscheidung 102): Eine Überschrift direkt über
  den Spalten ohne Abstand verhindert die Erkennung, Tabellen mit mehreren Zeilengruppen werden Spalte für Spalte über
  alle Gruppen gelesen, Tabellen mit einem Eintrag pro Zeile bleiben zeilenweise. Rechts-nach-links-Schriften werden
  nicht gesondert behandelt.
- Bei Scans mit OCR-Textebene ist der Text so gut wie die Windows-OCR: Stark verwaschene oder fette Schrift über
  Wasserzeichen wird teils falsch gelesen, „II“ als „11“. „§“ kennt sie nicht; die App stellt es her, wo Verweis oder Form
  eindeutig sind (Entscheidung 159), sonst bleibt „S“, „5“ oder eine Lücke. OCR-Wörter haben nur Wortboxen
  (Zeichen gleichmäßig verteilt), die Markierung innerhalb eines Worts ist daher nur ungefähr. Ohne installierte
  OCR-Sprache in Windows bleibt die Textebene der Datei.
- Dunkles Design (Entscheidung 162): Dateiauswahl von Windows, Einstellungsdialoge der Druckertreiber und die Meldung über einen unerwarteten
  Fehler zeichnet Windows; sie folgen dem Modus von Windows, nicht der Einstellung der App. Seiten werden
  nicht invertiert.
- Beim Speichern gehen Lesezeichen, Anhänge, benannte Ziele, XMP-Metadaten und eine Verschlüsselung verloren
  (Entscheidung 29); bei einem Formular, das ausfüllbar bleibt, und beim Speichern eines vollständigen Dokuments (alle
  Seiten genau einer Datei, beliebig umsortiert und gedreht) bleibt alles außer der Verschlüsselung erhalten
  (Entscheidungen 43, 81). Formulare werden sonst eingebrannt. Nach dem Speichern beginnt die Undo-Historie neu. Eine
  Verschlüsselung bleibt nur mit „Mit Passwort schützen …“ erhalten (neues Passwort, AES-256, keine Rechteverwaltung);
  Strg+S fragt vorher (Entscheidungen 93, 94).
- Die Textauswahl wird nach jeder Änderung der Seitenliste verworfen; eine offene Suche läuft danach neu.
- Suche: Treffer über Seitengrenzen und zwischen Textströmen (Fließtext, Randtext) werden nicht gefunden, ebenso Wörter
  mit Trennstrich am Zeilenende („Silben-“ + „trennung“). Keine Regex- oder Wortsuche, keine Suche in Kommentaren, Annotationen und
  Formularfeldern. Der Suchindex entsteht im Hintergrund; sucht man direkt nach dem Öffnen, ist die Suche erst mit dem
  Index vollständig (ca. 1 s für 450 Textseiten). Bei Scans mit OCR-Textebene kostet jede Seite weiterhin die
  Windows-OCR (ca. 0,5–1 s, eine Erkennung gleichzeitig): Der Index verlegt diese Zeit in den Hintergrund und, mit dem
  Index auf der Platte, aus dem nächsten Öffnen heraus, verkürzt sie aber nicht (Entscheidung 72). Bis dahin wird in der
  Textebene der Datei gesucht; diese vorläufigen Treffer können sich noch ändern (Entscheidung 75). PDFium bleibt
  serialisiert (nicht threadsicher, Entscheidung 71).
- Strg+A kopiert nur den Hauptstrom jeder Seite (kein gedrehter Randtext, keine Randbeschriftungen wie „Lösung:“).
- Absatzerkennung beim Kopieren ist rein geometrisch (Entscheidung 34). Zeilen in Tabellen oder Listen ohne Einzug
  können verbunden werden, wenn sie voll bis zum rechten Rand reichen. Absätze über eine Seitengrenze werden nicht
  verbunden. Randbeschriftungen werden nur erkannt, wenn sie links vom Textblock stehen (Entscheidung 35); stehen
  sie in Tabellenspalten oder neben fast jeder Zeile, bleiben sie im Text.
- Sehr große Titel (mindestens 4-facher Median der Fließtextgröße) gelten als dekorativ und sind nicht markierbar.
- Zeichen außerhalb der Basic Multilingual Plane erscheinen als U+FFFD (ein Zeichen pro PDFium-Zeichen).
- Bearbeiten lassen sich Textmarker, Striche, Kommentare, Text-Boxen und Formularfelder; Einschränkungen in den Abschnitten
  „Annotationen und Drehen“, „Kommentare“ und „Formulare und Textfelder“ (kein JavaScript, kein XFA, keine Signaturen).
- Texte gedrehter Seiten werden nach dem Speichern einmal neu geladen (bei Scans mit OCR also neu erkannt), weil die
  gespeicherte Seite ein neues /Rotate und damit andere Seitenkoordinaten hat (Entscheidung 37).
- Das weiche Scrollen ist zeitbasiert (120 ms); bei sehr niedriger Bildrate springt es in wenigen Schritten ans Ziel.
- Drucken: Text als Vektorpfade, ein Papierformat pro Auftrag, Formulare in der Druckkopie eingebrannt, ein Auftrag
  gleichzeitig; Einzelheiten im Abschnitt „Drucken“.
- Mehrere Dokumente: keine Tab-Gruppen, keine Vorschau beim Überfahren eines Tabs, kein Ziehen eines Tabs in den
  Windows-Explorer, keine Liste „Zuletzt geöffnet“ im Menü. Ein herausgezogener Tab wird mit einem eigenen
  Drag-Controller bewegt, nicht mit der Verschiebeschleife von Windows: Aero Snap (an den Bildschirmrand ziehen) greift
  dabei nicht (Entscheidung 85). Während Speichern, Export oder Druck eines Dokuments lässt sich sein Tab nur
  umsortieren, nicht herausziehen, und sein Fenster nicht andocken. Andocken (Entscheidung 88) nur mit der Maus, nicht
  mit Alt+Leertaste → Verschieben; die Tabs des Zielfensters rücken für den Platzhalter nicht zur Seite. Ein Fenster
  ohne Tabs dockt nicht an. Ein Druckauftrag läuft pro Fenster. Eine zweite Instanz (mit
  `PDFVIEWER_MULTI_INSTANCE=1`) sieht Einstellungsänderungen der ersten erst beim nächsten Start. Jeder offene Tab hält
  seine PDF-Datei im Speicher und PDFiums Dokumentstrukturen (Schriften, Bilder); gemessen ca. 7–27 MB je Tab zusätzlich
  zu den gemeinsamen Caches (Entscheidung 65).
- PDF/A (Entscheidungen 189–192): nur 2b, keine Stufen a und u, kein PDF/A-1 oder -3, kein PDF/UA, keine Stapelumwandlung, keine Texterkennung für Seiten als Bilder. Normales
  Speichern erhält die Konformität einer PDF/A-Datei nicht. Nicht eingebettete Schriften, die es auf dem Rechner nicht gibt, und nicht eingebettete ostasiatische Schriften gehen nur als Bild.
  Digitale Signaturen gehen immer verloren.
- Links (Entscheidung 81): Interne Links (Inhaltsverzeichnis, Querverweise) bleiben beim Speichern eines vollständigen
  Dokuments erhalten. Werden Seiten extrahiert, gelöscht, dupliziert oder andere Dateien eingefügt, bleiben nur
  Verweise auf spätere Seiten derselben Quelle erhalten; Verweise auf frühere Seiten und benannte Ziele gehen dabei
  verloren (PDFium-Seitenimport). URI-Links bleiben immer erhalten.

## Lizenz

Der eigene Code steht unter der MIT-Lizenz, siehe [LICENSE](LICENSE). Für die mitgelieferte Datei
`Microsoft.Windows.SDK.NET.dll` gelten stattdessen die Microsoft-Lizenzbedingungen des Windows SDK
([licenses/windows-sdk](licenses/windows-sdk/sdk_license.rtf)); wer PDF-Viewer benutzt oder weitergibt, stimmt ihnen zu.
Beim ersten Start fragt das Programm danach: Ohne Zustimmung zu den Lizenzbedingungen startet es nicht (Entscheidung 156).
Wer PDF-Viewer weitergibt, gibt diese Bedingungen mit; der Empfänger stimmt ihnen beim ersten Start selbst zu.

**Weitergeben:** am einfachsten ZIP oder Setup eines Release unverändert. `LICENSE`, `THIRD-PARTY-LICENSES.md` und der Ordner
`licenses` gehören immer dazu; wer Dateien einzeln kopiert, muss sie mitgeben.

## Lizenz der Abhängigkeiten

Siehe [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md), Originaltexte in [licenses/](licenses/README.md).
