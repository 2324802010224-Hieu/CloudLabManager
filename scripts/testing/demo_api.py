"""Run API smoke tests against a dedicated CloudLab Demo instance."""
import argparse
from datetime import datetime, timedelta, timezone
import json
import os
from urllib.error import HTTPError
from urllib.request import Request, urlopen
import time
import uuid


def as_json(response):
    return json.loads(response) if response else None


def call(base, path, payload=None, token=None, status=200, *, data=None, content_type="application/json"):
    headers = {"Content-Type": content_type}
    if token:
        headers["Authorization"] = "Bearer " + token
    if payload is not None:
        data = json.dumps(payload).encode("utf-8")
    request = Request(base + "/api" + path, headers=headers, data=data)
    try:
        with urlopen(request, timeout=20) as response:
            result, body = response.status, response.read()
    except HTTPError as error:
        result, body = error.code, error.read()
    if result != status:
        raise AssertionError(f"{path}: expected {status}, got {result}: {body[:400]!r}")
    return body


def utc(dt):
    return dt.isoformat().replace("+00:00", "Z")


def exercise(base):
    if as_json(call(base, "/config"))["mode"] != "Demo":
        raise ValueError("This smoke test requires a dedicated Demo instance.")
    def login(name, password=os.environ["CLOUDLAB_DEMO_PASSWORD"], status=200):
        return as_json(call(base, "/auth/login", {"email": name + "@cloudlab.test", "password": password}, status=status))
    login("lecturer", "incorrect-for-test", 401)
    lecturer = login("lecturer")["token"]
    student = login("student01")["token"]
    call(base, "/accounts", token=student, status=403)
    call(base, "/classes/cloud-class-03", token=lecturer, status=404)
    print("PASS login and authority boundaries", flush=True)
    base_tag = "smoke-" + uuid.uuid4().hex[:7]
    now = datetime.now(timezone.utc)
    created = []
    for size in (1, 10, 30, 50):
        cls = f"{base_tag}-{size}"
        created.append(cls)
        call(base, "/classes", {"id": cls, "name": "Kiểm thử CloudLab " + str(size), "semester": "2026–2027"}, lecturer, 201)
        csv = "email,name,studentRef\n" + "".join(
            f"student{i:02d}@cloudlab.test,Sinh vien {i:02d},sv-{i:03d}\n" for i in range(1, size + 1))
        boundary = "LabFixture" + uuid.uuid4().hex
        file = (f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="students.csv"\r\n'
                f'Content-Type: text/csv\r\n\r\n{csv}\r\n--{boundary}--\r\n').encode()
        imported = as_json(call(base, f"/classes/{cls}/students/import", token=lecturer,
                                data=file, content_type="multipart/form-data; boundary=" + boundary))
        assert imported["added"] == size
        assignment = as_json(call(base, f"/classes/{cls}/assignments", dict(
            name="Lab Nginx", templateId="basics", profileId="standard", startsAt=utc(now - timedelta(minutes=2)),
            endsAt=utc(now + timedelta(minutes=8)), retention="Delete"), lecturer, 201))
        request = dict(assignmentId=assignment["id"], wholeClass=True, idempotencyKey=uuid.uuid4().hex)
        provision = as_json(call(base, f"/classes/{cls}/provision", request, lecturer, 202))
        assert len(provision["labIds"]) == size
        duplicate = as_json(call(base, f"/classes/{cls}/provision", request, lecturer, 202))
        assert duplicate["id"] == provision["id"]
        call(base, f"/classes/{cls}/provision", request | {"idempotencyKey": uuid.uuid4().hex}, lecturer, 409)
        print(f"PASS PostgreSQL roster import, batch {size} and idempotency", flush=True)
        if size == 1:
            lab_id = provision["labIds"][0]
            first_cls = cls
    check = as_json(call(base, "/environments/" + lab_id, token=student))
    for _ in range(25):
        check = as_json(call(base, "/environments/" + lab_id, token=student))
        if check["lab"]["status"] == "Ready":
            break
        time.sleep(2)
    assert check["lab"]["status"] == "Ready", check["lab"]
    extension = as_json(call(base, f"/environments/{lab_id}/extensions",
                             {"newExpiry": utc(now + timedelta(hours=1)), "reason": "Dedicated integration test"}, student, 202))
    call(base, f'/extensions/{extension["id"]}/review', {"approve": True}, lecturer)
    for _ in range(30):
        check = as_json(call(base, "/environments/" + lab_id, token=student))
        if datetime.fromisoformat(check["lab"]["expiresAt"]).astimezone(timezone.utc) > now + timedelta(minutes=40):
            break
        time.sleep(2)
    assert datetime.fromisoformat(check["lab"]["expiresAt"]).astimezone(timezone.utc) > now + timedelta(minutes=40)
    print("PASS student extension and approval", flush=True)
    call(base, f"/environments/{lab_id}/retire", {}, lecturer, 202)
    for _ in range(48):
        check = as_json(call(base, "/environments/" + lab_id, token=student))
        if check["lab"]["status"] == "Retired":
            break
        time.sleep(2)
    assert check["lab"]["lifecycle"] == "Retired", check["lab"]
    assert check["lab"]["accessRevokedAt"] and check["lab"]["retiredAt"]
    assert check["lab"]["id"] == lab_id
    print("PASS simulated revoke, purge and retired tombstone", flush=True)
    costs = as_json(call(base, "/costs", token=lecturer))
    assert costs and all(row["source"] == "SIMULATED" for row in costs)
    assert call(base, "/costs/export?format=xlsx", token=lecturer).startswith(b"PK")
    trial = as_json(call(base, "/research/runs", dict(
        classId=first_cls, batchSize=10, method="Automatic", repetition=1, configRef="Smoke test only",
        startedAt=utc(now - timedelta(minutes=2))), lecturer, 201))
    call(base, f'/research/runs/{trial["id"]}/metrics', {"key": "RQ1_SMOKE", "value": 1, "unit": "s"}, lecturer)
    assert b"RQ1_SMOKE" in call(base, f'/research/runs/{trial["id"]}/export?format=csv', token=lecturer)
    print("PASS simulated cost provenance, XLSX and research CSV", flush=True)
    print("Test classes:", ", ".join(created), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", default="http://127.0.0.1:5173")
    opts = parser.parse_args()
    exercise(opts.base.rstrip("/"))
