"""The Python container: the readers pyarrow, Polars, and DuckDB."""
import datetime
import io

import duckdb
import polars
import polars.exceptions
import pyarrow
import pyarrow.parquet

from reader_server import serve

PYARROW_KINDS = {
    "bool": "bool",
    "int32": "int32",
    "int64": "int64",
    "double": "float64",
    "float": "float32",
    "string": "string",
}

POLARS_KINDS = {
    "Boolean": "bool",
    "Int32": "int32",
    "Int64": "int64",
    "Float64": "float64",
    "Float32": "float32",
    "String": "string",
}

DUCKDB_KINDS = {
    "BOOLEAN": "bool",
    "INTEGER": "int32",
    "BIGINT": "int64",
    "DOUBLE": "float64",
    "FLOAT": "float32",
    "VARCHAR": "string",
}

# The exceptions each library raises when it cannot read a file. pyarrow
# raises OSError for a file that ends too early and UnicodeDecodeError for
# text that is not valid UTF-8.
PYARROW_ERRORS = (pyarrow.ArrowException, OSError, UnicodeDecodeError)
POLARS_ERRORS = (polars.exceptions.PolarsError, polars.exceptions.PanicException)
DUCKDB_ERRORS = (duckdb.Error,)


def read_pyarrow(path):
    table = pyarrow.parquet.read_table(path)
    columns = [
        (field.name, str(field.type), PYARROW_KINDS.get(str(field.type), "unknown"), field.nullable)
        for field in table.schema
    ]
    values = [column.to_pylist() for column in table.columns]
    return columns, list(zip(*values))


def read_polars(path):
    # Polars' own Parquet reader, not pyarrow's.
    frame = polars.read_parquet(path, use_pyarrow=False)
    columns = [
        (name, str(dtype), POLARS_KINDS.get(str(dtype), "unknown"), None)
        for name, dtype in frame.schema.items()
    ]
    return columns, frame.rows()


def read_duckdb(path):
    connection = duckdb.connect()
    try:
        cursor = connection.execute("SELECT * FROM read_parquet(?)", [path])
        columns = [
            (column[0], str(column[1]), DUCKDB_KINDS.get(str(column[1]), "unknown"), None)
            for column in cursor.description
        ]
        return columns, cursor.fetchall()
    finally:
        connection.close()


def read_setup_fault(path):
    """Not a reader. Always raises, so that a test can check how the server
    answers a fault in its own code."""
    raise RuntimeError("a fault raised on purpose by the setup-fault reader")


def known_good_file():
    """A small file written by pyarrow with its default settings.
    KnownGoodFile.cs holds the same values, and the two must match."""
    schema = pyarrow.schema(
        [
            pyarrow.field("id", pyarrow.int64(), nullable=False),
            pyarrow.field("flag", pyarrow.bool_()),
            pyarrow.field("count", pyarrow.int32()),
            pyarrow.field("ratio", pyarrow.float64()),
            pyarrow.field("ratio32", pyarrow.float32()),
            pyarrow.field("name", pyarrow.string()),
        ]
    )
    table = pyarrow.table(
        {
            "id": [1, 2, 3, 9007199254740993, -9223372036854775808, 9223372036854775807],
            "flag": [True, False, None, True, False, None],
            "count": [10, None, -2147483648, 2147483647, 0, -1],
            "ratio": [1.5, float("nan"), None, -0.0, float("inf"), float("-inf")],
            "ratio32": [0.1, float("nan"), None, -0.0, float("inf"), float("-inf")],
            "name": ["alpha", "", "Zoë 東京 \U0001f40e", None, "two\nlines", "beta"],
        },
        schema=schema,
    )
    sink = io.BytesIO()
    pyarrow.parquet.write_table(table, sink)
    return sink.getvalue()


def unknown_types_file():
    """A file with two column types the setup does not know: a date and a
    timestamp with a time zone."""
    table = pyarrow.table(
        {
            "day": pyarrow.array([datetime.date(2026, 1, 2)], pyarrow.date32()),
            "at": pyarrow.array(
                [datetime.datetime(2026, 1, 2, 3, 4, 5)], pyarrow.timestamp("us", tz="UTC")
            ),
        }
    )
    sink = io.BytesIO()
    pyarrow.parquet.write_table(table, sink)
    return sink.getvalue()


if __name__ == "__main__":
    serve(
        readers={
            "pyarrow": (read_pyarrow, PYARROW_ERRORS),
            "polars": (read_polars, POLARS_ERRORS),
            "duckdb": (read_duckdb, DUCKDB_ERRORS),
            "setup-fault": (read_setup_fault, ()),
        },
        versions={
            "pyarrow": pyarrow.__version__,
            "polars": polars.__version__,
            "duckdb": duckdb.__version__,
        },
        files={
            "known-good.parquet": known_good_file,
            "unknown-types.parquet": unknown_types_file,
        },
    )
