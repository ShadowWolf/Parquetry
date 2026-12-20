"""The reader container for Spark. The same script runs in each Spark image."""
from py4j.protocol import Py4JJavaError
from pyspark.errors import PySparkException
from pyspark.sql import SparkSession

from reader_server import serve

SPARK_KINDS = {
    "boolean": "bool",
    "int": "int32",
    "bigint": "int64",
    "double": "float64",
    "float": "float32",
    "string": "string",
}

# The exceptions that reach Python when Spark cannot read a file.
SPARK_ERRORS = (Py4JJavaError, PySparkException)

spark = SparkSession.builder.appName("parquetry-reader").getOrCreate()
spark.sparkContext.setLogLevel("ERROR")


def read_spark(path):
    frame = spark.read.parquet("file://" + path)
    # Spark marks every column nullable whatever the file says, so nullable
    # is given as None.
    columns = [
        (
            field.name,
            field.dataType.simpleString(),
            SPARK_KINDS.get(field.dataType.simpleString(), "unknown"),
            None,
        )
        for field in frame.schema.fields
    ]
    # For the order of the rows, see "Row order" in
    # docs/architecture/testing.md.
    return columns, [tuple(row) for row in frame.collect()]


if __name__ == "__main__":
    # One query before the server starts, so that /health answers only when
    # Spark can run a job.
    spark.range(1).collect()
    serve(readers={"spark": (read_spark, SPARK_ERRORS)}, versions={"spark": spark.version})
