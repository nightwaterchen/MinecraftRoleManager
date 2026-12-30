"""Load the migrated add-on in a fresh, allow-listed Bedrock server, without a client."""
import argparse
import queue
import shutil
import subprocess
import threading
import time
import zipfile
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('--server', type=Path, required=True)
parser.add_argument('--fixture', type=Path, required=True)
parser.add_argument('--work', type=Path, required=True)
args = parser.parse_args()
root = args.work.resolve()
root.mkdir(parents=True, exist_ok=False)
server = root / "server"
server.mkdir()
for entry in ("behavior_packs", "config", "data", "definitions", "resource_packs"):
    shutil.copytree(args.server / entry, server / entry)
for entry in ("bedrock_server.exe", "packetlimitconfig.json", "profanity_filter.wlist"):
    if (args.server / entry).is_file():
        shutil.copy2(args.server / entry, server / entry)
(server / "allowlist.json").write_text("[]")
(server / "permissions.json").write_text("[]")
name = "HouseBridgeFoundationTest"
(server / "server.properties").write_text(f"""level-name={name}
server-name=HouseBridgeTest
gamemode=creative
allow-cheats=true
online-mode=true
allow-list=true
server-port=19148
server-portv6=19149
enable-lan-visibility=false
view-distance=4
tick-distance=4
content-log-console-output-enabled=true
""")
world = server / "worlds" / name
with zipfile.ZipFile(args.fixture) as archive:
    archive.extractall(world, [p for p in archive.namelist() if p == 'world_behavior_packs.json' or p.startswith('behavior_packs/housebridge/')])
scripts = world / 'behavior_packs' / 'housebridge' / 'scripts'
shutil.copyfile(Path(__file__).resolve().parents[1] / "tests/bedrock-bridge/GroundedRoom.js", scripts / 'engine-test.js')
with (scripts / "main.js").open('a',encoding='utf-8') as main:
    main.write("\nimport './engine-test.js';\n")
process = subprocess.Popen([str(server/'bedrock_server.exe')], cwd=server, creationflags=subprocess.CREATE_NO_WINDOW,
                           stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
lines = queue.Queue()


def watch():
    with (root/'engine.log').open("w", encoding="utf-8") as log:
        for line in process.stdout:
            log.write(line)
            log.flush()
            lines.put(line)


reader = threading.Thread(target=watch)
reader.start()
deadline = time.monotonic() + 100
passed = False
try:
    while process.poll() is None and time.monotonic() < deadline:
        try:
            line = lines.get(timeout=1)
        except queue.Empty:
            continue
        if any(text in line for text in ('Version:', 'HB_ENGINE', '[Scripting]', 'Server started')):
            print(line.strip())
        if 'HB_ENGINE_' in line:
            passed = 'HB_ENGINE_PASS' in line
            break
finally:
    if process.poll() is None:
        process.stdin.write("stop\n")
        process.stdin.flush()
        try:
            process.wait(timeout=35)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()
    reader.join()
if not passed or process.returncode != 0:
    raise SystemExit(f"Bedrock test failed. See {root / 'engine.log'}")
