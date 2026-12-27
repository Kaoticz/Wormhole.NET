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

> **Unofficial.** This project is not affiliated with or endorsed by Wormhole.

A *room* is one upload. Files are encrypted on your computer, and the key is part of the share link. Wormhole never receives it.

## Installation

If you have the .NET SDK, version 10 or later, you can install Wormhole.NET as a .NET tool.

```bash
dotnet tool install -g wormhole-net-cli
```

If you don't, download the version for your system from the [releases page][Releases]. It is available for Windows, Linux and macOS, on x64 and arm64, and does not need .NET. On Linux it needs the ICU libraries (`libicu`), which most desktop distributions already include.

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

Rooms you uploaded are kept in the [upload history](https://github.com/Kaoticz/Wormhole.NET/wiki/Upload-history), so you can name them by their ID.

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

The wiki has the [command line reference](https://github.com/Kaoticz/Wormhole.NET/wiki/Command-line-reference), with the exit codes, and the [limits](https://github.com/Kaoticz/Wormhole.NET/wiki/Limits) of Wormhole.

## NuGet

Wormhole.NET is also available as a library on NuGet. To add it to your .NET project, simply run the following command.

```
dotnet add package Wormhole.NET
```

To share files, create a `WormholeClient` and call its `UploadAsync` method.

```cs
using Wormhole;

var httpClient = new HttpClient();
var client = new WormholeClient(httpClient);

var room = await client.UploadAsync(
    [WormholeFile.FromPath("report.pdf"), .. WormholeFile.FromDirectory("photos")],
    WormholeRoomLifetime.OneHour,
    WormholeDownloadLimit.Five
);

Console.WriteLine(room.Link); // https://wormhole.app/<room>#<key>
```

With a share link, you can see what a room has and download all of its files, or only some.

```cs
var link = WormholeLink.Parse("https://wormhole.app/<room>#<key>");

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

To find your rooms again later, save them in a `WormholeUploadHistory`, as the command line tool does. The client never uses it by itself.

```cs
var history = new WormholeUploadHistory("history.json");
await history.SaveAsync(room);

var rooms = await history.ListAsync();
```

`UploadAsync` and `DownloadAsync` report progress through `IProgress<WormholeTransferProgress>`. File contents are streamed, so memory use doesn't grow with the size of the files.

The timeout of the `HttpClient` applies to each request. An upload request carries about 5 MB, so raise the default of 100 seconds for slow connections.

The wiki lists the [exceptions](https://github.com/Kaoticz/Wormhole.NET/wiki/Exceptions) the library throws and the [limits](https://github.com/Kaoticz/Wormhole.NET/wiki/Limits) of Wormhole.

## Development

To build and test the project, see [Development](https://github.com/Kaoticz/Wormhole.NET/wiki/Development) in the wiki.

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
