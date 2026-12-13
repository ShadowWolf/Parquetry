# The writer leaves a caller's stream open

Status: accepted
Date: 2026-12-01

## Context

The first destination the library can write to is a `Stream` that the caller
creates. Whether the writer closes that stream was left open in the
[architecture overview](../architecture/README.md#open-questions) until the
feature was built. The "Flat files" milestone builds it.

## Options considered

1. Leave the stream open. The caller created it and closes it.
2. Close the stream by default, and take a `leaveOpen` setting. `StreamWriter`
   and `ZipArchive` in .NET work this way.

## Decision

Option 1. The project owner chose it on 2026-12-01. These reasons were put
to the owner with the two options:

- pyarrow does the same with a file object it is handed. The program
  `docs/research/pyarrow-parity/flat_file.py` reads from the object after the
  writer is closed.
- `Utf8JsonWriter` in .NET does the same.
- A caller can write a file to a `MemoryStream` and read the bytes
  afterwards.

The author settled these details while building the "Flat files" milestone:

- `CompleteAsync` flushes the stream after the last byte of the file.
- The writer does not read or set the stream's position or length. A stream
  that cannot seek works. A file can follow other bytes in a stream, and the
  positions in its footer count from the first byte of the file.

## Consequences

- The caller disposes the stream. There is no setting that makes the writer
  do it.
- A writer that is disposed with no call to `CompleteAsync` does not close
  the stream either. In the "Flat files" milestone nothing has been written
  to the stream at that point, because all I/O happens in `CompleteAsync`.
- A `CompleteAsync` that fails or is cancelled can leave part of a file in
  the stream. The bytes already written remain, as the page on
  [layouts and destinations](../architecture/layouts-and-destinations.md#completing-aborting-and-failures)
  says. The same will hold once row groups are written as the file grows.
