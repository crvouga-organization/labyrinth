"""Unity sidecar checks without opening the Editor."""

from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import project


class MetadataTests(unittest.TestCase):
    def setUp(self):
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.enterContext(patch.object(project, 'ASSETS', Path(work.name) / 'Assets'))
        project.scaffolding()
        self.player = project.ASSETS / 'Labyrinth/Player'
        for name in ('README.md', 'Menu.cs', 'Theme.tss', 'Light.hlsl', 'Sky.shader'):
            (self.player / name).touch()
        project.metadata()
        self.theme = self.player / 'Theme.tss.meta'

    def test_generated_importers_and_stable_renames(self):
        for name, importer in (('README.md', 'TextScriptImporter'), ('Theme.tss', 'ScriptedImporter'),
                               ('Light.hlsl', 'ShaderIncludeImporter'), ('Sky.shader', 'ShaderImporter'),
                               ('Menu.cs', 'MonoImporter'), ('Labyrinth.Player.asmdef', 'AssemblyDefinitionImporter')):
            self.assertIn(importer + ':', (self.player / (name + '.meta')).read_text().splitlines())
        original = self.theme.read_bytes()
        self.assertIn(b'  script: {fileID: 12388, guid: 0000000000000000e000000000000000, type: 0}', original)
        self.theme.with_suffix('').rename(self.player / 'Other.tss')
        other = self.theme.rename(self.player / 'Other.tss.meta')
        project.metadata()
        self.assertEqual(other.read_bytes(), original)
        project.check_assets()

    def reject(self, meta, *changes):
        source = meta.read_text()
        for changed in changes:
            self.assertNotEqual(source, changed)
            with self.subTest(file=meta.name, data=changed), self.assertRaises(ValueError):
                meta.write_text(changed)
                project.check_assets()
        meta.write_text(source)

    def test_importer_must_be_one_correct_root(self):
        meta = self.player / 'README.md.meta'
        source = meta.read_text()
        self.reject(meta, *(source.replace('TextScriptImporter:', replacement) for replacement in (
            '', 'DefaultImporter:', 'TextScriptImporter', 'TextScriptImporter: invalid',
            '  TextScriptImporter:', 'TextScriptImporter:\nTextScriptImporter:',
            'TextScriptImporter:\nDefaultImporter:')))

    def test_exact_folder_flags_and_unique_guid(self):
        folder = self.player.with_suffix('.meta')
        source = folder.read_text()
        self.assertIn('folderAsset: yes\nDefaultImporter:', source)
        self.reject(folder, source.replace('folderAsset: yes\n', ''), source.replace('yes', 'no'),
                    source.replace('yes', 'yes\nfolderAsset: yes'))
        file = self.theme.read_text()
        guid = next(line for line in file.splitlines() if line.startswith('guid: '))
        other = next(line for line in source.splitlines() if line.startswith('guid: '))
        self.reject(self.theme, file.replace(guid, guid + '\nfolderAsset: yes'),
                    file.replace(guid, other), file.replace(guid, guid + '\nguid: invalid'))

    def test_theme_requires_its_builtin_importer(self):
        source = self.theme.read_text()
        script = next(line for line in source.splitlines() if line.startswith('  script: '))
        self.reject(self.theme, source.replace(script, ''), source + script + '\n',
                    source.replace('12388', '12389'), source.replace('e0000000', 'f0000000'),
                    source.replace('type: 0', 'type: 1'), source.replace(script, script.lstrip()),
                    source.replace(script, 'UnrelatedRoot:\n' + script))
