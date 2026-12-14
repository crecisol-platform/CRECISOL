#!/usr/bin/env python3
"""Bounded diff-ID verification of raw, gzip and Zstandard OCI layers."""
import gzip
import hashlib
import io
import json
import os
from pathlib import Path
import selectors
import subprocess
import sys
import tarfile
import tempfile
import time

ZSTD = '/usr/bin/zstd'
CHUNK = 1024 * 1024
MAX_COMPRESSED = 8 * 1024**3
MAX_EXPANDED = 16 * 1024**3
STAGES = frozenset(('pull', 'inspect', 'identity', 'save', 'archive', 'scan', 'preservation', 'receipt', 'reconcile'))
LAYER_ERRORS = frozenset(('invalid-layer-bound', 'layer-timeout', 'layer-expanded-limit', 'layer-input-size',
                          'zstd-unavailable', 'zstd-decompression-failed', 'layer-empty', 'layer-invalid-stream'))
SAFE_REASONS = frozenset(('image platform or ID mismatch', 'candidate official image ID mismatch',
                          'missing registry digest', 'pulled registry digest mismatch', 'image layer mismatch',
                          'archive size or type', 'ambiguous archive members', 'unsafe archive member',
                          'invalid archive metadata member', 'archive must have one image', 'archive config digest mismatch',
                          'archive config identity mismatch', 'archive layer inventory mismatch', 'invalid archive layer',
                          'invalid archive layer member', 'archive layer bytes mismatch', 'archive or database changed during scan',
                          'report exceeds bound', 'report hash mismatch', 'wrong scanned artifact', 'report image/layer drift',
                          'report platform mismatch', 'unknown or unsupported OS', 'report repository digest mismatch',
                          'missing scan results', 'unsupported scan target', 'duplicate scan target', 'filtered or modified findings',
                          'package inventory missing', 'OS package family mismatch', 'bad package version',
                          'invalid vulnerability identity', 'vulnerability not reconciled to package', 'no OS package coverage',
                          'stale DB or invalid scan interval', 'wrong report schema, version or type'))


class LayerError(ValueError):
    def __init__(self, reason):
        if reason not in LAYER_ERRORS:
            raise ValueError('invalid layer error code')
        super().__init__(reason)


def need(ok, reason):
    if not ok:
        raise LayerError(reason)


def hash_layer(raw, compressed_size, remaining, timeout=180):
    """Return sha256 diff ID and expanded bytes without extracting layer files."""
    need(type(compressed_size) is int and 0 < compressed_size <= MAX_COMPRESSED and
         type(remaining) is int and 0 <= remaining <= MAX_EXPANDED and
         type(timeout) in (float, int) and 0 < timeout <= 600, 'invalid-layer-bound')
    deadline = time.monotonic() + timeout
    checksum = hashlib.sha256()
    expanded = 0

    def left():
        seconds = deadline - time.monotonic()
        need(seconds > 0, 'layer-timeout')
        return seconds

    def add(data):
        nonlocal expanded
        expanded += len(data)
        need(expanded <= remaining, 'layer-expanded-limit')
        checksum.update(data)

    magic = raw.read(4)
    raw.seek(0)
    zstd = magic == b'\x28\xb5\x2f\xfd' or (len(magic) == 4 and 0x184D2A50 <= int.from_bytes(magic, 'little') <= 0x184D2A5F)
    if zstd:
        need(Path(ZSTD).is_file() and os.access(ZSTD, os.X_OK), 'zstd-unavailable')
        # Only compressed member bytes are copied into a private anonymous file.
        # No archive paths or content are ever extracted or executed.
        with tempfile.TemporaryFile(mode='w+b') as source:
            copied = 0
            while data := raw.read(CHUNK):
                left()
                copied += len(data)
                need(copied <= compressed_size, 'layer-input-size')
                source.write(data)
            need(copied == compressed_size, 'layer-input-size')
            source.seek(0)
            with subprocess.Popen([ZSTD, '-q', '-d', '-c', '-M128MB', '--no-progress', '-'],
                                  stdin=source, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                                  env={'LC_ALL':'C'}, close_fds=True) as process:
                try:
                    with selectors.DefaultSelector() as selector:
                        selector.register(process.stdout, selectors.EVENT_READ)
                        while True:
                            need(bool(selector.select(left())), 'layer-timeout')
                            data = os.read(process.stdout.fileno(), CHUNK)
                            if not data:
                                break
                            add(data)
                    try:
                        status = process.wait(timeout=left())
                    except subprocess.TimeoutExpired as error:
                        raise LayerError('layer-timeout') from error
                    need(status == 0, 'zstd-decompression-failed')
                finally:
                    if process.poll() is None:
                        process.kill()
                        process.wait(timeout=10)
    else:
        stream = gzip.GzipFile(fileobj=raw) if magic.startswith(b'\x1f\x8b') else raw
        try:
            while data := stream.read(CHUNK):
                left()
                add(data)
            need(raw.tell() == compressed_size, 'layer-input-size')
        except (OSError, EOFError) as error:
            raise LayerError('layer-invalid-stream') from error
        finally:
            if stream is not raw:
                stream.close()
    need(expanded > 0, 'layer-empty')
    return 'sha256:' + checksum.hexdigest(), expanded


def failure_record(stage, error):
    """Return only fixed labels; never exception messages, commands or raw reports."""
    if stage not in STAGES:
        raise ValueError('unknown image verification stage')
    if isinstance(error, LayerError):
        reason = str(error) if str(error) in LAYER_ERRORS else 'layer-rejected'
    elif isinstance(error, subprocess.TimeoutExpired):
        reason = 'subprocess-timeout'
    elif isinstance(error, (json.JSONDecodeError, UnicodeError)):
        reason = 'invalid-encoding-or-json'
    elif isinstance(error, KeyError):
        reason = 'missing-required-field'
    elif isinstance(error, tarfile.TarError):
        reason = 'invalid-archive'
    elif isinstance(error, OSError):
        reason = 'io-failure'
    elif isinstance(error, TypeError):
        reason = 'invalid-field-type'
    elif isinstance(error, ValueError):
        reason = str(error) if str(error) in SAFE_REASONS else 'validation-rejected'
    elif isinstance(error, subprocess.SubprocessError):
        reason = 'subprocess-failure'
    else:
        reason = 'unexpected-failure'
    return {'stage':stage, 'reason':reason}


def self_test():
    data = b'layer-fixture\0' * 20000
    expected = 'sha256:' + hashlib.sha256(data).hexdigest()
    zipped = gzip.compress(data)
    encoded = subprocess.run([ZSTD, '-q', '-c', '-'], input=data, capture_output=True, check=True, timeout=30).stdout
    count = 0
    def check(value):
        nonlocal count
        if not value:
            raise AssertionError('layer self-test failed')
        count += 1
    def reject(raw, size, bound, reason):
        try:
            hash_layer(io.BytesIO(raw), size, bound)
        except LayerError as error:
            check(str(error) == reason)
        else:
            raise AssertionError('unsafe layer accepted')
    for sample in (data, zipped, encoded):
        check(hash_layer(io.BytesIO(sample), len(sample), len(data)) == (expected, len(data)))
        reject(sample, len(sample), len(data)-1, 'layer-expanded-limit')
    with tempfile.TemporaryFile(mode='w+b') as archive:
        with tarfile.open(fileobj=archive, mode='w') as tar:
            for index, sample in enumerate((data, zipped, encoded)):
                entry = tarfile.TarInfo(f'layer-{index}'); entry.size = len(sample)
                tar.addfile(entry, io.BytesIO(sample))
        archive.seek(0)
        with tarfile.open(fileobj=archive, mode='r:') as tar:
            for member in tar.getmembers():
                with tar.extractfile(member) as raw:
                    check(hash_layer(raw, member.size, len(data)) == (expected, len(data)))
    reject(encoded[:-1], len(encoded)-1, len(data), 'zstd-decompression-failed')
    reject(zipped[:-1], len(zipped)-1, len(data), 'layer-invalid-stream')
    reject(encoded, len(encoded)+1, len(data), 'layer-input-size')
    reject(data, len(data)-1, len(data), 'layer-input-size')
    reject(data, len(data), -1, 'invalid-layer-bound')
    reject(data, MAX_COMPRESSED+1, len(data), 'invalid-layer-bound')
    check(hash_layer(io.BytesIO(encoded), len(encoded), MAX_EXPANDED)[0] == expected)
    changed = subprocess.run([ZSTD, '-q', '-c', '-'], input=data+b'x', capture_output=True, check=True, timeout=30).stdout
    check(hash_layer(io.BytesIO(changed), len(changed), MAX_EXPANDED)[0] != expected)
    check(failure_record('archive', LayerError('zstd-decompression-failed')) == {'stage':'archive','reason':'zstd-decompression-failed'})
    check(failure_record('reconcile', ValueError('report image/layer drift'))['reason'] == 'report image/layer drift')
    for error in (ValueError('PRIVATE-CONTENT'), KeyError('PRIVATE-CONTENT'), OSError('PRIVATE-CONTENT'),
                  TypeError('PRIVATE-CONTENT'), subprocess.TimeoutExpired(['PRIVATE-CONTENT'], 1)):
        check('PRIVATE-CONTENT' not in json.dumps(failure_record('scan', error)))
    print(f'PASS C07-06 I03 layer integrity and safe failure labels: {count} controls; real gzip and Zstandard')


if __name__ == '__main__':
    if sys.argv[1:] != ['--self-test']:
        sys.exit(2)
    self_test()
