# Research programs

Several decision records say that the behavior of another library was "checked
by running it". The programs used for those checks are kept here so that the
checks can be repeated. They are not part of the library, are not built by the
solution, and are not held to its coding rules.

## Parquet.Net

`parquet-net-probe` writes one row for each of a set of .NET types with
Parquet.Net and prints the schema Parquet.Net wrote, the value read back, or
the error. It was run on 2026-11-14 with Parquet.Net 6.0.3 on .NET 10. Its
`byte` case is quoted in the decision record on
[the byte annotation](../adr/0035-byte-annotation.md), and its enum case on
the [pyarrow parity](../architecture/pyarrow-parity.md) page.

```
dotnet run --project docs/research/parquet-net-probe
```

Its results are quoted in the decision records on
[required columns](../adr/0025-required-columns-from-nullable-annotations.md),
[enums](../adr/0026-enum-mapping.md),
[TimeSpan](../adr/0027-timespan-needs-an-explicit-representation.md),
[unsupported types](../adr/0028-unsupported-types-in-first-release.md), and
[timestamp precision](../adr/0029-timestamp-precision-loss.md).

## pyarrow

`pyarrow-timestamp-probe.py` writes two nanosecond timestamps with pyarrow
under several settings and prints what was stored or the error raised. One of
the two values is just before 1970, which shows the direction in which pyarrow
truncates. It was run on 2026-11-14 with pyarrow 26.0.1 and pandas 3.1.1.

```
uv run --no-project --with pyarrow==26.0.1 --with pandas==3.1.1 python docs/research/pyarrow-timestamp-probe.py
```

Its results are quoted in the decision record on
[timestamp precision](../adr/0029-timestamp-precision-loss.md).

The folder `pyarrow-parity` holds the program behind the
[pyarrow parity](../architecture/pyarrow-parity.md) page.

- `probe.py` writes small files with pyarrow for the cases that page compares
  and prints what pyarrow wrote: the schema, the encodings, the statistics
  fields, the page index, and pyarrow's default settings.
- `compact_thrift.py` decodes the raw footer, because pyarrow's API does not
  show every field, such as which statistics fields are present.
- `output.txt` is the output of the run on 2026-11-16 with pyarrow 26.0.1. The
  parity page can be checked against it without running anything.

```
uv run --no-project --with pyarrow==26.0.1 python docs/research/pyarrow-parity/probe.py
```

## Spark reading pyarrow's decimals and unsigned bytes

The folder `spark-decimal-check` holds a test that Spark reads decimals stored
the way pyarrow stores them, and unsigned 8-bit columns.

- `make_files.py` writes the test files with pyarrow. Each table is written
  with decimals as fixed-length bytes, pyarrow's default, and again with small
  decimals as INT32 and INT64.
- `check.py` reads the files with Spark and compares them with what was
  written. It has four parts: every value of flat columns, every value of
  nested columns, filters on sorted columns with the number of rows Spark had
  to scan, and reads that ask for a type different from the file's. It exits
  with status 1 if a comparison fails.
- `run.sh` runs both for Spark 3.3.3, 3.4.4, 3.5.7, 4.0.5, and 4.1.4, using
  the `apache/spark` container images. It needs `uv` and Docker.
- `results` holds the output from 2026-11-16: `files.txt` shows what pyarrow
  wrote, and there is one file per Spark version.

```
sh docs/research/spark-decimal-check/run.sh
```

The lines in the results that start with `RESULT SCHEMA` and `RESULT
INTSCHEMA` report reads with a mismatched type. Errors and wrong values are
expected there. They show how Spark behaves, and they do not count as
failures.

Its results are quoted in the decision records on
[decimal storage](../adr/0036-decimal-storage.md) and
[the byte annotation](../adr/0035-byte-annotation.md), and on the
[Spark and Databricks compatibility](../architecture/spark-and-databricks-compatibility.md)
page.

## Spark's row order

The folder `spark-row-order` holds a check of when Spark returns rows in the
order they have in a file. The reader tests compare rows in order, so they
rely on the answer.

- `make_files.py` writes a small file and an 88 MB file with pyarrow. In
  both, an `id` column counts up from 0.
- `check.py` reads each file with Spark and prints how many tasks Spark used
  and whether the ids came back in ascending order.
- `run.sh` runs both for Spark 3.5.9 and 4.3.0 with one, two, and four worker
  threads, using the `apache/spark` container images. It needs `uv` and
  Docker.
- `results.txt` is the output from 2026-11-18.

```
sh docs/research/spark-row-order/run.sh
```

Its results are quoted on the [Testing](../architecture/testing.md) page and
in the decision record on
[reader containers](../adr/0039-reader-containers-that-stay-running.md).

## Size of decimal columns

`pyarrow-parity/decimal_size.py` writes 1,000,000 decimal values with pyarrow
in each storage form, under several encodings and codecs, and prints the size
of the column. It also prints the statistics pyarrow writes for a fixed-length
decimal. Its output from 2026-11-16 is saved as `decimal_size_output.txt`.

```
uv run --no-project --with pyarrow==26.0.1 python docs/research/pyarrow-parity/decimal_size.py
```

## What pyarrow stores under the Arrow schema key

`pyarrow-parity/arrow_schema_key.py` writes a small file with pyarrow and
prints what is stored under the `ARROW:schema` key of its metadata: base64
text that decodes to a schema message of Arrow's IPC format, the format Arrow
uses to pass data between processes. Its output from
2026-11-16 is saved as `arrow_schema_key_output.txt`. It is quoted in the
decision record on
[the Arrow schema](../adr/0037-arrow-schema-not-written-in-first-release.md).

```
uv run --no-project --with pyarrow==26.0.1 python docs/research/pyarrow-parity/arrow_schema_key.py
```

## What pyarrow writes for a flat file

`pyarrow-parity/flat_file.py` writes files of required `bool`, 32-bit and
64-bit integer, and 32-bit and 64-bit floating-point columns with pyarrow,
with PLAIN encoding and no compression. It prints every field of each footer
and page header, and the bytes of each small page. The cases include a file
of ten rows with statistics on and off, a file with no rows written in two
ways, a file of 50,000 rows, and a file with two columns of the same name.
Its output from 2026-12-12 is saved as
`flat_file_output.txt`. The unit tests in
`tests/Parquetry.Tests/FlatFileStructureTests.cs` compare Parquetry's files
with it.

```
uv run --no-project --with pyarrow==26.0.1 python docs/research/pyarrow-parity/flat_file.py
```

## Readers and two columns with the same name

`duplicate-column-names/python_readers.py` writes two files with pyarrow: one
with two columns named `same`, and one with a column named `id` and a column
named `ID`. It reads each with pyarrow, Polars, and DuckDB.
`duplicate-column-names/spark_reader.py` reads the same files with Spark,
with `spark.sql.caseSensitive` off and on.

`duplicate-column-names/run.sh` runs both programs in the reader containers
of the reader tests, which have the versions those tests use, and saves what
they print as `output.txt`. From Spark's output it keeps only the lines with
results. The saved output is from 2026-12-12. The decision record on
[two columns with the same name](../adr/0049-duplicate-column-names-refused-unless-allowed.md)
and the [pyarrow parity](../architecture/pyarrow-parity.md) page give its
results.

```
docs/research/duplicate-column-names/run.sh <tag>
```

`<tag>` is the tag of the `parquetry-reader` images on the machine, which
`docker images` lists. The reader tests build them.

## Output files

The pyarrow programs write small Parquet files to the folder they are run
from and overwrite or remove them. `arrow_schema_key.py` and `flat_file.py`
are the exceptions and write nothing to disk. `run.sh` in
`duplicate-column-names` removes the two files `python_readers.py` writes. Each `run.sh` writes its test
files to a temp folder. None of these files is kept in the repository.
