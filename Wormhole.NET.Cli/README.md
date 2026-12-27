![Wormhole.NET CLI](https://raw.githubusercontent.com/Kaoticz/Wormhole.NET/main/Wormhole.NET.Cli/Assets/wormhole-net-cli-logo-adaptive.svg)

*Your files, on the other side, for a while*

[![NuGet Downloads][Nuget-Downloads]][Nuget-Url]
[![NuGet Badge][Nuget-Badge]][Nuget-Url]

---

Wormhole.NET CLI is a command line tool for [wormhole.app](https://wormhole.app/), the end-to-end encrypted file sharing service. It uploads files and folders, downloads all files of a room or only some, changes the expiry of your rooms, finds their links again, and deletes them.

> **Unofficial.** This project is not affiliated with or endorsed by Wormhole.

A *room* is one upload. Files are encrypted on your computer, and the key is only in the share link. Wormhole never receives it.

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

For additional information, please visit the [repository](https://github.com/Kaoticz/Wormhole.NET).

[Nuget-Badge]: https://img.shields.io/nuget/v/wormhole-net-cli.svg?label=NuGet
[Nuget-Downloads]: https://img.shields.io/nuget/dt/wormhole-net-cli
[Nuget-Url]: https://www.nuget.org/packages/wormhole-net-cli
