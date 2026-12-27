"""Integration checks for Bai7. Requires Python 3, .NET 10, RabbitMQ on localhost.

Stop Bai7 applications first. Run: python Bai7/scripts/verify.py
Uses the exercise queues, submits sample jobs, and saves evidence; stops only its own processes.
"""

import base64
import datetime
import json
import os
from pathlib import Path
import subprocess
import time
import urllib.error
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT / "evidence"
EVIDENCE.mkdir(exist_ok=True)
PROCESSES = []
RESULTS = []
PUB = ROOT / "PubSubDemo"
EDU = ROOT / "EventDrivenNotificationSystem"


def check(condition, message):
    if not condition:
        raise AssertionError(message)
    RESULTS.append("PASS " + message)
    print(RESULTS[-1], flush=True)


def request(url, method="GET", data=None, management=False):
    headers = {}
    if management:
        token = base64.b64encode(b"guest:guest").decode()
        headers["Authorization"] = "Basic " + token
    if data is not None:
        headers["Content-Type"] = "application/json"
        data = data if isinstance(data, bytes) else json.dumps(data).encode()
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        response = urllib.request.urlopen(req, timeout=10)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        body = response.read().decode()
        try:
            body = json.loads(body)
        except ValueError:
            pass
        return response.status, body


def wait_for(predicate, timeout=15):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if predicate():
            return
        time.sleep(0.2)
    raise TimeoutError("Timed out waiting for application state")


def text(log):
    return log.read_text(encoding="utf-8", errors="replace")


def dll(solution, name):
    return solution / "src" / name / "bin/Debug/net10.0" / (name + ".dll")


def start(solution, name, label, args=(), port=None):
    log = EVIDENCE / (label + ".log")
    handle = log.open("w", encoding="utf-8")
    env = os.environ.copy()
    if port:
        env["ASPNETCORE_URLS"] = "http://localhost:" + str(port)
    process = subprocess.Popen(
        ["dotnet", str(dll(solution, name)), *args],
        cwd=solution / "src" / name,
        stdout=handle, stderr=subprocess.STDOUT, env=env,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    PROCESSES.append((process, handle))
    return process, log


def stop(process):
    if process.poll() is None:
        process.terminate()
        process.wait(timeout=10)


def run_publisher(*args):
    result = subprocess.run(
        ["dotnet", str(dll(PUB, "EventPublisher")), *args],
        capture_output=True, text=True, encoding="utf-8", timeout=15,
    )
    with (EVIDENCE / "publisher.log").open("a", encoding="utf-8") as handle:
        handle.write(result.stdout + result.stderr)
    check(result.returncode == 0, "Publisher " + " ".join(args or ("all",)))


def queue_state():
    status, body = request(
        "http://localhost:15672/api/queues/%2F/"
        "edusubmit.notifications.submission-graded", management=True)
    assert status == 200, body
    return body


def submit():
    status, body = request("http://localhost:5200/api/submissions", "POST", {
        "assignmentId": 1, "studentId": "dtc245200211",
        "answerText": "Su kien la mot su that da xay ra, publisher khong biet ai nhan.",
    })
    assert status == 202, (status, body)
    assert body["status"] == "Processing", body
    return body["submissionId"]


def main():
    for solution in (PUB, EDU):
        result = subprocess.run(
            ["dotnet", "build", str(next(solution.glob("*.slnx"))), "--no-restore"],
            capture_output=True, text=True, encoding="utf-8", timeout=90)
        (EVIDENCE / (solution.name + "-build.log")).write_text(
            result.stdout + result.stderr, encoding="utf-8")
        check(result.returncode == 0, "Build " + solution.name)

    (EVIDENCE / "publisher.log").write_text("", encoding="utf-8")
    subscribers = []
    for pattern, label in (("order.*", "order"), ("user.*", "user"), ("#", "hash")):
        process, log = start(PUB, "EventSubscriber", label, (pattern,))
        wait_for(lambda: "Nhan Ctrl+C" in text(log))
        subscribers.append((process, log))
    run_publisher()
    wait_for(lambda: all(text(log).count("Nhan:") >= count
                        for (_, log), count in zip(subscribers, (3, 2, 5))))
    check([text(log).count("Nhan:") for _, log in subscribers] == [3, 2, 5],
          "PubSub subscribers receive 3 / 2 / 5")
    run_publisher("dup")
    wait_for(lambda: "Bo qua trung lap:" in text(subscribers[0][1]))
    check(text(subscribers[0][1]).count("Nhan:") == 4,
          "Duplicate EventId processed once and duplicate acknowledged")
    run_publisher("v2")
    wait_for(lambda: "v2.0" in text(subscribers[0][1]))
    check(True, "Old subscriber accepts v2 with Priority")
    _, wildcard_log = start(PUB, "EventSubscriber", "order-hash", ("order.#",))
    wait_for(lambda: "Nhan Ctrl+C" in text(wildcard_log))
    before = text(subscribers[0][1]).count("Nhan:")
    run_publisher("order.created.v2")
    wait_for(lambda: "[order.created.v2]" in text(wildcard_log))
    check(text(subscribers[0][1]).count("Nhan:") == before,
          "PT1: order.# accepts three-word key; order.* does not")
    result = subprocess.run(
        ["dotnet", str(dll(PUB, "EventSubscriber")), "order.*"],
        capture_output=True, text=True, encoding="utf-8", timeout=10)
    (EVIDENCE / "exclusive.log").write_text(
        result.stdout + result.stderr, encoding="utf-8")
    check(result.returncode != 0 and "RESOURCE_LOCKED" in result.stderr,
          "Second subscriber cannot own same exclusive queue")
    for process, _ in PROCESSES:
        stop(process)

    _, analytics_log = start(EDU, "Analytics.Worker", "analytics")
    wait_for(lambda: "dang nghe" in text(analytics_log))
    notification, notification_log = start(EDU, "Notification.Api", "notification", port=5300)
    wait_for(lambda: "Now listening" in text(notification_log))
    _, worker_log = start(EDU, "Grading.Worker", "worker")
    wait_for(lambda: "dang nghe job" in text(worker_log))
    _, api_log = start(EDU, "Submission.Api", "api", port=5200)
    wait_for(lambda: "Now listening" in text(api_log))
    api, noti = "http://localhost:5200", "http://localhost:5300"
    check(request(api + "/")[0] == 200, "HTTP case 1: 200")
    status, body = request(noti + "/")
    check(status == 200 and body["student"] == "dtc245200211", "HTTP case 2: 200 and MSSV")
    sid = submit()
    check(sid >= 21101, "HTTP case 3: 202 Processing, submission " + str(sid))
    status, body = request(api + "/api/submissions/" + str(sid))
    check(status == 200 and body["status"] == "Processing", "HTTP case 4: 200 Processing")
    url = noti + "/api/submissions/" + str(sid) + "/notifications"
    wait_for(lambda: request(url)[0] == 200)
    status, body = request(url)
    check(status == 200 and body["score"] == 8 and body["status"] == "Graded",
          "HTTP case 5: 200 Graded, score 8")
    check(request(noti + "/api/submissions/99999/notifications")[0] == 404, "HTTP case 6: 404")
    check(request(api + "/api/submissions/99999")[0] == 404, "HTTP case 7: 404")
    check(request(api + "/api/submissions", "POST", b'{"assignmentId":1,"studentId":')[0] == 400,
          "HTTP case 8: malformed JSON returns 400")
    status, body = request(noti + "/hubs/submissions/negotiate?negotiateVersion=1", "POST", b"")
    check(status == 200 and "connectionId" in body, "HTTP case 9: SignalR negotiate 200")
    result = subprocess.run(
        ["dotnet", str(dll(EDU, "Submission.RealtimeClient"))],
        capture_output=True, text=True, encoding="utf-8", timeout=25)
    (EVIDENCE / "client.log").write_text(result.stdout + result.stderr, encoding="utf-8")
    check(result.returncode == 0 and "SignalR: submission" in result.stdout,
          "SignalR client receives graded event end to end")
    wait_for(lambda: '"SubmissionId":' + str(sid) in text(analytics_log))
    check("submission.received" in text(analytics_log) and "submission.graded" in text(analytics_log),
          "BT1 Analytics receives received and graded events")
    journal = dll(EDU, "Notification.Api").parent / "notifications.jsonl"
    entries = [json.loads(line) for line in journal.read_text(encoding="utf-8").splitlines() if line]
    check(any(entry["SubmissionId"] == sid and entry["Score"] == 8 for entry in entries),
          "BT3 JSONL journal contains submitted grading result")
    stop(notification)
    wait_for(lambda: queue_state().get("consumers") == 0)
    ids = [submit(), submit()]
    wait_for(lambda: queue_state().get("messages_ready") == 2, timeout=20)
    check(True, "PT2a: Notification stopped; Ready 2, Consumers 0")
    _, recovery_log = start(EDU, "Notification.Api", "notification-recovery", port=5300)
    wait_for(lambda: all("submission " + str(item) + " score=" in text(recovery_log) for item in ids))
    wait_for(lambda: queue_state().get("messages_ready") == 0)
    check(True, "PT2b: Notification restarted and consumed both queued events")
    check(request(api + "/api/submissions/" + str(sid))[1]["status"] == "Processing",
          "Submission.Api remains Processing after grading as specified")


try:
    main()
except Exception as error:
    RESULTS.append("FAIL " + repr(error))
    raise
finally:
    for process, handle in reversed(PROCESSES):
        stop(process)
        handle.close()
    report = "Bai7 verification: " + datetime.datetime.now().astimezone().isoformat() + "\n"
    report += "\n".join(RESULTS) + "\n"
    (EVIDENCE / "verification.txt").write_text(report, encoding="utf-8")
