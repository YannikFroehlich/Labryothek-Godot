"""Joins two players over the internet: passes on what they send each other, and knows nothing about the game.
Only the standard library; python server.py --selftest checks it.

WebSocket. The first message (text) says what somebody wants:
  "host"         -> "code ABCDEF", and "joined" as soon as the partner is there
  "join ABCDEF"  -> "joined", or "none" if there is no such room
After that every binary message goes to the partner as it is. If one leaves, the other one is disconnected too, and the room is gone.
GET /health answers "ok". Nothing is stored or logged.
"""
import asyncio, base64, hashlib, ipaddress, os, secrets, sys, time

LETTERS = "23456789ABCDEFGHJKMNPQRSTVWXYZ"  # none that look alike; Labryothek/Online.cs knows them too
CODE, ROOMS, PER_ADDRESS, PER_MINUTE = 6, 50, 8, 30
LONGEST = 16 * 1024                 # one message
PER_SECOND, BURST = 64 * 1024, 512 * 1024  # bytes one player may send; a stalled line delivers a lot at once
QUIET, PATIENCE, WAITING = 20, 3, 30 * 60  # seconds until a ping; pings without an answer; how long a room waits for the partner
TEXT, BINARY, CLOSE, PING, PONG = 1, 2, 8, 9, 10


class Gone(Exception):
    pass


class Player:
    def __init__(self, reader, writer):
        self.reader, self.writer, self.partner, self.code = reader, writer, None, None
        self.budget, self.counted, self.since = BURST, time.monotonic(), time.monotonic()

    async def send(self, kind, data):
        size = len(data)
        self.writer.write(bytes([128 | kind]) + (bytes([size]) if size < 126 else b"\x7e" + size.to_bytes(2, "big")) + data)
        await asyncio.wait_for(self.writer.drain(), 30)  # somebody who does not read holds up only their own room, and not for long

    async def frame(self):
        head = await self.reader.readexactly(2)
        size = head[1] & 127
        if size == 127:  # longer than anything the game sends
            raise Gone
        if size == 126:
            size = int.from_bytes(await self.reader.readexactly(2), "big")
        if head[0] & 240 != 128 or head[1] < 128 or size > LONGEST:  # in pieces, with an extension, without a mask, too long
            raise Gone
        mask = await self.reader.readexactly(4)
        data = await self.reader.readexactly(size)
        now = time.monotonic()
        self.budget = min(BURST, self.budget + (now - self.counted) * PER_SECOND) - size - 6
        self.counted = now
        if self.budget < 0:
            raise Gone
        whole = int.from_bytes(data, "big") ^ int.from_bytes((mask * (size // 4 + 1))[:size], "big")
        return head[0] & 15, whole.to_bytes(size, "big")

    async def message(self):
        """The next text or binary message."""
        while True:
            if self.code and not self.partner and time.monotonic() - self.since > WAITING:  # looked at with every ping or answer to one
                raise Gone
            coming = asyncio.ensure_future(self.frame())
            try:
                for quiet in range(PATIENCE + 1):
                    done, _ = await asyncio.wait({coming}, timeout=QUIET)
                    if done:
                        break
                    if quiet == PATIENCE:
                        raise Gone
                    await self.send(PING, b"")
                kind, data = coming.result()
            finally:
                coming.cancel()
            if kind == PING:
                await self.send(PONG, data)
            elif kind in (TEXT, BINARY):
                return kind, data
            elif kind != PONG:
                raise Gone


def line_of(address):
    """Whom to count: a home has a whole /64 of IPv6 addresses."""
    ip = ipaddress.ip_address(address)
    return address if ip.version == 4 else str(ipaddress.ip_network((ip, 64), strict=False))


class Relay:
    def __init__(self):
        self.rooms, self.open, self.asked = {}, {}, {}

    def allows(self, address, minute):
        """Not too often a minute: nobody tries out codes."""
        self.asked = {key: n for key, n in self.asked.items() if key[1] == minute}
        self.asked[address, minute] = n = self.asked.get((address, minute), 0) + 1
        return n <= PER_MINUTE

    async def shake(self, player):
        """The HTTP request. Gives the address of a player, or None if that is all."""
        lines = (await player.reader.readuntil(b"\r\n\r\n")).decode("latin-1").split("\r\n")
        fields = {name.strip().lower(): value.strip() for name, _, value in (line.partition(":") for line in lines[1:])}

        def answer(status, body=""):
            player.writer.write(f"HTTP/1.1 {status}\r\nContent-Length: {len(body)}\r\nConnection: close\r\n\r\n{body}".encode())
        if lines[0].startswith("GET /health "):
            return answer("200 OK", "ok")
        # Browsers name the page they are on: no page may use this
        if not lines[0].startswith("GET / ") or fields.get("upgrade", "").lower() != "websocket" or "sec-websocket-key" not in fields or "origin" in fields:
            return answer("404 Not Found")
        # Behind the tunnel everything comes from this machine
        address = line_of(fields.get("cf-connecting-ip") or player.writer.get_extra_info("peername")[0])
        if not self.allows(address, int(time.time() // 60)) or self.open.get(address, 0) >= PER_ADDRESS or sum(self.open.values()) >= 2 * ROOMS + 20:
            return answer("429 Too Many Requests")
        accept = base64.b64encode(hashlib.sha1((fields["sec-websocket-key"] + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").encode()).digest()).decode()
        player.writer.write(f"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n".encode())
        return address

    async def meet(self, player):
        """Opens a room or enters one."""
        kind, data = await asyncio.wait_for(player.message(), 10)
        what = data.decode("ascii", "replace") if kind == TEXT else ""
        if what == "host" and len(self.rooms) < ROOMS:
            while not player.code or player.code in self.rooms:
                player.code = "".join(secrets.choice(LETTERS) for _ in range(CODE))
            self.rooms[player.code] = player
            await player.send(TEXT, b"code " + player.code.encode())
        elif what.startswith("join ") and (host := self.rooms.pop(what[5:], None)):
            player.partner, host.partner = host, player
            await player.send(TEXT, b"joined")
            await host.send(TEXT, b"joined")
        else:
            await player.send(TEXT, b"none")
            await asyncio.wait_for(player.message(), 5)  # they hang up: Godot throws away what comes together with a goodbye
            raise Gone

    async def serve(self, reader, writer):
        player, address = Player(reader, writer), None
        try:
            address = await asyncio.wait_for(self.shake(player), 10)
            if not address:
                return
            self.open[address] = self.open.get(address, 0) + 1
            await self.meet(player)
            while True:
                kind, data = await player.message()
                if kind != BINARY or not player.partner:
                    raise Gone
                await player.partner.send(BINARY, data)
        except (Gone, OSError, ValueError, asyncio.IncompleteReadError, asyncio.LimitOverrunError, asyncio.TimeoutError):
            pass
        finally:
            if address:
                self.open[address] -= 1
                if not self.open[address]:
                    del self.open[address]
            if self.rooms.get(player.code) is player:
                del self.rooms[player.code]
            for one in (player, player.partner):
                if one:
                    if address:
                        one.writer.write(b"\x88\x00")
                    one.writer.close()


async def selftest():
    global QUIET, WAITING
    QUIET = 0.2
    relay = Relay()
    server = await asyncio.start_server(relay.serve, "127.0.0.1", 0, limit=LONGEST + 1024)
    port = server.sockets[0].getsockname()[1]

    async def connect(more="", path="/"):
        reader, writer = await asyncio.open_connection("127.0.0.1", port)
        writer.write(f"GET {path} HTTP/1.1\r\nUpgrade: websocket\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n{more}\r\n".encode())
        return reader, writer, (await reader.readuntil(b"\r\n\r\n")).decode()

    def say(writer, kind, data):
        mask = secrets.token_bytes(4)
        size = bytes([128 | len(data)]) if len(data) < 126 else b"\xfe" + len(data).to_bytes(2, "big")
        writer.write(bytes([128 | kind]) + size + mask + bytes(b ^ mask[i % 4] for i, b in enumerate(data)))

    async def hear(reader):
        while True:
            head = await asyncio.wait_for(reader.readexactly(2), 5)
            data = await reader.readexactly(int.from_bytes(await reader.readexactly(2), "big") if head[1] == 126 else head[1])
            if head[0] & 15 != PING:
                return head[0] & 15, data

    reader, _, head = await connect(path="/health")
    assert "200 OK" in head and await reader.read() == b"ok"
    assert "404" in (await connect("Origin: https://example.com\r\n"))[2]
    a, to_a, head = await connect()
    assert "s3pPLMBiTxaQ9kYGzzhZRbK+xOo=" in head  # the example of RFC 6455
    say(to_a, TEXT, b"host")
    code = (await hear(a))[1].decode()[5:]
    assert len(code) == CODE and set(code) <= set(LETTERS)
    b, to_b, _ = await connect()
    say(to_b, TEXT, b"join " + code.encode())
    assert await hear(b) == await hear(a) == (TEXT, b"joined")
    for data in (b"", b"abc", secrets.token_bytes(125), secrets.token_bytes(126), secrets.token_bytes(LONGEST)):
        say(to_a, BINARY, data)
        assert await hear(b) == (BINARY, data)
        say(to_b, BINARY, data)
        assert await hear(a) == (BINARY, data)
    c, to_c, _ = await connect()
    say(to_c, TEXT, b"join " + code.encode())  # a room is for two
    assert await hear(c) == (TEXT, b"none")
    say(to_c, CLOSE, b"")
    assert (await hear(c))[0] == CLOSE
    to_b.close()
    assert (await hear(a))[0] == CLOSE
    d, to_d, _ = await connect()  # never answers a ping
    say(to_d, TEXT, b"host")
    await hear(d)
    assert len(relay.rooms) == 1 and (await hear(d))[0] == CLOSE
    e, to_e, _ = await connect()
    say(to_e, TEXT, b"host")
    await hear(e)
    say(to_e, BINARY, b"x")  # nobody is there to hear it
    assert (await hear(e))[0] == CLOSE
    f, to_f, _ = await connect()
    to_f.write(b"\x82\xff" + (1 << 40).to_bytes(8, "big"))
    assert (await hear(f))[0] == CLOSE
    g, to_g, _ = await connect()  # waits too long, though it pings all the time
    say(to_g, TEXT, b"host")
    await hear(g)
    WAITING = 0.3
    for _ in range(5):
        say(to_g, PING, b"")
        await asyncio.sleep(0.1)
    while (kind := (await hear(g))[0]) == PONG:
        pass
    assert kind == CLOSE
    assert line_of("2001:db8::1") == line_of("2001:db8::ffff:1") != line_of("2001:db8:0:1::1") and line_of("192.0.2.1") != line_of("192.0.2.2")
    await asyncio.sleep(0.1)
    assert not relay.rooms and not relay.open
    for _ in range(PER_MINUTE):
        head = (await connect())[2]
    assert "429" in head
    server.close()
    print("ok")


async def main():
    server = await asyncio.start_server(Relay().serve, os.environ.get("RELAY_HOST", "127.0.0.1"), int(os.environ.get("RELAY_PORT", "8197")), limit=LONGEST + 1024)
    await server.serve_forever()


if __name__ == "__main__":
    asyncio.run(selftest() if "--selftest" in sys.argv else main())
