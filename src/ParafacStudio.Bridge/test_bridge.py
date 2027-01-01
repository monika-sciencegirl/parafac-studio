"""Drives the bridge the way the Mac app does. Usage: test_bridge.py <path of parafac-bridge>"""
import io, json, os, shutil, zipfile, subprocess, sys, tempfile, time

exe = os.path.abspath(sys.argv[1])
p = subprocess.Popen([exe], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8")
last = 0

def send(cmd, **more):
    global last
    last += 1
    p.stdin.write(json.dumps({"id": last, "cmd": cmd, **more}) + "\n"); p.stdin.flush()
    return last

def answer(wanted, progress=None):
    while True:
        line = p.stdout.readline()
        assert line, "the bridge ended"
        m = json.loads(line)
        if m["type"] == "progress":
            if progress: progress(m["text"])
        elif m["id"] == wanted: return m

def ask(cmd, **more): return answer(send(cmd, **more))
def check(what, ok):
    print(("PASS  " if ok else "FAIL  ") + what)
    if not ok: p.kill(); sys.exit(1)

with tempfile.TemporaryDirectory() as root:
    demo = os.path.join(root, "Démo project")
    check("hello", ask("hello")["result"]["protocol"] == 1)
    check("run without a project is an error", ask("run", step="all")["type"] == "error")
    p.stdin.write("not json\n"); p.stdin.flush()
    check("a damaged line is an error", json.loads(p.stdout.readline())["type"] == "error")
    s = ask("create", folder=demo)["result"]
    check("a new project is empty", s["files"] == [] and s["steps"][0]["status"] == "Blocked")
    s = ask("demo", folder=demo)["result"]
    check("demo data go into a new, empty project", sum(f["kind"] == "Sample" for f in s["files"]) == 32)
    check("demo refuses a folder in use", ask("demo", folder=demo)["type"] == "error")
    other = os.path.join(root, "Other"); os.makedirs(os.path.join(other, "Samples"))
    with open(os.path.join(other, "Samples", "mine.csv"), "w") as f: f.write("1,2\n")
    check("demo refuses a folder with someone's data", ask("demo", folder=other)["type"] == "error" and os.listdir(other) == ["Samples"])
    direct = os.path.join(root, "My data"); shutil.copytree(os.path.join(demo, "Samples"), os.path.join(direct, "Measured")); s = ask("open", folder=direct)["result"]
    check("a folder with data is a project at once, without new sub-folders", sum(f["kind"] == "Sample" for f in s["files"]) == 32 and sorted(os.listdir(direct)) == ["Measured", "project.json"])
    ask("set", target="settings", name="EmStep", value="0")
    check("an emission step set by hand is remembered as the user's choice", json.load(open(os.path.join(direct, "project.json"), encoding="utf-8-sig"))["AutoStep"] is None)
    ask("open", folder=demo)
    outside = os.path.join(root, "outside"); os.rename(os.path.join(demo, "Samples", "Day1"), outside)
    n = len(ask("rescan")["result"]["files"]); s = ask("add", paths=[outside])["result"]
    check(f"files from another folder can be added ({n} to {len(s['files'])})", n == 21 and len(s["files"]) == 37)
    os.rename(outside, os.path.join(demo, "Samples", "Day1")); s = ask("rescan")["result"]
    key = next(f["key"] for f in s["files"] if f["kind"] == "Sample")
    s = ask("setFile", key=key, include=False)["result"]
    check("a file can be left out", not next(f for f in s["files"] if f["key"] == key)["include"])
    s = ask("open", folder=demo)["result"]
    check("and that is remembered", not next(f for f in s["files"] if f["key"] == key)["include"])
    ask("setFile", key=key, include=True)

    h = ask("help")["result"]
    check(f"the help has {len(h['topics'])} chapters, and every change for the Mac still fits {h['stale'] or ''}", len(h["topics"]) == 13 and not h["stale"])
    everything = " ".join(l["label"] + " " + l["text"] for t in h["topics"] for l in t["lines"])
    check("the help names nothing that only Windows has", not any(w in everything for w in ["Windows", "F1 ", "F9", "Ctrl", "Edge ", "F1"]))
    for t in h["topics"]:
        n = 0
        for l in t["lines"]:
            if l["kind"] == "step":
                k = int(l["label"].rstrip(".")); assert k in (1, n + 1), (t["key"], l); n = k
    check("the numbers of the steps follow each other", True)
    check("searching the help", "correct" in [t["key"] for t in ask("help", question="negative values")["result"]["topics"]] and ask("help", question="zzzz")["result"]["topics"] == [])

    d = ask("describe")["result"]; items = [i for g in d["settings"] + d["plot"] for i in g["items"]]
    check(f"every setting has a place in the app {d['forgotten'] or ''}", not d["forgotten"] and all(i["label"] and (i["type"] != "choice" or i["choices"]) for i in items))
    check("the terms are there", "MIT License" in ask("about")["result"]["terms"])
    was = s["settings"]["Rayleigh1"]
    s = ask("set", target="settings", name="Rayleigh1", value="17.5")["result"]
    check("a setting can be changed", s["settings"]["Rayleigh1"] == "17.5")
    for name, bad in [("Rayleigh1", "1,5"), ("Rayleigh1", ""), ("Starts", "2.5"), ("Rayleigh1Fix", "3"), ("Nothing", "1")]:
        m = ask("set", target="settings", name=name, value=bad); assert m["type"] == "error" and m["state"]["settings"]["Rayleigh1"] == "17.5", (name, bad, m["type"])
    check("a value that cannot be used is refused and changes nothing", True)
    ask("set", target="settings", name="ExMin", value="900"); m = ask("run", step="correct")
    check("impossible settings stop a run with a clear message", m["type"] == "error" and "Excitation" in m["message"])
    ask("set", target="settings", name="ExMin", value=s["settings"]["ExMin"]); ask("set", target="settings", name="Rayleigh1Fix", value="Keep")
    s = ask("setFile", key=key, batch="Day1", group="Lake", dilution="2.5", doc="3.1")["result"]; f = next(f for f in s["files"] if f["key"] == key)
    check("batch, group, dilution and DOC can be changed", (f["batch"], f["group"], f["dilution"], f["doc"]) == ("Day1", "Lake", 2.5, 3.1))
    check("a wrong dilution is refused", ask("setFile", key=key, dilution="abc")["type"] == "error")
    s = ask("open", folder=demo)["result"]; f = next(f for f in s["files"] if f["key"] == key)
    check("all of it is remembered", s["settings"]["Rayleigh1"] == "17.5" and s["settings"]["Rayleigh1Fix"] == "Keep" and f["dilution"] == 2.5)
    ask("setFile", key=key, dilution="1"); ask("set", target="settings", name="Rayleigh1", value=was); ask("set", target="settings", name="Rayleigh1Fix", value="Missing")
    check("there is nothing to export yet", ask("reportFigures")["type"] == "error" and ask("indices")["type"] == "error")

    # Stop in the middle of fitting.
    r = send("run", step="model"); stopped = []
    def on(text):
        if "fitting" in text and not stopped:
            check("the help can be read while fitting", ask("help", question="blank")["type"] == "result")
            stopped.append(time.time()); send("stop")
    m = answer(r, on)
    check(f"stop works while fitting ({time.time() - stopped[0]:.1f} s)", m["type"] == "stopped" and not m["state"]["steps"][3]["done"])

    texts = []; m = answer(send("run", step="all"), texts.append); s = m["result"]
    check(f"the whole workflow runs ({len(texts)} progress messages)", all(x["done"] for x in s["steps"]))
    check("four components are recommended", s["recommended"] == 4 and s["selected"] == 4)
    check("the report is written", os.path.exists(os.path.join(s["reportFolder"], "report.html")))
    for name in "raw stages diagnostics components spectra influence residual fmax splits wavelengths".split():
        c = ask("chart", name=name, sample=0, width=900)
        check("chart " + name, c["type"] == "result" and c["result"]["svg"].startswith("<svg"))
    check("the details of the validation are there", s["sensitivity"]["rows"] and len(s["sensitivity"]["head"]) == 6 and 0 <= s["poorest"] < 32 and all(len(m["splitTests"]) == 3 for m in s["models"]))
    check("the errors of models and samples are there", len(s["errors"]["rows"]) == len(s["models"]) and len(s["errors"]["head"]) == 6 and "RMSE" in s["errors"]["head"][1] and len(s["sampleErrors"]["rows"]) == 32)
    check("the suggested model passed with other splits too", [(m["divisions"], m["divisionsPassed"]) for m in s["models"] if m["components"] == s["recommended"]] == [(20, 20)])
    check("figures can be made of components and samples", [len(f["items"]) for f in s["figures"]] == [4, 32, 32, 32])
    for kind in ["Surface3D", "Wireframe3D", "Map2D"]:
        ask("set", target="plot", name="Kind", value=kind)
        for source in s["figures"]:
            c = ask("figure", source=source["name"], item=1)["result"]; assert c["svg"].startswith("<svg") and "NaN" not in c["svg"], (kind, source["name"])
        check("figure " + kind, True)
    ask("set", target="plot", name="Kind", value="Surface3D")
    auto = ask("figure", source="Components", item=0)["result"]["automatic"]
    check(f"the automatic axis values are given {auto}", (auto["ExFrom"], auto["ExTo"], auto["EmFrom"], auto["EmTo"], auto["ZFrom"], auto["ZTo"]) == ("250", "450", "300", "600", "0", "1") and all(float(auto[t]) > 0 for t in ["ExTick", "EmTick", "ZTick"]))
    before = ask("figure", source="Components", item=0)["result"]["svg"]
    for name, value in auto.items(): ask("set", target="plot", name=name, value=value)
    check("typing the automatic values gives the same figure", ask("figure", source="Components", item=0)["result"]["svg"] == before)
    for name in auto: ask("set", target="plot", name=name, value="")
    check("a word or a step of 0 on an axis is refused, and empty is fine", [ask("set", target="plot", name=n, value=v)["type"] for n, v in [("ExFrom", "abc"), ("ExTick", "0"), ("ExFrom", "")]] == ["error", "error", "result"])
    full, quick = ask("figure", source="Components", item=0)["result"]["svg"], ask("figure", source="Components", item=0, rotation=100, tilt=40)["result"]["svg"]
    check("turning a figure is quicker, and does not change the style", len(quick) < len(full) / 2 and ask("state")["result"]["plot"]["Rotation"] == "215")
    check("the standard look comes back", ask("set", target="plot", name="WidthCm", value="8.5")["result"]["plot"]["WidthCm"] == "8.5" and ask("standardLook")["result"]["plot"]["WidthCm"] == "12")
    i = ask("indices")["result"]
    check("optical indices", len(i["fluorescence"]["rows"]) == 32 and len(i["absorption"]["rows"]) == 32 and all(len(r) == len(i["fluorescence"]["head"]) for r in i["fluorescence"]["rows"]))
    book = os.path.join(root, "indices.xlsx"); ask("saveIndices", file=book)
    check("optical indices as an Excel file", "xl/workbook.xml" in zipfile.ZipFile(book).namelist())
    drawings = ask("reportFigures")["result"]; images = os.path.join(root, "images"); os.makedirs(images)
    for n in range(len(drawings)):
        with open(os.path.join(images, f"{n}.png"), "wb") as f: f.write(b"picture %d" % n)
    s = ask("word", images=images)["result"]; word = zipfile.ZipFile(io.BytesIO(open(os.path.join(s["reportFolder"], "report.docx"), "rb").read()))
    check(f"the Word file holds the {len(drawings)} figures in the right order", s["saved"] == ["report.docx"] and all(word.read(f"word/media/figure{n + 1}.png") == b"picture %d" % n for n in range(len(drawings))))
    s = ask("setFile", key=key, dilution="2")["result"]
    check("a new dilution keeps the results and marks them as outdated", s["steps"][2]["done"] and s["steps"][2]["outdated"]); ask("setFile", key=key, dilution="1")
    flagged = s["outliers"]; s = ask("leaveOut")["result"]
    check(f"flagged samples can be left out ({', '.join(flagged)})", flagged and sum(f["include"] and f["kind"] == "Sample" for f in s["files"]) == 32 - len(flagged))
    ask("rescan"); ask("run", step="all")
    s = ask("select", components=3)["result"]
    check("choosing another model clears the validation", s["selected"] == 3 and not s["steps"][4]["done"] and s["reportFolder"] is None)
    r = send("run", step="model"); p.stdin.close()
    try: p.wait(5); ended = True
    except subprocess.TimeoutExpired: ended = False
    check("it ends when the app is gone, also during a calculation", ended)
print("All bridge tests passed.")
