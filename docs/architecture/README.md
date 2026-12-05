# Architecture overview

Parquetry writes .NET objects to Parquet files. This page describes the parts
of the library and how data moves through them. Each part has its own page,
linked below. The reasons for the design are in the
[decision records](../adr/README.md).

These pages describe the intended design, and most of it is not built yet.
[What is built so far](#what-is-built-so-far) lists the parts that exist.
Code sketches show the shape of an interface and not its final form.

If Parquet's terms are new to you, read
[Parquet format notes](parquet-format-notes.md) first.

## Terms

| Term | Meaning |
|---|---|
| Row group | A run of rows stored together. A file is a series of row groups. |
| Column chunk | The stored data of one column within one row group. |
| Page | A piece of a column chunk, holding a few thousand values. Pages are the unit that is encoded and compressed. |
| Footer | The metadata at the end of the file: the schema and the position of every column chunk. |
| Page index | Optional metadata that records the value range and position of every page. |
| Bloom filter | Optional metadata that lets a reader rule out a column chunk when looking for one value. |
| Core | The main package, `Parquetry`. |
| Destination | Where the file's bytes go: a stream, an S3 object, an Azure blob. |
| Layout | The part of core that decides when page bytes are sent to the destination and in what arrangement. |
| Profile | A named set of defaults chosen so that a particular group of readers can read the file. |

## Packages

| Package | Contents |
|---|---|
| `Parquetry` | Schema, row shredding, encodings, codecs, file format, layouts, stream and temp-file destinations, options and profiles, diagnostics. Includes the source generator. No dependencies. |
| `Parquetry.Azure` | A destination for Azure Blob Storage that uploads data as blocks while a row group is still open. |
| `Parquetry.S3` | A destination for Amazon S3 that uses multipart upload with parallel parts. |
| `Parquetry.Extensions.DependencyInjection` | Service registration, configuration binding, named options, writer factory. |
| `Parquetry.Sync` | Synchronous wrappers over the async API. |

## How a row becomes bytes in a file

1. Shred. Code produced by the source generator reads one row and appends each
   value to a buffer for its column, along with two small numbers that record
   nesting and nulls. This step allocates nothing for a row.
2. Encode and compress. When a column's buffer holds a page worth of values,
   the column writer encodes and compresses them into memory owned by the
   layout. Steps 1 and 2 happen inside the writer's synchronous `Write` method
   and do no I/O.
3. Place. The layout decides where the page bytes go. The buffered layout
   keeps them until the row group is complete. The staged layout sends them to
   storage in flushes while the row group is still open.
4. Commit. When a row group closes, the layout reports where each column's
   bytes ended up, and core writes that row group's bloom filters. When the
   caller completes the writer, core closes the last row group and writes the
   page index and the footer.

`Write` does no I/O. I/O happens when the caller flushes or completes the
writer, and the high-level `WriteAsync` methods flush on the caller's behalf.
Disposing a writer without calling `CompleteAsync` aborts the file. The
methods are described in [Public API](public-api.md).

## Pages in this section

| Page | Covers |
|---|---|
| [Parquet format notes](parquet-format-notes.md) | The parts of the file format the design depends on, and storage service limits. |
| [Schema and type mapping](schema-and-type-mapping.md) | How .NET types map to Parquet types. |
| [Shredding and the source generator](shredding-and-source-generator.md) | How rows are split into columns, and what the generator produces. |
| [Encoding and compression](encoding-and-compression.md) | Value encodings and codecs. |
| [File format writing](file-format-writing.md) | Pages, footer, statistics, page index, bloom filters, encryption. |
| [Layouts and destinations](layouts-and-destinations.md) | Where page bytes go and how files are committed. |
| [Memory](memory.md) | The memory budget and buffer ownership. |
| [Options and profiles](options-and-profiles.md) | Configuration, profiles, and validation. |
| [Public API](public-api.md) | The writer, dependency injection, and the synchronous package. |
| [Spark and Databricks compatibility](spark-and-databricks-compatibility.md) | What Spark and Databricks can read, from research. |
| [pyarrow parity](pyarrow-parity.md) | How each decision compares with what pyarrow writes. |
| [Testing](testing.md) | How the output is verified. |
| [Roadmap](roadmap.md) | The order of work. |

## Repository layout

```
AGENTS.md  CLAUDE.md  LICENSE  README.md
Parquetry.slnx                     the solution
global.json                        the .NET SDK version and the test runner
Directory.Build.props              build settings shared by every project
Directory.Packages.props           the version of every package
.editorconfig  .gitattributes      formatting rules and line endings
.github/                           templates, the CI workflow, Dependabot settings,
                                   and the link check script
.claude/                           Claude Code settings and the committing skill
docs/adr/                          decision records
docs/architecture/                 these pages
docs/research/                     programs used to check how other libraries behave
src/Directory.Build.props          build settings shared by the published packages
src/Parquetry/
  Schema/  Shredding/  ParquetEncoding/  Compression/  Format/
  Layout/  IO/  Memory/  Options/  Encryption/  Diagnostics/
src/Parquetry.Generators/
src/Parquetry.Azure/
src/Parquetry.S3/
src/Parquetry.Extensions.DependencyInjection/
src/Parquetry.Sync/
tests/Shared/                      row types and shredders that both test
                                   projects below use
tests/Parquetry.Tests/             unit tests
tests/Parquetry.Generators.Tests/  checks on generated code
tests/Parquetry.Interop.Tests/     pyarrow, Polars, DuckDB, Spark in containers
tests/Parquetry.Aot.Tests/         an app published with Native AOT
tests/Parquetry.Cloud.Tests/       storage emulators and live services
benchmarks/Parquetry.Benchmarks/
```

This is the planned layout. Of the projects, `src/Parquetry`,
`tests/Parquetry.Tests`, and `tests/Parquetry.Interop.Tests` exist. In
`src/Parquetry`, the folders `Compression`, `Options`, `Encryption`, and
`Diagnostics` do not exist yet. Each other project is added by the milestone
that first puts code in it. The files outside `src`, `tests`, and
`benchmarks` all exist.

Each folder in `src/Parquetry` is a namespace. The folder for encodings is
named `ParquetEncoding`, because a namespace named `Encoding` would hide
.NET's class of that name inside the library.

## How classes get what they depend on

A class in the core package takes through its constructor, as an interface,
anything it uses that has or will have more than one implementation. A
factory with an interface of its own makes each choice among
implementations. A test can then give a class a stand-in, and a rule for
choosing can be tested without writing a file. The core package has no
dependency injection container. The decision record is
[core classes are given what they depend on](../adr/0047-core-classes-are-given-what-they-depend-on.md).

So far this covers two things. `IParquetEncoderFactory` chooses the encoder
of each column, as [Encoding and compression](encoding-and-compression.md#encoder-interface)
describes. `IColumnBufferFactory` creates each column's buffer together with
its column chunk writer, the class that writes the column's pages, as
[Shredding and the source generator](shredding-and-source-generator.md#column-buffers)
describes. The constructor of `ParquetWriter<T>` that takes a destination, a
row type, and a buffer pool creates the default factories.

## What is built so far

"Flat files" is the only milestone that has added library code. The library
writes a file from rows of `bool`, `int`, `long`, `float`, and `double`
values. What exists is less than the design on these pages in these ways:

- Every column is required, which means it cannot hold a null. Nulls, text,
  and the other types come with the "Types and statistics" milestone.
- Values are written with PLAIN encoding and no compression, in version 1
  data pages. No statistics are written.
- A file is one row group. The writer holds every page in memory until
  `CompleteAsync`, so its memory use grows with the file. There is no memory
  budget, no `NeedsFlush`, and no `FlushAsync`. One component, `BufferPool`,
  rents every buffer from .NET's shared array pool and counts the bytes.
  Nothing limits them yet.
- The only destination is a stream, and the only layout is the buffered one.
- There is no source generator. A shredder is written by hand, as described
  under
  [shredders written by hand](shredding-and-source-generator.md#shredders-written-by-hand).
- Every type is internal. The decision record is
  [library types stay internal until the public API is settled](../adr/0044-library-types-stay-internal-for-now.md).

## Open questions

### Decisions still open

Each of these gets a decision record when it is made.

| Question | Where it matters |
|---|---|
| What does the writer do when a staged destination runs out of segments? | [Memory](memory.md) |
| Is the share of the budget reserved for footer data a number of bytes or a fraction of the budget, and how does it work when several writers use one budget? | [Memory](memory.md) |
| When several writers share a budget, which one is asked to flush? | [Memory](memory.md) |
| How does a destination charge the memory it holds to the budget? | [Memory](memory.md) |
| Where does parallel encoding run, given that `Write` is synchronous? | [Memory](memory.md) |
| What state is the writer in after a flush or completion fails or is cancelled, and can it be retried? | [Layouts and destinations](layouts-and-destinations.md) |
| How does a user leave a property out of the file, and can a user supply their own conversion for a type? | [Schema and type mapping](schema-and-type-mapping.md) |
| Does a string that is not valid text raise an error, or is the invalid part replaced? | [Shredding and the source generator](shredding-and-source-generator.md) |
| Which ordering is declared for floating-point statistics under each profile: the original one or IEEE 754 total order? | [File format writing](file-format-writing.md) |
| What are the default page size, row group size, dictionary size limit, memory budget, and reserved share? These will be set from benchmarks, starting from pyarrow's values where it has them. | [Memory](memory.md) |
| For the `Modern` profile: the default codec, whether it writes the Spark version key, how it picks an encoding for a column, and whether it stores small decimals as integers. | [Options and profiles](options-and-profiles.md#not-yet-decided) |
| Is a `Databricks` profile needed? Live tests against Databricks will show. | [Options and profiles](options-and-profiles.md) |

### Details left until the feature is built

These are smaller points. Each is settled in the pull request that builds the
feature.

| Detail | Where it matters |
|---|---|
| The names of the attributes that choose a representation, rename a column, or set decimal precision. | [Schema and type mapping](schema-and-type-mapping.md) |
| Which members and collection types are written: fields, init-only properties, interfaces such as `IReadOnlyList<T>`. | [Schema and type mapping](schema-and-type-mapping.md) |
| The text format for a `TimeSpan`, and whether TIME is offered as a choice for it. | [The decision record for TimeSpan](../adr/0027-timespan-needs-an-explicit-representation.md) |
| How an enum written as text is annotated, and how `[Flags]` combinations and unnamed numbers are written. | [The decision record for enums](../adr/0026-enum-mapping.md) |
| The exact value written for the Spark version key. | [File format writing](file-format-writing.md) |
| Which setting wins when a column is configured both by an attribute and in options, and how options name nested and renamed columns. | [Options and profiles](options-and-profiles.md#not-yet-decided) |
| How compatibility messages are reported and how further profiles are registered. | [Options and profiles](options-and-profiles.md#not-yet-decided) |
| How a codec supplied by the user is registered. | [Encoding and compression](encoding-and-compression.md) |
| The interface through which a user supplies encryption keys. | [File format writing](file-format-writing.md) |
| The exact signatures of the methods that create a writer. | [Public API](public-api.md) |
| Whether the statistics say that a minimum or maximum is exact, as pyarrow's do. | [pyarrow parity](pyarrow-parity.md#points-not-yet-settled-in-parquetry) |
| Whether a value error also reports the position of the row in the caller's input. | [Public API](public-api.md) |
