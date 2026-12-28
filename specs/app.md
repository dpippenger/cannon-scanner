# App specification

## Purpose

Canon no longer properly supports the TS6000 on current Windows. This app keeps its flatbed useful: scan one or
more pages from the glass and save them as a single PDF, without Canon's software or a driver.

## What it does

**Finding the scanner.** On start, the app reconnects to the last scanner used. If that fails, or there is none,
it searches the network for 3 seconds and connects to the first scanner found. **Search again** repeats the
search, and **Enter address** accepts an IP address, a host name or a full URL.

**Scan options**

| Option | Choices | Default |
|---|---|---|
| Paper size | Letter, A4, whole glass | Letter |
| Quality | The scanner's own resolutions from 100 to 600 dpi | 300 dpi |
| Color mode | Color, grayscale | Color |

For the TS6000 that means 100, 150, 200, 300 and 600 dpi. It also offers 75 and 1200, which the app hides:
above 600 dpi a page is huge and gains nothing for documents.

**Pages.** Each scan adds one page to the end of the document. Pages can be previewed, rotated by 90 degrees,
moved up or down, and deleted after a confirmation. A scan in progress can be cancelled. Closing the app during
a scan cancels it, and the window stays open until the scanner has been told to drop the job.

**Saving.** All pages go into one PDF. The suggested name is `Scan <date> <time>` in Documents. Ctrl+S also saves.
Closing the app or starting a new document asks first if there are unsaved pages.

**Settings** (scanner address and name, paper, resolution, color) are kept in
`%APPDATA%\FlatbedScan\settings.json`. If that file is missing or unreadable, the defaults are used.

## PDF output

- PDF 1.4, written by the app itself with no PDF library.
- Each page holds the scanner's JPEG exactly as received, so saving loses no quality.
- Page size comes from the image's pixels and the requested resolution. If the resulting width is more than
  0.25 inch off the requested width, the scanner ignored the resolution, and the requested width is used instead.
- Rotation is stored as the page's `/Rotate` value.
- The file is written under a temporary name and then moved into place, so a failed save leaves any existing file intact.

## Structure

| Part | Responsibility |
|---|---|
| `ScannerDiscovery` | mDNS search on every network interface |
| `EsclClient` | Capabilities, scan jobs, retries, error messages |
| `ScannerCapabilities` | Reads what the scanner supports |
| `ScannedPage`, `Jpeg` | One page: JPEG bytes, real size and rotation |
| `PdfWriter` | Builds the PDF |
| `MainWindow` and the rest of `Flatbed.App` | The window, settings and dialogs |

`Flatbed.Core` uses only .NET itself. `Flatbed.App` adds Avalonia 12.2.2, which supports both PC types.

## Build output

One self-contained `.exe` per PC type, about 47 MB, with .NET included. It is not signed.

## Not included

- Text recognition (OCR): the PDFs are images and can't be searched.
- Document feeders and two-sided scanning. The TS6000 reports only a flatbed.
- Adding pages to an existing PDF, and image formats other than PDF.
- A Windows scanner driver: other programs can't scan through this app.
- Printing.
