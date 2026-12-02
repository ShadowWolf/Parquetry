# Library types stay internal until the public API is settled

Status: accepted
Date: 2026-12-01

## Context

The [roadmap](../architecture/roadmap.md) puts the public API in the "Memory
and public API" milestone: the high-level write methods, options, and
profiles. The "Flat files" milestone comes well before it and adds the
first writer, which its tests have to call. The
[Public API](../architecture/public-api.md) page says that the names and
signatures on it may change.

## Options considered

1. Make every type internal, and give the two test projects access to
   internal types.
2. Make the writer, the shredder base class, and the column buffers public
   now, shaped as the Public API page sketches them. Each would need an XML
   doc comment now, and each name would be open to change later.

## Decision

Option 1. The project owner chose it on 2026-12-01. `Parquetry.csproj` names
`Parquetry.Tests` and `Parquetry.Interop.Tests` as the assemblies that can
use its internal types.

The author chose how a test creates a writer, while building the "Flat
files" milestone. `ParquetWriter.Create` takes a stream and a `RowTypeInfo<T>`. A
`RowTypeInfo<T>` holds the schema of a row type and a function that creates
its shredder, the code that splits a row into one value per column. The
shredders in this milestone are written by hand.

## Consequences

- No public name or signature is settled by the "Flat files" milestone.
- The library has nothing a user can call. A package built from it now would
  be of no use.
- The build rule that every public type and member has an XML doc comment
  does not reach internal types.
- The "Source generator" milestone comes before "Memory and public API". The
  code it generates is compiled into the user's assembly and calls the
  shredder base class and the column buffers, so those types have to become
  public in that milestone at the latest.
