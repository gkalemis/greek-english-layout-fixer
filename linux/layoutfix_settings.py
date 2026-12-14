import json
import os
from pathlib import Path
import tempfile

CONFIG = Path(os.environ.get("XDG_CONFIG_HOME") or Path.home() / ".config") / "layoutfix"
MODES = {
    "automatic": "Αυτόματα",
    "manual": "Μόνο χειροκίνητα",
    "disabled": "Ανενεργό",
}


def load_settings():
    try:
        data = json.loads((CONFIG / "settings.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return False, {}
    if not isinstance(data, dict):
        return False, {}
    rules = data.get("applications")
    rules = {key: value for key, value in rules.items()
             if isinstance(value, str) and value in MODES} if isinstance(rules, dict) else {}
    return data.get("switch_layout") is True, rules


def save_settings(switch_layout, rules):
    CONFIG.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", dir=CONFIG, delete=False) as file:
        temporary = Path(file.name)
        try:
            json.dump({"switch_layout": switch_layout, "applications": rules},
                      file, indent=2, ensure_ascii=False)
            file.write("\n")
            file.close()
            temporary.replace(CONFIG / "settings.json")
        finally:
            temporary.unlink(missing_ok=True)
