"""What pyarrow writes for a flat file of required columns.

The "Flat files" milestone writes rows of required bool, int32, int64, float,
and double columns with PLAIN encoding and no compression. This program
writes the same kind of file with pyarrow and prints every field of the
footer and of each page header, and the bytes of each small page. It also
shows what pyarrow does with a file that has no rows and with two columns of
the same name.

Structs are printed with the field names of parquet.thrift in the
apache/parquet-format repository. A number in place of a name is a Thrift
field id.
"""
import inspect
import io
import struct

import pyarrow as pa
import pyarrow.parquet as pq

from compact_thrift import read_struct

FILE_META = {1: "version", 2: "schema", 3: "num_rows", 4: "row_groups", 5: "key_value_metadata",
             6: "created_by", 7: "column_orders", 8: "encryption_algorithm", 9: "footer_signing_key_metadata"}
SCHEMA_ELEMENT = {1: "type", 2: "type_length", 3: "repetition_type", 4: "name", 5: "num_children",
                  6: "converted_type", 7: "scale", 8: "precision", 9: "field_id", 10: "logicalType"}
ROW_GROUP = {1: "columns", 2: "total_byte_size", 3: "num_rows", 4: "sorting_columns", 5: "file_offset",
             6: "total_compressed_size", 7: "ordinal"}
COLUMN_CHUNK = {1: "file_path", 2: "file_offset", 3: "meta_data", 4: "offset_index_offset",
                5: "offset_index_length", 6: "column_index_offset", 7: "column_index_length",
                8: "crypto_metadata", 9: "encrypted_column_metadata"}
COLUMN_META = {1: "type", 2: "encodings", 3: "path_in_schema", 4: "codec", 5: "num_values",
               6: "total_uncompressed_size", 7: "total_compressed_size", 8: "key_value_metadata",
               9: "data_page_offset", 10: "index_page_offset", 11: "dictionary_page_offset",
               12: "statistics", 13: "encoding_stats", 14: "bloom_filter_offset",
               15: "bloom_filter_length", 16: "size_statistics", 17: "geospatial_statistics"}
STATISTICS = {1: "max", 2: "min", 3: "null_count", 4: "distinct_count", 5: "max_value", 6: "min_value",
              7: "is_max_value_exact", 8: "is_min_value_exact", 9: "nan_count"}
PAGE_HEADER = {1: "type", 2: "uncompressed_page_size", 3: "compressed_page_size", 4: "crc",
               5: "data_page_header", 6: "index_page_header", 7: "dictionary_page_header",
               8: "data_page_header_v2"}
DATA_PAGE_HEADER = {1: "num_values", 2: "encoding", 3: "definition_level_encoding",
                    4: "repetition_level_encoding", 5: "statistics"}
TYPES = ["BOOLEAN", "INT32", "INT64", "INT96", "FLOAT", "DOUBLE", "BYTE_ARRAY", "FIXED_LEN_BYTE_ARRAY"]
ENCODINGS = {0: "PLAIN", 2: "PLAIN_DICTIONARY", 3: "RLE", 4: "BIT_PACKED", 8: "RLE_DICTIONARY"}


def named(struct_, names, nested=None):
    nested = nested or {}
    out = {}
    for key, value in struct_.items():
        name = names.get(key, f"field{key}")
        if name in nested:
            sub = nested[name]
            if isinstance(value, list):
                value = [sub(item) for item in value]
            else:
                value = sub(value)
        out[name] = value
    return out


def stats(s):
    return named(s, STATISTICS)


def column_meta(s):
    out = named(s, COLUMN_META, {"statistics": stats})
    out["type"] = TYPES[out["type"]]
    out["encodings"] = [ENCODINGS.get(e, e) for e in out["encodings"]]
    return out


def column_chunk(s):
    return named(s, COLUMN_CHUNK, {"meta_data": column_meta})


def row_group(s):
    return named(s, ROW_GROUP, {"columns": column_chunk})


def schema_element(s):
    out = named(s, SCHEMA_ELEMENT)
    if "type" in out:
        out["type"] = TYPES[out["type"]]
    if "repetition_type" in out:
        out["repetition_type"] = ["REQUIRED", "OPTIONAL", "REPEATED"][out["repetition_type"]]
    return out


def show(title, table, **options):
    sink = io.BytesIO()
    pq.write_table(table, sink, **options)
    show_file(title, sink.getvalue(), options)


def show_file(title, data, options):
    print(f"\n==== {title} ====")
    print(f"options: {options}")
    footer_length = struct.unpack("<I", data[-8:-4])[0]
    footer_start = len(data) - 8 - footer_length
    print(f"file: {len(data)} bytes, starts {data[:4]!r}, ends {data[-4:]!r}, "
          f"footer at {footer_start}, footer length {footer_length}")
    raw, _ = read_struct(data, footer_start)
    meta = named(raw, FILE_META, {"schema": schema_element, "row_groups": row_group})
    for key, value in meta.items():
        if key == "schema":
            print("schema:")
            for element in value:
                print(f"  {element}")
        elif key == "row_groups":
            for index, group in enumerate(value):
                print(f"row group {index}:")
                for gkey, gvalue in group.items():
                    if gkey == "columns":
                        for chunk in gvalue:
                            print(f"  column chunk: { {k: v for k, v in chunk.items() if k != 'meta_data'} }")
                            print(f"    meta_data: {chunk.get('meta_data')}")
                    else:
                        print(f"  {gkey}: {gvalue}")
        else:
            print(f"{key}: {value}")

    # Walk the pages of each column chunk.
    for group in meta.get("row_groups", []):
        for chunk in group["columns"]:
            cm = chunk["meta_data"]
            pos = cm["data_page_offset"]
            end = pos + cm["total_compressed_size"]
            page = 0
            while pos < end:
                header, after = read_struct(data, pos)
                header = named(header, PAGE_HEADER,
                               {"data_page_header": lambda s: named(s, DATA_PAGE_HEADER, {"statistics": stats})})
                size = header["compressed_page_size"]
                body = data[after:after + size]
                shown = body.hex() if len(body) <= 256 else body[:24].hex() + "..."
                if page < 3:
                    print(f"  page of {cm['path_in_schema']} at {pos}: header {after - pos} bytes "
                          f"{header}, body {size} bytes: {shown}")
                page += 1
                pos = after + size
            if page > 3:
                print(f"  {cm['path_in_schema']}: {page} pages in all")


print(f"pyarrow {pa.__version__}")

schema = pa.schema([
    pa.field("flag", pa.bool_(), nullable=False),
    pa.field("count", pa.int32(), nullable=False),
    pa.field("id", pa.int64(), nullable=False),
    pa.field("ratio32", pa.float32(), nullable=False),
    pa.field("ratio", pa.float64(), nullable=False),
])
rows = {
    "flag": [True, False, True, True, False, False, False, False, True, True],
    "count": list(range(10)),
    "id": list(range(100, 110)),
    "ratio32": [float(i) for i in range(10)],
    "ratio": [float(i) / 2 for i in range(10)],
}
table = pa.table(rows, schema=schema)
flat = dict(use_dictionary=False, compression="NONE")

show("required columns, PLAIN, no compression, other settings default", table, **flat)
show("the same, with statistics off and no Arrow schema", table, **flat, write_statistics=False,
     store_schema=False)
show("no rows, written with write_table", table.slice(0, 0), **flat, write_statistics=False, store_schema=False)

sink = io.BytesIO()
options = dict(**flat, write_statistics=False, store_schema=False)
pq.ParquetWriter(sink, schema, **options).close()
show_file("no rows, a ParquetWriter closed with nothing written", sink.getvalue(), options)

big = pa.table({"id": list(range(50_000))}, schema=pa.schema([pa.field("id", pa.int64(), nullable=False)]))
show("50,000 rows, default page size", big, **flat, write_statistics=False, store_schema=False)

same_schema = pa.schema([pa.field("same", pa.int64(), nullable=False), pa.field("same", pa.int64(), nullable=False)])
same = pa.Table.from_arrays([pa.array([1, 50]), pa.array([2, 51])], schema=same_schema)
show("two columns with the same name", same, **flat, write_statistics=False, store_schema=False)
sink = io.BytesIO()
pq.write_table(same, sink, **flat, write_statistics=False, store_schema=False)
try:
    print(f"read_table: {pq.read_table(io.BytesIO(sink.getvalue())).to_pydict()}")
except Exception as error:  # noqa: BLE001
    print(f"read_table: ERROR {type(error).__name__}: {str(error).splitlines()[0]}")
columns = pq.ParquetFile(io.BytesIO(sink.getvalue())).read().columns
print(f"ParquetFile.read: {[column.to_pylist() for column in columns]}")

print("\n==== defaults of pyarrow.parquet.write_table that matter here ====")
signature = inspect.signature(pq.write_table)
for name in ("row_group_size", "version", "use_dictionary", "compression", "write_statistics",
             "data_page_size", "data_page_version", "write_page_checksum", "write_page_index",
             "store_schema"):
    if name in signature.parameters:
        print(f"{name} = {signature.parameters[name].default!r}")
