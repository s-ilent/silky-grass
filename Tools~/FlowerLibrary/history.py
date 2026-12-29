"""Load a checked-in plant template from a historical package layout."""
import json
import subprocess
from pathlib import Path


def historical_plant(revision, path):
    path = Path(path)
    for prefix in ("", "Packages/com.silent.silky-grass/", "Packages/com.silent.world-grass/"):
        for suffix in (path.suffix, ".wgplant"):
            relative = path.with_suffix(suffix).as_posix()
            result = subprocess.run(["git", "show", f"{revision}:{prefix}{relative}"],
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE)
            if result.returncode == 0:
                return json.loads(result.stdout)
    raise FileNotFoundError(f"Plant template {path} not found in Git revision {revision}")
