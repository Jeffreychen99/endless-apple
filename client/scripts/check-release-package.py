#!/usr/bin/env python3
"""Offline package checks; never signs, uploads, logs in, or certifies legal clearance."""
import argparse
import json
import plistlib
import re
from urllib.parse import urlsplit
from pathlib import Path

REASONS = {'FileTimestamp': 'C617.1', 'SystemBootTime': '35F9.1',
           'DiskSpace': 'E174.1', 'UserDefaults': 'CA92.1'}
REQUIRED = ('Acknowledgments/EndlessClient-MIT.txt', 'Acknowledgments/eo-protocol-MIT.txt',
            'Assets/Audio/GeneralUser-GS-LICENSE.txt', 'Fonts/CarterOne-OFL.txt')


def distribution_metadata_errors(info):
    errors = []
    if not isinstance(info.get('EOPublisherName'), str) or not info['EOPublisherName'].strip():
        errors.append('Missing publisher name: EOPublisherName')
    email = info.get('EOSupportEmail', '')
    if not isinstance(email, str) or not re.fullmatch(r'[^\s@]+@[^\s@]+\.[^\s@]+', email):
        errors.append('Missing or invalid support email: EOSupportEmail')
    try:
        url = urlsplit(info.get('EOPrivacyPolicyURL', ''))
        if url.scheme != 'https' or not url.hostname or url.username or url.password or url.hostname in {'localhost', '127.0.0.1', '::1'}:
            raise ValueError('Invalid policy URL')
    except (ValueError, TypeError, AttributeError):
        errors.append('Missing or invalid public HTTPS policy: EOPrivacyPolicyURL')
    return errors


def inspect(bundle, require_distribution_metadata=False):
    bundle = Path(bundle)
    resources = bundle/'Contents/Resources' if (bundle/'Contents').is_dir() else bundle
    errors = []
    for name in REQUIRED:
        if not (resources/name).is_file():
            errors.append('Missing notice: '+name)
    try:
        manifest = plistlib.loads((resources/'PrivacyInfo.xcprivacy').read_bytes())
        declared = {entry['NSPrivacyAccessedAPIType']: entry['NSPrivacyAccessedAPITypeReasons']
                    for entry in manifest['NSPrivacyAccessedAPITypes']}
        for category, reason in REASONS.items():
            if reason not in declared.get('NSPrivacyAccessedAPICategory'+category, []):
                errors.append('Missing required API reason: '+category)
        if manifest.get('NSPrivacyTracking') is not False:
            errors.append('Tracking declaration changed; privacy review required')
    except (OSError, ValueError, KeyError, TypeError):
        errors.append('Missing or invalid privacy manifest')
    files = [p for p in bundle.rglob('*') if p.is_file() and not p.is_symlink()]
    sizes = sorted(((p.stat().st_size, p.relative_to(bundle).as_posix()) for p in files), reverse=True)
    info_path = bundle/'Contents/Info.plist' if (bundle/'Contents').is_dir() else bundle/'Info.plist'
    try:
        info = plistlib.loads(info_path.read_bytes())
        for key in ('CFBundleIdentifier', 'CFBundleShortVersionString', 'CFBundleVersion', 'CFBundleExecutable'):
            if not info.get(key): errors.append('Missing app metadata: '+key)
    except (OSError, ValueError):
        info = {}; errors.append('Missing or invalid Info.plist')
    if require_distribution_metadata:
        errors.extend(distribution_metadata_errors(info))
    for p in files:
        if p.suffix.lower() in {'.env', '.p12', '.key', '.jsonl'}:
            errors.append('Unexpected sensitive/diagnostic file: '+p.relative_to(bundle).as_posix())
    return {'errors': errors, 'bundleBytes': sum(size for size, _ in sizes),
            'largestFiles': [{'path': name, 'bytes': size} for size, name in sizes[:15]],
            'appVersion': info.get('CFBundleShortVersionString'), 'build': info.get('CFBundleVersion'),
            'scope': 'Local packaging only. Not signing, App Review, privacy-label or IP clearance.'}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('bundle', type=Path)
    parser.add_argument('--require-distribution-metadata', action='store_true', help='Require owner-supplied publisher, support and public privacy-policy metadata; does not establish rights or approval')
    args = parser.parse_args()
    if not args.bundle.is_dir(): parser.error('App bundle directory does not exist')
    report = inspect(args.bundle, args.require_distribution_metadata)
    print(json.dumps(report, indent=2))
    return bool(report['errors'])


if __name__ == '__main__':
    raise SystemExit(main())
