# Lizenztexte der mitgelieferten Komponenten

Dieser Ordner liegt bei jedem Build und jeder Veröffentlichung neben `PdfViewer.exe` und ist in der App unter
Menü → „Über PDF-Viewer“ → „Lizenzen von Drittanbietern“ lesbar (README, Entscheidung 106). Die Dateien sind
**unveränderte Originaltexte** aus den unten genannten offiziellen Quellen; nur die Dateinamen unter `pdfiumcore/`,
`pdfium-binaries/` und `cswinrt/` haben die Endung `.txt` bekommen. Die Prüfsumme (SHA-256) gilt für die Datei, wie
sie hier liegt; `.gitattributes` schützt den Ordner vor Zeilenende-Umwandlung, `LicenseFileTests` vergleicht die
Prüfsummen. Stand der Prüfung: 2026-12-02. Übersicht und Bewertung: [THIRD-PARTY-LICENSES.md](../THIRD-PARTY-LICENSES.md).

## Pflichthinweise

Portions of this software are copyright © 2026 The FreeType Project (www.freetype.org). All rights reserved.
(FreeType License, Abschnitt „Introduction“; 2026 ist das Jahr der verwendeten FreeType-Version 2.14.3.)

This software is based in part on the work of the Independent JPEG Group.
(IJG License, `pdfium/libjpeg_turbo.ijg` Bedingung 3 und `pdfium/libjpeg_turbo.md`.)

## PDFium und die in `pdfium.dll` enthaltenen Bibliotheken (`pdfium/`)

Quelle: Release-Archiv `pdfium-win-x64.tgz` von bblanchon/pdfium-binaries, Tag `chromium/8100` („PDFium
157.0.8100.0“, veröffentlicht 2026-10-12), Ordner `licenses/`:
https://github.com/bblanchon/pdfium-binaries/releases/download/chromium/8100/pdfium-win-x64.tgz
Die Archive `pdfium-win-x86.tgz` und `pdfium-win-arm64.tgz` enthalten byte-gleiche Lizenzdateien. Die `pdfium.dll`
der Archive ist byte-gleich mit der im NuGet-Paket bblanchon.PDFium.Win32 157.0.8100 (x64 SHA-256
`ae913f407e8d3f5cdbf08a9869564d647b13e132e01eb376c0a5a33b7a227a45`); die Texte gehören also genau zu der Bibliothek, die
die App mitliefert. Build ohne V8 und ohne XFA (`args.gn` des Archivs). Versionen und Revisionen der Bibliotheken
stammen aus `third_party/*/README.pdfium` bzw. `DEPS` von PDFium im Zweig `chromium/8100`
(https://pdfium.googlesource.com/pdfium/+/refs/heads/chromium/8100/DEPS).

| Datei | Komponente | Version / Revision | Lizenz | SHA-256 |
|---|---|---|---|---|
| `pdfium/pdfium.txt` | PDFium | 157.0.8100.0 (`chromium/8100`, Commit `f51279699cb5`) | BSD-3-Clause, dazu Apache-2.0 | `961eacd9633fff6d051db7208b755e9210e30efac7adec3e6a6d52798f0ccf0e` |
| `pdfium/abseil.txt` | Abseil (abseil-cpp) | Revision `a00d74bb55b3` | Apache-2.0 (kein NOTICE im Repository) | `f54fff0b905df5b3464527c652a30e903b172d6dcab4d89b5e6f105d5e4a4603` |
| `pdfium/agg23.txt` | Anti-Grain Geometry | 2.3 | AGG-Lizenz (permissiv) | `c110d3ea2ad77467ce0dcff7d3337e6c8be8049a5103f4b9bd5fd911a77972e5` |
| `pdfium/dragonbox-Apache2-LLVM.txt` | Dragonbox | Revision `beeeef91cf6f` | Apache-2.0 mit LLVM-Ausnahme | `4964a7aaf2801a42d2342d2f5bbccd2126be7a5d8d46150e1338a43ea70da5de` |
| `pdfium/dragonbox-Boost.txt` | Dragonbox | Revision `beeeef91cf6f` | Boost Software License 1.0 (Wahlrecht) | `beb8e42e9d6b4284e03304d05a81a0755200a965fc8d0a5e0aea1e84cf805d6e` |
| `pdfium/fast_float.txt` | fast_float | Revision `b0ab987b3dfd` | MIT | `bf1b57355feca8fce77ee95f48002f8d4789fb71b30ec7599c06cda4901fbb2b` |
| `pdfium/freetype.txt` | FreeType | 2.14.3 (`VER-2-14-3-110`, Revision `891f904e2e7b`) | FreeType License (FTL) | `f4b133e25df1f86ad3ffea453aa0e613f0474f34778dbbb3e437e7b2724937d8` |
| `pdfium/harfbuzz.txt` | HarfBuzz | Revision `ff36703b9501` | „Old MIT“ | `bd836c0ddca8ea0bab54a03cd32b6ff7256cbb3840fca2edc1249a4ed92c5b02` |
| `pdfium/icu.txt` | ICU | Revision `5aa526207171` | Unicode License v3 (mit weiteren Hinweisen) | `93679f4389d53b6835d89843f251844fb9bc455b35bab036d3c8e7abe497a47a` |
| `pdfium/lcms.txt` | Little-CMS (lcms2) | 2.19 (Revision `b76633e60c83`) | MIT | `7312b68c5b25e9bf2b828706fb4e29588f22705112f411fd42e1f7d84c3d139a` |
| `pdfium/libjpeg_turbo.ijg` | libjpeg-turbo (IJG README) | Revision `640f254ad0fa` | IJG License | `db16a04128171879c60708d171b88d97345a2dd20f9bfc173680a4497c73f704` |
| `pdfium/libjpeg_turbo.md` | libjpeg-turbo | Revision `640f254ad0fa` | IJG, BSD-3-Clause, zlib | `be2b2b5ab168bce87bc3e31f2a5c5adba4b7f6e9e51d618e958d1d46972ebd95` |
| `pdfium/libopenjpeg.txt` | OpenJPEG | 2.5.4 (Revision `6c4a29b00211`) | BSD-2-Clause | `c5ab0890a737c2dfa7ba675036554f6d17741d98629b0c2a145354d00617e6b2` |
| `pdfium/libpng.txt` | libpng | Revision `0179a807421c` | PNG Reference Library License v2 | `452390433ba0f88aa3e2b122c647741b72a0c117cd6ed7a329b49785aecb5511` |
| `pdfium/llvm-libc.txt` | LLVM libc | Revision `14e51fd2cd7e` | Apache-2.0 mit LLVM-Ausnahme | `3b6226c32e168c83b891d8d6f0d3c29c2116dc3ef93dc93c307b54f279ecf383` |
| `pdfium/simdutf.txt` | simdutf | Revision `f7356eed293f` | MIT (Wahlrecht Apache-2.0) | `c172a0ba936ff31230febb5dad869e25cb7c1a07480c7a381be8cf011bb52719` |
| `pdfium/zlib.txt` | zlib (Chromium-Fassung) | Revision `456ae730017b` | zlib License | `33fd641c9f3b0e0be64bc78fea9e94807674cdd70c48477599226cb8956565fe` |

`pdfium/pdfium.txt` ist inhaltsgleich mit `LICENSE` von PDFium im Zweig `chromium/8100`; das Build-Skript von
pdfium-binaries entfernt nur die Kommentarzeichen `// ` am Zeilenanfang
(https://pdfium.googlesource.com/pdfium/+/refs/heads/chromium/8100/LICENSE). PDFium selbst hat keine NOTICE-Datei.

## Weitere Komponenten

| Datei | Komponente | Version | Lizenz | Quelle | SHA-256 |
|---|---|---|---|---|---|
| `pdfium-binaries/LICENSE.txt` | bblanchon/pdfium-binaries (Build der `pdfium.dll`, NuGet-Pakete bblanchon.PDFium.*) | 157.0.8100 (Repository-Commit `5b4d6b2ede1c` laut `.nuspec`) | MIT (das NuGet-Paket ist als Apache-2.0 deklariert) | `LICENSE` aus demselben Archiv wie `pdfium/`; gleich mit https://github.com/bblanchon/pdfium-binaries/blob/5b4d6b2ede1c1b0e17f5dc7b996c42d68d534ca8/LICENSE plus dem Satz des Archivs zum Ordner `licenses/` | `8854f4388f1ca13b3ad9baa42e95f5546b4c0b17109c159256d3eca7be39b09b` |
| `pdfiumcore/LICENSE.txt` | PDFiumCore (`PDFiumCore.dll`) | 157.0.8100 (Commit `9818b101e713` laut `.nuspec`) | Apache-2.0 (kein NOTICE im Repository) | https://raw.githubusercontent.com/Dtronix/PDFiumCore/9818b101e713409e033b5489cb41c949e953dced/LICENSE | `c71d239df91726fc519c6eb72d318ec65820627232b2f796219e87dcf35d0ab4` |
| `cswinrt/LICENSE.txt` | C#/WinRT (`WinRT.Runtime.dll`) | 2.3.1.54291 (Commit `ff5227a4ffca` aus der Produktversion der DLL in Microsoft.Windows.SDK.NET.Ref 10.0.19041.87) | MIT (kein NOTICE im Repository) | https://raw.githubusercontent.com/microsoft/CsWinRT/ff5227a4ffca06dfa6de8ca0a5c127c04f294291/LICENSE | `9906940f61b1f0b533fa7d99baf55178b2808fbe113ea51dfbfad8572ccd5f2b` |
| `velopack/LICENSE.txt` | Velopack (`Velopack.dll`; `Update.exe`, `Squirrel.exe`, `PDF-Viewer_ExecutionStub.exe` und das Setup aus vpk 1.2.161) | 1.2.161 (Commit `92d6a1c91716` laut `.nuspec`) | MIT (kein NOTICE im Repository) | https://raw.githubusercontent.com/velopack/velopack/92d6a1c91716729d449034df5c50307dcce39493/LICENSE | `91845db83551c877ebbb1118e0fb92e4e527290d23b995c55dcd438b3293943f` |
| `windows-sdk/sdk_license.rtf` | Windows-SDK-Projektion (`Microsoft.Windows.SDK.NET.dll`, Paket Microsoft.Windows.SDK.NET.Ref) | Paket 10.0.19041.87, DLL 10.0.19041.86; Lizenztext `EULAID:WIN10SDK.RTM.AUG_2018_en-US` | Microsoft Software License Terms – Windows SDK for Windows 10 | `licenseUrl` des `.nuspec` https://aka.ms/WinSDKLicenseURL → https://download.microsoft.com/download/0/F/F/0FF2B061-47DD-4F55-89B6-FD1D8C44F14D/sdk_license.rtf (Last-Modified 2025-01-18) | `dd07eb178e00c6bba4148457fc00ff77cd4887eb521d504186fe59c9ec8bbe62` |
| `windows-sdk/redist.txt` | REDIST.TXT-Liste zur Windows-SDK-Lizenz (Abschnitt 2.a), Einleitung und Abschnitt „Microsoft.Windows.SDK.NET.Ref“ | „UPDATED 10/21/2024“ | Teil der Lizenzbedingungen | Text (ohne HTML) von https://learn.microsoft.com/en-us/legal/windows-sdk/redist (Link der Lizenz `go.microsoft.com/fwlink/?LinkId=524842`), Auszug | `a52f2f9a17b60af8a883f4286f9cd2d9cc71102b393a71b0e789fa188504cd33` |

Die .NET-Laufzeit wird nicht mitgeliefert (framework-abhängige Veröffentlichung) und steht deshalb nicht hier.

Velopack (ergänzt 2026-12-18, README Entscheidungen 143–147): `velopack/LICENSE.txt` gilt für die .NET-Bibliothek und für
die in Rust geschriebenen Programme `Update.exe`, Setup und Stub, die vpk aus demselben Repository mitbringt. Diese
Programme enthalten Rust-Bibliotheken, deren Lizenzen Velopack mit `cargo-deny` auf eine Liste freier Lizenzen beschränkt
(`deny.toml` zum Commit oben: MIT, Apache-2.0, BSD-2/3-Clause, ISC, Unicode-3.0, Zlib, MPL-2.0, 0BSD, Unlicense,
CDLA-Permissive-2.0, Apache-2.0 mit LLVM-Ausnahme). Deren Einzeltexte liefert Velopack nicht mit; sie liegen deshalb
auch hier nicht vor (offener Punkt in THIRD-PARTY-LICENSES.md).
