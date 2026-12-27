"""Run after starting Submission.Api, with RabbitMQ stopped."""
import json
import urllib.error
import urllib.request
from pathlib import Path

valid = {"assignmentId": 6, "studentId": "dtc235200025", "answerText": "Bai thu"}
cases = [
    ("GET", "/", None, 200),
    ("GET", "/api/submissions/999999", None, 404),
    ("POST", "/api/submissions", {"assignmentId": 6, "studentId": "dtc235200025"}, 400),
    ("POST", "/api/submissions", "{ abc", 400),
    ("POST", "/api/submissions", dict(valid, priority=9), 400),
    ("POST", "/api/submissions", dict(valid, studentId=""), 400),
    ("POST", "/api/submissions", valid, 503),
]
lines = []
for method, path, body, expected in cases:
    data = None if body is None else (body if isinstance(body, str) else json.dumps(body)).encode()
    request = urllib.request.Request("http://localhost:5000" + path, data=data, method=method,
                                     headers={"Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=20) as response:
            code = response.status
    except urllib.error.HTTPError as error:
        code = error.code
    assert code == expected, (path, expected, code)
    lines.append(f"{method} {path}: expected={expected}, actual={code}, PASS")
    print(lines[-1])
Path("verification.txt").write_text("HTTP checks without RabbitMQ\n" + "\n".join(lines) + "\n", encoding="utf-8")
