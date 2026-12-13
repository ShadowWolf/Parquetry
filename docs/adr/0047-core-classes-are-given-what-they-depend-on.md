# Core classes are given what they depend on

Status: accepted
Date: 2026-12-05

## Context

An earlier decision,
[dependency injection support is a separate package](0016-dependency-injection-package.md),
keeps `Microsoft.Extensions` out of the core package. It says nothing about
how the classes inside the core package get the objects they work with.

The "Flat files" milestone built them in the shortest way. A column chunk
is the pages of one column in one row group, and the class that writes one,
`ColumnChunkWriter`, called a static encoder by name. `ParquetWriter<T>`
created each column chunk writer itself, and a static method with a `switch`
on the column's type created each column's buffer. A test of the column
chunk writer was therefore also a test of the PLAIN encoding, and a second
encoding would have meant changing the column chunk writer.

The project owner raised this on 2026-12-05 while reviewing that milestone.
Their points were:

- The encoder should be given to the column chunk writer, not be a static
  class.
- Where the library chooses among several implementations, the choice
  belongs in a factory or a strategy that can be tested on its own. A
  strategy is an object that does one job behind an interface, so that
  another object with the same interface can take its place. Without this,
  each new code path means testing again every other path it could affect.
- The core package has no dependency injection container, and it should
  still be possible to use one with it.

## Options considered

1. Static classes, and objects created where they are used. This is the
   least code. A class cannot be tested apart from what it calls, and a
   container has nothing to supply.
2. A class takes what it depends on through its constructor, typed as an
   interface. A factory behind an interface makes each choice among
   implementations. One place creates the default objects.
3. The core package references a container's abstractions and resolves its
   parts from it. The decision that dependency injection support is a
   separate package rules this out.

## Decision

Option 2, with these rules for the core package:

- A class takes through its constructor, as an interface, anything it uses
  that has or is planned to have more than one implementation.
- A choice among implementations is made by a factory that has an interface
  of its own. The class that uses the result does not make the choice.
- One place creates the default factories. Today that is the constructor of
  `ParquetWriter<T>` that takes a destination, a row type, and a buffer
  pool. The constructor with fewer parameters calls it.
- A class checks what it is given. It refuses a missing object, and where a
  factory's result can be checked cheaply, it checks it.
- The core package still has no container and no `Microsoft.Extensions`
  reference. Registering these interfaces with a container is the job of
  `Parquetry.Extensions.DependencyInjection`.
- A helper with one implementation and no state can stay static. The footer
  writer and the lookup from a .NET type to a Parquet type are examples.

The project owner stated the three points under Context. The author wrote
these rules from them. The owner reviews this wording with the pull request
that adds the record, and the record is accepted when that is merged.

## Consequences

- A test can give a class a stand-in for what it depends on.
  `tests/Parquetry.Tests/Support/FakeEncoder.cs` has the first ones.
- The rule is applied so far to encoders and to the creation of column
  buffers, as the record
  [an encoder is chosen for each column by a factory](0048-encoder-chosen-per-column-by-a-factory.md)
  describes.
- `ParquetWriter<T>` still creates its layout itself. The layout gets an
  interface when the "Staged layout" milestone adds a second one.
- `ColumnBuffer<TValue>` hands its values to the class
  `ColumnChunkWriter<TValue>` directly. An interface between the two is
  added at the start of the "Types and statistics" milestone. That milestone
  adds nulls, which changes what a buffer hands over, so an interface
  written before it would change at once.
- `BufferPool` is a class with no interface. It has one implementation and
  no second one is planned. The "Memory and public API" milestone adds the
  memory budget and decides whether that changes.
- The interfaces are internal, like every type in the library today, so an
  application's container cannot supply them yet. Which of them become
  public is settled in the "Memory and public API" milestone.
- A call through an interface costs more than a direct call. An encoder is
  called once for each page. The two factories are called once for each
  column when a writer is created. Nothing is called through an interface
  once for each value.
