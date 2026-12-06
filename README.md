# PDFTextSave

PDFTextSave is a desktop tool for extracting editable text from PDFs and page images, and printing rendered pages, even when a PDF’s permissions restrict copying or printing. It processes documents locally using OCR, saves in various formats and works offline. It's compatible with Windows 11, Ubuntu and Mac. (Tested on Windows and Ubuntu - I don't have a Mac but it probably works.) Supports English only.

![PDFTextSave on Windows 11 showing a sample PDF beside its recognised text](docs/pdftextsave-windows.jpg)

## Why I built it

I paid solicitors to write a document for me but the PDF they supplied had its security settings block me from copying the text. My text that I own! I built PDFTextSave to allow me to copy any text directly from OCR rendered pages. The same approach lets the app print page images when the PDF’s permissions block printing from a PDF viewer.

PDFTextSave needs to be able to open the document for viewing. If a PDF requires a password to open, the app cannot read it. OCR can misread characters, so check important text against the source. Text exports preserve the recognised words and basic paragraph breaks.

## Key features

- **Offline OCR** with bundled Tesseract and an English recognition model. The Windows build also offers Windows OCR.
- **Automatic processing** when you open or drop a PDF, PNG, JPEG, or BMP. Multi-page PDFs show the first recognised page while the remaining pages are processed.
- **Side-by-side review** with a source preview and editable recognised text. The preview fits the pane by default and supports zoom up to 600%, left-drag panning, and page navigation.
- **Text cleanup** with optional hard-wrap removal and a separate display-only line wrap. You can change either option after recognition.
- **Editable exports** to UTF-8 text (`.txt`) and Word (`.docx`).
- **Page image export and printing.** Save the current page, all pages, or a page range as JPEGs. Print a PDF from its rendered pages.
- **Fine Print mode** for small type, with PDF rendering up to 600 DPI.

## Platforms and testing

| Platform | Testing status |
| --- | --- |
| Windows 11, x64 | Built and tested on Windows 11. |
| Linux, x64 | Built and tested on Ubuntu 24.04 under WSL2 and WSLg. |
| macOS 14 or newer, Apple Silicon | Cross-built and inspected. The app has yet to be tested on a Mac. |
| Linux ARM64 and Intel Mac | Optional cross-builds. Runtime testing is pending. |

## Getting started

Download the package for your platform from [Releases](https://github.com/gazzaf/PDFTextSave/releases) and extract it. Keep the supplied files together so the app can find its OCR engine and language model.

- On **Windows**, run `PDFTextSave.exe`.
- On **Linux**, run `./PDFTextSave` from the extracted directory.
- On **macOS**, open `PDFTextSave.app`. The preview build is awaiting macOS testing and notarisation.

Choose or drop a file to start OCR. Review the text against the source page, then save it as text or Word. On macOS and Linux, printing requires a configured default CUPS printer and the `lp` command.

## License and credits

PDFTextSave is available under the [MIT License](LICENSE.txt). It uses PdfPig and SkiaSharp to render PDFs, Tesseract for OCR, and Avalonia for the macOS and Linux interface. Third-party components are distributed under their own licenses.

See the [macOS and Linux build notes](CrossPlatform/README.md) for packaging and smoke-test instructions.

To build the Windows executable, run `.\Build.ps1` in PowerShell from the repository root. The checked-in `Windows-x64/PdfRuntime/` holds the compile-time DLLs. To run the resulting executable, keep it beside the native rendering libraries and the `Tesseract/` folder from the Windows release package.
