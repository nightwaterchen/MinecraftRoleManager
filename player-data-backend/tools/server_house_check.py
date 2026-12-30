"""Copy a Forge server, place a HouseBridge structure in a fresh world, save, stop.

Only the copy under --work is modified: loopback-only, spare port, new world, smaller heap.
"""
import argparse, json, queue, re, shutil, subprocess, sys, threading, time
from pathlib import Path

p = argparse.ArgumentParser()
p.add_argument('--server-source', required=True)
p.add_argument('--work', required=True)
p.add_argument('--structure', required=True)
p.add_argument('--id', required=True)
p.add_argument('--at', nargs=3, type=int, default=[1000, 150, 1000])
p.add_argument('--probe', nargs=3, type=int, required=True)
p.add_argument('--size', nargs=2, type=int, default=[31, 31], help='x and z extent to forceload from --at')
p.add_argument('--entity', help='optional selector for one /data get entity after placing')
a = p.parse_args()

java = shutil.which('java') or sys.exit('Java 17 required')
work = Path(a.work); server = work / 'server'
if server.exists():
    sys.exit(f'server copy already exists: {server}')
shutil.copytree(a.server_source, server)

props = server / 'server.properties'
override = {'server-ip': '127.0.0.1', 'server-port': '43999', 'level-name': 'housecheck', 'view-distance': '4', 'simulation-distance': '4'}
out = []
for line in props.read_text(encoding='latin-1').splitlines():
    key = line.split('=', 1)[0]
    out.append(f'{key}={override[key]}' if key in override else line)
props.write_text('\n'.join(out) + '\n', encoding='latin-1')
(server / 'user_jvm_args.txt').write_text('-Xms2G -Xmx6G -XX:+UseG1GC -Dfile.encoding=UTF-8\n', encoding='ascii')

log = open(work / 'console.log', 'w', encoding='utf-8')
proc = subprocess.Popen([java, '@user_jvm_args.txt', '@libraries/net/minecraftforge/forge/1.20.1-47.3.12/win_args.txt', 'nogui'],
                        cwd=server, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                        encoding='utf-8', errors='replace', bufsize=1)
lines = queue.Queue()
def pump():
    for line in proc.stdout:
        log.write(line); log.flush(); lines.put(line.rstrip('\n'))
threading.Thread(target=pump, daemon=True).start()

def wait_for(pattern, seconds):
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            line = lines.get(timeout=0.5)
        except queue.Empty:
            if proc.poll() is not None:
                raise RuntimeError(f'server exited early ({proc.returncode})')
            continue
        if re.search(pattern, line):
            return line
    raise TimeoutError(f'timed out waiting for /{pattern}/')

def send(command):
    log.write(f'> {command}\n'); log.flush()
    proc.stdin.write(command + '\n'); proc.stdin.flush()

result = {}
try:
    wait_for(r'Done \(', 1200)
    folder = server / 'housecheck' / 'generated' / 'housebridge' / 'structures'
    folder.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(a.structure, folder / f'h{a.id}.nbt')
    x, y, z = a.at
    send(f'forceload add {x} {z} {x + a.size[0]} {z + a.size[1]}')
    result['forceload'] = wait_for(r'[Cc]hunk|forceload|force', 120)
    time.sleep(5)
    send(f'place template housebridge:h{a.id} {x} {y} {z}')
    result['place'] = wait_for(r'[Tt]emplate|[Pp]laced|[Ff]ailed|[Ii]nvalid|Unknown', 120)
    time.sleep(2)
    send('data get block {} {} {}'.format(*a.probe))
    result['probe'] = wait_for(r'block data|has the following|not a block entity|Items|[Ee]rror', 60)
    if a.entity:
        send(f'data get entity {a.entity}')
        result['entity'] = wait_for(r'entity data|has the following|No entity was found|[Ee]rror', 60)
    send('save-all flush')
    result['save'] = wait_for(r'Saved the game', 300)
    send('stop')
    proc.wait(timeout=240)
    result['exitCode'] = proc.returncode
finally:
    if proc.poll() is None:
        proc.kill()
    log.close()
result['world'] = str(server / 'housecheck')
print(json.dumps(result, ensure_ascii=False, indent=1))
