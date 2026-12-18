"""Run against a disposable local Firestore emulator, using this folder's fragment."""
import base64
import concurrent.futures
import json
import sys
import urllib.error
import urllib.request
import uuid

project = "demo-tutorial-tracking"
port = int(sys.argv[1])
root = f"projects/{project}/databases/(default)/documents"
url = f"http://127.0.0.1:{port}/v1/{root}:commit"
uid = uuid.uuid4().hex
doc = f"{root}/players/{uid}"


def encode(obj):
    return base64.urlsafe_b64encode(json.dumps(obj).encode()).decode().rstrip("=")


def field(v):
    if isinstance(v, dict):
        return {"mapValue": {"fields": {k: field(val) for k, val in v.items()}}}
    if isinstance(v, bool):
        return {"booleanValue": v}
    if isinstance(v, int):
        return {"integerValue": str(v)}
    return {"stringValue": v}


def commit(write, user=uid):
    token = encode({"alg": "none", "typ": "JWT"}) + "." + encode({
        "sub": user, "user_id": user, "aud": project,
        "iss": "https://securetoken.google.com/" + project,
        "iat": 1700000000, "exp": 4102444800,
        "firebase": {"sign_in_provider": "anonymous"},
    }) + "."
    req = urllib.request.Request(url, json.dumps({"writes": [write]}).encode(),
        {"Authorization": "Bearer " + token, "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req) as response:
            return response.status
    except urllib.error.HTTPError as err:
        return err.code


def update(data, masks, stamp=False):
    w = {"update": {"name": doc, "fields": {k: field(v) for k, v in data.items()}},
         "updateMask": {"fieldPaths": masks}}
    if stamp:
        w["updateTransforms"] = [{"fieldPath": "tutorial.v1.completed_at",
                                  "setToServerValue": "REQUEST_TIME"}]
    return w


def finish(route="continue", intro=False, win=False):
    v = {"attempt_id": uuid.uuid4().hex, "route": route, "completed": True,
         "intro_skipped": intro, "win_skipped": win}
    for key, stage, enabled in [("intro_tap", "intro_in_prefilled_line_2", intro),
                                ("win_tap", "win_before_welcome", win)]:
        if enabled:
            v[key] = {"stage": stage, "elapsed_ms": 325, "device_utc_ms": 1700000000325}
    return update({"tutorial": {"v1": v}}, ["tutorial.v1." + k for k in v], True)


ordinary = update({"progress": {"last_played_level": 2}}, ["progress.last_played_level"])
assert commit(ordinary, "other") == 403
assert commit(ordinary) == 200
assert commit(finish("win_skip")) == 403
no_timestamp = finish()
del no_timestamp["updateTransforms"]
assert commit(no_timestamp) == 403
with concurrent.futures.ThreadPoolExecutor(2) as pool:
    results = list(pool.map(commit, [finish(), finish("win_skip", True, True)]))
assert sorted(results) == [200, 403], results
assert commit(ordinary) == 200
interrupted = {"attempt_id": uuid.uuid4().hex,
               "intro_tap": {"stage": "intro_unknown", "elapsed_ms": 100, "device_utc_ms": 1700000000000}}
assert commit(update({"tutorial": {"last_interrupted_v1": interrupted}},
                     ["tutorial.last_interrupted_v1"])) == 200
interrupted["intro_tap"]["stage"] = "not_an_intro"
assert commit(update({"tutorial": {"last_interrupted_v1": interrupted}},
                     ["tutorial.last_interrupted_v1"])) == 403
assert commit(update({"tutorial": {"v1": {"completed": False}}}, ["tutorial.v1.completed"])) == 403
assert commit(update({}, ["tutorial.v1.intro_skipped"])) == 403
assert commit(update({}, ["tutorial"])) == 403
assert commit({"delete": doc}) == 403
assert commit(finish()) == 403
for route, intro, win in [("continue", True, False), ("win_skip", False, True),
                          ("win_skip", True, True), ("continue", False, False)]:
    doc = f"{root}/players/{uid + route + str(intro) + str(win)}"
    user = doc.rsplit("/", 1)[1]
    assert commit(finish(route, intro, win), user) == 200
print("Passed ownership, valid routes/taps, timestamp, concurrent first completion, normal merge, mutation and delete guards.")
