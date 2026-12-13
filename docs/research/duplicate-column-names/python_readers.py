"""Writes two files with pyarrow and reads them back with three readers.

same.parquet has two columns named "same". case.parquet has a column named
"id" and one named "ID". Both are written to the folder this program is in.
pyarrow, Polars, and DuckDB then read each. spark_reader.py reads the same
files with Spark. run.sh runs both programs and saves what they print as
output.txt.
"""
import pathlib

import duckdb
import polars as pl
import pyarrow as pa
import pyarrow.parquet as pq

folder = pathlib.Path(__file__).parent


def attempt(label, read):
    try:
        print(f"  {label}: {read()}")
    except Exception as error:  # noqa: BLE001
        print(f"  {label}: ERROR {type(error).__name__}: {str(error).splitlines()[0]}")


for file_name, names in (("same.parquet", ["same", "same"]), ("case.parquet", ["id", "ID"])):
    path = str(folder / file_name)
    schema = pa.schema([pa.field(name, pa.int64(), nullable=False) for name in names])
    table = pa.Table.from_arrays([pa.array([1, 50]), pa.array([2, 51])], schema=schema)
    pq.write_table(table, path, use_dictionary=False, compression="NONE", write_statistics=False, store_schema=False)

    print(f"{file_name}, columns {names}")
    attempt(f"pyarrow {pa.__version__} read_table", lambda: pq.read_table(path).to_pydict())
    attempt(f"pyarrow {pa.__version__} ParquetFile.read",
            lambda: [column.to_pylist() for column in pq.ParquetFile(path).read().columns])
    attempt(f"Polars {pl.__version__} read_parquet", lambda: pl.read_parquet(path).to_dict(as_series=False))
    attempt(f"DuckDB {duckdb.__version__} select *",
            lambda: (duckdb.sql(f"select * from '{path}'").columns, duckdb.sql(f"select * from '{path}'").fetchall()))
