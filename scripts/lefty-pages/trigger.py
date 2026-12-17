"""Run only the Lefty mirror, and wait for this event's receipt."""
import json
import os
import re
import time
from urllib.request import Request, urlopen
from urllib.error import HTTPError


def api(path, body=None):
    request = Request("https://api.cnb.cool/lefty-downloads/lefty/-/build/" + path,
                      data=json.dumps(body).encode() if body else None,
                      headers={"Authorization": "Bearer " + os.environ["CNB_TOKEN"].strip(),
                               "Accept": "application/vnd.cnb.api+json",
                               "Content-Type": "application/json"})
    with urlopen(request, timeout=35) as response:
        return json.load(response)


result = api("start", {"branch": "main", "event": "api_trigger", "sync": "false"})
sn = result.get("sn", "")
if not result.get("success") or not re.fullmatch("[a-zA-Z0-9-]+", sn):
    raise SystemExit("CNB did not accept the mirror build")
print("https://cnb.cool/lefty-downloads/lefty/-/build/logs/" + sn, flush=True)
for attempt in range(75):
    time.sleep(10)
    try:
        status = api("status/" + sn)["status"].lower()
    except HTTPError as exc:
        if exc.code in (404, 429, 502, 503, 504) and attempt < 6:
            continue
        raise
    print("CNB:", status, flush=True)
    if status == "success":
        break
    if status in ("failed", "failure", "canceled", "cancelled", "error", "timeout"):
        raise SystemExit("CNB mirror failed")
else:
    raise SystemExit("Timed out waiting for CNB")
