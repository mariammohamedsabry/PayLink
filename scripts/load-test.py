#!/usr/bin/env python3
"""
PayLink load test (NFR-02: 100 payments per second for 1 minute against the mock billers).

Python 3 standard library only, nothing to install.

Why so many accounts: the velocity rule blocks an account after more than 5 payments in
60 seconds. 100 payments/s for 60 s = 6000 payments, so we need at least 1200 accounts.
The default is 1500 accounts, each paying 4 times.

Usage (stack running with `docker compose up`):
  1) Smoke run first (10 accounts, 5/s, 10 s):
       python scripts/load-test.py --service-id 1 --accounts 10 --rate 5 --duration 10
  2) The real run:
       python scripts/load-test.py --service-id 1

--service-id is the id of the ElectroCo service in the catalog (see GET /billers).
"""
import argparse
import http.client
import json
import statistics
import sys
import threading
import time
import uuid
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from urllib.parse import urlparse

local = threading.local()


def conn(base):
    c = getattr(local, "c", None)
    if c is None:
        u = urlparse(base)
        c = http.client.HTTPConnection(u.hostname, u.port or 80, timeout=30)
        local.c = c
    return c


def call(base, method, path, body=None, headers=None):
    h = {"Content-Type": "application/json"}
    if headers:
        h.update(headers)
    data = json.dumps(body) if body is not None else None
    for attempt in range(2):
        try:
            c = conn(base)
            c.request(method, path, body=data, headers=h)
            r = c.getresponse()
            raw = r.read()
            try:
                return r.status, json.loads(raw) if raw else None
            except ValueError:
                return r.status, None
        except (http.client.HTTPException, OSError):
            local.c = None  # reconnect once
            if attempt == 1:
                return 0, None


def pick(d, *names):
    """Read a JSON property whatever its casing is."""
    if not isinstance(d, dict):
        return None
    lower = {k.lower(): v for k, v in d.items()}
    for n in names:
        if n.lower() in lower:
            return lower[n.lower()]
    return None


def electro_bill(meter):
    # Same formula as the mock biller: 100 + (digit sum * 37 % 900).
    return 100 + (sum(int(c) for c in meter if c.isdigit()) * 37 % 900)


_failures = []


def note_failure(step, st, res):
    if len(_failures) < 3:
        _failures.append((step, st, json.dumps(res)[:200] if res else None))


def setup_account(base, i, run_id, topup):
    phone = f"01{run_id}{i:05d}"  # 2 + 4 + 5 = 11 digits, unique per account and per run
    st, res = call(base, "POST", "/api/customers",
                   {"fullName": f"Load {i}", "phoneNumber": phone, "password": "LoadTest#12345", "email": None})
    uid = pick(res, "userId")
    if st >= 300 or uid is None:
        note_failure("register", st, res)
        return None
    st, res = call(base, "POST", f"/api/customers/{uid}/top-ups",
                 {"amount": topup, "method": "SimulatedCard", "agentUserId": None})
    if st >= 300:
        note_failure("top-up", st, res)
        return None
    return uid


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--base", default="http://localhost:8080")
    p.add_argument("--service-id", type=int, required=True)
    p.add_argument("--meter", default="1000001", help="ElectroCo meter number (must not start with 000)")
    p.add_argument("--accounts", type=int, default=1500)
    p.add_argument("--rate", type=int, default=100, help="payments per second")
    p.add_argument("--duration", type=int, default=60, help="seconds")
    p.add_argument("--topup", type=float, default=1000.0)
    p.add_argument("--workers", type=int, default=64)
    a = p.parse_args()

    total = a.rate * a.duration
    per_account = -(-total // a.accounts)
    if per_account > 5:
        sys.exit(f"{per_account} payments per account in {a.duration}s would trigger the velocity rule (max 5 per 60 s). "
                 f"Use at least {-(-total // 5)} accounts.")

    amount = electro_bill(a.meter)
    st, res = call(a.base, "POST", "/api/payments/inquiry",
                   {"serviceId": a.service_id, "inputs": {"meter_number": a.meter}, "amount": None})
    print(f"Inquiry status {st}; computed bill {amount}; response: {json.dumps(res)[:200] if res else None}")
    if st != 200:
        sys.exit("Inquiry failed: check --service-id, --meter and that the stack is up.")
    due = pick(res, "amountDue", "amount", "billAmount")
    if isinstance(due, (int, float)) and abs(float(due) - amount) > 0.001:
        print(f"Using the bill from the inquiry: {due} (not the computed {amount})")
        amount = float(due)

    run_id = str(int(time.time()) % 10000).zfill(4)
    print(f"Setup: registering and topping up {a.accounts} accounts ...")
    t = time.time()
    with ThreadPoolExecutor(16) as ex:
        ids = [u for u in ex.map(lambda i: setup_account(a.base, i, run_id, a.topup), range(a.accounts)) if u]
    print(f"  {len(ids)}/{a.accounts} accounts ready in {time.time() - t:.1f}s")
    if len(ids) < a.accounts:
        for f in _failures:
            print("  first failures:", f)
        sys.exit("Setup did not finish for all accounts; fix that first (see the API log).")

    lat, outcomes, http_codes, errors = [], Counter(), Counter(), []
    lock = threading.Lock()

    def one(i):
        uid = ids[i % len(ids)]
        t0 = time.perf_counter()
        st, res = call(a.base, "POST", f"/api/customers/{uid}/payments",
                       {"serviceId": a.service_id, "amount": amount, "inputs": {"meter_number": a.meter}},
                       {"Idempotency-Key": str(uuid.uuid4())})
        ms = (time.perf_counter() - t0) * 1000
        status = pick(res, "status") or "no-body"
        with lock:
            lat.append(ms)
            outcomes[str(status)] += 1
            http_codes[st] += 1
            if str(status) not in ("Completed",) and len(errors) < 5:
                errors.append((st, json.dumps(res)[:200] if res else None))

    print(f"Load: {total} payments, target {a.rate}/s for {a.duration}s, amount {amount}")
    start = time.perf_counter()
    with ThreadPoolExecutor(a.workers) as ex:
        for i in range(total):
            wait = start + i / a.rate - time.perf_counter()
            if wait > 0:
                time.sleep(wait)
            ex.submit(one, i)
    elapsed = time.perf_counter() - start

    lat.sort()
    q = lambda f: lat[min(len(lat) - 1, int(len(lat) * f))]
    done = outcomes.get("Completed", 0)
    print("\n=== Result ===")
    print(f"Requests sent        : {len(lat)} in {elapsed:.1f}s  ->  {len(lat) / elapsed:.1f} req/s")
    print(f"Completed payments   : {done}  ->  {done / elapsed:.1f} payments/s")
    print(f"Outcomes             : {dict(outcomes)}")
    print(f"HTTP codes           : {dict(http_codes)}")
    print(f"Latency ms           : p50 {q(0.50):.0f}  p95 {q(0.95):.0f}  p99 {q(0.99):.0f}  max {lat[-1]:.0f}  mean {statistics.mean(lat):.0f}")
    if errors:
        print("First non-Completed responses:")
        for e in errors:
            print("  ", e)
    ok = done / elapsed >= a.rate * 0.95
    print(f"\nTarget {a.rate}/s sustained: {'MET' if ok else 'NOT MET'}")
    print("Now check correctness in the database (no negative balance, no double charge): see the SQL in the chat.")


if __name__ == "__main__":
    main()
