# Wormhole.NET

A .NET library and command line tool for [wormhole.app](https://wormhole.app/), the end-to-end encrypted file sharing service.

> **Unofficial.** This project is not affiliated with or endorsed by Wormhole. Wormhole has no public API, so this client uses the website's internal one, which can change and break it without notice.

With it you can:

- upload files and folders, and get a share link
- see a room's files and expiry without using up a download
- download all files of a room, or only some
- change the expiry of rooms you uploaded, and look up their links again
- delete a room

A *room* is one upload. Files are encrypted on your computer, and the key is only in the share link. Wormhole never receives it.

## Build

You need the .NET 11 SDK. The projects target `net10.0` and `net11.0`. There are no published packages yet.

```bash
dotnet build Wormhole.NET.sln
```

## Command line

After building, run `Wormhole.NET.Cli/bin/Debug/net11.0/wormhole`, or use `dotnet run --project Wormhole.NET.Cli -f net11.0 --` followed by the arguments. The name clashes with [magic-wormhole](https://github.com/magic-wormhole/magic-wormhole) if both are on your `PATH`.

```bash
# Upload files and folders. Only the link goes to the standard output.
wormhole upload report.pdf photos --expires 1h --downloads 5

# Look at a room. Quote the link, because it contains a '#'.
wormhole info 'https://wormhole.app/<room>#<key>'

# Download everything, or only some files.
wormhole download 'https://wormhole.app/<room>#<key>' --output downloads
wormhole download 'https://wormhole.app/<room>#<key>' --file '*.pdf' --file 'photos/*'

# Rooms you uploaded can be named by their ID.
wormhole list
wormhole link <room>
wormhole expire <room> --expires 24h --downloads 100
wormhole delete <room>

# Remove rooms from the upload history only. They stay on Wormhole until they expire.
wormhole forget <room>
wormhole forget --all
```

- `--expires` takes `1h`, `2h`, `6h`, `12h` or `24h`, and `--downloads` takes `1`, `5`, `10`, `20`, `50` or `100`. The defaults are `24h` and `100`.
- In `--file`, `*` stands for any text and `?` for any character. A pattern without `/` is compared with the file name alone, in any folder.
- Every command accepts `--json`. Results go to the standard output, and progress and errors to the standard error.
- `delete` and `forget` ask for confirmation, and so does `expire` when the new expiry has already been reached. Use `--yes` to skip the question, which is required when there is no terminal.

| Exit code | Meaning |
|---|---|
| 0 | Success |
| 1 | Unexpected or network failure |
| 2 | Invalid arguments |
| 3 | The room is gone |
| 4 | Not permitted: wrong key, or not a room you uploaded |
| 5 | Too large, or needs a direct transfer |

### Upload history

The tool keeps the rooms you upload in a file, which is the only way to recover a lost link or change an expiry later:

- Linux: `$XDG_STATE_HOME/wormhole-net/history.json`, by default in `~/.local/state`
- macOS and Windows: `wormhole-net/history.json` in your local application data folder

**The file holds secret keys in plain text.** On Linux and macOS only you can read it. Expired rooms are removed the next time it is read. Use `upload --no-history` to keep a room out of it, and `forget` to remove rooms from it.

## Library

```csharp
using Wormhole;

using var httpClient = new HttpClient();
var client = new WormholeClient(httpClient);

var room = await client.UploadAsync(
    [WormholeFile.FromPath("report.pdf"), .. WormholeFile.FromDirectory("photos")],
    WormholeRoomLifetime.OneHour,
    WormholeDownloadLimit.Five);
Console.WriteLine(room.Link);

var link = WormholeLink.Parse(room.Link.ToString());
var info = await client.GetRoomInfoAsync(link);
await client.DownloadAsync(link, "downloads", x => x.Path.EndsWith(".pdf"));

// Keep the room itself, not only its link: changing the expiry needs its writer token.
room = await client.UpdateExpiryAsync(room, downloadLimit: WormholeDownloadLimit.Ten);
await client.DeleteAsync(link);
```

`UploadAsync` and `DownloadAsync` report progress through `IProgress<WormholeTransferProgress>`. File contents are streamed, so memory use doesn't grow with the size of the files.

The timeout of the `HttpClient` applies to each request. An upload request carries about 5 MB, so raise the default of 100 seconds for slow connections.

`WormholeUploadHistory` stores uploaded rooms in a file, as the command line tool does. The client never uses it by itself.

| Exception | Meaning |
|---|---|
| `WormholeRoomGoneException` | The room expired, was deleted, ran out of downloads or never existed |
| `WormholeInvalidKeyException` | The key in the link, or the writer token, is wrong |
| `WormholeUploadTooLargeException` | The files are over the server's limit |
| `WormholeRoomNotReadyException` | The upload is unfinished, or the room needs a direct transfer |
| `WormholeProtocolException` | Wormhole sent something unexpected. Its API may have changed |
| `WormholeException` | The base of all the above, also used for network failures and damaged files |

Problems with local files are reported as `IOException` or `UnauthorizedAccessException`.

## Limits

- **Size.** Wormhole stores up to 5.5 GB per room, counted after encryption. The website sends larger uploads directly between browsers, which this project does not support.
- **Lifetime counts from the room's creation**, not from the last change.
- **Each download command uses up one download**, however many files it saves. If it fails halfway, trying again uses another one.
- **Only the uploader can change the expiry**, but anyone with the full link can delete the room.
- **A lost link cannot be recovered** unless the room is in your upload history.
- Files cannot be added to or removed from an existing room.

## Development

```bash
dotnet test Wormhole.NET.sln
```

This needs the .NET 10 and .NET 11 runtimes. With only .NET 11, add `-f net11.0`. Tests use no network, except for the ones that contact the real service, which are skipped unless `WORMHOLE_LIVE_TESTS=1` is set.

The protocol, the design and the plan are described in [docs/PLAN.md](docs/PLAN.md), the vocabulary in [CONTEXT.md](CONTEXT.md), and the code conventions in [AGENTS.md](AGENTS.md).

## License

See [LICENSE](LICENSE).
