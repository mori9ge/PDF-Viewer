# Lizenztexte der mitgelieferten Komponenten

Dieser Ordner liegt bei jedem Build und jeder Veröffentlichung neben `PdfViewer.exe` und ist in der App unter
Menü → „Über PDF-Viewer“ → „Lizenzen von Drittanbietern“ lesbar (README, Entscheidung 106). Die Dateien sind
**unveränderte Originaltexte** aus den unten genannten offiziellen Quellen; nur die Dateinamen unter `pdfiumcore/`,
`pdfium-binaries/`, `cswinrt/`, `cppsharp/` und `velopack/` sind angepasst (Endung `.txt`). Ausnahmen mit Herkunft in der
Tabelle: `velopack/rust-libraries.txt` ist eine erzeugte Sammlung, `velopack/vbaccelerator.txt` und
`windows-sdk/redist.txt` sind Text von Webseiten ohne HTML. Die Prüfsumme (SHA-256) gilt für die Datei, wie
sie hier liegt; `.gitattributes` schützt den Ordner vor Zeilenende-Umwandlung, `LicenseFileTests` vergleicht die
Prüfsummen. Stand der Prüfung: 2026-12-30. Übersicht und Bewertung: [THIRD-PARTY-LICENSES.md](../THIRD-PARTY-LICENSES.md).

## Pflichthinweise

Portions of this software are copyright © 2026 The FreeType Project (www.freetype.org). All rights reserved.
(FreeType License, Abschnitt „Introduction“; 2026 ist das Jahr der verwendeten FreeType-Version 2.15.0.)

This software is based in part on the work of the Independent JPEG Group.
(IJG License, `pdfium/libjpeg_turbo.ijg` Bedingung 3 und `pdfium/libjpeg_turbo.md`.)

This product includes software developed by vbAccelerator (http://vbaccelerator.com/).
(vbAccelerator Software License, `velopack/vbaccelerator.txt` Bedingung 3; die Klasse `ShellLink` in `Velopack.dll`.)

Für die enthaltene Datei Microsoft.Windows.SDK.NET.dll gelten die Microsoft-Lizenzbedingungen des Windows SDK (Ordner licenses/windows-sdk), nicht die MIT-Lizenz. Wer PDF-Viewer benutzt oder weitergibt, stimmt ihnen zu.
(Windows-SDK-Lizenz, `windows-sdk/sdk_license.rtf` Abschnitt 2.a(ii).)

## PDFium und die in `pdfium.dll` enthaltenen Bibliotheken (`pdfium/`)

Quelle: Release-Archiv `pdfium-win-x64.tgz` von bblanchon/pdfium-binaries, Tag `chromium/8244` („PDFium
162.0.8244.0“, veröffentlicht 2026-12-29), Ordner `licenses/`:
https://github.com/bblanchon/pdfium-binaries/releases/download/chromium/8244/pdfium-win-x64.tgz
Die Archive `pdfium-win-x86.tgz` und `pdfium-win-arm64.tgz` enthalten byte-gleiche Lizenzdateien. Die `pdfium.dll`
der Archive ist byte-gleich mit der im NuGet-Paket bblanchon.PDFium.Win32 162.0.8244 (x64 SHA-256
`f8cea576810eeec19bb58c26a9119759c50d9e418d6be39057e6b1437ef7f760`); die Texte gehören also genau zu der Bibliothek, die
die App mitliefert. Build ohne V8 und ohne XFA (`args.gn` des Archivs). Versionen und Revisionen der Bibliotheken
stammen aus `third_party/*/README.pdfium` bzw. `DEPS` von PDFium im Zweig `chromium/8244`
(https://pdfium.googlesource.com/pdfium/+/refs/heads/chromium/8244/DEPS).

Nicht übernommen ist `rust-library.html` aus dem Archiv (Hinweise zur Rust-Standardbibliothek): PDFium verlangt Rust seit Dezember 2026 zum
Bauen, in dieser `pdfium.dll` steckt aber kein Rust-Code. Er gehört zu XFA (PNG), Skia und Fontations, und die sind hier abgeschaltet; in den drei
DLLs (x64, x86, arm64) findet sich keine Spur davon (Entscheidung 193). libpng gibt es in PDFium nicht mehr.

| Datei | Komponente | Version / Revision | Lizenz | SHA-256 |
|---|---|---|---|---|
| `pdfium/pdfium.txt` | PDFium | 162.0.8244.0 (`chromium/8244`, Commit `2be387ab2df4`) | BSD-3-Clause, dazu Apache-2.0 | `961eacd9633fff6d051db7208b755e9210e30efac7adec3e6a6d52798f0ccf0e` |
| `pdfium/abseil.txt` | Abseil (abseil-cpp) | Revision `2ff965e713ee` | Apache-2.0 (kein NOTICE im Repository) | `f54fff0b905df5b3464527c652a30e903b172d6dcab4d89b5e6f105d5e4a4603` |
| `pdfium/agg23.txt` | Anti-Grain Geometry | 2.3 | AGG-Lizenz (permissiv) | `c110d3ea2ad77467ce0dcff7d3337e6c8be8049a5103f4b9bd5fd911a77972e5` |
| `pdfium/brotli.txt` | Brotli (Entpacken) | Revision `c4af64aa2d6d` | MIT | `60ae0f13e76cc2eaaa108677eefa4ce16b647f6bbe8cf0a1ac9429d82eca7248` |
| `pdfium/dragonbox-Apache2-LLVM.txt` | Dragonbox | Revision `beeeef91cf6f` | Apache-2.0 mit LLVM-Ausnahme | `4964a7aaf2801a42d2342d2f5bbccd2126be7a5d8d46150e1338a43ea70da5de` |
| `pdfium/dragonbox-Boost.txt` | Dragonbox | Revision `beeeef91cf6f` | Boost Software License 1.0 (Wahlrecht) | `beb8e42e9d6b4284e03304d05a81a0755200a965fc8d0a5e0aea1e84cf805d6e` |
| `pdfium/fast_float.txt` | fast_float | Revision `dd25733fc731` | MIT | `bf1b57355feca8fce77ee95f48002f8d4789fb71b30ec7599c06cda4901fbb2b` |
| `pdfium/freetype.txt` | FreeType | 2.15.0 (`VER-2-15-0-66`, Revision `28c9638df388`) | FreeType License (FTL) | `f4b133e25df1f86ad3ffea453aa0e613f0474f34778dbbb3e437e7b2724937d8` |
| `pdfium/harfbuzz.txt` | HarfBuzz | Revision `c8f3caa93552` | „Old MIT“ | `bd836c0ddca8ea0bab54a03cd32b6ff7256cbb3840fca2edc1249a4ed92c5b02` |
| `pdfium/highway.txt` | Highway | Revision `2607d3b5b011` | Apache-2.0 (kein NOTICE im Repository) | `c71d239df91726fc519c6eb72d318ec65820627232b2f796219e87dcf35d0ab4` |
| `pdfium/icu.txt` | ICU | Revision `d3c612f44146` | Unicode License v3 (mit weiteren Hinweisen) | `93679f4389d53b6835d89843f251844fb9bc455b35bab036d3c8e7abe497a47a` |
| `pdfium/lcms.txt` | Little-CMS (lcms2) | 2.19.1 (Revision `21c582a594fe`) | MIT | `7312b68c5b25e9bf2b828706fb4e29588f22705112f411fd42e1f7d84c3d139a` |
| `pdfium/libjpeg_turbo.ijg` | libjpeg-turbo (IJG README) | Revision `640f254ad0fa` | IJG License | `db16a04128171879c60708d171b88d97345a2dd20f9bfc173680a4497c73f704` |
| `pdfium/libjpeg_turbo.md` | libjpeg-turbo | Revision `640f254ad0fa` | IJG, BSD-3-Clause, zlib | `3c5eb552a257568606ee52e9291db3ac72e768b164d4c39a164e56d12c643f93` |
| `pdfium/libopenjpeg.txt` | OpenJPEG | 2.5.4 (Revision `6c4a29b00211`) | BSD-2-Clause | `c5ab0890a737c2dfa7ba675036554f6d17741d98629b0c2a145354d00617e6b2` |
| `pdfium/libyuv.txt` | libyuv | Version 1993 (Revision `8fde69a19036`) | BSD-3-Clause | `91b2be0a4696a7f98e38ec95d53fb3c1e8a476ce7246f54390276f94d9508ec2` |
| `pdfium/llvm-libc.txt` | LLVM libc | Revision `a2c6266803b7` | Apache-2.0 mit LLVM-Ausnahme | `3b6226c32e168c83b891d8d6f0d3c29c2116dc3ef93dc93c307b54f279ecf383` |
| `pdfium/simdutf.txt` | simdutf | Revision `f7356eed293f` | MIT (Wahlrecht Apache-2.0) | `c172a0ba936ff31230febb5dad869e25cb7c1a07480c7a381be8cf011bb52719` |
| `pdfium/zlib.txt` | zlib (Chromium-Fassung) | Revision `02826dbec8ef` | zlib License | `2935ca50d86084237a0a7910914c0b1609b2d102dd3dd21ef006b6c3d0326fb2` |

`pdfium/pdfium.txt` ist inhaltsgleich mit `LICENSE` von PDFium im Zweig `chromium/8244`; das Build-Skript von
pdfium-binaries entfernt nur die Kommentarzeichen `// ` am Zeilenanfang
(https://pdfium.googlesource.com/pdfium/+/refs/heads/chromium/8244/LICENSE). In `libjpeg_turbo.md` ändert es nur den Link auf `libjpeg_turbo.ijg`. PDFium selbst hat keine NOTICE-Datei.

## Weitere Komponenten

| Datei | Komponente | Version | Lizenz | Quelle | SHA-256 |
|---|---|---|---|---|---|
| `pdfium-binaries/LICENSE.txt` | bblanchon/pdfium-binaries (Build der `pdfium.dll`, NuGet-Paket bblanchon.PDFium.Win32) | 162.0.8244 (Repository-Commit `486c5c4576bd` laut `.nuspec`) | MIT (das NuGet-Paket ist als Apache-2.0 deklariert) | `LICENSE` aus demselben Archiv wie `pdfium/`; gleich mit https://github.com/bblanchon/pdfium-binaries/blob/486c5c4576bd933f65782194e7ea62babe41e9be/LICENSE plus dem Satz des Archivs zum Ordner `licenses/` | `8854f4388f1ca13b3ad9baa42e95f5546b4c0b17109c159256d3eca7be39b09b` |
| `pdfiumcore/LICENSE.txt` | PDFiumCore (`PDFiumCore.dll`) | 157.0.8100 (Commit `9818b101e713` laut `.nuspec`) | Apache-2.0 (kein NOTICE im Repository) | https://raw.githubusercontent.com/Dtronix/PDFiumCore/9818b101e713409e033b5489cb41c949e953dced/LICENSE | `c71d239df91726fc519c6eb72d318ec65820627232b2f796219e87dcf35d0ab4` |
| `cswinrt/LICENSE.txt` | C#/WinRT (`WinRT.Runtime.dll`) | 2.2.0.48161 (Commit `8649ee3eeb24` aus der Produktversion der DLL in Microsoft.Windows.SDK.NET.Ref 10.0.19041.57) | MIT (kein NOTICE im Repository) | https://raw.githubusercontent.com/microsoft/CsWinRT/8649ee3eeb2445ca2a36d80d878ef60b96a6c65d/LICENSE | `9906940f61b1f0b533fa7d99baf55178b2808fbe113ea51dfbfad8572ccd5f2b` |
| `cppsharp/LICENSE.txt` | CppSharp (sieben Quelldateien der Laufzeit, einkompiliert in `PDFiumCore.dll`) | Commit `87dd4352d11c` (Submodul von PDFiumCore zum Commit oben) | MIT | https://raw.githubusercontent.com/mono/CppSharp/87dd4352d11cf7a5f48c8582b71a2aaa0b93c746/LICENSE | `e0cd2de9e19b15163a58bbefe9b882001792a2b4654406de01b0aa83e8e19dd6` |
| `dotnet/LICENSE.txt` | .NET: das Startprogramm (apphost), aus dem das .NET SDK `PdfViewer.exe` und `PdfViewer.Worker.exe` erzeugt | 10.0 (Text aus `v10.0.16`; die Revision bestimmt das SDK beim Bauen) | MIT | https://raw.githubusercontent.com/dotnet/runtime/v10.0.16/LICENSE.TXT | `cfc21f5e8bd655ae997eec916138b707b1d290b83272c02a95c9f821b8c87310` |
| `dotnet/THIRD-PARTY-NOTICES.txt` | .NET: Hinweise zu Drittanbietern | wie oben | verschiedene, siehe Text | https://raw.githubusercontent.com/dotnet/runtime/v10.0.16/THIRD-PARTY-NOTICES.TXT | `3f444ebe8821cd7f1ed6c574ac29fff8c5b13424da97f9b72894812b5c390d46` |
| `velopack/LICENSE.txt` | Velopack (`Velopack.dll`; `Update.exe`, `Squirrel.exe`, `PDF-Viewer_ExecutionStub.exe` und das Setup aus vpk 1.2.161) | 1.2.161 (Commit `92d6a1c91716` laut `.nuspec`) | MIT (kein NOTICE im Repository) | https://raw.githubusercontent.com/velopack/velopack/92d6a1c91716729d449034df5c50307dcce39493/LICENSE | `91845db83551c877ebbb1118e0fb92e4e527290d23b995c55dcd438b3293943f` |
| `velopack/rust-libraries.txt` | Rust-Bibliotheken (222), Rust-Standardbibliothek und übernommene Codeteile in `Update.exe`, `Squirrel.exe`, `PDF-Viewer_ExecutionStub.exe` und im Setup | Velopack 1.2.161, Versionen je Bibliothek im Text | MIT, Apache-2.0, BSD, ISC, Zlib, Unicode-3.0, CDLA-Permissive-2.0 | erzeugt mit `samples/New-VelopackLicenses.ps1` aus `Cargo.lock` zum Commit oben und den Paketen von https://crates.io | `1fb0017b55318cc6e45e30658a89157f64f817774d25f3f916bf91e5407bac3f` |
| `velopack/webview2-loader.txt` | WebView2 Loader (`WebView2LoaderStatic.lib`, einkompiliert in `Update.exe` und Setup) | 1.0.3800.47 | BSD-3-Clause | `LICENSE.txt` aus dem NuGet-Paket Microsoft.Web.WebView2 1.0.3800.47, dessen Bibliothek byte-gleich mit der in webview2-com-sys 0.39.1 ist | `0af8f1b807512aae39c2ac1aa4d0cae65cabecb6fd554b8439a5162a0d6eca55` |
| `velopack/webview2-loader-notice.txt` | WebView2 Loader: Hinweise zu Drittanbietern | 1.0.3800.47 | BSD-3-Clause, MIT | `NOTICE.txt` aus demselben Paket | `106423785c5b7eba0a8e61d1837f2132e9c828e20ad530f565d981c1df60dd90` |
| `velopack/vbaccelerator.txt` | vbAccelerator `ShellLink` (Klasse in `Velopack.dll`, Quelle im Kopf von Velopacks `ShellLink.cs` genannt) | Lizenz 1.0 | vbAccelerator Software License (auf Basis der Apache-Lizenz 1.1, Hinweis verlangt) | Text (ohne HTML) von http://www.vbaccelerator.com/home/The_Site/Usage_Policy/article.asp | `cf55169b5e8a64c82c74c5a7d5b127456e5cf8eb2ddc6db243e1700181583d2f` |
| `velopack/reactive-extensions.txt` | Reactive Extensions, Ix (Hilfsmethoden in `Velopack.dll`, `EnumerableExtensions.cs` mit Copyright von Microsoft Open Technologies) | Lizenz aus `ixnet-v3.2.0` | Apache-2.0 (voller Text: `pdfiumcore/LICENSE.txt`) | https://raw.githubusercontent.com/dotnet/reactive/ixnet-v3.2.0/LICENSE | `ed9a91224f26ea2dd074dcf0695e53a44c11dd824bf477b55561ae5a108ef587` |
| `windows-sdk/sdk_license.rtf` | Windows-SDK-Projektion (`Microsoft.Windows.SDK.NET.dll`, Paket Microsoft.Windows.SDK.NET.Ref) | Paket 10.0.19041.57, DLL 10.0.19041.55; Lizenztext `EULAID:WIN10SDK.RTM.AUG_2018_en-US` | Microsoft Software License Terms – Windows SDK for Windows 10 | `licenseUrl` des `.nuspec` https://aka.ms/WinSDKLicenseURL → https://download.microsoft.com/download/0/F/F/0FF2B061-47DD-4F55-89B6-FD1D8C44F14D/sdk_license.rtf (Last-Modified 2025-01-18) | `dd07eb178e00c6bba4148457fc00ff77cd4887eb521d504186fe59c9ec8bbe62` |
| `windows-sdk/redist.txt` | REDIST.TXT-Liste zur Windows-SDK-Lizenz (Abschnitt 2.a), Einleitung und Abschnitt „Microsoft.Windows.SDK.NET.Ref“ | „UPDATED 10/21/2024“ | Teil der Lizenzbedingungen | Text (ohne HTML) von https://learn.microsoft.com/en-us/legal/windows-sdk/redist (Link der Lizenz `go.microsoft.com/fwlink/?LinkId=524842`), Auszug | `a52f2f9a17b60af8a883f4286f9cd2d9cc71102b393a71b0e789fa188504cd33` |

Die .NET-Laufzeit wird nicht mitgeliefert (framework-abhängige Veröffentlichung); nur das Startprogramm in `PdfViewer.exe` und `PdfViewer.Worker.exe`
stammt aus .NET.

Velopack (ergänzt 2026-12-18, README Entscheidungen 143–147): `velopack/LICENSE.txt` gilt für die .NET-Bibliothek und für
die in Rust geschriebenen Programme `Update.exe`, Setup und Stub, die vpk aus demselben Repository mitbringt. Diese
Programme enthalten Rust-Bibliotheken, deren Texte Velopack nicht mitliefert; sie stehen seit 2026-12-19 gesammelt in
`velopack/rust-libraries.txt` (README, Entscheidung 154). Nach jedem Velopack-Update neu erzeugen. `zstd` wird unter
BSD-3-Clause und `self_cell` unter Apache-2.0 benutzt, nicht unter der jeweils wahlweise angebotenen GPL.
