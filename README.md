# pd-websocket-listener

A lightweight, self-hosted **WebSocket listener** built on `System.Net.HttpListener` (no ASP.NET Core, no third‑party WebSocket libraries). It exposes two authenticated endpoints that **receive** JSON messages from clients and deserialize them into strongly‑typed .NET objects:

| Endpoint                       | Inbound payload type | Purpose                                  |
| ------------------------------ | -------------------- | ---------------------------------------- |
| `ws://localhost:8080/api/image`  | `DicomTagInfo`       | DICOM tag information for a single image |
| `ws://localhost:8080/api/folder` | `Folder`             | Folder / dataset metadata                |

The server validates each message, logs it to the console, and replies with a small JSON acknowledgement.

---

## Table of contents

- [Features](#features)
- [Requirements](#requirements)
- [Project layout](#project-layout)
- [Build & run](#build--run)
- [Authentication](#authentication)
- [Endpoints & message contracts](#endpoints--message-contracts)
  - [`/api/image` — `DicomTagInfo`](#apiimage--dicomtaginfo)
  - [`/api/folder` — `Folder`](#apifolder--folder)
- [Server acknowledgement](#server-acknowledgement)
- [HTTP status codes](#http-status-codes)
- [Usage examples](#usage-examples)
  - [Browser (JavaScript)](#browser-javascript)
  - [Node.js (`ws` package)](#nodejs-ws-package)
  - [`wscat` CLI](#wscat-cli)
  - [.NET client (`ClientWebSocket`)](#net-client-clientwebsocket)
  - [PowerShell](#powershell)
- [Configuration](#configuration)
- [Notes for Windows (`HttpListener`)](#notes-for-windows-httplistener)
- [Troubleshooting](#troubleshooting)

---

## Features

- Plain **.NET 10** console application — no ASP.NET Core, no extra NuGet packages.
- Two routed WebSocket endpoints (`/api/image`, `/api/folder`).
- **HTTP Basic authentication** validated during the upgrade handshake.
- Buffers fragmented frames, deserializes UTF‑8 text JSON into POCOs.
- Per-message JSON acknowledgement (`{ "status": "ok" | "error", "message": "..." }`).
- Concurrent clients handled via `Task.Run` per accepted request.
- Graceful shutdown with `Ctrl+C`.

---

## Requirements

- **.NET SDK 10** (the project targets `net10.0`).
- Windows, Linux, or macOS. The default URL is `http://localhost:8080/`.
- On Windows, you may need to register a URL ACL or run elevated the first time (see [Notes](#notes-for-windows-httplistener)).

---

## Project layout

```
pd-websocket-listener/
├── Models/
│   ├── DicomTagInfo.cs   # Inbound payload for /api/image
│   └── Folder.cs         # Inbound payload for /api/folder
├── Program.cs            # HttpListener + WebSocket dispatch + auth + JSON parsing
├── pd-websocket-listener.csproj
└── README.md
```

---

## Build & run

From the repository root:

```powershell
dotnet build
dotnet run --project .\pd-websocket-listener.csproj
```

On startup you should see:

```
WebSocket listener started on ws://localhost:8080
Endpoints:
  ws://localhost:8080/api/image  -> expects DicomTagInfo JSON
  ws://localhost:8080/api/folder -> expects Folder JSON
Press Ctrl+C to exit.
```

Stop the server with `Ctrl+C`.

---

## Authentication

Both endpoints require **HTTP Basic authentication** during the WebSocket upgrade.

| Setting    | Value      |
| ---------- | ---------- |
| Username   | `pdAdmin`  |
| Password   | `1122aAaA` |
| Realm      | `pd-websocket-listener` |

The credentials are baked into `Program.cs` as constants (`BasicAuthUser`, `BasicAuthPass`). Change them there if you need different values.

The `Authorization` header sent by the client must look like:

```
Authorization: Basic cGRBZG1pbjoxMTIyYUFhQQ==
```

Where `cGRBZG1pbjoxMTIyYUFhQQ==` is `Base64("pdAdmin:1122aAaA")`.

If the header is missing or wrong, the server responds during the HTTP upgrade with:

```
HTTP/1.1 401 Unauthorized
WWW-Authenticate: Basic realm="pd-websocket-listener", charset="UTF-8"
```

> Most browsers/JS clients **do not** allow setting custom headers on the `WebSocket` upgrade. Use either the `ws://user:pass@host/...` URL form, or a non-browser client that supports headers (Node `ws`, .NET `ClientWebSocket`, `wscat`, etc.).

---

## Endpoints & message contracts

The server expects **UTF‑8 text frames** containing a single JSON object per WebSocket message. Property names are deserialized **case‑insensitively** (`InstitutionName`, `institutionName`, `INSTITUTIONNAME` all match — but underscored or differently‑named fields are not auto‑mapped).

### `/api/image` — `DicomTagInfo`

C# definition (`Models/DicomTagInfo.cs`):

| Property                    | Type       | Notes                                                              |
| --------------------------- | ---------- | ------------------------------------------------------------------ |
| `InstitutionName`           | string     | DICOM tag (0008,0080)                                              |
| `ReferringPhysicianName`    | string     | DICOM tag (0008,0090), `PN` value (e.g. `DOE^JOHN`)                |
| `StationName`               | string     | DICOM tag (0008,1010)                                              |
| `Manufacturer`              | string     | DICOM tag (0008,0070)                                              |
| `DimensionOrganizationType` | string     | DICOM tag (0020,9311), e.g. `3D`, `3D_TEMPORAL`, `TILED_FULL`      |
| `PixelSpacing`              | `double[]` | DICOM tag (0028,0030), 2 values: `[rowSpacing, columnSpacing]` mm  |
| `SpacingBetweenSlices`      | `double`   | DICOM tag (0018,0088), in mm                                       |
| `AcquisitionDateTime`       | `DateTime` | DICOM tag (0008,002A), ISO‑8601 (`2025-01-01T12:00:00Z`)           |

Sample payload:

```json
{
  "institutionName": "Sample Hospital",
  "referringPhysicianName": "DOE^JOHN",
  "stationName": "CT-01",
  "manufacturer": "ACME",
  "dimensionOrganizationType": "3D",
  "pixelSpacing": [0.7, 0.7],
  "spacingBetweenSlices": 1.0,
  "acquisitionDateTime": "2025-01-01T12:00:00Z"
}
```

### `/api/folder` — `Folder`

C# definition (`Models/Folder.cs`):

| Property            | Type     | Notes                            |
| ------------------- | -------- | -------------------------------- |
| `FolderUuid`        | `Guid`   | Standard GUID format             |
| `FolderName`        | string   | Folder display name              |
| `FolderDescription` | string   | Free‑text description            |
| `CreatorName`       | string   | Name of the user/system creator  |

Sample payload:

```json
{
  "folderUuid": "8f0a6b7e-1234-4abc-9def-0123456789ab",
  "folderName": "Study-001",
  "folderDescription": "Chest CT acquired on 2025-01-01",
  "creatorName": "pdAdmin"
}
```

---

## Server acknowledgement

For every received message, the server replies with a single text frame:

```json
{ "status": "ok",    "message": "DicomTagInfo received." }
{ "status": "ok",    "message": "Folder received." }
{ "status": "error", "message": "Invalid JSON: <details>" }
{ "status": "error", "message": "Payload was null." }
{ "status": "error", "message": "Only text JSON messages are supported." }
```

Binary frames are not supported.

---

## HTTP status codes

These apply to the initial HTTP upgrade request, **before** the WebSocket connection is established:

| Code | When                                                                |
| ---- | ------------------------------------------------------------------- |
| 101  | Upgrade succeeded → WebSocket session started                       |
| 400  | Path is correct but the request is not a valid WebSocket upgrade    |
| 401  | Missing or invalid `Authorization: Basic …` header                  |
| 404  | Path is neither `/api/image` nor `/api/folder`                      |

---

## Usage examples

In all examples replace the credentials if you've changed them in `Program.cs`.

### Browser (JavaScript)

Browsers don't allow custom headers on `WebSocket`, so use the userinfo form of the URL:

```html
<script>
  const ws = new WebSocket("ws://pdAdmin:1122aAaA@localhost:8080/api/image");

  ws.onopen = () => {
    ws.send(JSON.stringify({
      institutionName: "Sample Hospital",
      referringPhysicianName: "DOE^JOHN",
      stationName: "CT-01",
      manufacturer: "ACME",
      dimensionOrganizationType: "3D",
      pixelSpacing: [0.7, 0.7],
      spacingBetweenSlices: 1.0,
      acquisitionDateTime: new Date().toISOString()
    }));
  };

  ws.onmessage = (e) => console.log("ack:", e.data);
  ws.onerror   = (e) => console.error("ws error", e);
  ws.onclose   = (e) => console.log("closed", e.code, e.reason);
</script>
```

### Node.js (`ws` package)

```bash
npm install ws
```

```js
import WebSocket from "ws";

const ws = new WebSocket("ws://localhost:8080/api/folder", {
  headers: {
    Authorization: "Basic " + Buffer.from("pdAdmin:1122aAaA").toString("base64")
  }
});

ws.on("open", () => {
  ws.send(JSON.stringify({
    folderUuid: "8f0a6b7e-1234-4abc-9def-0123456789ab",
    folderName: "Study-001",
    folderDescription: "Chest CT acquired on 2025-01-01",
    creatorName: "pdAdmin"
  }));
});

ws.on("message", (data) => console.log("ack:", data.toString()));
ws.on("close", (code, reason) => console.log("closed", code, reason.toString()));
```

### `wscat` CLI

```bash
npm install -g wscat

wscat -c ws://localhost:8080/api/image \
      -H "Authorization: Basic $(echo -n 'pdAdmin:1122aAaA' | base64)"
```

Then paste a JSON payload and press Enter.

### .NET client (`ClientWebSocket`)

```csharp
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

using var ws = new ClientWebSocket();
var creds = Convert.ToBase64String(Encoding.UTF8.GetBytes("pdAdmin:1122aAaA"));
ws.Options.SetRequestHeader("Authorization", $"Basic {creds}");

await ws.ConnectAsync(new Uri("ws://localhost:8080/api/image"), CancellationToken.None);

var payload = new
{
    institutionName            = "Sample Hospital",
    referringPhysicianName     = "DOE^JOHN",
    stationName                = "CT-01",
    manufacturer               = "ACME",
    dimensionOrganizationType  = "3D",
    pixelSpacing               = new[] { 0.7, 0.7 },
    spacingBetweenSlices       = 1.0,
    acquisitionDateTime        = DateTime.UtcNow
};

var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);

var buffer = new byte[4096];
var result = await ws.ReceiveAsync(buffer, CancellationToken.None);
Console.WriteLine("ack: " + Encoding.UTF8.GetString(buffer, 0, result.Count));

await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
```

### PowerShell

```powershell
$creds  = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("pdAdmin:1122aAaA"))
$ws     = [System.Net.WebSockets.ClientWebSocket]::new()
$ws.Options.SetRequestHeader("Authorization", "Basic $creds")

$cts = [Threading.CancellationTokenSource]::new()
$ws.ConnectAsync([Uri]"ws://localhost:8080/api/folder", $cts.Token).GetAwaiter().GetResult()

$payload = @{
    folderUuid        = [guid]::NewGuid().ToString()
    folderName        = "Study-001"
    folderDescription = "Chest CT acquired on 2025-01-01"
    creatorName       = "pdAdmin"
} | ConvertTo-Json -Compress

$bytes  = [Text.Encoding]::UTF8.GetBytes($payload)
$buffer = [ArraySegment[byte]]::new($bytes)
$ws.SendAsync($buffer, [System.Net.WebSockets.WebSocketMessageType]::Text, $true, $cts.Token).GetAwaiter().GetResult()

$recv   = [byte[]]::new(4096)
$seg    = [ArraySegment[byte]]::new($recv)
$result = $ws.ReceiveAsync($seg, $cts.Token).GetAwaiter().GetResult()
[Text.Encoding]::UTF8.GetString($recv, 0, $result.Count)

$ws.CloseAsync([System.Net.WebSockets.WebSocketCloseStatus]::NormalClosure, "done", $cts.Token).GetAwaiter().GetResult()
```

---

## Configuration

All configuration lives in `Program.cs` as `const` values:

| Constant          | Default                  | Description                            |
| ----------------- | ------------------------ | -------------------------------------- |
| `BasicAuthUser`   | `pdAdmin`                | HTTP Basic username                    |
| `BasicAuthPass`   | `1122aAaA`               | HTTP Basic password                    |
| `ListenerPrefix`  | `http://localhost:8080/` | `HttpListener` URL prefix (with `/`)   |

> The prefix is HTTP — that's the syntax `HttpListener` uses for both `http://` and `ws://` traffic. Clients still connect using `ws://` URLs.

To listen on all interfaces, change the prefix to `http://+:8080/` (this requires an admin URL ACL on Windows; see below).

---

## Notes for Windows (`HttpListener`)

`System.Net.HttpListener` on Windows uses HTTP.sys, which restricts non‑admin users from binding arbitrary URLs. `http://localhost:*/` typically works without elevation. For other prefixes you have two options:

1. Run the console **as Administrator**, or
2. Register a URL ACL once (admin command prompt):

   ```powershell
   netsh http add urlacl url=http://+:8080/ user=Everyone
   ```

   To remove it later:

   ```powershell
   netsh http delete urlacl url=http://+:8080/
   ```

If you also need to open the firewall:

```powershell
New-NetFirewallRule -DisplayName "pd-websocket-listener 8080" `
    -Direction Inbound -Protocol TCP -LocalPort 8080 -Action Allow
```

---

## Troubleshooting

- **`HttpListenerException: Access is denied`**
  Either run the console as Administrator or register a URL ACL (see above).
- **`HttpListenerException: Failed to listen on prefix … because it conflicts with an existing registration`**
  Another process is already bound to that port/prefix. Stop it or pick a different port in `ListenerPrefix`.
- **Browser keeps disconnecting with code 1006 immediately after open**
  The `Authorization` header is missing/incorrect. Browsers can't set custom headers on `WebSocket`; embed the credentials in the URL (`ws://user:pass@host/…`) or use a non‑browser client.
- **`{"status":"error","message":"Invalid JSON: …"}`**
  The text frame wasn't valid JSON or didn't match the expected shape. Verify property names match the `DicomTagInfo` / `Folder` model (case‑insensitive matching is enabled, but underscores or different field names are not auto-mapped).
- **No ack received**
  Check the server console window for an exception or for "WebSocket connected" / "WebSocket disconnected" messages, and confirm you're sending a **text** frame (not binary).

