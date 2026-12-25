"""Passes UDP packets between the games and the server like a mediocre internet connection does: each one arrives late, by a
different time, and some never. Used by `gametest.py run --ping MS`, ends with it.

    python3 tools/gametest/internet.py <port for the games> <port of the server> <ping in ms> <lost packets in percent>
"""
import heapq
import itertools
import random
import selectors
import socket
import sys
import time


def main():
    front, back, ping, lost = int(sys.argv[1]), int(sys.argv[2]), float(sys.argv[3]) / 1000, float(sys.argv[4]) / 100
    ready, count = selectors.DefaultSelector(), itertools.count()
    entrance = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    entrance.bind(("127.0.0.1", front))
    print("listens", flush=True)
    entrance.setblocking(False)
    ready.register(entrance, selectors.EVENT_READ)
    to_server, player_of, under_way = {}, {}, []  # socket per player, the way back, and a heap of (arrival, count, socket, data, address)

    while True:
        wait = max(0, under_way[0][0] - time.monotonic()) if under_way else None
        for key, _ in ready.select(wait):
            for _ in range(200):
                try:
                    data, sender = key.fileobj.recvfrom(65536)
                except (BlockingIOError, ConnectionRefusedError):
                    break
                if key.fileobj is entrance:
                    if sender not in to_server:
                        way = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
                        way.bind(("127.0.0.1", 0))
                        way.setblocking(False)
                        ready.register(way, selectors.EVENT_READ)
                        to_server[sender], player_of[way] = way, sender
                    out, address = to_server[sender], ("127.0.0.1", back)
                else:
                    out, address = entrance, player_of[key.fileobj]
                if random.random() >= lost:
                    # Mostly near half the ping, now and then twice as long.
                    late = ping / 2 * (random.uniform(0.9, 1.2) if random.random() < 0.95 else random.uniform(1.2, 2))
                    heapq.heappush(under_way, (time.monotonic() + late, next(count), out, data, address))
        while under_way and under_way[0][0] <= time.monotonic():
            _, _, out, data, address = heapq.heappop(under_way)
            try:
                out.sendto(data, address)
            except OSError:
                pass  # the server or the game is gone


if __name__ == "__main__":
    main()
