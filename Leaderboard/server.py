"""The best times of the daily maze. Only the standard library; python server.py --selftest checks it.

POST /scores {"version", "day", "difficulty", "ghost", "player", "name", "seconds"} -> {"place"}
GET  /scores?version=&day=&difficulty=&ghost= -> [{"name", "seconds"}, ...], the best ten

Kept: the name the player chose, the time and a hash of a random number the game made up. Gone after 30 days.
"""
import hashlib, json, math, os, sqlite3, sys, threading, time, unicodedata
from datetime import date, datetime, timedelta, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlsplit

# ponytail: only times nobody can run are refused; replay the way on the server if somebody cheats
FASTEST = (8, 15, 25)
SLOWEST, KEEP_DAYS, PER_MINUTE = 6 * 3600, 30, 30


class Refused(Exception):
    pass


def whole(value, low, high):
    if isinstance(value, bool) or not isinstance(value, int) or not low <= value <= high:
        raise Refused("number")
    return value


def board(data, today):
    """Which list is meant: the day may be one off, the clocks of the players are not all in one zone."""
    try:
        day = date.fromisoformat(data["day"])
    except (KeyError, TypeError, ValueError):
        raise Refused("day") from None
    if abs((day - today).days) > 1:
        raise Refused("day")
    return whole(data.get("version"), 1, 1000), day.isoformat(), whole(data.get("difficulty"), 0, 2), whole(data.get("ghost"), 0, 3)


def name_of(text):
    if not isinstance(text, str):
        raise Refused("name")
    text = "".join(c for c in unicodedata.normalize("NFC", text) if unicodedata.category(c)[0] in "LNPSZ")
    text = " ".join(text.split())[:20].strip()
    if not text:
        raise Refused("name")
    return text


class Scores:
    WHERE = "version = ? AND day = ? AND difficulty = ? AND ghost = ?"

    def __init__(self, path):
        self.lock = threading.Lock()
        self.db = sqlite3.connect(path, check_same_thread=False)
        self.db.execute("CREATE TABLE IF NOT EXISTS scores (version INT, day TEXT, difficulty INT, ghost INT, player TEXT, name TEXT, seconds REAL, PRIMARY KEY (version, day, difficulty, ghost, player))")

    def add(self, data, today):
        if not isinstance(data, dict):
            raise Refused("data")
        which, name = board(data, today), name_of(data.get("name"))
        player, seconds = data.get("player"), data.get("seconds")
        if not isinstance(player, str) or not 16 <= len(player) <= 64:
            raise Refused("player")
        if isinstance(seconds, bool) or not isinstance(seconds, (int, float)) or not math.isfinite(seconds) or not FASTEST[which[2]] <= seconds <= SLOWEST:
            raise Refused("time")
        player = hashlib.sha256(player.encode()).hexdigest()
        with self.lock, self.db:
            self.db.execute("DELETE FROM scores WHERE day < ?", ((today - timedelta(days=KEEP_DAYS)).isoformat(),))
            self.db.execute("INSERT INTO scores VALUES (?, ?, ?, ?, ?, ?, ?) ON CONFLICT DO UPDATE SET name = excluded.name, seconds = min(seconds, excluded.seconds)", (*which, player, name, round(seconds, 2)))
            best = self.db.execute(f"SELECT seconds FROM scores WHERE {self.WHERE} AND player = ?", (*which, player)).fetchone()[0]
            return {"place": 1 + self.db.execute(f"SELECT count(*) FROM scores WHERE {self.WHERE} AND seconds < ?", (*which, best)).fetchone()[0]}

    def top(self, query, today):
        try:
            data = {k: v[0] if k == "day" else int(v[0]) for k, v in query.items()}
        except ValueError:
            raise Refused("number") from None
        with self.lock:
            return [{"name": n, "seconds": s} for n, s in self.db.execute(f"SELECT name, seconds FROM scores WHERE {self.WHERE} ORDER BY seconds, rowid LIMIT 10", board(data, today))]


class Limit:
    """So many requests per address and minute; the addresses are only in memory."""
    def __init__(self):
        self.lock, self.minute, self.seen = threading.Lock(), 0, {}

    def allows(self, address, now):
        with self.lock:
            if int(now // 60) != self.minute:
                self.minute, self.seen = int(now // 60), {}
            self.seen[address] = self.seen.get(address, 0) + 1
            return self.seen[address] <= PER_MINUTE


class Handler(BaseHTTPRequestHandler):
    server_version, sys_version, timeout = "scores", "", 10
    scores, limit = None, Limit()

    def answer(self, code, data):
        body = json.dumps(data, ensure_ascii=False).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def handle_with(self, work):
        address = urlsplit(self.path)
        if address.path == "/health" and self.command == "GET":
            return self.answer(200, {"ok": True})
        if address.path != "/scores":
            return self.answer(404, {"error": "path"})
        # Behind the tunnel every request comes from this machine
        if not self.limit.allows(self.headers.get("CF-Connecting-IP") or self.client_address[0], time.time()):
            return self.answer(429, {"error": "too many"})
        try:
            self.answer(200, work(address.query))
        except Refused as refused:
            self.answer(400, {"error": str(refused)})

    def do_GET(self):
        self.handle_with(lambda query: self.scores.top(parse_qs(query), datetime.now(timezone.utc).date()))

    def do_POST(self):
        def work(_):
            length = self.headers.get("Content-Length", "")
            if not length.isdigit() or int(length) > 1000:
                raise Refused("length")
            try:
                data = json.loads(self.rfile.read(int(length)))
            except (ValueError, RecursionError):
                raise Refused("data") from None
            return self.scores.add(data, datetime.now(timezone.utc).date())
        self.handle_with(work)

    def log_message(self, *_):
        pass  # no addresses in the log


def selftest():
    scores, today = Scores(":memory:"), date(2026, 12, 25)
    run = {"version": 2, "day": "2026-12-25", "difficulty": 1, "ghost": 1, "player": "a" * 32, "name": "  Ada\n ", "seconds": 90.5}
    query = {"version": ["2"], "day": ["2026-12-25"], "difficulty": ["1"], "ghost": ["1"]}
    assert scores.add(run, today) == {"place": 1}
    assert scores.add(run | {"player": "b" * 32, "name": "Bo", "seconds": 80}, today) == {"place": 1}
    assert scores.add(run | {"seconds": 200}, today) == {"place": 2}  # slower: the old time stays
    assert scores.top(query, today) == [{"name": "Bo", "seconds": 80.0}, {"name": "Ada", "seconds": 90.5}]
    assert scores.add(run | {"seconds": 70}, today) == {"place": 1}
    assert scores.top(query | {"ghost": ["2"]}, today) == []
    for wrong in ({"seconds": 3}, {"seconds": float("nan")}, {"seconds": "9"}, {"seconds": True}, {"day": "2026-12-20"}, {"day": None}, {"difficulty": 3}, {"ghost": "1"}, {"name": "\n\u202e"}, {"name": 5}, {"player": "x"}, {"version": None}):
        try:
            scores.add(run | wrong, today)
        except Refused:
            continue
        raise AssertionError(wrong)
    for wrong in ({}, query | {"ghost": ["x"]}):
        try:
            scores.top(wrong, today)
        except Refused:
            continue
        raise AssertionError(wrong)
    scores.add(run | {"day": "2027-02-01"}, date(2027, 2, 1))
    assert scores.db.execute("SELECT count(*) FROM scores").fetchone() == (1,)  # the old ones are gone
    limit = Limit()
    assert [limit.allows("a", 60) for _ in range(PER_MINUTE + 1)][-2:] == [True, False] and limit.allows("b", 60) and limit.allows("a", 120)
    print("ok")


if __name__ == "__main__":
    if "--selftest" in sys.argv:
        selftest()
    else:
        Handler.scores = Scores(os.environ.get("SCORES_DB", "scores.db"))
        ThreadingHTTPServer((os.environ.get("SCORES_HOST", "127.0.0.1"), int(os.environ.get("SCORES_PORT", "8196"))), Handler).serve_forever()
