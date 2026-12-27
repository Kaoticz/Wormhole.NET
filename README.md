<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="Wormhole.NET/Assets/wormhole-net-logo-dark.svg">
    <img alt="Wormhole.NET" src="Wormhole.NET/Assets/wormhole-net-logo.svg">
  </picture>
</p>

<div align="center">

*Your files, on the other side, for a while*

</div>

<div align="center">

[![.NET Unit Tests][.NET-Badge]][.NET-Url]
[![CodeQL][CodeQL-Badge]][CodeQL-Url]
[![CodeFactor][CodeFactor-Badge]][CodeFactor-Url]
[![NuGet Downloads][Nuget-Downloads]][Nuget-Url]
[![NuGet Badge][Nuget-Badge]][Nuget-Url]
[![NuGet Nightly Badge][Nuget-Nightly-Badge]][Nuget-Url]

</div>

---

Wormhole.NET is a CLI application and .NET library for [wormhole.app](https://wormhole.app/), the end-to-end encrypted file sharing service. It uploads files and folders, downloads all files of a room or only some, changes the expiry of your rooms, finds their links again, and deletes them.

> **Unofficial.** This project is not affiliated with or endorsed by Wormhole. Wormhole has no public API, so this client uses the website's internal one, which can change and break it without notice.

A *room* is one upload. Files are encrypted on your computer, and the key is only in the share link. Wormhole never receives it.

## Installation

If you have `dotnet` installed, you can install Wormhole.NET as a NuGet tool. It needs .NET 10 or .NET 11.

```bash
dotnet tool install -g wormhole-net-cli
```

If you don't, download the version for your system from the [releases page][Releases]. It is available for Windows, Linux and macOS, on x64 and arm64, and needs nothing else installed.

The command is called `wormhole`, which clashes with [magic-wormhole](https://github.com/magic-wormhole/magic-wormhole) if both are on your `PATH`.

## Quick start

Upload files and folders to get a share link. Only the link goes to the standard output, so it is easy to pipe.

```bash
$ wormhole upload report.pdf photos --expires 1h --downloads 5
Expires on 2026-12-27 19:24 or after 5 downloads.
https://wormhole.app/<room>#<key>
```

Look at the files and expiry of a room, without using up a download. Quote the link, because it contains a `#`.

```bash
$ wormhole info 'https://wormhole.app/<room>#<key>'
Room:      <room>
Expires:   2026-12-27 19:24
Downloads: 5 of 5 left
┌──────────────────┬────────┐
│ File             │ Size   │
├──────────────────┼────────┤
│ report.pdf       │ 1.5 MB │
│ photos/beach.jpg │ 2.3 MB │
└──────────────────┴────────┘
```

Download everything, or only some files.

```bash
wormhole download 'https://wormhole.app/<room>#<key>' --output downloads
wormhole download 'https://wormhole.app/<room>#<key>' --file '*.pdf' --file 'photos/*'
```

Rooms you uploaded are kept in the [upload history](#upload-history), so you can name them by their ID.

```bash
$ wormhole list
┌────────┬───────────────────────┬────────┬──────────────────┬────────────────┐
│ Room   │ Files                 │ Size   │ Expires          │ Download limit │
├────────┼───────────────────────┼────────┼──────────────────┼────────────────┤
│ <room> │ report.pdf and 1 more │ 3.8 MB │ 2026-12-27 19:24 │ 5              │
└────────┴───────────────────────┴────────┴──────────────────┴────────────────┘
```

Get the link of a room again, change its expiry, or delete it.

```bash
wormhole link <room>
wormhole expire <room> --expires 24h --downloads 100
wormhole delete <room>
```

You can also remove rooms from the upload history only. They stay on Wormhole until they expire.

```bash
wormhole forget <room>
wormhole forget --all
```

To see all options of a command, ask for help with it.

```bash
wormhole upload --help
```

## NuGet

Wormhole.NET is also available as a library on NuGet, for .NET 10 and .NET 11. To add it to your .NET project, simply run the following command.

```
dotnet add package Wormhole.NET
```

To share files, create a `WormholeClient` and call its `UploadAsync` method.

```cs
using Wormhole;

using var httpClient = new HttpClient();
var client = new WormholeClient(httpClient);

var room = await client.UploadAsync(
    [WormholeFile.FromPath("report.pdf"), .. WormholeFile.FromDirectory("photos")],
    WormholeRoomLifetime.OneHour,
    WormholeDownloadLimit.Five);

Console.WriteLine(room.Link); // https://wormhole.app/<room>#<key>
```

With a share link, you can see what a room has and download all of its files, or only some.

```cs
var link = WormholeLink.Parse(room.Link.ToString());

// This does not use up a download.
var info = await client.GetRoomInfoAsync(link);

// This uses up one download, however many files are chosen.
await client.DownloadAsync(link, "downloads", x => x.Path.EndsWith(".pdf"));
```

You can also change the expiry of a room you uploaded, and delete any room. Keep the room itself, not only its link: changing the expiry needs its writer token.

```cs
room = await client.UpdateExpiryAsync(room, downloadLimit: WormholeDownloadLimit.Ten);
await client.DeleteAsync(room.Link);
```

To find your rooms again later, save them in a `WormholeUploadHistory`, as the command line tool does. The client never uses it by itself. The file holds secret keys in plain text.

```cs
var history = new WormholeUploadHistory("history.json");
await history.SaveAsync(room);

var rooms = await history.ListAsync();
```

`UploadAsync` and `DownloadAsync` report progress through `IProgress<WormholeTransferProgress>`. File contents are streamed, so memory use doesn't grow with the size of the files.

The timeout of the `HttpClient` applies to each request. An upload request carries about 5 MB, so raise the default of 100 seconds for slow connections.

### Exceptions

| Exception | Meaning |
|---|---|
| `WormholeRoomGoneException` | The room expired, was deleted, ran out of downloads or never existed |
| `WormholeInvalidKeyException` | The key in the link, or the writer token, is wrong |
| `WormholeUploadTooLargeException` | The files are over the server's limit |
| `WormholeRoomNotReadyException` | The upload is unfinished, or the room needs a direct transfer |
| `WormholeProtocolException` | Wormhole sent something unexpected. Its API may have changed |
| `WormholeException` | The base of all the above, also used for network failures and damaged files |

Problems with local files are reported as `IOException` or `UnauthorizedAccessException`.

## Command line reference

- `--expires` takes `1h`, `2h`, `6h`, `12h` or `24h`, and `--downloads` takes `1`, `5`, `10`, `20`, `50` or `100`. The defaults are `24h` and `100`.
- In `--file`, `*` stands for any text and `?` for any character. A pattern without `/` is compared with the file name alone, in any folder.
- `download` keeps files that already exist, unless you use `--overwrite`.
- `list --all` shows the upload history without asking Wormhole which rooms still exist.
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

## Limits

- **Size.** Wormhole stores up to 5.5 GB per room, counted after encryption. The website sends larger uploads directly between browsers, which this project does not support.
- **Lifetime counts from the room's creation**, not from the last change.
- **Each download command uses up one download**, however many files it saves. If it fails halfway, trying again uses another one.
- **Only the uploader can change the expiry**, but anyone with the full link can delete the room.
- **A lost link cannot be recovered** unless the room is in your upload history.
- Files cannot be added to or removed from an existing room.

## Development

You need the .NET 11 SDK. The projects target `net10.0` and `net11.0`.

```bash
dotnet build Wormhole.NET.sln
dotnet test Wormhole.NET.sln
```

After building, run `Wormhole.NET.Cli/bin/Debug/net11.0/wormhole`, or use `dotnet run --project Wormhole.NET.Cli -f net11.0 --` followed by the arguments.

The tests need the .NET 10 and .NET 11 runtimes. With only .NET 11, add `-f net11.0`. Tests use no network, except for the ones that contact the real service, which are skipped unless `WORMHOLE_LIVE_TESTS=1` is set.

The protocol, the design and the plan are described in [docs/PLAN.md](docs/PLAN.md), the vocabulary in [CONTEXT.md](CONTEXT.md), and the code conventions in [AGENTS.md](AGENTS.md).

## License

Copyright 2026 Kotz

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

> http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.

[Releases]: ../../releases/latest
[CodeFactor-Url]: https://www.codefactor.io/repository/github/kaoticz/wormhole.net/overview/main
[CodeFactor-Badge]: https://www.codefactor.io/repository/github/kaoticz/wormhole.net/badge/main
[.NET-Url]: ../../actions/workflows/dotnet.yml
[.NET-Badge]: ../../actions/workflows/dotnet.yml/badge.svg
[CodeQL-Url]: ../../actions/workflows/codeql.yml
[CodeQL-Badge]: ../../actions/workflows/codeql.yml/badge.svg
[Nuget-Badge]: https://img.shields.io/nuget/v/Wormhole.NET.svg?label=NuGet
[Nuget-Downloads]: https://img.shields.io/nuget/dt/Wormhole.NET
[Nuget-Nightly-Badge]: https://img.shields.io/nuget/vpre/Wormhole.NET?color=00007f&label=NuGet%20Nightly
[Nuget-Url]: https://www.nuget.org/packages/Wormhole.NET
