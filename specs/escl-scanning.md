# Scanning over the network with eSCL

eSCL is the HTTP and XML protocol behind AirPrint scanning. This describes the parts the app uses. The code is in
`src/Flatbed.Core/ScannerDiscovery.cs` and `EsclClient.cs`.

## 1. Find the scanner (mDNS)

The app sends a PTR query for `_uscan._tcp.local` (HTTP) and `_uscans._tcp.local` (HTTPS) to 224.0.0.251, port 5353.
It asks on every IPv4 interface, because a PC with WSL or a VPN has several, and repeats once after 0.7 seconds.

From the replies it takes the port (SRV record), the path (`rs` in the TXT record, default `eSCL`), the name (`ty`)
and the sender's IP address. When a scanner offers both HTTP and HTTPS, HTTP is used.

## 2. Read what it supports

`GET /eSCL/ScannerCapabilities`, with a 15 second limit. The app reads the flatbed section (`PlatenInputCaps`):
maximum size, resolutions and color modes.

## 3. Scan a page

| Step | Request | Expected reply |
|---|---|---|
| Start the job | `POST /eSCL/ScanJobs` with the settings below | 201, with the job's address in `Location` |
| Collect the page | `GET <job>/NextDocument` | 200, with the JPEG |
| Release the job | `DELETE <job>` | Any. Sent even after an error or a cancel |

Settings for a color Letter page at 300 dpi:

```xml
<?xml version="1.0" encoding="UTF-8"?>
<scan:ScanSettings xmlns:scan="http://schemas.hp.com/imaging/escl/2011/05/03"
                   xmlns:pwg="http://www.pwg.org/schemas/2010/12/sm">
  <pwg:Version>2.62</pwg:Version>
  <pwg:ScanRegions>
    <pwg:ScanRegion>
      <pwg:ContentRegionUnits>escl:ThreeHundredthsOfInches</pwg:ContentRegionUnits>
      <pwg:XOffset>0</pwg:XOffset>
      <pwg:YOffset>0</pwg:YOffset>
      <pwg:Width>2550</pwg:Width>
      <pwg:Height>3300</pwg:Height>
    </pwg:ScanRegion>
  </pwg:ScanRegions>
  <pwg:InputSource>Platen</pwg:InputSource>
  <scan:ColorMode>RGB24</scan:ColorMode>
  <pwg:DocumentFormat>image/jpeg</pwg:DocumentFormat>
  <scan:XResolution>300</scan:XResolution>
  <scan:YResolution>300</scan:YResolution>
</scan:ScanSettings>
```

- `Version` repeats the version the scanner reported.
- Width and height are always in 1/300 inch, whatever the resolution, and are limited to the size of the glass.
- `ColorMode` is `RGB24` or `Grayscale8`. If the scanner offers only one of the two, the app asks for that one.

## Problems and replies

| Reply | What the app does |
|---|---|
| 503 when starting or collecting | Waits 1 second and tries again, up to 60 times |
| 409 when starting | Says the scanner rejected the settings |
| 404 or 410 when collecting | Says the scanner stopped before sending the page |
| `Location` with an unknown host name | Uses only its path, with the address already in use |
| `Location` that can't be read as an address | Says the scanner didn't say where to collect the scan |
| No answer | Says the scanner can't be reached |
| Connection lost, or the limits below passed, during a reply | Says the connection dropped |

Any single request may take up to 5 minutes, reply included, because a 600 dpi page can be slow to arrive. A reply
may be up to 1 MB, or 256 MB for a page, so that a device which isn't a scanner can't fill the PC's memory.
HTTPS certificates are not checked, because printers sign their own.

## What the TS6000 reported (27 December 2026)

| Item | Value |
|---|---|
| Model | `TS6000 series` |
| eSCL version | 2.62 |
| Input | Flatbed only |
| Largest area | 2550 × 3508, which is 8.5 × 11.69 inches |
| Color modes | `Grayscale8`, `RGB24` (the printer's default) |
| Resolutions | 75, 100, 150, 200, 300, 600, 1200 dpi |
| Scan regions per job | 1 |
| Address at the time | `http://10.2.0.128/eSCL/` |

The reply is saved in `tests/Flatbed.Tests/fixtures/ts6000-capabilities.xml`, and a test checks that the app reads it
correctly.

**Test scan.** The settings above, sent to the printer from a Windows PC, returned a complete color page in about
17 seconds. The glass appeared to be empty, so this proved the protocol but not the image quality.

The other resolutions, grayscale and A4 are reported as supported but have no recorded test on the real printer.
