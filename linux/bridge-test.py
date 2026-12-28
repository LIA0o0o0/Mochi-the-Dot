"""Run the actual packaged bridge in an isolated Xwayland-like X server."""
import base64
import os
from pathlib import Path
import subprocess
import sys

config = Path(os.environ["XDG_CONFIG_HOME"]) / "mochi-cursor"
config.mkdir(exist_ok=True, parents=True)
(config / "preferences.ini").write_text("Pet=2\nPointer=1\nHideFromCapture=True\n")
with subprocess.Popen([sys.argv[1], "--shell-bridge"], stdin=subprocess.PIPE,
                      stdout=subprocess.PIPE, text=True) as process:
    def request(x, button=0, command=0):
        print(x, 200, 0, 0, 1280, 720, 1, button, 0, 0, 0, command, 0,
              file=process.stdin, flush=True)
        line = process.stdout.readline()
        assert line, "No response from bridge"
        return line.split()
    for i in range(20):
        x = 300 + i * 5
        row = request(x, 1 if i > 8 else 0)
        assert row[0] == "P" and row[5] == "1", str(row)[:100]
        left, top, width, height = map(int, row[1:5])
        data = base64.b64decode(row[6], validate=True)
        assert len(data) == width * height * 4
        offset = ((200-top)*width + x-left)*4
        assert data[offset+2] > 230 and data[offset+3] == 255
    assert request(400, command=2) == ["H"]
    assert request(400, command=2)[0] == "P"
    assert request(400, command=3) == ["Q"]
    assert process.wait(timeout=5) == 0
print("PASS packaged Shell bridge, click marker, pause, resume and exit")
