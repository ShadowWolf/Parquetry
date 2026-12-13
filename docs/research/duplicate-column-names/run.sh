#!/bin/sh
# Runs the two programs in the reader containers of the reader tests and
# saves what they print as output.txt.
#
# Usage: ./run.sh <tag>
# <tag> is the tag of the parquetry-reader images, which "docker images"
# lists. The reader tests build them.
set -eu
tag="$1"
cd "$(dirname "$0")"
{
    docker run --rm -v "$PWD:/work" --entrypoint python "parquetry-reader-python:$tag" /work/python_readers.py
    for version in 3.5 4; do
        docker run --rm -v "$PWD:/work" "parquetry-reader-spark-$version:$tag" \
            /opt/spark/bin/spark-submit --master 'local[1]' --conf spark.ui.enabled=false /work/spark_reader.py 2>/dev/null \
            | grep '^RESULT ' | sed 's/^RESULT /  /'
    done
} > output.txt
rm -f same.parquet case.parquet
