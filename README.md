# Flatbed Scan

A small Windows app that scans pages from a network flatbed and saves them as one PDF.
Made for the Canon PIXMA TS6000 series. It needs no Canon software and installs no driver:
it uses eSCL, the HTTP protocol behind AirPrint scanning.

## Status (28 December 2026)

| What | State |
|---|---|
| Scan request against the real TS6000 | Works. A 300 dpi color Letter page came back in about 17 seconds. The request was sent by hand, with the same content the app sends. |
| App on a Windows PC | Runs, and reported to work. |
| Multi-page PDF from real documents | Not confirmed yet. |
| Snapdragon (ARM64) version | Builds, but has not been run on a Snapdragon PC yet. |
| Automated tests | All 19 pass on Linux. Not run on Windows yet. |

## Use the app

1. Open `FlatbedScan.exe`. The app isn't signed, so Windows may warn about an unknown publisher.
   To run it anyway, choose **More info**, then **Run anyway**.
2. It searches for the scanner. If it finds nothing, open **Enter address** and type the IP address
   shown on the printer's screen.
3. Place a page on the glass and choose **Scan page**. Repeat for each page.
4. Rotate, reorder or delete pages if needed, then choose **Save as PDF**.

## Build it

Building needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on the PC, and an
internet connection the first time so it can download the libraries. Running the finished app needs neither.

Open a terminal in this folder:

    powershell -ExecutionPolicy Bypass -File test.ps1
    powershell -ExecutionPolicy Bypass -File build.ps1

`build.ps1` makes both versions:

- `publish\win-x64\FlatbedScan.exe` for Intel and AMD PCs
- `publish\win-arm64\FlatbedScan.exe` for Snapdragon PCs

Add `-Runtime win-x64` or `-Runtime win-arm64` to build only one. Only the `.exe` is needed to run the app;
the `.pdb` files next to it are for debugging.

To try the app without the printer, run `fake-scanner.ps1` the same way, leave it open, and enter
`127.0.0.1:8085` as the address in the app.

## What's in this folder

| Path | Contents |
|---|---|
| `src/Flatbed.Core` | Scanner discovery, the eSCL client and the PDF writer |
| `src/Flatbed.App` | The desktop app (Avalonia) |
| `tests/Flatbed.Tests` | Automated tests, with sample scans and the TS6000's own capabilities reply |
| `tools/FakeScanner` | The simulated scanner |
| `specs/app.md` | What the app does and how it is put together |
| `specs/escl-scanning.md` | How scanning works over the network, and what the TS6000 reported |
| `build.ps1`, `test.ps1`, `fake-scanner.ps1` | Build tools |
| `CLAUDE.md` | Notes for Claude when working on this code |
