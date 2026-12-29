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
| Automated tests | All 20 pass on Linux and, in GitHub's CI, on Windows. |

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

GitHub also runs the tests and builds both versions for every pull request and every change to `main`.
The builds can be downloaded from the run's page, under **Artifacts**, for 14 days.

## Release it

GitHub makes a release when a version tag is pushed. Pick the next version number, then run:

    git tag v0.2.0
    git push origin v0.2.0

A few minutes later the **Releases** page has a new release with three files:
`FlatbedScan-0.2.0-Intel-AMD-x64.exe`, `FlatbedScan-0.2.0-Snapdragon-arm64.exe` and `SHA256SUMS.txt`,
which holds their checksums. If a test fails, no release is made. A tag with a hyphen, such as
`v0.2.0-rc1`, is marked as a pre-release.

Until signing is set up, the downloads are unsigned and Windows warns about an unknown publisher.
Signing uses Microsoft's [Artifact Signing](https://learn.microsoft.com/azure/artifact-signing/quickstart).
It costs about $10 a month, and a person, as opposed to a company, must live in the US or Canada to sign up.
To turn it on:

1. In the Azure portal, create an Artifact Signing account, complete identity validation, and create a
   **Public Trust** certificate profile.
2. Create an app registration in Microsoft Entra ID. On that certificate profile, not on the whole account,
   give it the **Artifact Signing Certificate Profile Signer** role.
3. Give the app registration a federated credential for **GitHub Actions**: this repository, entity type
   **Environment**, environment name `release`. In the repository's **Settings**, **Environments**, that
   environment accepts only `v` tags. Keep it that way: whatever can run in it can sign.
4. In the repository, open **Settings**, **Secrets and variables**, **Actions**, and add three secrets:
   `AZURE_CLIENT_ID` and `AZURE_TENANT_ID` from the app registration's overview page, and
   `AZURE_SUBSCRIPTION_ID` from the signing account's overview page.
5. On the **Variables** tab, add `ARTIFACT_SIGNING_ENDPOINT` (the signing account's **Account URI**) and
   `ARTIFACT_SIGNING_CERTIFICATE_PROFILE_NAME`. Add `ARTIFACT_SIGNING_ACCOUNT_NAME` last: once it has a
   value, every release is signed, and one that can't be signed fails without publishing anything.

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
| `.github/workflows` | What GitHub runs: `ci.yml` for tests and builds, `release.yml` for releases |
| `.github/dependabot.yml` | Has Dependabot open pull requests for newer libraries and GitHub Actions, once a week |
| `global.json` | Keeps the build on the .NET 10 SDK when a newer one is also installed |
| `CLAUDE.md` | Notes for Claude when working on this code |
