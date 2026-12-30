"""Copy a Forge server, add the HouseBridge jar, and check it loads beside the modpack.

Only the copy under --work is modified: loopback-only, spare port, new world, smaller heap.
Without a player the deploy flow cannot run here, so this checks loading, the jar's data and item registration.
"""
import argparse, json, queue, re, shutil, subprocess, sys, threading, time
from pathlib import Path

p = argparse.ArgumentParser()
p.add_argument('--server-source', required=True)
p.add_argument('--work', required=True)
p.add_argument('--jar', required=True)
a = p.parse_args()

java = shutil.which('java') or sys.exit('Java 17 required')
work = Path(a.work); server = work / 'server'
if server.exists():
    sys.exit(f'server copy already exists: {server}')
shutil.copytree(a.server_source, server)
shutil.copy(a.jar, server / 'mods')

props = server / 'server.properties'
override = {'server-ip': '127.0.0.1', 'server-port': '43998', 'level-name': 'modcheck', 'view-distance': '4', 'simulation-distance': '4'}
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
    result['done'] = wait_for(r'Done \(', 1200)
    send('forceload add 0 0')
    result['forceload'] = wait_for(r'[Cc]hunk|forceload|force', 120)
    time.sleep(3)
    # The jar's own data pack: its GameTest template is a 16x16x16 air structure.
    send('place template housebridge:empty 0 100 0')
    # \b keeps "Can't keep up! Is the server overloaded?" from matching.
    result['placeEmpty'] = wait_for(r'[Tt]emplate|[Pp]laced|[Ff]ailed|[Ii]nvalid|Unknown|\bloaded', 120)
    send('setblock 2 120 2 minecraft:chest')
    result['setblock'] = wait_for(r'[Cc]hanged the block|Could not set', 60)
    send('item replace block 2 120 2 container.0 with housebridge:selector')
    result['selector'] = wait_for(r'[Rr]eplaced|Unknown item|Incorrect|[Ee]rror', 60)
    send('item replace block 2 120 2 container.1 with housebridge:deployer{HouseBridge:{House:"housebridge:empty",Name:"modcheck",Size:[I;16,16,16]}}')
    result['deployer'] = wait_for(r'[Rr]eplaced|Unknown item|Incorrect|[Ee]rror', 60)
    send('data get block 2 120 2 Items')
    result['items'] = wait_for(r'block data|has the following|Items|[Ee]rror', 60)
    send('stop')
    proc.wait(timeout=240)
    result['exitCode'] = proc.returncode
finally:
    if proc.poll() is None:
        proc.kill()
    log.close()
text = (work / 'console.log').read_text(encoding='utf-8', errors='replace').splitlines()
result['houseBridgeLogLines'] = [l for l in text if re.search(r'housebridge|HouseBridge', l) and re.search(r'ERROR|WARN|Exception', l)][:20]
result['accessTransformerProblems'] = [l for l in text if re.search(r'[Aa]ccess ?[Tt]ransformer', l) and re.search(r'ERROR|WARN|fail', l, re.I)][:10]
print(json.dumps(result, ensure_ascii=False, indent=1))
