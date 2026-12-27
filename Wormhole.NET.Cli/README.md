![Wormhole.NET CLI](https://raw.githubusercontent.com/Kaoticz/Wormhole.NET/main/Wormhole.NET.Cli/Assets/wormhole-net-cli-logo-adaptive.svg)

*Your files, on the other side, for a while*

[![NuGet Downloads][Nuget-Downloads]][Nuget-Url]
[![NuGet Badge][Nuget-Badge]][Nuget-Url]

---

Wormhole.NET CLI is a command line tool for [wormhole.app](https://wormhole.app/), the end-to-end encrypted file sharing service. It uploads files and folders, downloads all files of a room or only some, changes the expiry of your rooms, finds their links again, and deletes them.

> **Unofficial.** This project is not affiliated with or endorsed by Wormhole. Wormhole has no public API, so this client uses the website's internal one, which can change and break it without notice.

A *room* is one upload. Files are encrypted on your computer, and the key is only in the share link. Wormhole never receives it.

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

## Reference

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

## Upload history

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

For additional information, please visit the [repository](https://github.com/Kaoticz/Wormhole.NET).

[Nuget-Badge]: https://img.shields.io/nuget/v/wormhole-net-cli.svg?label=NuGet
[Nuget-Downloads]: https://img.shields.io/nuget/dt/wormhole-net-cli
[Nuget-Url]: https://www.nuget.org/packages/wormhole-net-cli
