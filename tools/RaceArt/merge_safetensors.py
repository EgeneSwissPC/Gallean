"""Merge sharded safetensors files (a Hugging Face model-0000N-of-0000M set) into one file.

usage: python3 -I merge_safetensors.py <out.safetensors> <shard> [<shard> ...]
stable-diffusion.cpp's --llm takes a single file; FLUX 3 Image Klein ships its Qwen3-VL text encoder in shards.
Streams the tensor data, so it needs little memory.
"""
import json
import struct
import sys


def header(path):
    f = open(path, "rb")
    n = struct.unpack("<Q", f.read(8))[0]
    return f, n, json.loads(f.read(n))


def main(out, shards):
    entries, sources, offset, meta = {}, [], 0, {}
    for path in shards:
        f, n, h = header(path)
        meta.update(h.pop("__metadata__", {}) or {})
        for name, info in sorted(h.items(), key=lambda kv: kv[1]["data_offsets"][0]):
            a, b = info["data_offsets"]
            entries[name] = {"dtype": info["dtype"], "shape": info["shape"], "data_offsets": [offset, offset + b - a]}
            sources.append((path, 8 + n + a, b - a))
            offset += b - a
        f.close()
    if meta:
        entries["__metadata__"] = {k: str(v) for k, v in meta.items()}
    head = json.dumps(entries, separators=(",", ":")).encode()
    head += b" " * (-len(head) % 8)
    with open(out, "wb") as o:
        o.write(struct.pack("<Q", len(head)))
        o.write(head)
        for path, start, length in sources:
            with open(path, "rb") as f:
                f.seek(start)
                while length:
                    chunk = f.read(min(length, 64 << 20))
                    o.write(chunk)
                    length -= len(chunk)
    print(f"wrote {out}: {len(entries) - (1 if meta else 0)} tensors, {offset} bytes of data")


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2:])
