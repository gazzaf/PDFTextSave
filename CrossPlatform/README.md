# PDFTextSave for macOS and Linux

The desktop port shares the Windows app's PdfPig and SkiaSharp rendering, Tesseract OCR and layout processing, and TXT, Word and JPEG export code. The Avalonia interface uses the bundled English model offline. The .NET runtime and native libraries are included in each archive.

## Open a preview build

- **Apple Silicon** is the primary Mac target. Extract `PDFTextSave-osx-arm64.tar.gz` and open `PDFTextSave.app`. The target is macOS 14 or newer. The Windows/WSL cross-build has no Developer ID signature or notarisation and still needs a launch and GUI test on macOS.
- **Linux x64** was tested on Ubuntu 24.04 under WSL and WSLg. Extract `PDFTextSave-linux-x64.tar.gz` and run `./PDFTextSave` from the extracted directory. Linux uses the usual desktop system libraries, including X11 or XWayland and Fontconfig. File pickers use the desktop integration provided by Avalonia.
- **Intel Mac** and **Linux ARM64** are optional builds. Their package binaries were cross-built and inspected, and still need a runtime test on the target platforms.

On macOS and Linux, **Print PDF** makes an image-only PDF in a temporary file and submits it to the system's default CUPS printer after confirmation. The system needs a configured printer and the `lp` command. Windows continues to use its print dialog.

## Build and verify

The build needs the .NET 10 SDK, Python 3, and a Conda-compatible package manager. Packaging a Linux target also needs `readelf`. The portable source lives here, and the shared engine source, English model and dependency notices are in the parent project. The build does not need a macOS SDK to compile the desktop code.

Run from this directory on Linux or macOS:

```sh
rid=linux-x64
subdir=linux-64
# For Apple Silicon, use rid=osx-arm64 and subdir=osx-arm64.
# Optional pairs are osx-x64 / osx-64 and linux-arm64 / linux-aarch64.
CONDA_OVERRIDE_OSX=14.0 micromamba create --yes --override-channels -c conda-forge \
  --platform "$subdir" --prefix "$PWD/bin/ocr-$rid" tesseract=5.5.3
dotnet publish -c Release -r "$rid" --self-contained -o "bin/publish-$rid"
python3 package.py "$rid" "bin/publish-$rid" "bin/ocr-$rid" dist
```

The archive includes the app license, third-party notices and the resolved OCR package URLs and hashes under `Tesseract/licenses/packages.json`. Building the Mac package on macOS applies an ad hoc signature. Public macOS distribution still needs a Developer ID signing and notarisation step.

For a runtime smoke test, choose a sample PDF with text on each page and run the executable from the extracted build:

```sh
./PDFTextSave --smoke-test /path/to/sample.pdf /path/to/test-output
```

On macOS the executable is at `PDFTextSave.app/Contents/MacOS/PDFTextSave`. This check exercises rendering, offline OCR, TXT, Word and JPEG export, and creation of the raster PDF used for printing. It does not send a print job.
