"""Canonical automation locations; runtime state stays outside source."""
import os
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
def login_path():
    override = os.environ.get('EO_LOGIN_FILE')
    if override:
        return Path(override).expanduser()
    config = ROOT / '.local/login-path'
    if config.is_file():
        return Path(config.read_text(encoding='utf-8').strip()).expanduser()
    return ROOT / '.local/credentials.txt'


PLAYTHROUGH = ROOT / 'playthrough'
AUTOMATION = PLAYTHROUGH / 'automation'
SCRIPTS = PLAYTHROUGH / 'scripts'
HUNTS = SCRIPTS / 'hunts.json'
GATHERS = SCRIPTS / 'gathers.json'
DAILIES = SCRIPTS / 'dailies.json'
QUESTS = SCRIPTS / 'quests.json'
SESSION_RUNTIME = PLAYTHROUGH / 'state/farming-runtime'
RUNNER_LOCK = SESSION_RUNTIME / 'runner.lock'


def map_assets(root=ROOT):
    """Prefer the current release when it is installed."""
    local = Path(root) / '.local'
    current = local / 'official-0461'
    if (current / 'data/maps').is_dir():
        return current
    current = local / 'official-0460'
    return current if (current / 'data/maps').is_dir() else local / 'official-0459'
