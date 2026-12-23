"""Run the actual Bai5 services, clients and failure experiments; save raw evidence.

This is the student's verifier, not the teacher's KichBanTest.cs.
Uses Python's standard library and .NET SDK 10, no third-party Python packages.
"""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone, timedelta
import json
from pathlib import Path
import re
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.request

sys.stdout.reconfigure(encoding="utf-8")
ROOT = Path(__file__).resolve().parent
OUT = ROOT / "evidence"
OUT.mkdir(exist_ok=True)
HTTP = urllib.request.build_opener(urllib.request.ProxyHandler({}))
creation_flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
processes = []
checks = []
report = {"started_at": datetime.now(timezone(timedelta(hours=7))).isoformat(), "checks": checks}


def check(label, condition, actual=None):
    checks.append({"label": label, "passed": bool(condition), "actual": actual})
    print(f"{'PASS' if condition else 'FAIL'}: {label}", flush=True)
    if not condition:
        raise AssertionError(f"{label}: {actual!r}")


def command(name, args, timeout=120):
    result = subprocess.run(args, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                            encoding="utf-8", errors="replace", timeout=timeout,
                            creationflags=creation_flags)
    (OUT / f"{name}.txt").write_text(
        f"Time: {datetime.now(timezone(timedelta(hours=7))).isoformat()}\n"
        f"Command: {subprocess.list2cmdline(list(map(str, args)))}\n"
        f"Exit: {result.returncode}\n\n{result.stdout}", encoding="utf-8")
    check(f"{name}: exit 0", result.returncode == 0, result.returncode)
    return result.stdout


def request(path, method="GET", body=None, content_type="application/json", base="http://localhost:5000"):
    data = body.encode("utf-8") if isinstance(body, str) else (
        json.dumps(body).encode("utf-8") if body is not None else None)
    headers = {} if content_type is None else {"Content-Type": content_type}
    # urllib adds a form Content-Type for data; override with empty value for missing-media test.
    if data is not None and content_type is None:
        headers["Content-Type"] = ""
    req = urllib.request.Request(base + path, data=data, headers=headers, method=method)
    try:
        response = HTTP.open(req, timeout=8)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        return response.status, dict(response.headers), response.read().decode("utf-8", errors="replace")


def http_case(label, expected, path="/api/submissions", method="POST", body=None, **kwargs):
    status, headers, text = request(path, method, body, **kwargs)
    item = {"status": status, "headers": headers, "body": text}
    check(label, status == expected, item)
    return item


def start(name, project, *args, ready="http://localhost:5000/"):
    project_path = ROOT / project
    dll = project_path / "bin" / "Debug" / "net10.0" / f"{project_path.name}.dll"
    log = (OUT / f"{name}.txt").open("w", encoding="utf-8")
    log.write(f"Started: {datetime.now(timezone(timedelta(hours=7))).isoformat()}\n")
    log.flush()
    process = subprocess.Popen(["dotnet", str(dll), *args], cwd=project_path,
                               stdout=log, stderr=subprocess.STDOUT, creationflags=creation_flags)
    processes.append((process, log))
    for _ in range(100):
        if process.poll() is not None:
            raise RuntimeError(f"{name} stopped early; read {log.name}")
        try:
            with HTTP.open(ready, timeout=0.5):
                return process
        except urllib.error.HTTPError:
            return process  # HTTP/1.1 -> HTTP/2-only returns 400: still proves listening.
        except (OSError, urllib.error.URLError):
            time.sleep(0.1)
    raise TimeoutError(f"{name} did not start")


def stop(process):
    if process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=8)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait(timeout=5)


def client(name, project, *args):
    project_path = ROOT / project
    dll = project_path / "bin" / "Debug" / "net10.0" / f"{project_path.name}.dll"
    return command(name, ["dotnet", str(dll), *args], timeout=45)


CALC = "CalcGrpc/src/CalcGrpcService"
CALC_CLIENT = "CalcGrpc/src/CalcGrpcClient"
GRADING = "GrpcSubmissionSystem/src/Grading.GrpcService"
API = "GrpcSubmissionSystem/src/Submission.GrpcApi"
EDU_CLIENT = "GrpcSubmissionSystem/src/Submission.GrpcClient"
VALID = {"assignmentId": 1, "studentId": "SV001",
         "answerText": "gRPC dung hop dong .proto de tao client stub va server stub."}

try:
    # Never terminate somebody else's process or silently test an old server.
    for port in (5000, 5101, 5102, 5200, 5999):
        with socket.socket() as probe:
            probe.settimeout(0.3)
            if probe.connect_ex(("127.0.0.1", port)) == 0:
                raise RuntimeError(f"Port {port} is in use; stop the old service first.")
    command("build-calc", ["dotnet", "build", "CalcGrpc/CalcGrpc.slnx", "--nologo"])
    command("build-edu", ["dotnet", "build", "GrpcSubmissionSystem/GrpcSubmissionSystem.slnx", "--nologo"])
    calc = start("server-calc", CALC, "--urls", "http://localhost:5200", ready="http://localhost:5200/")
    grading = start("server-grading", GRADING, ready="http://localhost:5102/")
    api = start("server-api", API, "--urls", "http://localhost:5000")

    calc_text = client("client-calc", CALC_CLIENT)
    report["calc_checks"] = int(re.search(r"CALC RESULT: (\d+)", calc_text).group(1))
    edu_text = client("client-edu", EDU_CLIENT)
    report["edu_checks"] = int(re.search(r"EDU RESULT: (\d+)", edu_text).group(1))
    report["payload"] = json.loads(re.search(r"PAYLOAD_JSON (.+)", edu_text).group(1))
    report["benchmark"] = json.loads(re.search(r"BENCHMARK_JSON (.+)", edu_text).group(1))

    http_case("R01 API health", 200, "/", "GET")
    result = http_case("R02 normal answer", 200, body=VALID)
    normal = json.loads(result["body"])
    check("R02 score=8 from actual grading service", normal["score"] == 8 and normal["grader"] == "Grading.GrpcService", normal)
    result = http_case("R03 short answer", 200, body={**VALID, "answerText": "ok"})
    short = json.loads(result["body"])
    check("R03 score=3, unique increasing ID", short["score"] == 3 and short["submissionId"] > normal["submissionId"], short)
    missing_answer = {key: value for key, value in VALID.items() if key != "answerText"}
    invalid = http_case("R04 missing answerText", 400, body=missing_answer)
    check("R04 business validation code", json.loads(invalid["body"])["code"] == "INVALID_SUBMISSION")
    http_case("R05 malformed JSON", 400, body='{"assignmentId":1,')
    http_case("R07 missing media type", 415, body=VALID, content_type=None)
    method = http_case("R08 wrong method", 405, method="GET")
    check("R08 Allow POST", "POST" in method["headers"].get("Allow", ""), method["headers"])
    http_case("R09 null answer", 400, body={**VALID, "answerText": None})
    http_case("R10 whitespace answer", 400, body={**VALID, "answerText": "   "})
    http_case("R11 missing student", 400, body={"assignmentId": 1, "answerText": "ok"})
    http_case("R12 invalid assignment", 400, body={**VALID, "assignmentId": 0})
    history = http_case("R13 REST history", 200, "/api/submissions/history/SV001", "GET")
    rows = json.loads(history["body"])["records"]
    check("R13 history only SV001 and includes submitted IDs", all(x["studentId"] == "SV001" for x in rows)
          and {normal["submissionId"], short["submissionId"]}.issubset({x["submissionId"] for x in rows}), rows)
    empty = http_case("R14 empty history", 200, "/api/submissions/history/CHUA-NOP-BAI", "GET")
    check("R14 records=[]", json.loads(empty["body"])["records"] == [])
    for size, score in ((12, 6), (80, 10)):
        result = http_case(f"R15/R16 length {size}", 200, body={**VALID, "answerText": "x" * size})
        check(f"Length {size} score {score}", json.loads(result["body"])["score"] == score)
    http_case("JSON null body", 400, body="null")
    http_case("Wrong JSON type", 400, body={**VALID, "assignmentId": "abc"})
    http_case("Unknown route", 404, "/api/unknown", "GET")
    only_h2 = http_case("HTTP1 to gRPC 5101", 400, "/", "GET", base="http://localhost:5101")
    check("HTTP2 only diagnostic", "HTTP/2" in only_h2["body"], only_h2["body"])

    def concurrent_submit(index):
        status, _, text = request("/api/submissions", "POST", {**VALID, "studentId": "CONCURRENT", "answerText": "x" * (12 + index)})
        return status, json.loads(text)
    with ThreadPoolExecutor(max_workers=6) as pool:
        parallel = list(pool.map(concurrent_submit, range(12)))
    check("12 concurrent REST calls return 200 and score=6", all(s == 200 and b["score"] == 6 for s, b in parallel), parallel)
    check("Concurrent IDs are unique", len({b["submissionId"] for _, b in parallel}) == 12)
    status, _, text = request("/api/submissions/history/CONCURRENT")
    check("Concurrent history retains all 12 records", status == 200 and len(json.loads(text)["records"]) == 12)

    stop(grading)
    offline = http_case("R06 grading service stopped", 503, body=VALID)
    check("Offline reports transport failure or deadline", any(code in offline["body"] for code in
          ("Unavailable", "DeadlineExceeded")), offline["body"])
    http_case("History with grading offline", 503, "/api/submissions/history/SV001", "GET")
    client("client-edu-offline", EDU_CLIENT, "--expect-unavailable")
    stop(calc)
    client("client-calc-offline", CALC_CLIENT, "--expect-unavailable")

    stop(api)
    api = start("server-api-wrong-url", API, "--urls", "http://localhost:5000", "--GradingUrl", "http://localhost:5999")
    wrong = http_case("Wrong GradingUrl", 503, body=VALID)
    check("Wrong URL reports transport failure or deadline", any(code in wrong["body"] for code in
          ("Unavailable", "DeadlineExceeded")), wrong["body"])

    stop(api)
    grading = start("server-grading-delay", GRADING, "--GradingDelayMs", "4000", ready="http://localhost:5102/")
    api = start("server-api-deadline", API, "--urls", "http://localhost:5000")
    started = time.monotonic()
    deadline = http_case("4-second grading exceeds 3-second deadline", 503, body=VALID)
    elapsed = time.monotonic() - started
    check("DeadlineExceeded and response under 5 seconds", "DeadlineExceeded" in deadline["body"] and elapsed < 5, {"seconds": elapsed, "body": deadline["body"]})
    history = http_case("History after cancelled grading", 200, "/api/submissions/history/SV001", "GET")
    check("Cancelled grading not stored", json.loads(history["body"])["records"] == [])

    stop(grading)
    stop(api)
    grading = start("server-grading-http1", GRADING, "--Kestrel:Endpoints:Grpc:Protocols", "Http1", ready="http://localhost:5102/")
    api = start("server-api-http1", API, "--urls", "http://localhost:5000")
    no_h2 = http_case("Missing HTTP2", 503, body=VALID)
    check("HTTP1 backend reports gRPC Internal", "Internal" in no_h2["body"], no_h2["body"])
    client("client-edu-http1", EDU_CLIENT, "--expect-http1")
    report["passed"] = True
except Exception as error:
    report["passed"] = False
    report["error"] = str(error)
    print(f"FAILED: {error}", flush=True)
finally:
    for process, log in reversed(processes):
        stop(process)
        log.close()
    report["finished_at"] = datetime.now(timezone(timedelta(hours=7))).isoformat()
    report["python_checks"] = len(checks)
    report["total_checks"] = len(checks) + report.get("calc_checks", 0) + report.get("edu_checks", 0)
    (OUT / "results.json").write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
    summary = f"Started: {report['started_at']}\nFinished: {report['finished_at']}\n"
    summary += "\n".join(f"{'PASS' if c['passed'] else 'FAIL'} {c['label']}" for c in checks)
    summary += f"\n\nOverall: {report['passed']}; total checks: {report['total_checks']}\n"
    if "error" in report:
        summary += report["error"] + "\n"
    (OUT / "verification-results.txt").write_text(summary, encoding="utf-8")
sys.exit(0 if report["passed"] else 1)
