import importlib.util
from pathlib import Path
import plistlib
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location('release_package', ROOT/'client/scripts/check-release-package.py')
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)


class ReleasePackageTests(unittest.TestCase):
    def fixture(self, folder):
        bundle = Path(folder)/'Example.app'; bundle.mkdir()
        for name in release.REQUIRED:
            path = bundle/name; path.parent.mkdir(parents=True, exist_ok=True); path.write_text('notice')
        (bundle/'PrivacyInfo.xcprivacy').write_bytes((ROOT/'client/apps/resources/PrivacyInfo.xcprivacy').read_bytes())
        (bundle/'Info.plist').write_bytes(plistlib.dumps(dict(CFBundleIdentifier='test.example', CFBundleVersion='1', CFBundleShortVersionString='0.1', CFBundleExecutable='Example')))
        return bundle

    def test_complete_bundle_and_missing_notice(self):
        with tempfile.TemporaryDirectory() as folder:
            bundle = self.fixture(folder)
            self.assertEqual([], release.inspect(bundle)['errors'])
            (bundle/release.REQUIRED[0]).unlink()
            self.assertTrue(release.inspect(bundle)['errors'])

    def test_privacy_reason_and_sensitive_file(self):
        with tempfile.TemporaryDirectory() as folder:
            bundle = self.fixture(folder)
            path = bundle/'PrivacyInfo.xcprivacy'; manifest = plistlib.loads(path.read_bytes())
            manifest['NSPrivacyAccessedAPITypes'] = []
            path.write_bytes(plistlib.dumps(manifest))
            (bundle/'private.key').write_text('synthetic')
            errors = release.inspect(bundle)['errors']
            self.assertEqual(4, sum('API reason' in e for e in errors))
            self.assertTrue(any('private.key' in e for e in errors))

    def test_native_reuse_tracks_privacy_manifest(self):
        spec = importlib.util.spec_from_file_location('ui_proof', ROOT/'client/scripts/iphone-ui-proof.py')
        proof = importlib.util.module_from_spec(spec); spec.loader.exec_module(proof)
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder); path = root/'client/apps/resources/PrivacyInfo.xcprivacy'
            path.parent.mkdir(parents=True); path.write_text('first')
            before = proof.inputs(root)
            path.write_text('second')
            self.assertNotEqual(before, proof.inputs(root))

    def test_distribution_metadata_is_optional_locally_and_required_when_requested(self):
        with tempfile.TemporaryDirectory() as folder:
            bundle = self.fixture(folder)
            self.assertEqual([], release.inspect(bundle)['errors'])
            self.assertEqual(3, len(release.inspect(bundle, True)['errors']))
            path = bundle/'Info.plist'; info = plistlib.loads(path.read_bytes())
            info.update(EOPublisherName='Synthetic Publisher', EOSupportEmail='support@example.org', EOPrivacyPolicyURL='https://example.org/privacy')
            path.write_bytes(plistlib.dumps(info))
            self.assertEqual([], release.inspect(bundle, True)['errors'])
            for invalid in ['http://example.org/privacy', 'https://localhost/privacy', 'https://user:secret@example.org/privacy', 123]:
                info['EOPrivacyPolicyURL'] = invalid; path.write_bytes(plistlib.dumps(info))
                self.assertTrue(any('policy' in error for error in release.inspect(bundle, True)['errors']))
