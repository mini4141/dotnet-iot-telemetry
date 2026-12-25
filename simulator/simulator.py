"""Simulates a fleet of machines. Each device has its own MQTT account and connection.

A reading counts as published only when the broker has acknowledged it (QoS 1). Until then the
device repeats it with the same sequence number, like a real device with a small buffer would.
"""

import asyncio
import json
import logging
import math
import os
import random
import threading
import time
import urllib.error
import urllib.request
from datetime import UTC, datetime
from http.cookiejar import CookieJar
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

import aiomqtt

API_URL = os.environ["API_URL"]
SITES = os.environ.get("SITES", "hamburg,rotterdam,gdansk,bilbao,trieste").split(",")
PER_SITE = int(os.environ.get("PER_SITE", "100"))

# normal value, swing and a value above the alert limit for each device type
PROFILES = {
    "pump": (62, 9, 96.0),
    "motor": (3.4, 1.4, 9.3),
    "compressor": (7.4, 0.9, 11.8),
    "furnace": (845, 28, 968.0),
}

logging.basicConfig(level=logging.INFO, format='{"time":"%(asctime)s","level":"%(levelname)s","message":"%(message)s"}')
log = logging.getLogger("simulator")


class Fleet:
    def __init__(self) -> None:
        self.rate = float(os.environ.get("RATE", "100"))  # readings per second over all devices
        self.published = 0
        self.connected = 0
        self.rejected: set[str] = set()
        self.spikes: dict[str, float] = {}
        self.size = len(SITES) * PER_SITE

    def interval(self) -> float:
        """Seconds between two readings of one device."""
        return self.size / self.rate if self.rate > 0 else math.inf

    def stats(self) -> dict:
        return {"published": self.published, "connected": self.connected, "rejected": sorted(self.rejected), "rate": self.rate}


fleet = Fleet()


def register() -> list[dict]:
    """Signs in as the operator, registers the devices and receives their MQTT passwords."""
    opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(CookieJar()))

    def post(path: str, body: dict) -> bytes:
        request = urllib.request.Request(API_URL + path, json.dumps(body).encode(), {"Content-Type": "application/json"})
        with opener.open(request, timeout=60) as response:
            return response.read()

    while True:
        try:
            post("/api/session", {"user": "operator", "password": os.environ["OPERATOR_PASSWORD"]})
            return json.loads(post("/api/devices/fleet", {"sites": SITES, "perSite": PER_SITE}))
        except (urllib.error.URLError, TimeoutError, ConnectionError) as error:
            log.info("API is not ready: %s", error)
            time.sleep(2)


def measure(device: dict, phase: float) -> float:
    normal, swing, spike = PROFILES[device["type"]]
    if fleet.spikes.get(device["id"], 0) > time.time():
        return round(spike * random.uniform(0.99, 1.01), 2)
    wave = math.sin(time.time() / 40 + phase) * 0.7 + random.uniform(-0.3, 0.3)
    return round(normal + swing * wave, 2)


async def run_device(device: dict, connecting: asyncio.Semaphore) -> None:
    topic = f"sites/{device['site']}/devices/{device['id']}/telemetry"
    seq = int(time.time() * 1000)  # grows across restarts: far fewer than 1000 readings per second and device
    phase = random.uniform(0, math.tau)
    payload = None
    while True:
        client = aiomqtt.Client(os.environ["MQTT_HOST"], identifier=device["id"], username=device["id"], password=device["password"], timeout=20)
        online = False
        try:
            async with connecting:
                await client.__aenter__()
            online = True
            fleet.connected += 1
            fleet.rejected.discard(device["id"])
            await asyncio.sleep(random.uniform(0, 1))
            last = time.monotonic()
            while True:
                if payload is None:
                    # Short naps, so that a new rate counts at once and not after the current interval.
                    while (due := last + fleet.interval()) > time.monotonic():
                        if due == math.inf:
                            last = time.monotonic()  # paused: nothing to catch up afterwards
                        await asyncio.sleep(min(due - time.monotonic(), 0.5))
                    last = max(due, time.monotonic() - 2)  # catch up at most two seconds
                    seq += 1
                    payload = json.dumps({"seq": seq, "ts": datetime.now(UTC).isoformat(), "value": measure(device, phase)})
                await client.publish(topic, payload, qos=1)
                fleet.published += 1
                payload = None
        except aiomqtt.MqttError as error:
            if "ot authori" in str(error) and device["id"] not in fleet.rejected:
                fleet.rejected.add(device["id"])
                log.warning("%s was rejected by the broker: %s", device["id"], error)
        finally:
            if online:
                fleet.connected -= 1
                try:
                    await client.__aexit__(None, None, None)
                except aiomqtt.MqttError:
                    pass
        await asyncio.sleep(random.uniform(2, 4))


class Control(BaseHTTPRequestHandler):
    """GET /stats, POST /rate?value=1000, POST /spike?device=<id>&seconds=5"""

    def do_GET(self) -> None:
        self.answer()

    def do_POST(self) -> None:
        url = urlparse(self.path)
        query = {key: values[0] for key, values in parse_qs(url.query).items()}
        if url.path == "/rate":
            fleet.rate = float(query["value"])
        elif url.path == "/spike":
            fleet.spikes[query["device"]] = time.time() + float(query.get("seconds", "5"))
        log.info("control: %s", self.path)
        self.answer()

    def answer(self) -> None:
        body = json.dumps(fleet.stats()).encode()
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *_: object) -> None:
        pass


async def main() -> None:
    threading.Thread(target=ThreadingHTTPServer(("", 8000), Control).serve_forever, daemon=True).start()
    devices = await asyncio.to_thread(register)
    log.info("registered %d devices on %d sites", len(devices), len(SITES))
    connecting = asyncio.Semaphore(25)
    async with asyncio.TaskGroup() as tasks:
        for device in devices:
            tasks.create_task(run_device(device, connecting))
        while True:
            await asyncio.sleep(10)
            log.info("published=%d connected=%d rejected=%d rate=%g", fleet.published, fleet.connected, len(fleet.rejected), fleet.rate)


if __name__ == "__main__":
    asyncio.run(main())
