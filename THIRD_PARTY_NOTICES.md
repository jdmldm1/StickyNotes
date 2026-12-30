# Third-Party Notices

StickyNotes++'s own source code is licensed under the [MIT License](LICENSE). It uses the NuGet
packages below, each under its own license. This file does not change the license of StickyNotes++'s
own code; follow the links for the exact terms.

## NuGet packages

| Package | Version | License | Source |
|---|---|---|---|
| [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore) | 10.0.12 | MIT | Includes SQLite (public domain) through SQLitePCLRaw (Apache-2.0) |
| [DocumentFormat.OpenXml](https://github.com/dotnet/Open-XML-SDK) | 3.1.0 | MIT | Word export |
| [System.Speech](https://github.com/dotnet/runtime) | 10.0.12 | MIT | Dictation |
| [QuestPDF](https://github.com/QuestPDF/QuestPDF) | 2024.10.3 | **QuestPDF Community License** | PDF export |

**QuestPDF is not MIT-licensed.** The app selects its Community license, which is free for individuals,
non-profits, open-source projects and organisations under the revenue limit in its terms; larger
commercial users need a paid QuestPDF licence. See <https://www.questpdf.com/license/> before
redistributing builds commercially.

## Windows components

OCR (`Windows.Media.Ocr`), WPF and Windows Forms are part of Windows and .NET and are used under their
own Microsoft licenses. The installer is built with the [WiX Toolset](https://github.com/wixtoolset/wix)
(MS-RL), which is not included in the app.
