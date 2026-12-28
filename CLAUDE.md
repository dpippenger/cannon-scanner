# Flatbed Scan

Windows desktop app (C#, .NET 10, Avalonia 12) that scans from a Canon PIXMA TS6000 flatbed over eSCL and
saves multi-page PDFs. Written to replace Canon's unsupported software. Must run natively on both
Intel/AMD (`win-x64`) and Snapdragon (`win-arm64`) PCs.

Read `specs/app.md` for behavior and `specs/escl-scanning.md` for the protocol and what the printer reported.
Update them, and the status table in `README.md`, when a change makes them wrong.

## Commands

    powershell -ExecutionPolicy Bypass -File test.ps1            # all tests, no printer needed
    powershell -ExecutionPolicy Bypass -File build.ps1           # both PC types, into publish\
    powershell -ExecutionPolicy Bypass -File fake-scanner.ps1    # simulated scanner on 127.0.0.1:8085
    dotnet test tests/Flatbed.Tests --filter "FullyQualifiedName~WaitsWhileBusy"    # one test
    dotnet run --project src/Flatbed.App                         # run from source

These need the .NET 10 SDK. If `dotnet` is missing, ask before installing it.

## Layout

- `src/Flatbed.Core`: no UI and no NuGet packages. Discovery (`ScannerDiscovery`), protocol (`EsclClient`,
  `ScannerCapabilities`), output (`PdfWriter`, `Jpeg`, `ScannedPage`).
- `src/Flatbed.App`: the Avalonia window. Logic is in `MainWindow.axaml.cs`, with no MVVM framework.
- `tools/FakeScanner`: eSCL server used by both the tests and `fake-scanner.ps1`.
- `tests/Flatbed.Tests`: xUnit. `fixtures/ts6000-capabilities.xml` is the real printer's reply; don't edit it.

## Rules that are easy to break

- Embed the scanner's JPEG bytes in the PDF unchanged. Rotation is a page property, never a re-encode.
- Always DELETE the scan job, including after an error or a cancel, or the scanner can stay busy.
- Use only the path of the job's `Location` header. Printers often put an unresolvable host name in it.
- Match XML elements by local name. Printers disagree on namespace prefixes.
- Save PDFs through a temporary file, so a failed save can't damage an existing one.
- Throw `ScannerException` for expected failures. Its message is shown to the user as it is, so write it in plain words.
- Warnings are errors, and nullable reference types are on (`Directory.Build.props`).

## Working with the real printer

- Its last known address is 10.2.0.128. The router may give it a new one.
- A test scan moves the scan head and captures whatever is on the glass, so ask before starting one.
- Don't add its serial number or UUID to files here.

## Files that aren't part of the source

`FlatbedScan-Intel-AMD-x64*` is a downloaded build, and `test-scan.jpg` and `test-scan-request.xml` came from the
first real scan. Leave them alone unless asked. `bin/`, `obj/` and `publish/` are build output.

A port to Bun was started and dropped. C# is the version to maintain.
