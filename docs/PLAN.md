# Wormhole.NET plan

A .NET library and CLI for [wormhole.app](https://wormhole.app/). Terms such as *room* and *writer token* are defined in [CONTEXT.md](../CONTEXT.md).

## 1. Verdict

**Feasible.** Every requested feature can be built with plain HTTP and local encryption. No browser or account is needed. Two limits apply:

- Uploads over about 5 GB need peer-to-peer transfer, which is deferred to a later phase.
- Only the uploader can change a room's expiry, and only the uploader's machine can recover a lost share link.

The main risk is that Wormhole has no public API. This plan relies on the website's internal one, which can change without notice.

### How this was checked (2026-12-27)

- Uploaded, changed, downloaded and deleted dummy files through the real site while recording its requests.
- Read the site's own client code and its [security design](https://wormhole.app/security).
- Read [`wormhole-crypto`](https://github.com/SocketDev/wormhole-crypto), the MIT-licensed encryption library made for Wormhole.
- Read [`@ziuchen/wormhole-client`](https://www.npmjs.com/package/@ziuchen/wormhole-client), an unofficial JavaScript client that uses the same API.

The .NET client has since been tested against the service. Items still marked **(unverified)** have not.

## 2. Features

| Requested feature | Status | Notes |
|---|---|---|
| Upload local files | Covered | One or more files or folders, up to the server's limit (currently 5.5 GB encrypted) |
| Change expiry | Covered for owned rooms | At upload or later |
| Fetch the share link | Covered for owned rooms | Read from the upload history, then checked against the server |
| Delete a room by link | Covered for any valid link | Wormhole lets anyone with the full link delete it |
| Download all files | Covered | |
| Download specific files | Covered | Fetches only the parts it needs |

Also included, because the features above need them: showing a room's files and expiry, progress reporting, cancellation and JSON output.

### Limits imposed by Wormhole

- **Expiry values.** Lifetime is 1, 2, 6, 12 or 24 hours. Download limit is 1, 5, 10, 20, 50 or 100. We reject anything else locally. Defaults are 24 hours and 100 downloads.
- **Lifetime counts from creation.** Choosing 1 hour on a 3-hour-old room should therefore expire it at once **(unverified)**. The CLI asks for confirmation first.
- **Changing someone else's expiry is not supported.** The website uses the writer token, which is not in the link.
- **A lost link cannot be recovered from the server.** Wormhole never receives the secret key.
- **Previews and downloads both count.** In testing, previewing one file used one download, and so did "Download all". Viewing the page used none. The count appears tied to requesting download access, so we request it once per command, however many files are chosen.

### Not covered

| Feature | Why |
|---|---|
| Uploads over the server limit | Need WebRTC and WebTorrent. Rejected with a clear error now; see Phase 6 |
| Downloading direct-transfer rooms | Same reason |
| Adding or removing files in a room | The website offers no such action |
| Zip download | Files are saved individually; zipping is easy to do afterwards |
| Preview, report, QR code, email | Website conveniences outside the request |
| Package managers other than NuGet | The CLI is also available as self-contained downloads on the GitHub releases page |

## 3. Library API

Package `Wormhole.NET`, targeting `net10.0` and `net11.0`.

```csharp
namespace Wormhole;

public interface IWormholeClient
{
    Task<WormholeRoom> UploadAsync(
        IReadOnlyList<WormholeFile> files,
        WormholeRoomLifetime lifetime = WormholeRoomLifetime.OneDay,
        WormholeDownloadLimit downloadLimit = WormholeDownloadLimit.Hundred,
        IProgress<WormholeTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);

    // Does not use up a download. Throws WormholeRoomGoneException if expired or deleted.
    Task<WormholeRoomInfo> GetRoomInfoAsync(WormholeLink link, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(WormholeLink link, CancellationToken cancellationToken = default);

    // Uses up one download, however many files are selected.
    // A null filter selects every file. Without overwrite, an existing file is an error.
    Task<IReadOnlyList<WormholeDownloadedFile>> DownloadAsync(
        WormholeLink link,
        string destinationDirectory,
        Func<WormholeRoomFile, bool>? filter = null,
        bool overwrite = false,
        IProgress<WormholeTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);

    // Returns the room with its new expiry. A null argument leaves that value unchanged.
    Task<WormholeRoom> UpdateExpiryAsync(
        WormholeRoom room,
        WormholeRoomLifetime? lifetime = null,
        WormholeDownloadLimit? downloadLimit = null,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(WormholeLink link, CancellationToken cancellationToken = default);
}

public sealed class WormholeClient : IWormholeClient
{
    public WormholeClient(HttpClient httpClient);
}

public enum WormholeRoomLifetime { OneHour = 3600, TwoHours = 7200, SixHours = 21600, TwelveHours = 43200, OneDay = 86400 }
public enum WormholeDownloadLimit { One = 1, Five = 5, Ten = 10, Twenty = 20, Fifty = 50, Hundred = 100 }

public sealed record WormholeLink : IParsable<WormholeLink>   // RoomId, SecretKey, ToUri()
// A room you uploaded. Holds the writer token, which is needed to change its expiry.
public sealed record WormholeRoom(WormholeLink Link, string WriterToken, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt, WormholeDownloadLimit DownloadLimit, IReadOnlyList<WormholeRoomFile> Files);
// What any valid link reveals about a room.
public sealed record WormholeRoomInfo(string RoomId, IReadOnlyList<WormholeRoomFile> Files, DateTimeOffset ExpiresAt,
    int DownloadLimit, int RemainingDownloads, WormholeUploadState UploadState);
public sealed record WormholeRoomFile(string Path, long Size);
public sealed record WormholeDownloadedFile(WormholeRoomFile File, string LocalPath);
public sealed record WormholeTransferProgress(WormholeTransferStage Stage, long CompletedBytes, long TotalBytes);

// A local file or stream to upload. Files already in a room are WormholeRoomFile.
public sealed class WormholeFile
{
    public static WormholeFile FromPath(string path, string? roomPath = null);
    public static IReadOnlyList<WormholeFile> FromDirectory(string path);
    // The stream is opened more than once, so a factory is required.
    public static WormholeFile FromStream(string roomPath, long length, Func<Stream> open);
}

// Optional. The client never uses a store by itself.
public interface IWormholeUploadHistory
{
    Task SaveAsync(WormholeRoom room, CancellationToken cancellationToken = default);
    Task<WormholeRoom?> FindAsync(string roomId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WormholeRoom>> ListAsync(CancellationToken cancellationToken = default);
    Task RemoveAsync(string roomId, CancellationToken cancellationToken = default);
}
public sealed class WormholeUploadHistory(string filePath) : IWormholeUploadHistory;
```

Example:

```csharp
var client = new WormholeClient(httpClient);
var room = await client.UploadAsync(
    [WormholeFile.FromPath("report.pdf")],
    WormholeRoomLifetime.OneHour,
    WormholeDownloadLimit.Five);

Console.WriteLine(room.Link);
await client.UpdateExpiryAsync(room, downloadLimit: WormholeDownloadLimit.Ten);
await client.DownloadAsync(room.Link, "downloads", x => x.Path.EndsWith(".pdf"));
await client.DeleteAsync(room.Link);
```

All failures derive from `WormholeException`:

| Exception | Meaning |
|---|---|
| `WormholeRoomGoneException` | Expired, deleted or out of downloads |
| `WormholeInvalidKeyException` | The link's key is wrong |
| `WormholeUploadTooLargeException` | Over the server limit; includes both sizes |
| `WormholeRoomNotReadyException` | Upload unfinished, or a direct-transfer room |
| `WormholeProtocolException` | Unexpected response; the API may have changed |

## 4. CLI

Command `wormhole`, which clashes with magic-wormhole if both are installed. `<room>` is a share link, or a room ID found in the upload history.

| Command | Purpose |
|---|---|
| `wormhole upload <path>... [--expires 1h\|2h\|6h\|12h\|24h] [--downloads 1\|5\|10\|20\|50\|100] [--no-history]` | Upload and print the share link |
| `wormhole list [--all]` | List owned rooms that still exist; `--all` skips the server check |
| `wormhole link <room-id>` | Print the share link if the room still exists |
| `wormhole info <room>` | Show files, sizes and expiry without using a download |
| `wormhole expire <room> [--expires ...] [--downloads ...] [--yes]` | Change the expiry of an owned room |
| `wormhole download <room> [--file <glob>]... [--output <dir>] [--overwrite]` | Download all files, or only those matching |
| `wormhole delete <room> [--yes]` | Delete the room for everyone |
| `wormhole forget <room>\|--all [--yes]` | Remove rooms from the upload history without deleting them from Wormhole |

- Every command accepts `--json`. Results go to stdout; progress and errors go to stderr.
- `delete` and `forget` ask for confirmation. When there is no terminal they require `--yes`.
- With `--no-history`, the link cannot be looked up later and the expiry cannot be changed from the CLI.

| Exit code | Meaning |
|---|---|
| 0 | Success |
| 1 | Unexpected or network failure |
| 2 | Invalid arguments |
| 3 | Room gone |
| 4 | Not permitted: wrong key, or not an owned room |
| 5 | Too large, or needs direct transfer |

**History file.** `$XDG_STATE_HOME/wormhole-net/history.json` on Linux, and the per-user local application data folder on macOS and Windows. It holds secret keys and writer tokens, so on Unix it is created with mode `600`. Expired rooms are removed when the history is next read.

## 5. Protocol reference

Base URL `https://wormhole.app/api`. Authorization is `Bearer sync-v1 <base64 token>`.

| Call | Token | Purpose |
|---|---|---|
| `POST /room` | none | Send `readerToken` and `salt`; returns `id`, `writerToken`, `maxCloudSize` and expiry. Ignores an expiry sent with it |
| `PATCH /room/{id}/uploader-online` | writer | Keep-alive; the site repeats it every 30 s while uploading |
| `PATCH /room/{id}` | writer | Send `infoHash`, `encryptedTorrentFile`, `multiFile`, `sizeMb`. Answers `404` when another room, even a deleted one, used the same `infoHash` |
| `POST /room/{id}/b2/auth-upload` | writer | Send `numTokens`; returns Backblaze upload URLs. 5 worked and 11 gave a `500` |
| `POST /room/{id}/b2/finish-upload` | writer | Send `success`. Answers `400` unless an upload was started |
| `PATCH /room/{id}/expiration` | writer | Send `lifetime` (seconds), `maxDownloads` or both. Returns no expiry |
| `GET /room/{id}/salt` | none | Returns `salt` |
| `GET /room/{id}` | either | File list, upload state and expiry; `403` means a wrong key |
| `GET /room/{id}/cloud-state` | reader | Upload state |
| `GET /room/{id}/remaining-downloads` | either | Downloads left; `0` instead of `410` once the room is gone |
| `POST /room/{id}/b2/auth-download` | reader | Returns a Backblaze download URL and token. Uses up one download. Answers `400` until the upload is finished |
| `DELETE /room/{id}` | either | Deletes the room |

Calls answer `410` when a room is deleted, expired or out of downloads, and `404` when it never existed.

**Upload state.** `cloudState` is `not-started`, `uploading`, `uploaded`, `upload-failed`, or `sender-left` when the uploader is offline and nothing was uploaded. The file list is `null` until it is sent.

**Keys.** The secret key and room salt are 16 random bytes each. HKDF-SHA-256 derives the 16-byte reader token (info `authentication`) and file-list key (info `metadata`).

**File contents.** Each file is encrypted separately with RFC 8188 `aes128gcm`: 64 KiB records, a fresh salt per file, and the secret key as input. .NET's `AesGcm` supports this. An empty file is stored as its 21-byte header alone, without the final record the RFC asks for.

**File list.** A `.torrent` file encrypted with AES-128-GCM and stored as `IV + ciphertext + tag`. The IV is 16 bytes, which .NET's `AesGcm` rejects, so this step uses BouncyCastle.

**Storage.** The encrypted files are joined end to end and cut into pieces of about 5 MB. Piece *n* is stored in Backblaze as `{roomId}/{n}`. The torrent holds each piece's SHA-1 hash. Downloads come from `{downloadUrl}/file/socket-dev-prod/{roomId}/{n}` and accept `Range`, answering `200` instead of `206` when the range covers the whole piece.

**Torrent.** A room with several files is named `torrent` and lists each path in segments. A single file only has a name, so it loses its folder. A random `nonce` keeps the info hash unique.

## 6. Design

```text
Wormhole.NET.sln
Wormhole.NET/          library: all logic
Wormhole.NET.Cli/      argument parsing, output, history location
Wormhole.NET.Tests/    all tests: library, CLI and live
```

Code style and conventions are in [AGENTS.md](../AGENTS.md). Protocol, encryption and torrent types are `internal`; the test project reaches them through `InternalsVisibleTo`.

| Dependency | Used by | Version checked |
|---|---|---|
| `BouncyCastle.Cryptography` | Library | 2.7.0 |
| `System.CommandLine` | CLI | 3.0.1 |
| `Spectre.Console` | CLI progress and tables | 0.57.2 |
| `TUnit` | Tests | 1.95.10 |

- **Upload in two passes.** Piece hashes are sent before the pieces. The first pass encrypts and hashes; the second encrypts again with the same salts and uploads. This avoids holding 5 GB in memory or on disk.
- **Detect files that change during upload.** Compare each piece with its first-pass hash before sending. On a mismatch, stop and delete the room. This also prevents sending different data under the same key and nonce.
- **Bounded memory.** At most five pieces in flight, matching the website.
- **Clean up failures.** If an upload fails or is cancelled, try to delete the room.
- **Retries.** Retry network errors and `5xx` with backoff. After a failed Backblaze upload, request a new upload URL. Never silently repeat `auth-download`, because it may use another download.
- **Untrusted file names.** Names in a room come from someone else. Reject absolute paths and `..`, and never write outside the destination folder.
- **Safe writes.** Download to a temporary file and rename it only after decryption succeeds.
- **No secrets in errors or logs.** Never include share links, keys or tokens.

## 7. Testing

One project, `Wormhole.NET.Tests`, with `Library/`, `Cli/` and `Live/` folders.

**Unit tests (TUnit)** run by default, without network access:

- RFC 8188 examples, plus fixtures generated by `wormhole-crypto`, for encryption and decryption.
- File sizes around record and piece boundaries: 0, 1, 65,518, 65,519, 65,520 bytes, and files that span pieces.
- Torrent reading and writing, share link parsing, and unsafe file names.
- A fake Wormhole and Backblaze HTTP handler covering every client method, retries, cancellation, `403`, `410` and malformed responses.
- CLI parsing, output, exit codes and history, using a fake `IWormholeClient`.

**Live tests** are skipped unless `WORMHOLE_LIVE_TESTS=1`, using a TUnit skip attribute. They upload tiny dummy files, exercise every feature and always delete their rooms.

## 8. Phases

Phases 0 to 5 are implemented, except for the checks listed as open under Phase 1.

### Phase 0: Setup
Create `Wormhole.NET.sln` and the three projects at the repository root, shared build settings and the TUnit runner. Use `dotnet new sln --format sln`, because newer SDKs create `.slnx` by default. Add a `.gitignore` that covers build output and `TestResults/`.
**Done when** the build and an example test pass on both target frameworks. The .NET 10 runtime is needed to run its tests.

### Phase 1: Encryption and protocol proof
Build the encryption, torrent and share link code. Then settle the unverified points:

1. A room uploaded by our code opens in the browser, and the reverse.
2. Which request uses up a download.
3. What happens when the new lifetime has already passed, or the new limit is below the downloads already used.
4. The response for a room that never existed.
5. Whether Backblaze accepts partial (`Range`) requests with the download token. If not, fetch whole pieces.
6. How long a download token lasts. The one recorded looked like one hour, which matters for slow downloads.
7. How the website handles empty files and duplicate names.

Findings (2026-12-27):

- Item 1: works both ways, with several files, folders, empty files and duplicate names.
- Item 2: `auth-download` uses up the download. Fetching pieces afterwards does not.
- Item 3: setting the limit to the number of downloads already used ends the room at once. A lifetime that has already passed was not tested.
- Item 4: `404`, while a deleted room gives `410`.
- Item 5: yes, `Range` works.
- Item 6: not measured. When a token ends, the download stops with an error instead of using up another download.
- Item 7: the website uploads both. Duplicate names simply appear twice in the file list. We refuse them when uploading, and number them when downloading.

**Done when** the fixtures pass, item 1 works both ways, and section 5 is updated. If item 1 fails, stop and revisit this plan.

### Phase 2: Read and delete
`GetRoomInfoAsync`, `ExistsAsync`, `DownloadAsync` and `DeleteAsync`.
**Done when** all files or a chosen subset download byte for byte.

### Phase 3: Upload and expiry
`UploadAsync`, `UpdateExpiryAsync` and `WormholeUploadHistory`.
**Done when** a multi-file folder survives a round trip, and memory use stays flat for a large file.

### Phase 4: CLI
All commands in section 4.
**Done when** every library feature is available from the CLI, with tests for each exit code.

### Phase 5: Documentation
README with examples, limits, and a clear note that the project is unofficial.

### Packaging and distribution
Not a numbered phase: added after Phase 5. The library is published on NuGet as `Wormhole.NET`, and the CLI as the .NET tool `wormhole-net-cli` and as self-contained downloads for Windows, Linux and macOS. The workflows in `.github/workflows/` build and publish all of them.

### Phase 6 (later): Direct transfer research
Test whether a .NET WebRTC library can exchange a file with the website through its WebTorrent tracker. Build it only if that small test succeeds.
**Decide then** whether the size of the dependency is worth supporting 5-10 GB files.

## 9. Risks

| Risk | Response |
|---|---|
| Wormhole changes its internal API | Keep protocol code in one place, fail with `WormholeProtocolException`, and run the live tests before releases |
| Wormhole objects to unofficial clients | A keyword search of the [legal page](https://wormhole.app/legal) found no ban, but it was not fully reviewed. Read it, and consider asking Wormhole, before publishing |
| Heavy use looks like abuse | Limit concurrency, back off on errors, and keep live tests small and opt-in |
| Encryption mistakes | Use published examples and cross-check with `wormhole-crypto` in both directions |
| History file exposes secrets | User-only permissions, removal of expired rooms, and `--no-history` |
