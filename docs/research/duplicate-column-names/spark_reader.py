"""Reads the two files that python_readers.py writes with Spark.

Each result is printed on a line that starts with RESULT, so that run.sh can
pick it out of what Spark logs.
"""
import pathlib

from pyspark.sql import SparkSession

folder = pathlib.Path(__file__).parent
spark = SparkSession.builder.appName("duplicate-column-names").getOrCreate()
spark.sparkContext.setLogLevel("ERROR")


def attempt(file_name, case_sensitive):
    spark.conf.set("spark.sql.caseSensitive", str(case_sensitive).lower())
    label = f"Spark {spark.version} read.parquet of {file_name}, spark.sql.caseSensitive={str(case_sensitive).lower()}"
    try:
        frame = spark.read.parquet(str(folder / file_name))
        print(f"RESULT {label}: {frame.columns} {[tuple(row) for row in frame.collect()]}")
    except Exception as error:  # noqa: BLE001
        print(f"RESULT {label}: ERROR {type(error).__name__}: {str(error).splitlines()[0]}")


attempt("same.parquet", False)
attempt("same.parquet", True)
attempt("case.parquet", False)
attempt("case.parquet", True)
