"""Real RabbitMQ integration experiments. Start compose first; requires idle lab queues.
Run from repository root: python scripts/Run-Lab.py
No existing messages are purged. Only processes started here are terminated.
"""
import base64
import json
import os
from pathlib import Path
import re
import subprocess
import time
import urllib.error
import urllib.request
from datetime import datetime

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'evidence' / datetime.now().strftime('%Y%m%d-%H%M%S')
OUT.mkdir(parents=True)
AUTH = 'Basic ' + base64.b64encode(b'guest:guest').decode()
Q = 'edusubmit.grading.jobs'
processes = []
results = {'started': datetime.now().isoformat(), 'output': str(OUT), 'http': [], 'snapshots': []}
browser_runtime = None
browser = None
page = None
if os.environ.get('LAB_SCREENSHOTS') == '1':
    from playwright.sync_api import sync_playwright
    browser_runtime = sync_playwright().start()
    browser = browser_runtime.chromium.launch(executable_path='C:/Program Files/Google/Chrome/Application/chrome.exe', headless=True)
    page = browser.new_page(viewport={'width': 1440, 'height': 1100})
    page.goto('http://localhost:15672')
    page.locator('input[name=username]').fill('guest')
    page.locator('input[name=password]').fill('guest')
    page.locator('input[type=submit]').click()
    page.wait_for_selector('#logout')


def request(path, data=None, management=False, method=None):
    url = ('http://localhost:15672/api' if management else 'http://localhost:5000') + path
    headers = {'Content-Type': 'application/json'}
    if management:
        headers['Authorization'] = AUTH
    body = None if data is None else (data if isinstance(data, str) else json.dumps(data)).encode()
    req = urllib.request.Request(url, body, headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=20) as response:
            raw = response.read().decode()
            return response.status, json.loads(raw) if raw else None, dict(response.headers)
    except urllib.error.HTTPError as error:
        raw = error.read().decode()
        try:
            body = json.loads(raw)
        except ValueError:
            body = raw
        return error.code, body, dict(error.headers)


def wait(predicate, timeout=60):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        if predicate():
            return
        time.sleep(.3)
    raise AssertionError('Timeout waiting for experiment condition')


def state(queue=Q):
    code, body, _ = request('/queues/%2F/' + queue, management=True)
    if code == 404:
        return {'messages_ready': 0, 'messages_unacknowledged': 0, 'consumers': 0}
    assert code == 200, (code, body)
    return body


def queue_is(ready, unacked, consumers=None, queue=Q):
    s = state(queue)
    return (s.get('messages_ready') == ready and s.get('messages_unacknowledged') == unacked
            and (consumers is None or s.get('consumers') == consumers))


def snapshot(label, queue=Q):
    s = state(queue)
    s['capturedAt'] = datetime.now().isoformat()
    (OUT / (label + '.json')).write_text(json.dumps(s, ensure_ascii=False, indent=2), encoding='utf-8')
    item = {'label': label, 'queue': queue, 'ready': s.get('messages_ready'),
            'unacked': s.get('messages_unacknowledged'), 'consumers': s.get('consumers'), 'time': s['capturedAt']}
    results['snapshots'].append(item)
    print(item, flush=True)
    if page is not None:
        page.goto('http://localhost:15672/#/queues/%2F/' + queue)
        page.wait_for_selector('h1')
        page.wait_for_timeout(1500)
        page.screenshot(path=str(OUT / (label + '.png')), full_page=True)


def start(name, project, **env):
    folder = 'TaskQueueDemo' if project == 'TaskProcessor' else 'AsyncQueueSubmissionSystem'
    dll = ROOT / folder / 'src' / project / 'bin' / 'Debug' / 'net10.0' / (project + '.dll')
    log = OUT / (name + '.log')
    stream = log.open('w', encoding='utf-8')
    args = ['dotnet', str(dll)]
    if project == 'Submission.Api':
        args += ['--urls', 'http://localhost:5000']
    variables = dict(os.environ)
    variables.pop('GRADING_DELAY_SECONDS', None)
    variables.pop('WORKER_NAME', None)
    variables.update(env)
    proc = subprocess.Popen(args, cwd=ROOT, env=variables, stdout=stream, stderr=subprocess.STDOUT,
                            creationflags=subprocess.CREATE_NO_WINDOW)
    processes.append((proc, stream, log))
    wait(lambda: 'Now listening' in log.read_text(encoding='utf-8') if project == 'Submission.Api'
         else 'Dang lang nghe' in log.read_text(encoding='utf-8'))
    return proc, stream, log


def stop(item):
    proc, stream, _ = item
    if proc.poll() is None:
        proc.kill()
        proc.wait(timeout=10)
    stream.close()


def sender(*args):
    dll = ROOT / 'TaskQueueDemo/src/MessageSender/bin/Debug/net10.0/MessageSender.dll'
    result = subprocess.run(['dotnet', str(dll), *map(str, args)], capture_output=True, text=True, timeout=20)
    with (OUT / 'sender.log').open('a', encoding='utf-8') as f:
        f.write(result.stdout + result.stderr)
    assert result.returncode == 0, result.stderr


def post(priority=1, text='Hoang Tien Anh - xu ly bat dong bo bang RabbitMQ va Worker Service.'):
    before = time.monotonic()
    code, body, headers = request('/api/submissions', dict(assignmentId=6, studentId='dtc235200025', answerText=text, priority=priority))
    elapsed = round((time.monotonic() - before) * 1000, 2)
    assert code == 202 and body['status'] == 'Processing', (code, body)
    assert headers.get('Location') == body['statusUrl']
    results['http'].append(dict(code=code, body=body, elapsedMs=elapsed, priority=priority))
    return body['submissionId']


def ids(item):
    return [int(x) for x in re.findall(r'Da cham submission (\d+)', item[2].read_text(encoding='utf-8'))]


try:
    for queue in [Q, 'demo.task.queue']:
        s = state(queue)
        assert not s.get('messages_ready', 0) and not s.get('messages_unacknowledged', 0) and not s.get('consumers', 0), 'Lab queue must be idle: ' + queue
    print('TaskQueueDemo: sending 5 jobs with worker stopped', flush=True)
    sender(5)
    wait(lambda: queue_is(5, 0, 0, 'demo.task.queue'))
    snapshot('demo-ready5', 'demo.task.queue')
    demo = start('demo-worker', 'TaskProcessor', WORKER_NAME='Demo-W1')
    wait(lambda: queue_is(0, 0, 1, 'demo.task.queue'))
    sender(3, 'gap', 3)
    sender(1, 'tam-thoi')
    sender('hong')
    wait(lambda: 'Thong diep hong' in demo[2].read_text(encoding='utf-8') and 'GIAO LAI' in demo[2].read_text(encoding='utf-8'))
    wait(lambda: queue_is(0, 0, 1, 'demo.task.queue'))
    assert demo[2].read_text(encoding='utf-8').count('-> ack') == 9
    snapshot('demo-complete', 'demo.task.queue')
    stop(demo)

    api = start('submission-api', 'Submission.Api')
    code, body, _ = request('/')
    assert code == 200 and body['studentName'] == 'Hoàng Tiến Anh', body
    print('Worker stopped: three accepted jobs', flush=True)
    backlog = [post(3), post(), post()]
    wait(lambda: queue_is(3, 0, 0))
    snapshot('worker-off-ready3')
    code, body, _ = request('/api/submissions/' + str(backlog[0]))
    assert code == 200 and body['status'] == 'Processing'
    grader = start('backlog-worker', 'Grading.Worker', WORKER_NAME='Backlog-W1')
    wait(lambda: queue_is(0, 0, 1))
    assert sorted(ids(grader)) == backlog
    assert 'priority=3' in grader[2].read_text(encoding='utf-8')
    results['backlog'] = backlog
    snapshot('backlog-complete')
    stop(grader)
    wait(lambda: queue_is(0, 0, 0))

    print('BT2: three workers, ten submissions', flush=True)
    workers = [start('bt2-' + name, 'Grading.Worker', WORKER_NAME=name) for name in ['W1', 'W2', 'W3']]
    wait(lambda: queue_is(0, 0, 3))
    before = time.monotonic()
    ten = [post() for _ in range(10)]
    wait(lambda: sum(len(ids(w)) for w in workers) == 10)
    results['bt2ElapsedSeconds'] = round(time.monotonic() - before, 2)
    wait(lambda: queue_is(0, 0, 3))
    allocation = {name: ids(w) for name, w in zip(['W1', 'W2', 'W3'], workers)}
    assert sorted(x for values in allocation.values() for x in values) == ten
    results['bt2'] = allocation
    snapshot('bt2-complete')
    for w in workers:
        stop(w)
    wait(lambda: queue_is(0, 0, 0))

    print('BT3: kill a worker before ACK', flush=True)
    victim = start('bt3-killed-W1', 'Grading.Worker', WORKER_NAME='W1', GRADING_DELAY_SECONDS='120')
    replay = post()
    wait(lambda: queue_is(0, 1, 1))
    snapshot('bt3-before-kill')
    stop(victim)
    wait(lambda: queue_is(1, 0, 0))
    snapshot('bt3-after-kill')
    successor = start('bt3-redelivery-W2', 'Grading.Worker', WORKER_NAME='W2')
    wait(lambda: queue_is(0, 0, 1))
    assert ids(successor) == [replay] and 'GIAO LAI' in successor[2].read_text(encoding='utf-8')
    results['bt3'] = {'submissionId': replay, 'redelivered': True}
    snapshot('bt3-complete')
    stop(successor)
    wait(lambda: queue_is(0, 0, 0))

    print('BT4: grading and notification compete on one queue', flush=True)
    g = start('bt4-grading', 'Grading.Worker', WORKER_NAME='Grading')
    n = start('bt4-notification', 'Notification.Worker', WORKER_NAME='Notification')
    wait(lambda: queue_is(0, 0, 2))
    submissions = [post() for _ in range(6)]
    # Management queue counters are sampled; zero can be stale just after publishing.
    wait(lambda: len(ids(g)) + len(re.findall(r'Ghi nhat ky: submission (\d+)', n[2].read_text(encoding='utf-8'))) == 6)
    wait(lambda: queue_is(0, 0, 2))
    notified = [int(x) for x in re.findall(r'Ghi nhat ky: submission (\d+)', n[2].read_text(encoding='utf-8'))]
    graded = ids(g)
    assert graded and notified and sorted(graded + notified) == submissions and not set(graded) & set(notified)
    results['bt4'] = {'graded': graded, 'notifiedOnly': notified}
    snapshot('bt4-complete')
    stop(g)
    stop(n)

    print('Testing invalid HTTP bodies against live RabbitMQ', flush=True)
    invalid = [({'assignmentId': 6, 'studentId': 'dtc235200025'}, 400), ('{ abc', 400),
               ({'assignmentId': 6, 'studentId': 'dtc235200025', 'answerText': 'test', 'priority': 9}, 400)]
    for body, expected in invalid:
        code, response, _ = request('/api/submissions', body)
        assert code == expected, (code, response)
    wait(lambda: queue_is(0, 0, 0))
    snapshot('invalid-http-no-messages')
    # Same-name queue declared with a conflicting durable value: management rejects with 406.
    code, response, _ = request('/queues/%2F/' + Q, {'durable': False, 'auto_delete': False, 'arguments': {}}, management=True, method='PUT')
    assert code in (400, 406), (code, response)
    results['conflictingDeclaration'] = {'httpStatus': code, 'response': response}
    results['passed'] = True
    print('ALL EXPERIMENTS PASSED', flush=True)
finally:
    for item in reversed(processes):
        stop(item)
    (OUT / 'results.json').write_text(json.dumps(results, ensure_ascii=False, indent=2), encoding='utf-8')
    if browser is not None:
        browser.close()
        browser_runtime.stop()
    print('Evidence: ' + str(OUT), flush=True)
