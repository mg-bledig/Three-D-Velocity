"""Smoke-test the restoration server using its normal console and TCP entry points."""

import io
import socket
import struct
import subprocess
import sys
import tempfile
import time
import uuid
from pathlib import Path


def connect(server):
    deadline = time.monotonic() + 15
    while time.monotonic() < deadline:
        if server.poll() is not None:
            raise RuntimeError("The server exited before accepting connections")
        try:
            return socket.create_connection(("127.0.0.1", 4444), timeout=2)
        except ConnectionRefusedError:
            time.sleep(0.2)
    raise TimeoutError("The server did not open its game port")


def read_exact(stream, size):
    data = stream.read(size)
    if len(data) != size:
        raise ValueError("Incomplete server response")
    return data


def check_login(client):
    # BinaryWriter encodes a short string as its byte length followed by UTF-8.
    call_sign = b"CI Smoke Test"
    payload = bytes([len(call_sign)]) + call_sign
    client.sendall(struct.pack("<I", len(payload)) + payload)
    with client.makefile("rb") as stream:
        size, = struct.unpack("<I", read_exact(stream, 4))
        if not 5 <= size <= 4096:
            raise ValueError(f"Unexpected login response length: {size}")
        response = io.BytesIO(read_exact(stream, size))
    flags, = struct.unpack("<I", read_exact(response, 4))
    if not flags & 16:
        raise ValueError(f"The server did not assign a player tag: {flags}")
    tag_length = read_exact(response, 1)[0]
    uuid.UUID(read_exact(response, tag_length).decode("ascii"))


def main(executable):
    with tempfile.TemporaryDirectory() as directory:
        with tempfile.TemporaryFile(mode="w+b") as output:
            with subprocess.Popen(
                [str(executable.resolve())], cwd=directory,
                stdin=subprocess.PIPE, stdout=output, stderr=subprocess.STDOUT,
            ) as server:
                try:
                    with connect(server) as client:
                        check_login(client)
                    server.stdin.write(b"exit\n")
                    server.stdin.flush()
                    exit_code = server.wait(timeout=25)
                    if exit_code != 0:
                        raise RuntimeError(f"The server exited with code {exit_code}")
                finally:
                    if server.poll() is None:
                        server.kill()
                        server.wait(timeout=5)
                    output.seek(0)
                    print(output.read().decode(errors="replace"))
    print("Server startup, login and clean shutdown passed.")


if __name__ == "__main__":
    main(Path(sys.argv[1]))
