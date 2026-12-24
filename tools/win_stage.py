"""Offline Windows build inputs. Read only four named files from the fixed SDK."""
import argparse
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile

from stage import stage

PACKAGE = Path("win/obj/webview2.nupkg")
EXPECTED = "911a472128c82ac8baa0c486c23342cc9dd6e7dc50d754e676726642ca065c60"
FILES = {
    "lib/net462/Microsoft.Web.WebView2.Core.dll": "Microsoft.Web.WebView2.Core.dll",
    "runtimes/win-x64/native/WebView2Loader.dll": "WebView2Loader.dll",
    "LICENSE.txt": "WebView2-LICENSE.txt",
    "NOTICE.txt": "WebView2-NOTICE.txt",
}

parser = argparse.ArgumentParser()
parser.add_argument("destination", type=Path)
args = parser.parse_args()
if not PACKAGE.is_file() or PACKAGE.is_symlink() or sha256(PACKAGE.read_bytes()).hexdigest() != EXPECTED:
    raise SystemExit("Expected verified Microsoft.Web.WebView2 1.0.3650.58 at win/obj/webview2.nupkg. See BUILD.md.")
args.destination.mkdir(parents=True, exist_ok=False)
with ZipFile(PACKAGE) as package:
    for source, name in FILES.items():
        (args.destination / name).write_bytes(package.read(source))
stage(args.destination / "web")
