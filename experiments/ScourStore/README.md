# Offline record store and scour

Self-contained C# source, with no provider calls or external packages. Include
`ScourStore.cs` in a .NET 10 project. Run the synthetic checks with
`dotnet run --project tests/ScourStoreChecks/ScourStoreChecks.csproj`.

## API

- `RecordStore.Write(path, IEnumerable<RecordInput>)` creates or overwrites a
  store. `RecordInput(Id, Name, Type, Sender, Payload, Key = null)` uses a null
  key for plaintext and a non-null password for encrypted content. IDs must be
  nonempty, whitespace-free and unique; strings must not be null. IDs and public
  metadata must be valid Unicode without control or format characters or
  line/paragraph separators. The interactive command requires a nonempty,
  whitespace-free key, so empty or whitespace-containing passwords are not
  usable there. Payloads are exact strings,
  including empty strings and line endings; invalid UTF-16 is rejected.
- `RecordStore.Load(path)` validates and loads the JSON store into memory.
  Invalid structure or duplicate IDs fails; malformed JSON and I/O errors
  propagate. Metadata must be valid Unicode without control, format, or
  line/paragraph separator characters, and IDs cannot contain whitespace.
  Invalid metadata fails the entire store before any ID can be offered. There
  is no live reload.
- `store.CreateSession()` creates independent, in-memory offered/opened state.
  `session.Search(query)` returns `SearchResult.Records`, descriptors containing
  `Id`, `Name`, `Type`, `Sender`, `Locked` (encrypted on disk), and `More`.
  Only the first 10 matching IDs are offered; there is no pagination.
- `session.Open(id, key = null)` returns the exact payload string, or null for
  an ID not offered in that session, missing/wrong key, authentication failure,
  or a key supplied for a plaintext record. Empty payload is `""`, not null.
  Successful opens set `session.IsOpen(id)` and make encrypted content searchable
  in that session. A failed open does not revoke an earlier successful open.
- `session.OpenedRecords()` returns a snapshot of `OpenedRecord` pairs
  (`Descriptor`, exact `Payload`) for successful opens only. The optional
  `accept` predicate on `Open` rejects a payload before it enters opened state.

The application accepts `--records <json>` for opt-in loading. Explicit
`scour <query>` returns metadata; `read <id> [--decrypt <key>]` writes the exact
payload without framing or added newline, or `[unavailable]` on failure. Shell
reads reject controls other than LF and paired CRLF, bare carriage returns,
format characters, Unicode line/paragraph separators, and malformed UTF-16
before opening. The input log redacts complete
`read` commands, but terminals or external input capture can still echo keys;
keys cannot contain whitespace in this command syntax. Successful opened
records become candidates in subsequent scry searches. Recent successful reads
also become candidates for two-call augury and evidence for speculation during
the ten-command window. These workflows may send record content to the configured
provider; scour and read themselves make no provider calls. A failed read does
not refresh that window, and expiration does not revoke opened state.

Search uses implicit AND or explicit `AND`, `-` exclusions, word prefixes,
quoted contiguous word phrases, exact `type:` and `from:` fields (quoted values
allowed), and `*.log`. Invalid syntax and negative-only queries throw
`ArgumentException`. Matching is invariant case-insensitive; words use .NET
`\w+` and invariant lowercase, which can differ from Python Unicode casefold.
Phrases do not cross fields. Plaintext bodies are searchable immediately;
encrypted bodies are invisible to scoring and exclusions until opened. Ranking
is descending number of exact word/phrase matches, then summed best field
weight (name 3, type/sender 2, body 1), then ordinal ID. Repeated identical
terms do not boost score. Field filters and extension do not add rank.

## Disk format and security

UTF-8 JSON object `{ "Version": 1, "Records": [...] }`. Each entry has string
`Id`, `Name`, `Type`, `Sender`, and either `Plain` as a string with `Salt`,
`Nonce`, `Ciphertext`, `Tag` null, or `Plain` null with those four fields
base64-encoded byte arrays. Encrypted entries use random 16-byte salt and
12-byte nonce; PBKDF2-HMAC-SHA256 (210,000 iterations) derives a 32-byte key
from the password, and AES-256-GCM produces ciphertext and a 16-byte tag.
Associated data is the UTF-8 JSON serialization of the four-element string
array `[Id, Name, Type, Sender]` using `System.Text.Json` defaults. Authentication
is checked on open, not load. Metadata, record counts, and ciphertext lengths
are public; the store as a whole does not authenticate ordering, deletion, or
plaintext records. Password guessing is possible offline; use strong keys.
Opened content and keys exist in process memory. This is not an access-control
boundary against someone controlling the process or store. Do not send real
keys through provider prompts or logs.
