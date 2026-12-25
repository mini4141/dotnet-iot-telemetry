"""Talks to the running simulator: control.py stats | rate 1000 | spike <device> [seconds]"""

import sys
import urllib.request

command, *args = sys.argv[1:]
path = {
    "stats": lambda: "/stats",
    "rate": lambda value: f"/rate?value={value}",
    "spike": lambda device, seconds="5": f"/spike?device={device}&seconds={seconds}",
}[command](*args)
request = urllib.request.Request("http://localhost:8000" + path, method="GET" if command == "stats" else "POST")
print(urllib.request.urlopen(request, timeout=10).read().decode())
