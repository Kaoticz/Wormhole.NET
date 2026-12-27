![Wormhole.NET](https://raw.githubusercontent.com/Kaoticz/Wormhole.NET/main/Wormhole.NET/Assets/wormhole-net-logo-adaptive.svg)

*Your files, on the other side, for a while*

[![NuGet Downloads][Nuget-Downloads]][Nuget-Url]
[![NuGet Badge][Nuget-Badge]][Nuget-Url]
[![NuGet Nightly Badge][Nuget-Nightly-Badge]][Nuget-Url]

---

Wormhole.NET is a library for [wormhole.app](https://wormhole.app/), the end-to-end encrypted file sharing service. It uploads files and folders, downloads all files of a room or only some, changes the expiry of your rooms, and deletes them.

> **Unofficial.** This project is not affiliated with or endorsed by Wormhole. Wormhole has no public API, so this client uses the website's internal one, which can change and break it without notice.

A *room* is one upload. Files are encrypted on your computer, and the key is only in the share link. Wormhole never receives it.

## Quick start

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

## Exceptions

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
- **Each call to `DownloadAsync` uses up one download**, however many files it saves. If it fails halfway, trying again uses another one.
- **Only the uploader can change the expiry**, but anyone with the full link can delete the room.
- **A lost link cannot be recovered** unless the room is in an upload history.
- Files cannot be added to or removed from an existing room.

For additional information, please visit the [repository](https://github.com/Kaoticz/Wormhole.NET).

[Nuget-Badge]: https://img.shields.io/nuget/v/Wormhole.NET.svg?label=NuGet
[Nuget-Downloads]: https://img.shields.io/nuget/dt/Wormhole.NET
[Nuget-Nightly-Badge]: https://img.shields.io/nuget/vpre/Wormhole.NET?color=00007f&label=NuGet%20Nightly
[Nuget-Url]: https://www.nuget.org/packages/Wormhole.NET
