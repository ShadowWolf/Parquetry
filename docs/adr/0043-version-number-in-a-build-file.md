# The version number is written in a build file and starts at 0.1.0

Status: accepted
Date: 2026-12-01

## Context

A Parquet file names the program that wrote it in a footer field called
`created_by`. The page on
[file format writing](../architecture/file-format-writing.md#footer) says the
library writes `Parquetry version x.y.z (build <hash>)`, because readers built
on the Java Parquet library parse this field.

The "Flat files" milestone writes the first footer, so it needs a version
number. The decision on
[the solution and its build settings](0041-solution-layout-and-build-settings.md)
left the version number undecided.

## Options considered

1. A version number in a build file, changed by hand at each release.
2. A build tool that works the version out from the latest git tag, such as
   MinVer or Nerdbank.GitVersioning. The tool is a package that the core
   project would reference at build time. The build check that keeps
   dependencies out of the core project would have to allow it by name.
3. A placeholder such as 0.0.0 until packaging is decided. Files written in
   the meantime would carry a version that means nothing.

## Decision

Option 1. The project owner chose it on 2026-12-01.
`src/Directory.Build.props` sets `Version` to 0.1.0 for every project in
`src`.

The author settled these details while building the "Flat files" milestone:

- The commit hash comes from the .NET SDK. When a project is built inside a
  git repository, the SDK sets the assembly's informational version to the
  version number, a plus sign, and the hash of the commit. The library reads
  that value and writes, for example,
  `Parquetry version 0.1.0 (build 0b215e8fb90cfab78d374361c89fd5b32f7c3a99)`.
  The hash is written in full.
- A build made outside a git repository has no hash. The library then writes
  `Parquetry version 0.1.0`. pyarrow's own `created_by` has this form, with
  no build part.
- A build setting can stop the SDK from writing the informational version.
  This repository does not use it. If it were used, the library would write
  the assembly's version number, which comes from the same build file.

## Consequences

- The number is changed by hand, in one file, before a release. Nothing
  checks that it was changed.
- Every package built from `src` has the same version.
- A file records the commit its writer was built from. That helps when a
  fault is reported against a file.
- A unit test checks the form of the text and that it carries the version
  set in the build file. With no version in the build file the SDK uses
  1.0.0, and the test fails on that number.
- How version numbers are chosen is still not decided: what counts as a
  breaking change, and how a pre-release is labelled. That is decided before
  the first package is published.
