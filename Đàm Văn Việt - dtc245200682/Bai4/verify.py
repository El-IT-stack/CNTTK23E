"""Build, run the real APIs/clients, execute requests.http, save original evidence.

Python standard library only. Owns only the child processes it starts.
"""
from __future__ import annotations

import argparse
import contextlib
from datetime import datetime, timedelta, timezone
from http.client import HTTPConnection
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
from pathlib import Path
import re
import socket
import subprocess
import sys
import threading
import time

ROOT = Path(__file__).resolve().parent
EVIDENCE = ROOT / "evidence"
PROJECTS = {
    "book": ("BookGraphql", "BookGraphql.Api", "BookGraphql.Client"),
    "edu": ("EduSubmit", "Submission.GraphqlApi", "Submission.GraphqlClient"),
}
checks: list[str] = []
transactions: list[dict] = []


def check(condition, message):
    if not condition:
        raise AssertionError(message)
    checks.append(message)
    print(f"PASS {message}", flush=True)


def run(command, name, expected=0):
    result = subprocess.run(command, cwd=ROOT, capture_output=True, encoding="utf-8",
                            errors="replace", timeout=90)
    (EVIDENCE / f"{name}.txt").write_text(
        f"$ {subprocess.list2cmdline(list(map(str, command)))}\n"
        f"exit={result.returncode}\n{result.stdout}{result.stderr}", encoding="utf-8")
    check(result.returncode == expected, f"{name}: exit {result.returncode} (expected {expected})")
    return result.stdout + result.stderr


def dll(kind, role):
    solution, api, client = PROJECTS[kind]
    project = api if role == "api" else client
    return ROOT / solution / "src" / project / "bin" / "Debug" / "net10.0" / f"{project}.dll"


def http(port, method, path, body=None, headers=None):
    conn = HTTPConnection("127.0.0.1", port, timeout=5)
    try:
        # http.client does NOT add Content-Type when absent: necessary for the 415 cases.
        conn.request(method, path, body.encode("utf-8") if body is not None else None, headers or {})
        response = conn.getresponse()
        raw = response.read()
        return response.status, dict(response.getheaders()), raw
    finally:
        conn.close()


def free_port(port):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", port))


@contextlib.contextmanager
def server(kind, port):
    _, project, _ = PROJECTS[kind]
    log_path = EVIDENCE / f"server-{kind}.txt"
    with log_path.open("w", encoding="utf-8") as log:
        command = ["dotnet", str(dll(kind, "api")), "--urls", f"http://localhost:{port}"]
        log.write(f"$ {subprocess.list2cmdline(command)}\n")
        log.flush()
        process = subprocess.Popen(command, cwd=ROOT / PROJECTS[kind][0] / "src" / project,
                                   stdout=log, stderr=subprocess.STDOUT)
        try:
            deadline = time.monotonic() + 20
            while time.monotonic() < deadline:
                if process.poll() is not None:
                    raise RuntimeError(f"{kind} API exited; see {log_path}")
                try:
                    status, _, body = http(port, "GET", "/")
                    if status == 200 and json.loads(body)["service"] in ("BookGraphqlApi", "Submission.GraphqlApi"):
                        break
                except (OSError, ValueError, KeyError):
                    pass
                time.sleep(0.1)
            else:
                raise TimeoutError(f"{kind} API did not become ready")
            yield
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=8)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait(timeout=5)


def load_requests(file):
    for block in file.read_text(encoding="utf-8-sig").split("###")[1:]:
        lines = block.strip().splitlines()
        name = lines[0].strip()
        expected = int(re.search(r"# Expected: (\d+)", block).group(1))
        index = next(i for i, line in enumerate(lines) if re.match(r"^(GET|POST) ", line))
        method, url = lines[index].split(" ", 1)
        path = url.replace("{{baseUrl}}", "")
        headers = {}
        index += 1
        while index < len(lines) and lines[index].strip():
            key, value = lines[index].split(":", 1)
            headers[key] = value.strip()
            index += 1
        body = "\n".join(lines[index:]).strip() or None
        yield name, expected, method, path, headers, body


def exact_keys(rows, keys, count, label):
    check(len(rows) == count and all(set(row) == set(keys) for row in rows), label)


def run_requests(kind, port):
    results = {}
    for name, expected, method, path, headers, body in load_requests(ROOT / PROJECTS[kind][0] / "requests.http"):
        status, response_headers, raw = http(port, method, path, body, headers)
        case = name.split()[0]
        transactions.append(dict(case=case, request=dict(method=method, path=path, headers=headers, body=body),
                                 status=status, headers=response_headers, bytes=len(raw),
                                 response=raw.decode("utf-8", errors="replace")))
        check(status == expected, f"{case}: HTTP {status} expected {expected}")
        if status == 405:
            check("POST" in response_headers.get("Allow", ""), f"{case}: Allow POST")
        is_executor = method == "POST" and headers.get("Content-Type") == "application/json" and case != "B13"
        if is_executor:
            doc = json.loads(raw)
            check(set(doc) == {"data", "errors"}, f"{case}: envelope data/errors, no hasErrors")
            if expected == 400:
                check(doc["data"] is None and bool(doc["errors"]), f"{case}: data null and errors nonempty")
            else:
                check(doc["data"] is not None and doc["errors"] is None, f"{case}: data present and errors null")
            results[case] = doc
        elif status == 200:
            results[case] = json.loads(raw)
    if kind == "book":
        exact_keys(results["B02"]["data"]["books"], ["id", "title"], 5, "Book compact exactly 2 keys, 5 rows")
        exact_keys(results["B03"]["data"]["books"], ["id", "title", "author", "year", "genre"], 5, "Book full exactly 5 keys")
        exact_keys(results["B11"]["data"]["books"], ["id", "title"], 5, "Book duplicate id merged")
        exact_keys(results["B12"]["data"]["books"], ["title"], 5, "Book title only, no null filler")
        for case, fragment in [("B04", "price"), ("B05", "khong duoc rong"), ("B06", "Title"),
                               ("B09", "can co dang"), ("B10", "khong duoc rong")]:
            check(fragment in " ".join(results[case]["errors"]), f"{case}: errors contains {fragment}")
    else:
        exact_keys(results["E03"]["data"]["assignments"], ["id", "title", "isOpen"], 3, "Edu SV exactly 3 keys")
        dashboard = results["E04"]["data"]["assignments"]
        exact_keys(dashboard, ["id", "title", "dueDate", "submissionCount"], 3, "Edu GV exactly 4 keys")
        check([a["submissionCount"] for a in dashboard] == [2, 1, 0], "Edu submissionCount = 2,1,0")
        check([a["dueDate"] for a in dashboard] == ["2026-03-15", "2026-03-22", "2026-03-29"], "Edu date yyyy-MM-dd")
        check([a["maxPoints"] for a in results["E11"]["data"]["assignments"]] == [10, 10, 20], "BT1 maxPoints = 10,10,20")
        nested = results["E12"]["data"]["assignments"]
        exact_keys(nested, ["title", "submissions"], 3, "BT2 outer keys")
        for i, count in enumerate([2, 1, 0]):
            exact_keys(nested[i]["submissions"], ["studentCode", "status"], count, f"BT2 nested keys assignment {i+1}")
        check(nested[0]["submissions"][0] == {"studentCode": "SV001", "status": "received"}, "BT2 nested values")
        exact_keys(results["E15"]["data"]["assignments"], ["id", "title"], 3, "Edu duplicate id merged")
        merged = results["E21"]["data"]["assignments"]
        exact_keys(merged, ["id", "title", "submissions"], 3, "Edu repeated root selections merged")
        exact_keys(merged[0]["submissions"], ["studentCode", "status"], 2, "Edu repeated nested selections merged")
        for case, fragment in [("E05", "score"), ("E06", "khong duoc rong"), ("E07", "Title"),
                               ("E10", "khong duoc rong"), ("E13", "Submission"), ("E16", "banana"),
                               ("E17", "ket thuc dot ngot"), ("E18", "scalar"), ("E19", "truong con")]:
            check(fragment in " ".join(results[case]["errors"]), f"{case}: errors contains {fragment}")


def extra_edu_cases(port):
    cases = [
        ("comments, comma, named query", "query Test { #comment\n assignments { id, title } }", 200),
        ("root case-sensitive", "{ Assignments { id } }", 400),
        ("length limit", " " * 8200 + "{ assignments { id } }", 400),
        ("depth limit", "{" + "a{" * 10 + "id" + "}" * 11, 400),
        ("field limit", "{ assignments { " + "id " * 129 + "} }", 400),
    ]
    for name, query, expected in cases:
        body = json.dumps({"query": query})
        status, headers, raw = http(port, "POST", "/graphql", body, {"Content-Type": "application/json"})
        transactions.append(dict(case=name, request={"query": query}, status=status,
                                 headers=headers, bytes=len(raw), response=raw.decode()))
        check(status == expected, f"Edu {name}: HTTP {status}")


@contextlib.contextmanager
def fake_server(status, body, delay=0):
    class Handler(BaseHTTPRequestHandler):
        def do_POST(self):
            self.rfile.read(int(self.headers.get("Content-Length", "0")))
            time.sleep(delay)
            try:
                self.send_response(status)
                self.send_header("Content-Type", "application/json")
                self.end_headers()
                self.wfile.write(body.encode())
            except (BrokenPipeError, ConnectionResetError):
                pass

        def log_message(self, *_args):
            pass

    with ThreadingHTTPServer(("127.0.0.1", 0), Handler) as instance:
        thread = threading.Thread(target=instance.serve_forever, daemon=True)
        thread.start()
        try:
            yield instance.server_port
        finally:
            instance.shutdown()
            thread.join(timeout=2)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--book-port", type=int, default=5200)
    parser.add_argument("--edu-port", type=int, default=5000)
    args = parser.parse_args()
    if args.book_port == args.edu_port:
        raise ValueError("Two APIs need distinct ports")
    for port in [args.book_port, args.edu_port]:
        free_port(port)  # Fail before building or spawning if another app uses the port.
    for kind, (solution, _, _) in PROJECTS.items():
        sln_name = "BookGraphql" if kind == "book" else "GraphqlSubmissionSystem"
        run(["dotnet", "build", f"{solution}/{sln_name}.slnx", "--nologo", "--ignore-failed-sources"], f"build-{kind}")
    for kind, port in [("book", args.book_port), ("edu", args.edu_port)]:
        with server(kind, port):
            run_requests(kind, port)
            if kind == "edu":
                extra_edu_cases(port)
            output = run(["dotnet", str(dll(kind, "client")), f"http://localhost:{port}"], f"client-{kind}")
            check("Loi 400:" in output, f"{kind} client prints expected GraphQL error")
            if kind == "edu":
                check("BT3 - 10 lan" in output and "REST:" in output, "Edu client completed byte and time benchmark")
        output = run(["dotnet", str(dll(kind, "client")), f"http://localhost:{port}"], f"offline-{kind}", expected=1)
        check("Loi ket noi" in output and "Unhandled exception" not in output, f"{kind} offline handled")
    # Controlled HTTP doubles only for error paths; main API/client evidence above is real.
    for name, status, body, delay, fragment in [
        ("errors-http200", 200, '{"data":null,"errors":[{"message":"forced validation error"}]}', 0, "forced validation error"),
        ("malformed-json", 502, "<html>Bad Gateway</html>", 0, "Loi phan hoi JSON"),
        ("scalar-json", 200, "42", 0, "Loi phan hoi JSON"),
        ("missing-envelope", 200, "{}", 0, "thieu data va errors"),
        ("timeout", 200, "{}", 6, "Loi timeout"),
    ]:
        with fake_server(status, body, delay) as port:
            output = run(["dotnet", str(dll("book", "client")), f"http://127.0.0.1:{port}"], f"client-{name}", expected=1)
            check(fragment in output and "Unhandled exception" not in output, f"client {name} handled")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    EVIDENCE.mkdir(exist_ok=True)
    started = datetime.now(timezone(timedelta(hours=7))).isoformat()
    failure = None
    try:
        print(f"Started {started}", flush=True)
        main()
    except Exception as exception:
        failure = f"{type(exception).__name__}: {exception}"
        print(f"FAIL {failure}", flush=True)
    finally:
        result = dict(started=started, finished=datetime.now(timezone(timedelta(hours=7))).isoformat(),
                      passed=len(checks), failure=failure, checks=checks, transactions=transactions)
        (EVIDENCE / "results.json").write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
        summary = f"Started {started}\n" + "\n".join(f"PASS {line}" for line in checks)
        summary += f"\nPassed {len(checks)} checks. Failure: {failure}\n"
        (EVIDENCE / "verification-results.txt").write_text(summary, encoding="utf-8")
    sys.exit(1 if failure else 0)
