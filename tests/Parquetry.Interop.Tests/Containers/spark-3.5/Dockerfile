# The reader container for Spark 3.5. The build context is the
# Containers folder.
FROM apache/spark:3.5.10-java17-python3

COPY reader_server.py spark_reader.py /opt/reader/

EXPOSE 8080
# local[1] runs Spark with one worker thread. "Row order" in
# docs/architecture/testing.md says why.
CMD ["/opt/spark/bin/spark-submit", "--master", "local[1]", "--conf", "spark.ui.enabled=false", "/opt/reader/spark_reader.py"]
