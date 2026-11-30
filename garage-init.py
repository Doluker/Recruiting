import json
import os
import time
import urllib.error
import urllib.request

ADMIN_URL = os.environ.get("GARAGE_ADMIN_URL", "http://garage:3903").rstrip("/")
ADMIN_TOKEN = os.environ.get("GARAGE_ADMIN_TOKEN", "garage-admin-token-12345")
ACCESS_KEY = os.environ.get("STORAGE_ACCESS_KEY", "GK000000000000000000000001")
SECRET_KEY = os.environ.get("STORAGE_SECRET_KEY", "0000000000000000000000000000000000000000000000000000000000000001")
BUCKET_NAME = os.environ.get("STORAGE_BUCKET", "resumes")


def api_request(method: str, path: str, body: dict | list | None = None) -> tuple[int, dict | list | str | None]:
    url = f"{ADMIN_URL}{path}"
    data = json.dumps(body).encode("utf-8") if body is not None else None
    headers = {
        "Authorization": f"Bearer {ADMIN_TOKEN}",
        "Content-Type": "application/json",
    }
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=10) as resp:
            raw = resp.read().decode("utf-8")
            return resp.status, json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        raw = e.read().decode("utf-8", errors="ignore")
        try:
            parsed = json.loads(raw) if raw else None
        except json.JSONDecodeError:
            parsed = raw
        return e.code, parsed


def wait_for_garage() -> str:
    for attempt in range(30):
        try:
            status, data = api_request("GET", "/v1/status")
            if status == 200 and isinstance(data, dict) and data.get("node"):
                return data["node"]
        except Exception:
            pass
        print(f"Waiting for Garage ({attempt + 1}/30)...")
        time.sleep(2)
    raise RuntimeError("Garage Admin API did not become ready in time")


def ensure_layout(node_id: str) -> None:
    status, layout = api_request("GET", "/v1/layout")
    if status != 200 or not isinstance(layout, dict):
        raise RuntimeError(f"Failed to get Garage layout: {status} {layout}")

    if layout.get("roles"):
        print("Garage layout already configured.")
        return

    version = layout.get("version", 0)
    print(f"Configuring Garage layout for node {node_id}...")
    s1, r1 = api_request(
        "POST",
        "/v1/layout",
        [
            {
                "id": node_id,
                "zone": "dc1",
                "capacity": 10 * 1024 * 1024 * 1024,
                "tags": [],
            }
        ],
    )
    if s1 not in (200, 204):
        raise RuntimeError(f"Failed to stage layout: {s1} {r1}")

    s2, r2 = api_request("POST", "/v1/layout/apply", {"version": version + 1})
    if s2 not in (200, 204):
        raise RuntimeError(f"Failed to apply layout: {s2} {r2}")
    print("Garage layout applied.")


def ensure_key() -> None:
    status, _ = api_request("GET", f"/v1/key?id={ACCESS_KEY}")
    if status == 200:
        print("Garage access key already exists.")
        return

    print("Importing Garage access key...")
    s, r = api_request(
        "POST",
        "/v1/key/import",
        {
            "accessKeyId": ACCESS_KEY,
            "secretAccessKey": SECRET_KEY,
            "name": "recruiting-app-key",
        },
    )
    if s not in (200, 201, 409):
        raise RuntimeError(f"Failed to import key: {s} {r}")
    print("Garage access key ready.")


def ensure_bucket() -> None:
    status, data = api_request("GET", f"/v1/bucket?globalAlias={BUCKET_NAME}")
    if status == 200 and isinstance(data, dict) and data.get("id"):
        bucket_id = data["id"]
        print(f"Bucket '{BUCKET_NAME}' already exists (id={bucket_id}).")
    else:
        print(f"Creating bucket '{BUCKET_NAME}'...")
        s, r = api_request("POST", "/v1/bucket", {"globalAlias": BUCKET_NAME})
        if s not in (200, 201) or not isinstance(r, dict) or not r.get("id"):
            raise RuntimeError(f"Failed to create bucket: {s} {r}")
        bucket_id = r["id"]

    s_allow, r_allow = api_request(
        "POST",
        "/v1/bucket/allow",
        {
            "bucketId": bucket_id,
            "accessKeyId": ACCESS_KEY,
            "permissions": {"read": True, "write": True, "owner": True},
        },
    )
    if s_allow not in (200, 204):
        raise RuntimeError(f"Failed to grant bucket permissions: {s_allow} {r_allow}")
    print(f"Bucket '{BUCKET_NAME}' permissions granted.")


def main() -> None:
    node_id = wait_for_garage()
    ensure_layout(node_id)
    ensure_key()
    ensure_bucket()
    print("Garage initialization completed successfully.")


if __name__ == "__main__":
    main()
