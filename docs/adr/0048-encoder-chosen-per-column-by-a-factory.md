# An encoder is chosen for each column by a factory

Status: accepted
Date: 2026-12-05

## Context

An encoder turns the values of a page into bytes. The design has seven
encodings, listed in
[Encoding and compression](../architecture/encoding-and-compression.md). The
"Flat files" milestone built one, PLAIN, as a static class. The column chunk
writer, which is the class that writes the pages of one column, called it by
name.

The project owner asked on 2026-12-05 for the encoder to be given to the
column chunk writer, for the choice of encoder to be made by a factory or a
strategy that can be tested on its own, and for the column chunk writer not
to need a change for each new thing the library supports. The general rule
is in the record
[core classes are given what they depend on](0047-core-classes-are-given-what-they-depend-on.md).

The folder for encodings was named `Encoding`. Each folder is a namespace,
so inside the library the name `Encoding` meant that namespace, and .NET's
class `System.Text.Encoding` had to be written with its full name.

## Options considered

For the shape of an encoder:

1. One interface for all value types, with generic methods:
   `IParquetEncoder` with `Write<TValue>`. The column chunk writer stays one
   class. Every page is then written through a generic method on an
   interface. Such a call is slower than other calls. Native AOT compiles
   all code before the program runs, so it has to work out from the code
   which value types each such method is called with, and a call it cannot
   work out fails when the program runs.
2. An interface typed by the value: `IParquetEncoder<TValue>`. The column
   chunk writer becomes generic as well. No page is written through a
   generic method on an interface.

For the folder name, `Encodings` and `ParquetEncoding` were considered.
Either ends the clash with .NET's class.

## Decision

Option 2. The author proposed `IParquetEncoder<TValue>` with the three
members below, and the project owner approved it on 2026-12-05. The owner
chose the folder name `ParquetEncoding`.

- `IParquetEncoder<TValue>` gives the number the format has for its
  encoding, says how many bytes a count of values takes, and writes values.
  `PlainEncoder<TValue>` is the only one so far. It is named for the
  encoding it writes, which the format calls PLAIN.
- `IParquetEncoderFactory` creates the encoder for a column.
  `ParquetEncoderFactory` is the one the library uses. It chooses PLAIN for
  every column and gives each column an encoder of its own.
- `ColumnChunkWriter<TValue>` is given its encoder. It takes the number of
  the values' encoding for the page header from the encoder.
- `ColumnChunkWriter`, a base class with no type parameter, has the column,
  the counts, and the encoding's number. `ParquetWriter<T>` and the footer
  handle the columns of a file together, whatever the types of their values,
  and use the base class for that.
- `IColumnBufferFactory` creates a column's buffer together with its column
  chunk writer. `ColumnBufferFactory` is the one the library uses. It is the
  one place that goes from a column's Parquet type to the .NET type of its
  values, and it is given the encoder factory.
- The folder and namespace are `ParquetEncoding`.

The author chose the two factories and the base class. The owner reviews
them with the pull request that adds this record, and the record is
accepted when that is merged.

## Consequences

- An encoding that fits the interface is a new class and a change to the
  encoder factory. The column chunk writer does not change for it. An
  encoding fits if the size of a page is known before the page is encoded.
  Of the seven encodings, only PLAIN is known to fit.
- The interface is expected to change in the "Encodings and compression"
  milestone, and the column chunk writer with it. A dictionary encoder
  cannot say how many bytes a page takes before it has encoded the page. It
  has a dictionary page of its own, and it can hand over to PLAIN partway
  through a column, so a column chunk can have two encodings where the
  footer now records one. With compression, the page header needs the size
  of the compressed page, so the column chunk writer has to have the encoded
  bytes before it writes the header, and a size given in advance has no use.
  Every type involved is internal, so the change breaks no user's code.
- The rule for choosing an encoder can be tested without writing a file,
  and the column chunk writer can be tested with an encoder made for the
  test.
- The column chunk writer raises an error if an encoder writes a different
  number of bytes than it said it would, because the page header would then
  give the wrong size. `ParquetWriter<T>` raises an error if a column buffer
  factory gives it no buffer for a column, gives it the buffer of another
  column, or sends a column's pages to memory other than the memory it was
  given.
- The footer takes the encoding of a column chunk from the column chunk
  writer, not from a constant. It lists RLE, which the format requires for
  levels, and then that encoding.
- `IParquetEncoderFactory.Create<TValue>` is a generic method on an
  interface. It is called in one place, once for each column when a writer
  is created, and the five value types are written out there, so Native AOT
  can work out the calls. A program that writes a file was published with
  Native AOT and gave the same file as the same program run without it. The
  check was made by hand with a program that is not in the repository. The
  project that repeats it for every pull request comes with the "Source
  generator" milestone.
- `System.Text.Encoding` can be written as `Encoding` inside the library
  again.
