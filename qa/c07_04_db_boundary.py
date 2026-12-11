#!/usr/bin/env python3
"""C07-04 SEC-09: only a newly created, disposable MySQL container.

Only assigned local addresses; no external destination, credential logs or production DB.
"""
import argparse
import copy
import errno
import ipaddress
import json
import os
import secrets
import socket
import subprocess
import time
from unittest.mock import patch

IMAGE = 'mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
LABEL = 'crecisol.qa.c07-04-i05'
DOCKER = ['docker', '--host', 'unix:///var/run/docker.sock']


def require(value, message):
    if not value:
        raise RuntimeError(message)


def port_of(snapshot, name, label_value):
    require(snapshot['Name'] == '/' + name, 'unexpected container name')
    require(snapshot['State']['Running'] is True, 'container not running')
    config = snapshot['Config']
    host = snapshot['HostConfig']
    require(config['Image'] == IMAGE and config['Labels'][LABEL] == label_value,
            'unexpected image or ownership label')
    require(host['AutoRemove'] is True and host['Privileged'] is False,
            'container lifecycle or privilege mismatch')
    require(host['NetworkMode'] == 'bridge' and host['PublishAllPorts'] is False,
            'network mode or automatic publication mismatch')
    require(not host.get('Binds') and not host.get('CapAdd') and not host.get('Devices'),
            'unexpected host bindings or additional privileges')
    require(all(m.get('Type') == 'volume' for m in snapshot.get('Mounts', [])),
            'host filesystem mount not permitted')
    bindings = host['PortBindings']
    require(set(bindings) == {'3306/tcp'}, 'unexpected requested port')
    require(len(bindings['3306/tcp']) == 1 and bindings['3306/tcp'][0]['HostIp'] == '127.0.0.1',
            'requested binding is not IPv4 loopback only')
    published = {k: v for k, v in snapshot['NetworkSettings']['Ports'].items() if v}
    require(set(published) == {'3306/tcp'}, 'unexpected published port')
    endpoints = published['3306/tcp']
    require(len(endpoints) == 1 and endpoints[0]['HostIp'] == '127.0.0.1',
            'actual binding is not IPv4 loopback only')
    raw = endpoints[0]['HostPort']
    require(isinstance(raw, str) and raw.isascii() and raw.isdecimal(), 'invalid host port')
    port = int(raw)
    require(1024 < port <= 65535 and port != 3306, 'not an ephemeral fixture port')
    return port


def local_addresses(rows):
    result = set()
    for interface in rows:
        for addr in interface.get('addr_info', []):
            if addr.get('family') != 'inet' or addr.get('scope') != 'global':
                continue
            value = ipaddress.IPv4Address(addr['local'])
            require(not value.is_loopback and not value.is_multicast and not value.is_unspecified,
                    'invalid global interface address')
            result.add(str(value))
    return sorted(result)


def greeting(sock):
    def read_exact(n):
        result = b''
        while len(result) < n:
            chunk = sock.recv(n - len(result))
            if not chunk:
                raise RuntimeError('incomplete MySQL greeting')
            result += chunk
        return result
    header = read_exact(4)
    length = int.from_bytes(header[:3], 'little')
    require(header[3] == 0 and 8 <= length <= 4096, 'invalid MySQL packet header')
    payload = read_exact(length)
    version, separator, _ = payload[1:].partition(b'\0')
    require(payload[0] == 10 and separator and version.startswith(b'8.4.') and len(version) <= 128,
            'not the expected MySQL 8.4 greeting')


def denied_connection(address, port):
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
        sock.settimeout(2)
        code = sock.connect_ex((address, port))
    # These are addresses of this runner, not remote targets. Local resource
    # exhaustion, missing routes or permission failures cannot prove isolation.
    require(code in {errno.ECONNREFUSED, errno.ETIMEDOUT},
            'TCP isolation failed or returned an unclassified error')


def self_test():
    name, tag = 'crecisol-c07-04-i05-fixture', 'fixture'
    fixture = {
        'Name': '/' + name, 'State': {'Running': True},
        'Config': {'Image': IMAGE, 'Labels': {LABEL: tag}},
        'HostConfig': {'AutoRemove': True, 'Privileged': False, 'NetworkMode': 'bridge',
                       'PublishAllPorts': False, 'PortBindings': {'3306/tcp': [{'HostIp': '127.0.0.1', 'HostPort': ''}]}},
        'NetworkSettings': {'Ports': {'3306/tcp': [{'HostIp': '127.0.0.1', 'HostPort': '49152'}], '33060/tcp': None}},
        'Mounts': [{'Type': 'volume'}],
    }
    require(port_of(fixture, name, tag) == 49152, 'valid fixture rejected')
    mutations = [
        lambda x: x['Config'].update(Image='mysql:latest'),
        lambda x: x['Config']['Labels'].update({LABEL: 'other'}),
        lambda x: x.update(Name='/other'),
        lambda x: x['State'].update(Running=False),
        lambda x: x['HostConfig'].update(AutoRemove=False),
        lambda x: x['HostConfig'].update(Privileged=True),
        lambda x: x['HostConfig'].update(NetworkMode='host'),
        lambda x: x['HostConfig'].update(PublishAllPorts=True),
        lambda x: x['HostConfig'].update(Binds=['/:/host']),
        lambda x: x['HostConfig'].update(CapAdd=['SYS_ADMIN']),
        lambda x: x['HostConfig'].update(Devices=['fixture']),
        lambda x: x['Mounts'].append({'Type': 'bind'}),
        lambda x: x['HostConfig']['PortBindings']['3306/tcp'][0].update(HostIp='0.0.0.0'),
        lambda x: x['HostConfig']['PortBindings'].update({'33060/tcp': []}),
        lambda x: x['NetworkSettings']['Ports']['3306/tcp'][0].update(HostIp='0.0.0.0'),
        lambda x: x['NetworkSettings']['Ports']['3306/tcp'].append({'HostIp': '::', 'HostPort': '49152'}),
        lambda x: x['NetworkSettings']['Ports'].update({'33060/tcp': [{'HostIp': '127.0.0.1', 'HostPort': '49153'}]}),
        lambda x: x['NetworkSettings']['Ports']['3306/tcp'][0].update(HostPort='3306'),
        lambda x: x['NetworkSettings']['Ports']['3306/tcp'][0].update(HostPort='65536'),
    ]
    for mutate in mutations:
        changed = copy.deepcopy(fixture)
        mutate(changed)
        try:
            port_of(changed, name, tag)
        except RuntimeError:
            continue
        raise RuntimeError('hostile container metadata accepted')
    rows = [{'addr_info': [{'family': 'inet', 'scope': 'host', 'local': '127.0.0.1'},
                           {'family': 'inet', 'scope': 'global', 'local': '192.0.2.42'},
                           {'family': 'inet6', 'scope': 'global', 'local': '2001:db8::1'}]}]
    require(local_addresses(rows) == ['192.0.2.42'], 'local IPv4 enumeration oracle')
    class FixtureSocket:
        def __init__(self, data):
            self.data = data
        def recv(self, n):
            result, self.data = self.data[:min(n, 2)], self.data[min(n, 2):]
            return result
    def packet(payload, seq=0):
        return len(payload).to_bytes(3, 'little') + bytes([seq]) + payload
    greeting(FixtureSocket(packet(b'\x0a8.4.9\0fixture')))
    malformed = [b'', b'\x01\x00\x00\x00x', packet(b'\x0a8.4.9\0fixture', 1),
                 packet(b'\x098.4.9\0fixture'), packet(b'\x0a5.7.9\0fixture'),
                 packet(b'\x0a8.4.9\0fixture')[:-1], b'\x01\x10\x00\x00',
                 packet(b'\x0a8.4.9-without-terminator')]
    for wire in malformed:
        try:
            greeting(FixtureSocket(wire))
        except RuntimeError:
            continue
        raise RuntimeError('malformed greeting accepted')
    with patch('socket.socket') as factory:
        connection = factory.return_value.__enter__.return_value
        connection.connect_ex.return_value = errno.ECONNREFUSED
        denied_connection('127.0.0.1', 49152)
        connection.connect_ex.assert_called_once_with(('127.0.0.1', 49152))
        for code in (0, errno.EINVAL, errno.EAGAIN, errno.EHOSTUNREACH, errno.ENETUNREACH, errno.EACCES, errno.EPERM, errno.EMFILE):
            connection.connect_ex.return_value = code
            try:
                denied_connection('127.0.0.1', 49152)
            except RuntimeError:
                continue
            raise RuntimeError('successful or invalid connection classified as denied')
    # Real, isolated TCP controls: a listening port must not be classified as
    # denied; reserve a separate local port without listening and
    # require a genuine refusal. No addresses or port values from the caller.
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as listener:
        listener.bind(('127.0.0.1', 0))
        listener.listen(2)
        listener.settimeout(2)
        port = listener.getsockname()[1]
        try:
            denied_connection('127.0.0.1', port)
        except RuntimeError:
            pass
        else:
            raise RuntimeError('live listening socket classified as denied')
        with socket.create_connection(('127.0.0.1', port), timeout=2) as client:
            # The first connection was opened and closed by denied_connection.
            accepted, _ = listener.accept()
            accepted.close()
            accepted, _ = listener.accept()
            with accepted:
                accepted.sendall(packet(b'\x0a8.4.9\0fixture'))
                greeting(client)
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as reserved:
        reserved.bind(('127.0.0.1', 0))
        denied_connection('127.0.0.1', reserved.getsockname()[1])
    print('PASS C07-04 I05 preflight: 19 unsafe metadata variants, 8 malformed greetings and 8 false denials rejected; 3 real local TCP controls; no Docker')


def run():
    require(os.environ.get('GITHUB_ACTIONS') == 'true' and os.environ.get('RUNNER_ENVIRONMENT') == 'github-hosted',
            'runtime permitted only on disposable GitHub-hosted Actions runner')
    env = {k: v for k, v in os.environ.items() if not k.startswith('DOCKER_')}
    env['MYSQL_ROOT_PASSWORD'] = secrets.token_hex(24)
    tag = secrets.token_hex(12)
    name = 'crecisol-c07-04-i05-' + tag
    def docker(*args, timeout=45):
        completed = subprocess.run([*DOCKER, *args], env=env, check=False,
                                   capture_output=True, text=True, timeout=timeout)
        require(completed.returncode == 0, 'Docker operation failed: ' + args[0])
        return completed.stdout
    container = None
    port = None
    try:
        candidate = docker('run', '--pull=missing', '--rm', '-d', '--name', name, '--label', LABEL + '=' + tag,
                           '--network', 'bridge', '-p', '127.0.0.1::3306', '-e', 'MYSQL_ROOT_PASSWORD', IMAGE, timeout=180).strip()
        require(len(candidate) == 64 and all(c in '0123456789abcdef' for c in candidate), 'unexpected container ID')
        container = candidate
        def inspect():
            result = json.loads(docker('inspect', name))
            require(len(result) == 1 and result[0]['Id'] == container, 'unexpected container identity')
            return result[0]
        port = port_of(inspect(), name, tag)
        deadline = time.monotonic() + 120
        while time.monotonic() < deadline:
            try:
                with socket.create_connection(('127.0.0.1', port), timeout=2) as sock:
                    greeting(sock)
                break
            except (OSError, RuntimeError):
                time.sleep(1)
        else:
            raise RuntimeError('MySQL 8.4 loopback readiness failed')
        require(port_of(inspect(), name, tag) == port, 'binding changed after readiness')
        output = subprocess.check_output(['ip', '-j', '-4', 'address', 'show', 'scope', 'global'], text=True, timeout=10)
        addresses = local_addresses(json.loads(output))
        require(addresses, 'no non-loopback IPv4 address; negative test cannot be exercised')
        for address in addresses:
            denied_connection(address, port)
        with socket.create_connection(('127.0.0.1', port), timeout=2) as sock:
            greeting(sock)
        require(port_of(inspect(), name, tag) == port, 'binding changed during TCP tests')
        print(f'PASS C07-04 I05 TCP: MySQL8.4 positive loopback before/after; {len(addresses)} local non-loopback IPv4 destinations denied; only one published port; no external target')
    finally:
        if container is not None:
            # Own validated full ID only; never prune unrelated containers or volumes.
            docker('rm', '-f', '-v', container)
            require(not docker('container', 'ls', '-a', '--filter', 'id=' + container, '--format', '{{.ID}}').strip(),
                    'disposable container still exists')
        env.pop('MYSQL_ROOT_PASSWORD', None)
    require(port is not None, 'missing runtime proof')
    denied_connection('127.0.0.1', port)
    print('PASS C07-04 I05 SEC-09: disposable loopback binding, non-loopback denial and cleanup; no production network claim')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument('--self-test', action='store_true')
    mode.add_argument('--run', action='store_true')
    args = parser.parse_args()
    self_test()
    if args.run:
        run()
