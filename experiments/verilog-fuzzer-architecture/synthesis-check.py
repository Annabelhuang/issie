"""Run under Linux/WSL from the repository root, on unchanged Issie exports."""
import collections
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

root = Path("build-fable/fuzzer-architecture/external-tools/yosys/usr").resolve()
if root.is_dir():
    os.environ["PATH"] = str(root / "bin") + os.pathsep + os.environ["PATH"]
    os.environ["LD_LIBRARY_PATH"] = str(root / "lib/x86_64-linux-gnu") + os.pathsep + os.environ.get("LD_LIBRARY_PATH", "")

def check(source, systemverilog):
    with tempfile.TemporaryDirectory() as work:
        rtl = Path(work, "rtl.json")
        mapped = Path(work, "ice40.json")
        # Snapshot RTL attributes before technology mapping.
        script = f'read_verilog {"-sv " if systemverilog else ""}-Istatic/hdl "{source}"; proc; write_json "{rtl}"; synth_ice40 -flatten -json "{mapped}"'
        result = subprocess.run(["yosys", "-p", script], capture_output=True, text=True)
        row = dict(file=source.name, sha256=hashlib.sha256(source.read_bytes()).hexdigest(),
                   language="SystemVerilog" if systemverilog else "Verilog", exit=result.returncode)
        if result.returncode:
            row["error"] = result.stderr.strip().splitlines()[-1]
        else:
            module = json.loads(rtl.read_text())["modules"]["main"]
            row["init"] = {k: v["attributes"]["init"] for k, v in module["netnames"].items() if "init" in v["attributes"]}
            cells = json.loads(mapped.read_text())["modules"]["main"]["cells"]
            row["cells"] = dict(collections.Counter(c["type"] for c in cells.values()))
        return row

if __name__ == "__main__":
    if not sys.argv[1:]:
        sys.exit("Supply one or more exported HDL files")
    print(json.dumps(dict(version=subprocess.check_output(["yosys", "-V"], text=True).strip(),
                          runs=[check(Path(file), sv) for file in sys.argv[1:] for sv in (False, True)]), indent=2))
