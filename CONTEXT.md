# Wormhole.NET

A .NET client for the Wormhole file sharing service (wormhole.app). This glossary fixes the words used in the library, CLI and docs.

## Language

**Room**:
One upload on Wormhole: a set of encrypted files with an expiry. Opening its share link shows the download page.
_Avoid_: Download page, wormhole, transfer

**Share Link**:
The full URL of a room, including its secret key. Whoever has it can read, download and delete the room.
_Avoid_: Download URL, room URL

**Secret Key**:
The key that decrypts a room's files. It is part of the share link and is never sent to Wormhole.
_Avoid_: Password, token

**Writer Token**:
The secret given only to the uploader when a room is created. It proves ownership and cannot be derived from a share link.
_Avoid_: Owner key, API key

**Reader Token**:
The proof, derived from a share link, that someone may read or delete a room.
_Avoid_: Password, access key

**Owned Room**:
A room whose writer token we hold, so its expiry can be changed.
_Avoid_: My room, local room

**Expiry**:
The rule for when a room is removed: its lifetime ends or its download limit is reached, whichever comes first.
_Avoid_: TTL, retention

**Lifetime**:
How long a room lasts, counted from its creation and not from the last change.
_Avoid_: Duration, timeout

**Download Limit**:
How many downloads a room allows in total.
_Avoid_: Max uses, quota

**Upload History**:
The uploader's local list of owned rooms. It is the only way to recover a lost share link.
_Avoid_: Cache, database

**Direct Transfer**:
A peer-to-peer transfer used by Wormhole for uploads too large to store. The sender must stay online.
_Avoid_: P2P upload, streaming
