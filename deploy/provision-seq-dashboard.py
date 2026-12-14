#!/usr/bin/env python3
import json
import os
import sys
import urllib.error
import urllib.request


def load_env(path):
    env = {}
    with open(path, "r", encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if not line or line.startswith("#") or "=" not in line:
                continue
            k, v = line.split("=", 1)
            env[k] = v
    return env


def seq_request(base_url, path, method="GET", payload=None, cookie=None):
    headers = {}
    data = None
    if payload is not None:
        data = json.dumps(payload).encode("utf-8")
        headers["Content-Type"] = "application/json"
    if cookie:
        headers["Cookie"] = cookie
    req = urllib.request.Request(base_url + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=20) as resp:
            body = resp.read().decode("utf-8")
            cookies = resp.headers.get_all("Set-Cookie") or []
            return resp.status, (json.loads(body) if body else None), cookies
    except urllib.error.HTTPError as e:
        err_body = e.read().decode("utf-8", errors="replace")
        raise RuntimeError(f"Seq API {method} {path} failed ({e.code}): {err_body}") from e


def main():
    base_url = os.environ.get("SEQ_URL", "http://127.0.0.1:5341").rstrip("/")
    env_file = sys.argv[1] if len(sys.argv) > 1 else "/opt/hamnavamusic/.env"
    env = load_env(env_file)

    _, _, cookies = seq_request(
        base_url,
        "/api/users/login",
        method="POST",
        payload={"Username": env["SEQ_ADMIN_USER"], "Password": env["SEQ_ADMIN_PASSWORD"]},
    )
    cookie = "; ".join(c.split(";", 1)[0] for c in cookies)
    if not cookie:
        raise RuntimeError("Did not receive Seq session cookie on login.")

    # 1. Ensure Ingestion API key exists matching .env
    _, keys, _ = seq_request(base_url, "/api/apikeys?shared=true", cookie=cookie)
    if not any(k.get("Title") == "HamNavaMusic App" for k in keys):
        _, template, _ = seq_request(base_url, "/api/apikeys/template", cookie=cookie)
        template["Title"] = "HamNavaMusic App"
        template["Token"] = env["SEQ_INGESTION_API_KEY"]
        template["AssignedPermissions"] = ["Ingest"]
        seq_request(base_url, "/api/apikeys/", method="POST", payload=template, cookie=cookie)
        print("Created Seq Ingestion API key: HamNavaMusic App")
    else:
        print("Seq Ingestion API key already exists.")

    # 2. Ensure Shared Signals exist
    desired_signals = [
        ("لاگین‌های موفق", "ورود موفق کاربران به هم‌نوا", "EventKind = 'UserLogin'"),
        ("خطاها و استثناها", "تمام خطاها همراه با پارامترهای ورودی و محل خطا", "@Level in ['Error', 'Fatal'] or @Exception is not null"),
        ("وارنینگ‌ها و هشدارها", "هشدارها، خطاهای اعتبارسنجی و درخواست‌های کند", "@Level = 'Warning'"),
        ("پیامک — احراز هویت (OTP)", "پیامک‌های بخش کد یک‌بارمصرف", "EventKind = 'SmsSent' and StartsWith(SmsSection, 'OTP')"),
        ("پیامک — پیامک اساتید", "پیامک‌های فردی و گروهی اساتید", "EventKind = 'SmsSent' and StartsWith(SmsSection, 'TeacherSms')"),
        ("ورود و پیامک ناموفق", "تلاش‌های ناموفق ورود و ارسال پیامک", "EventKind in ['UserLoginFailed', 'OtpRequestFailed', 'UserRegistrationFailed', 'SmsFailed']"),
    ]

    _, existing_signals, _ = seq_request(base_url, "/api/signals?shared=true", cookie=cookie)
    existing_by_title = {s.get("Title"): s for s in existing_signals}

    for title, desc, flt in desired_signals:
        payload = {
            "Title": title,
            "Description": desc,
            "Filters": [{"Description": None, "DescriptionIsExcluded": False, "Filter": flt, "FilterNonStrict": None}],
            "Columns": [],
            "IsProtected": False,
            "IsIndexSuppressed": False,
            "Grouping": "Explicit",
            "ExplicitGroupName": "HamNavaMusic",
            "OwnerId": None,
        }
        if title in existing_by_title:
            cur = existing_by_title[title]
            cur["Description"] = desc
            cur["Filters"] = payload["Filters"]
            cur["Grouping"] = "Explicit"
            cur["ExplicitGroupName"] = "HamNavaMusic"
            seq_request(base_url, f"/api/signals/{cur['Id']}", method="PUT", payload=cur, cookie=cookie)
        else:
            seq_request(base_url, "/api/signals", method="POST", payload=payload, cookie=cookie)
    print(f"Provisioned {len(desired_signals)} HamNavaMusic signals.")

    # 3. Provision HamNavaMusic Monitoring Dashboard
    dashboard_title = "هم‌نوا موزیک — مانیتورینگ جامع"
    charts = [
        {
            "Id": "chart-101",
            "Title": "تعداد لاگین‌های موفق",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-101",
                "Measurements": [{"Value": "count(*)", "Label": "لاگین موفق"}],
                "Where": "EventKind = 'UserLogin'",
                "SignalExpression": None,
                "GroupBy": [],
                "DisplayStyle": {"Type": "Value", "LineFillToZeroY": False, "LineShowMarkers": False, "BarOverlaySum": False, "SuppressLegend": True, "Palette": "Greens"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 3, "HeightRows": 1},
        },
        {
            "Id": "chart-102",
            "Title": "تعداد خطاها (Errors)",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-102",
                "Measurements": [{"Value": "count(*)", "Label": "خطا"}],
                "Where": "@Exception is not null or @Level in ['Error', 'Fatal']",
                "SignalExpression": None,
                "GroupBy": [],
                "DisplayStyle": {"Type": "Value", "LineFillToZeroY": False, "LineShowMarkers": False, "BarOverlaySum": False, "SuppressLegend": True, "Palette": "Reds"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 3, "HeightRows": 1},
        },
        {
            "Id": "chart-103",
            "Title": "تعداد وارنینگ‌ها (Warnings)",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-103",
                "Measurements": [{"Value": "count(*)", "Label": "وارنینگ"}],
                "Where": "@Level = 'Warning'",
                "SignalExpression": None,
                "GroupBy": [],
                "DisplayStyle": {"Type": "Value", "LineFillToZeroY": False, "LineShowMarkers": False, "BarOverlaySum": False, "SuppressLegend": True, "Palette": "Default"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 3, "HeightRows": 1},
        },
        {
            "Id": "chart-104",
            "Title": "کل پیامک‌های ارسالی",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-104",
                "Measurements": [{"Value": "count(*)", "Label": "پیامک"}],
                "Where": "EventKind = 'SmsSent'",
                "SignalExpression": None,
                "GroupBy": [],
                "DisplayStyle": {"Type": "Value", "LineFillToZeroY": False, "LineShowMarkers": False, "BarOverlaySum": False, "SuppressLegend": True, "Palette": "Blues"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 3, "HeightRows": 1},
        },
        {
            "Id": "chart-105",
            "Title": "روند لاگین کاربران (به تفکیک نقش)",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-105",
                "Measurements": [{"Value": "count(*)", "Label": "لاگین"}],
                "Where": "EventKind = 'UserLogin'",
                "SignalExpression": None,
                "GroupBy": ["UserRole"],
                "DisplayStyle": {"Type": "Bar", "LineFillToZeroY": False, "LineShowMarkers": True, "BarOverlaySum": True, "SuppressLegend": False, "Palette": "Greens"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 6, "HeightRows": 1},
        },
        {
            "Id": "chart-106",
            "Title": "تعداد ارسال پیامک هر بخش در طول زمان",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-106",
                "Measurements": [{"Value": "count(*)", "Label": "ارسال پیامک"}],
                "Where": "EventKind = 'SmsSent'",
                "SignalExpression": None,
                "GroupBy": ["SmsSection"],
                "DisplayStyle": {"Type": "Bar", "LineFillToZeroY": False, "LineShowMarkers": True, "BarOverlaySum": True, "SuppressLegend": False, "Palette": "Blues"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 6, "HeightRows": 1},
        },
        {
            "Id": "chart-107",
            "Title": "سهم ارسال پیامک به تفکیک بخش",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-107",
                "Measurements": [{"Value": "count(*)", "Label": "تعداد"}],
                "Where": "EventKind = 'SmsSent'",
                "SignalExpression": None,
                "GroupBy": ["SmsSection"],
                "DisplayStyle": {"Type": "Pie", "LineFillToZeroY": False, "LineShowMarkers": False, "BarOverlaySum": False, "SuppressLegend": False, "Palette": "Blues"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 4, "HeightRows": 1},
        },
        {
            "Id": "chart-108",
            "Title": "روند خطاها و وارنینگ‌ها",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-108",
                "Measurements": [{"Value": "count(*)", "Label": "تعداد"}],
                "Where": "@Level in ['Error', 'Fatal', 'Warning'] or @Exception is not null",
                "SignalExpression": None,
                "GroupBy": ["@Level"],
                "DisplayStyle": {"Type": "Bar", "LineFillToZeroY": False, "LineShowMarkers": True, "BarOverlaySum": True, "SuppressLegend": False, "Palette": "Reds"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 4, "HeightRows": 1},
        },
        {
            "Id": "chart-109",
            "Title": "توزیع لاگین بر اساس نقش",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-109",
                "Measurements": [{"Value": "count(*)", "Label": "لاگین"}],
                "Where": "EventKind = 'UserLogin'",
                "SignalExpression": None,
                "GroupBy": ["UserRole"],
                "DisplayStyle": {"Type": "Pie", "LineFillToZeroY": False, "LineShowMarkers": False, "BarOverlaySum": False, "SuppressLegend": False, "Palette": "Greens"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 4, "HeightRows": 1},
        },
        {
            "Id": "chart-110",
            "Title": "محل خطاهای پرتکرار (کلاس / متد / خط)",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-110",
                "Measurements": [{"Value": "count(*)", "Label": "تعداد خطا"}],
                "Where": "(@Exception is not null or @Level in ['Error', 'Fatal']) and ErrorLocation is not null",
                "SignalExpression": None,
                "GroupBy": ["ErrorLocation"],
                "DisplayStyle": {"Type": "Table", "LineFillToZeroY": False, "LineShowMarkers": False, "BarOverlaySum": False, "SuppressLegend": False, "Palette": "Reds"},
                "Having": None,
                "OrderBy": ["count(*) desc"],
                "Limit": 10,
            }],
            "DisplayStyle": {"WidthColumns": 6, "HeightRows": 1},
        },
        {
            "Id": "chart-111",
            "Title": "رخدادهای ناموفق (لاگین / OTP / پیامک)",
            "SignalExpression": None,
            "Queries": [{
                "Id": "chartquery-111",
                "Measurements": [{"Value": "count(*)", "Label": "تعداد"}],
                "Where": "EventKind in ['UserLoginFailed', 'OtpRequestFailed', 'UserRegistrationFailed', 'SmsFailed']",
                "SignalExpression": None,
                "GroupBy": ["EventKind"],
                "DisplayStyle": {"Type": "Bar", "LineFillToZeroY": False, "LineShowMarkers": True, "BarOverlaySum": True, "SuppressLegend": False, "Palette": "Reds"},
                "Having": None,
                "OrderBy": [],
                "Limit": None,
            }],
            "DisplayStyle": {"WidthColumns": 6, "HeightRows": 1},
        },
    ]

    _, existing_dashes, _ = seq_request(base_url, "/api/dashboards?shared=true", cookie=cookie)
    existing_dash = next((d for d in existing_dashes if d.get("Title") == dashboard_title), None)

    dash_payload = {
        "OwnerId": None,
        "Title": dashboard_title,
        "IsProtected": False,
        "SignalExpression": None,
        "Charts": charts,
    }

    if existing_dash:
        existing_dash["Charts"] = charts
        existing_dash["Title"] = dashboard_title
        seq_request(base_url, f"/api/dashboards/{existing_dash['Id']}", method="PUT", payload=existing_dash, cookie=cookie)
        print(f"Updated Seq dashboard: {existing_dash['Id']}")
    else:
        _, created, _ = seq_request(base_url, "/api/dashboards", method="POST", payload=dash_payload, cookie=cookie)
        print(f"Created Seq dashboard: {created.get('Id')}")


if __name__ == "__main__":
    main()
