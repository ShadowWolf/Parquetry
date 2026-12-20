# Two columns with the same name are refused unless the schema allows them

Status: accepted
Date: 2026-12-12

## Context

Given a table in which two columns have the same name, pyarrow writes the
file. The rule of this project is to write what pyarrow writes unless a
reason not to is recorded.

The "Flat files" milestone first refused such a schema in every case. The
reason recorded was that pyarrow's own `read_table` does not read the file.
That is a reason to refuse by default. It is not a reason to have no way of
writing the file pyarrow writes.

What each reader does with such a file was checked on 2026-12-12 with the
programs in `docs/research/duplicate-column-names`. The readers are the ones
the reader tests use. pyarrow wrote a file with two `int64` columns named
`same`, and each reader read it:

| Reader | Result |
|---|---|
| pyarrow 26.0.1, `read_table` | An error: more than one column matches the name. |
| pyarrow 26.0.1, `ParquetFile.read` | Both columns. |
| Polars 2.1.0 | An error: the name occurs more than once. |
| DuckDB 2.0.0 | Both columns. The second is renamed `same_1`. |
| Spark 3.5.9 | An error: the column already exists. |
| Spark 4.3.0 | An error: the column already exists. |

A file with the same two columns that the library wrote was then read by
hand with each of the six. Every result was the same as for pyarrow's file.
That check has no saved output, because the research programs cannot call
the library.

## Options considered

1. Refuse the schema in every case.
2. Write the file in every case, as pyarrow does. A user finds out about
   the names when a reader fails.
3. Refuse the schema unless it was created with a setting that allows two
   columns to have the same name.

## Decision

Option 3. `ParquetSchema` has a parameter, `allowDuplicateNames`, which is
false unless the caller sets it. With it set, the library writes the column
entries of the schema and the column paths that pyarrow writes. Without it,
creating the schema raises an error that gives the name, the index of both
columns, and the parameter.

Names are compared exactly, one character with the next. Names that differ
only by case are different names and are accepted, and so are names that
look the same and are made of different characters.

## Consequences

- The file pyarrow writes can be written. The difference from pyarrow is
  only in what happens when nothing is set.
- A user who has such columns by mistake finds out when the schema is
  created, not when a reader fails.
- The setting is a constructor parameter of an internal class today. It
  becomes an option when options and profiles are built in the "Memory and
  public API" milestone.
- Names that differ only by case are not covered by this check, and Spark
  does not read a file that has them either. The same programs wrote a file
  with columns `id` and `ID`. Spark 3.5.9 and Spark 4.3.0 raised the error
  that the column already exists, and read the file once
  `spark.sql.caseSensitive` was set to true. pyarrow and Polars read it, and
  DuckDB read it and renamed the second column `ID_1`. The design gives such
  names a compatibility message, a notice raised when the writer is created
  that says which reader cannot read the file.
  [Options and profiles](../architecture/options-and-profiles.md#validation)
  describes these messages. They are built in the "Memory and public API"
  milestone, and until then the library writes such a file with no notice.
  That milestone also decides whether two columns with the same name are
  reported as a compatibility message in place of this error.
- An error that names a column gives the column's index in the schema,
  counted from zero, as well as its name, for example
  `Column 'same' at index 1`. The index says which of the columns that
  share a name is meant. To have it, a schema keeps its own copy of each
  column it is given, and the copy knows its index. A column buffer has to
  be created for the schema's copy, and the writer refuses a buffer created
  for any other column object.
- The reader tests do not cover a file with such columns.
