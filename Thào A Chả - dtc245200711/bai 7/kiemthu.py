"""Kiểm thử Bài 7 với RabbitMQ đang chạy. Build hai solution trước khi chạy."""
import base64, json, os, subprocess, time, urllib.request, urllib.error
from pathlib import Path

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "ketqua"
OUT.mkdir(exist_ok=True)
PUB = ROOT / "PubSubDemo"
EDU = ROOT / "EventDrivenNotificationSystem"
children = []
results = []
flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)

def check(code, expected, actual, ok):
    results.append({"ca": code, "mong_doi": expected, "thuc_te": actual, "dat": bool(ok)})
    print(code, "DAT" if ok else "TRUOT", str(actual)[:180], flush=True)

def dll(base, name):
    return base / "src" / name / "bin" / "Debug" / "net10.0" / (name + ".dll")

def start(base, name, label, args=(), env=None):
    log = OUT / (label + ".log")
    stream = log.open("w", encoding="utf-8")
    p = subprocess.Popen(["dotnet", str(dll(base, name)), *args], cwd=base / "src" / name,
        stdin=subprocess.PIPE, stdout=stream, stderr=subprocess.STDOUT,
        env={**os.environ, **(env or {})}, creationflags=flags)
    children.append((p, stream))
    return p, log

def stop(p):
    if p.poll() is None:
        p.terminate()
        try: p.wait(timeout=5)
        except subprocess.TimeoutExpired:
            p.kill()
            p.wait()

def run(base, name, label, args=(), env=None, timeout=25):
    p, log = start(base, name, label, args, env)
    try: p.wait(timeout=timeout)
    except subprocess.TimeoutExpired: stop(p)
    return p.returncode, log.read_text(encoding="utf-8", errors="replace")

def waitlog(log, needle, timeout=15):
    end = time.time() + timeout
    while time.time() < end:
        if log.exists() and needle in log.read_text(encoding="utf-8", errors="replace"): return True
        time.sleep(.2)
    return False

def http(url, data=None, auth=False):
    headers = {}
    if data is not None:
        headers["Content-Type"] = "application/json"
        if not isinstance(data, bytes): data = json.dumps(data).encode()
    if auth:
        headers["Authorization"] = "Basic " + base64.b64encode(b"guest:guest").decode()
    req = urllib.request.Request(url, data=data, headers=headers)
    try:
        with urllib.request.urlopen(req, timeout=10) as res:
            body = res.read().decode()
            try: body = json.loads(body)
            except json.JSONDecodeError: pass
            return res.status, body
    except urllib.error.HTTPError as ex:
        return ex.code, ex.read().decode(errors="replace")

def mq(path):
    return http("http://localhost:15672/api/" + path, auth=True)[1]

def wait_counts(expected, timeout=18):
    end = time.time() + timeout
    counts = {}
    while time.time() < end:
        counts = {x["name"]: x.get("messages_ready", 0) for x in mq("queues/%2F")}
        if all(counts.get(k) == v for k, v in expected.items()): break
        time.sleep(1)
    return counts

def snapshot(name, data):
    (OUT / (name + ".json")).write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")

def submit():
    return http("http://localhost:5200/api/submissions",
        {"assignmentId": 1, "studentId": "DTC245200711",
         "answerText": "Su kien la mot su that da xay ra, publisher khong biet ai nhan."})

def wait_http(url, timeout=20):
    end = time.time() + timeout
    while time.time() < end:
        try:
            if http(url)[0] == 200: return True
        except OSError: pass
        time.sleep(.3)
    return False

try:
    if not wait_http("http://localhost:15672/", 45): raise RuntimeError("RabbitMQ management not ready")
    overview = mq("overview")
    snapshot("P0-overview", {k: overview.get(k) for k in ("node", "rabbitmq_version", "cluster_name")})
    check("P0-1", "rabbit@rmq-dtc245200711", overview.get("node"), "rmq-dtc245200711" in str(overview))
    exchanges = mq("exchanges/%2F")
    check("P0-2", "exchange mac dinh", [x["name"] for x in exchanges], all(not x["name"].startswith("demo.") for x in exchanges))
    rc, out = run(PUB, "EventPublisher", "P2-contract", ["--contract"])
    check("P2-1..3", "MSSV, 5 key, EVT-0711", out.strip(), rc == 0 and "5" in out and "EVT-0711" in out)
    p, log = start(PUB, "EventPublisher", "P3-declare", ["--declare-only"])
    ready = waitlog(log, "Da khai bao exchange")
    exchange = next((x for x in mq("exchanges/%2F") if x["name"] == "demo.events"), {})
    check("P3-1..3", "topic durable, connection mang MSSV", exchange.get("type"),
          ready and exchange.get("type") == "topic" and exchange.get("durable"))
    snapshot("P3-connections", [{k: x.get(k) for k in ("name", "client_properties")} for x in mq("connections")])
    stop(p)
    rc, out = run(PUB, "EventPublisher", "P3-type-mismatch", env={"Demo__ExchangeType": "fanout"})
    check("P3-4", "406 PRECONDITION_FAILED", out.splitlines()[:3], rc != 0 and "406" in out)
    rc, out = run(PUB, "EventPublisher", "P3-unreachable", env={"Demo__Port": "1"})
    check("P3-5", "BrokerUnreachableException", out.splitlines()[:2], rc != 0 and "BrokerUnreachableException" in out)
    rc, out = run(PUB, "EventPublisher", "P4-no-subscribers")
    queues = mq("queues/%2F")
    check("P4-1..3", "5 tin, khong co queue demo", {"sent": out.count("Da phat"), "queues": [x["name"] for x in queues]},
          rc == 0 and out.count("Da phat") == 5 and not any(x["name"].startswith("demo.subscriber.") for x in queues))
    bind = []
    for pattern, label in [("order.*", "P5-order"), ("#", "P5-hash")]:
        p, log = start(PUB, "EventSubscriber", label, [pattern], {"Demo__BindOnly": "true"})
        bind.append(p)
        if not waitlog(log, "Buoc 5"): raise RuntimeError("P5 subscriber did not start")
    run(PUB, "EventPublisher", "P5-publisher")
    time.sleep(1)
    queues = mq("queues/%2F")
    counts = wait_counts({"demo.subscriber.order.star": 3, "demo.subscriber.hash": 5})
    snapshot("P5-queues", counts)
    check("P5-1..4", "order Ready 3, hash Ready 5", counts,
          counts.get("demo.subscriber.order.star") == 3 and counts.get("demo.subscriber.hash") == 5)
    for p in bind: stop(p)
    subs = {}
    for pattern, label in [("order.*", "B2-order"), ("user.*", "B2-user"), ("#", "B2-hash")]:
        p, log = start(PUB, "EventSubscriber", label, [pattern])
        subs[pattern] = (p, log)
        if not waitlog(log, "Nhan Ctrl+C"): raise RuntimeError("P6 subscriber did not start")
    rc, out = run(PUB, "EventPublisher", "B2-publisher")
    time.sleep(4)
    counts = {k: v[1].read_text(encoding="utf-8").count("Nhan:") for k, v in subs.items()}
    check("P6-1..5", "3 / 2 / 5", counts, counts == {"order.*": 3, "user.*": 2, "#": 5})
    snapshot("B3-bindings", [{k: x.get(k) for k in ("source", "destination", "routing_key")} for x in mq("bindings/%2F") if x.get("source") == "demo.events"])
    rc, out = run(PUB, "EventPublisher", "PT4a-duplicate", ["dup"])
    time.sleep(2)
    subtext = subs["order.*"][1].read_text(encoding="utf-8")
    check("P7-1", "Bo qua trung lap", "Bo qua trung lap" in subtext, "Bo qua trung lap" in subtext)
    run(PUB, "EventPublisher", "P7-v2", ["v2"])
    time.sleep(1)
    check("P7-2", "v2.0", "v2.0" in subs["order.*"][1].read_text(encoding="utf-8"),
          "v2.0" in subs["order.*"][1].read_text(encoding="utf-8"))
    rc, out = run(PUB, "EventSubscriber", "P7-exclusive", ["order.*"])
    check("P7-3", "RESOURCE_LOCKED", out.splitlines()[:2], rc != 0 and "RESOURCE_LOCKED" in out)
    p, log = start(PUB, "EventSubscriber", "PT1-order-hash", ["order.#"])
    if not waitlog(log, "Nhan Ctrl+C"): raise RuntimeError("PT1 subscriber did not start")
    before = subs["order.*"][1].read_text(encoding="utf-8").count("Nhan:")
    run(PUB, "EventPublisher", "PT1-publisher", ["order.created.v2"])
    time.sleep(1)
    a = subs["order.*"][1].read_text(encoding="utf-8").count("Nhan:") - before
    b = log.read_text(encoding="utf-8").count("Nhan:")
    check("PT1", "order.*: 0, order.#: 1", {"star": a, "hash": b}, a == 0 and b == 1)
    stop(p)
    for p, _ in subs.values(): stop(p)
    time.sleep(1)
    p, log = start(PUB, "EventSubscriber", "PT4b-no-dedup", ["order.*"], {"Demo__DisableDedup": "true"})
    if not waitlog(log, "Nhan Ctrl+C"): raise RuntimeError("PT4 subscriber did not start")
    run(PUB, "EventPublisher", "PT4b-publisher", ["dup"])
    time.sleep(2)
    n = log.read_text(encoding="utf-8").count("Nhan:")
    check("PT4", "co chong trung: 1, tat: 2", {"tat": n, "bat": "Bo qua trung lap" in subtext},
          n == 2 and "Bo qua trung lap" in subtext)
    stop(p)
    api, apilog = start(EDU, "Submission.Api", "E3-submission-api", env={"ASPNETCORE_URLS": "http://localhost:5200"})
    if not wait_http("http://localhost:5200/"): raise RuntimeError("Submission API did not start")
    status, body = submit()
    check("E3-1..2", "202, id 71101", {"status": status, "body": body}, status == 202 and body["submissionId"] == 71101)
    status_body = http("http://localhost:5200/api/submissions/71101")[1]
    check("E3-3", "Processing", status_body, status_body.get("status") == "Processing")
    counts = wait_counts({"edusubmit.grading.jobs": 1})
    check("E3-6", "Ready 1", counts.get("edusubmit.grading.jobs"), counts.get("edusubmit.grading.jobs") == 1)
    worker, wlog = start(EDU, "Grading.Worker", "E4-E5-worker")
    if not waitlog(wlog, "Da phat event"): raise RuntimeError("Worker did not grade first job")
    check("E4-E5", "Da phat event submission.graded", True, True)
    noti, nlog = start(EDU, "Notification.Api", "E6-E7-notification", env={"ASPNETCORE_URLS": "http://localhost:5300"})
    if not waitlog(nlog, "Notification.Api dang nghe") or not wait_http("http://localhost:5300/"):
        raise RuntimeError("Notification API did not start")
    check("E6-before-bind", "404 (su kien truoc khi bind mat)", http("http://localhost:5300/api/submissions/71101/notifications")[0],
          http("http://localhost:5300/api/submissions/71101/notifications")[0] == 404)
    cases = [(1, "http://localhost:5200/", 200), (2, "http://localhost:5300/", 200),
             (4, "http://localhost:5200/api/submissions/71101", 200),
             (6, "http://localhost:5300/api/submissions/99999/notifications", 404),
             (7, "http://localhost:5200/api/submissions/99999", 404)]
    for num, url, expected in cases:
        st, body = http(url)
        check("HTTP-" + str(num), str(expected), {"status": st, "body": body}, st == expected)
    st, body = http("http://localhost:5200/api/submissions", b'{"assignmentId":1,"studentId":')
    check("HTTP-8", "400", st, st == 400)
    st, body = submit()
    sid = body["submissionId"]
    time.sleep(3)
    st, body = http(f"http://localhost:5300/api/submissions/{sid}/notifications")
    check("E6-3 / HTTP-5", "200 Graded score 8", {"status": st, "body": body}, st == 200 and body.get("status") == "Graded" and body.get("score") == 8)
    st, body = http(f"http://localhost:5200/api/submissions/{sid}")
    check("E6-5", "Processing", body, st == 200 and body.get("status") == "Processing")
    st, body = http("http://localhost:5300/hubs/submissions/negotiate?negotiateVersion=1", b"")
    check("E7-2", "200 connectionId", {"status": st, "connectionId": body.get("connectionId")}, st == 200 and bool(body.get("connectionId")))
    analytics, alog = start(EDU, "Analytics.Worker", "B7-analytics")
    if not waitlog(alog, "Analytics.Worker dang nghe"): raise RuntimeError("Analytics did not start")
    rc, out = run(EDU, "Submission.RealtimeClient", "B4-realtime-client", timeout=25)
    check("E8", "SignalR nhan ket qua", out.strip(), rc == 0 and "SignalR: submission" in out)
    check("BT1", "received va graded", waitlog(alog, "submission.graded"), waitlog(alog, "submission.received"))
    snapshot("B5-connections", [{k: x.get(k) for k in ("name", "client_properties")} for x in mq("connections")])
    stop(noti)
    ids = [submit()[1]["submissionId"] for _ in range(2)]
    deadline = time.time() + 20
    while True:
        q = next(x for x in mq("queues/%2F") if x["name"] == "edusubmit.notifications.submission-graded")
        if q.get("messages_ready") == 2 and q.get("consumers") == 0: break
        if time.time() > deadline: break
        time.sleep(1)
    snapshot("PT2a-queue", {k: q.get(k) for k in ("name", "messages_ready", "consumers")})
    check("PT2a", "Ready 2, Consumers 0", {"ready": q.get("messages_ready"), "consumers": q.get("consumers")},
          q.get("messages_ready") == 2 and q.get("consumers") == 0)
    noti, nlog = start(EDU, "Notification.Api", "PT2b-notification", env={"ASPNETCORE_URLS": "http://localhost:5300"})
    if not waitlog(nlog, "Notification.Api dang nghe"): raise RuntimeError("Notification restart failed")
    time.sleep(1)
    statuses = [http(f"http://localhost:5300/api/submissions/{i}/notifications")[0] for i in ids]
    check("PT2b", "ca hai 200", statuses, statuses == [200, 200])
    stop(worker)
    worker, wlog = start(EDU, "Grading.Worker", "PT3-wrong-routing", env={"Demo__RoutingKey": "submission.grade"})
    if not waitlog(wlog, "Grading.Worker dang nghe"): raise RuntimeError("PT3 worker did not start")
    rc, out = run(EDU, "Submission.RealtimeClient", "PT3-client-timeout", timeout=25)
    check("PT3", "worker phat, client timeout", out.strip(), rc == 0 and "Qua thoi gian" in out)
    stop(worker)
    worker, wlog = start(EDU, "Grading.Worker", "worker-restored")
    if not waitlog(wlog, "Grading.Worker dang nghe"): raise RuntimeError("Worker restore failed")
except Exception as ex:
    check("HARNESS", "hoan tat", repr(ex), False)
finally:
    for p, stream in reversed(children):
        stop(p)
        stream.close()
    (OUT / "ket-qua.json").write_text(json.dumps(results, ensure_ascii=False, indent=2), encoding="utf-8")
    print("Tong:", sum(x["dat"] for x in results), "/", len(results), flush=True)

