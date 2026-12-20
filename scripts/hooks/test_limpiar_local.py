import hashlib
import os
from pathlib import Path
import tempfile
import time
import unittest
from unittest.mock import patch

import limpiar_local as cleaner


class QueueTests(unittest.TestCase):
    @patch("limpiar_local.psutil.process_iter")
    def test_front_dev_server_protects_implicit_vite_caches(self, processes):
        process = unittest.mock.Mock(pid=-1, info={"cwd": str(cleaner.FRONT.parent),
                                                   "cmdline": ["node", "scripts/capturas-manual-funciones.mjs"]})
        processes.return_value = [process]
        self.assertTrue(cleaner.in_use(cleaner.FRONT, cleaner.FRONT / "vite-manual", cleaner.process_paths()))

    @patch("limpiar_local.subprocess.run")
    def test_front_uses_backend_queue_and_keeps_front_reservations(self, run):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "ArquitecturaBaseMutitenantFront/.local"
            root.mkdir(parents=True)
            self.enterContext(patch.object(cleaner, "FRONT", root))
            self.enterContext(patch.object(cleaner, "ROOT", Path(tmp) / "back/.local"))
            run.return_value.returncode = 0
            run.return_value.stdout = b"Sin turnos."
            self.assertFalse(cleaner.busy(root))
            self.assertEqual(run.call_args.kwargs["cwd"], cleaner.ROOT.parent)
            db = root / "copias/.turnos.sqlite"
            db.parent.mkdir()
            db.write_bytes(b"invalida")
            self.assertTrue(cleaner.busy(root))

    @patch("limpiar_local.subprocess.run")
    def test_waiting_turn_protects_its_copy_and_query_failure_protects_everything(self, run):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / ".local"
            target = root / "copias/prueba"
            run.return_value.returncode = 0
            run.return_value.stdout = f"#5 PID 21 · rapida · esperando 8 s · {target}/front".encode()
            self.assertTrue(cleaner.busy(root, target))
            self.assertFalse(cleaner.busy(root, root / "otra"))
            run.return_value.returncode = 1
            self.assertTrue(cleaner.busy(root))
            run.return_value.returncode = 0
            reserve = root / "arneses/coordinador/KAN-20.activo.json"
            reserve.parent.mkdir(parents=True)
            reserve.touch()
            self.assertTrue(cleaner.busy(root))


class CleanupTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name) / ".local"
        self.copy = self.root / "copias" / "prueba"
        self.output = self.copy / "src/App/bin/Debug/net10.0"
        self.output.mkdir(parents=True)
        (self.copy / "ArquitecturaBaseMultitenant.slnx").touch()
        (self.copy / "src/App/App.csproj").touch()
        (self.output / "App.dll").touch()
        self.modules = self.copy / "front/node_modules"
        self.modules.mkdir(parents=True)
        (self.modules / ".package-lock.json").touch()
        (self.modules.parent / "package-lock.json").touch()
        (self.modules.parent / "package.json").write_text('{"name":"arquitecturabase-multitenant-front"}')
        self.now = time.time() + 10 * 86400
        self.active = []
        for name, value in (("process_paths", self.active), ("busy", False)):
            mock = patch.object(cleaner, name, return_value=value)
            mock.start()
            self.addCleanup(mock.stop)

    def clean(self, apply=True):
        cleaner.clean(self.root, self.now, apply)

    def test_only_removes_generated_outputs_after_preview(self):
        other = self.output.parents[1] / "personal.txt"
        other.touch()
        for name in ("cambio.patch", "captura.png", "src/App/prueba.cs", "bin/nota.txt", ".git/index"):
            path = self.copy / name
            path.parent.mkdir(exist_ok=True)
            path.touch()
        (self.root / "e25-test.log").touch()
        self.clean(False)
        self.assertTrue(self.modules.exists())
        self.clean()
        self.assertFalse(self.modules.exists())
        self.assertFalse(self.output.exists())
        self.assertTrue(other.exists())
        self.assertFalse((self.root / "e25-test.log").exists())
        for name in ("cambio.patch", "captura.png", "src/App/prueba.cs", "bin/nota.txt", ".git/index"):
            self.assertTrue((self.copy / name).exists())
        self.clean()

    def test_does_not_remove_files_changed_after_inventory(self):
        path = self.output / "App.dll"
        before = path.stat()
        path.write_bytes(b"nuevo")
        with self.assertRaises(OSError):
            cleaner.remove(self.root, self.copy, [(path, before)], [])
        self.assertTrue(path.exists())

    def test_protects_local_data_and_unrecognized_projects(self):
        obj = self.copy / "src/App/obj"
        obj.mkdir()
        (obj / "project.assets.json").touch()
        db = obj / "copia.sqlite"
        db.touch()
        self.clean()
        self.assertTrue(db.exists())
        db.unlink()
        (self.modules.parent / "package.json").write_text('{"name":"otra-app"}')
        self.clean()
        self.assertTrue(self.modules.exists())
        self.assertFalse(obj.exists())

    def test_skips_recent_reserved_running_and_pinned_copies(self):
        cleaner.clean(self.root, time.time(), True)
        self.assertTrue(self.output.exists())
        with patch.object(cleaner, "busy", return_value=True):
            self.clean()
        self.assertTrue(self.output.exists())
        self.active.append(str(self.output).lower())
        self.clean()
        self.assertTrue(self.modules.exists())
        self.active.clear()
        (self.copy / ".conservar").touch()
        self.clean()
        self.assertTrue(self.output.exists())

    def test_preserves_recent_source_and_open_log(self):
        log = self.root / "e22-test.log"
        log.touch()
        self.active.append(str(log).lower())
        os.utime(self.copy / "src/App/App.csproj", (self.now, self.now))
        self.clean()
        self.assertTrue(log.exists())
        self.assertTrue(self.modules.exists())

    def test_front_removes_only_known_caches_and_skips_visual_reviews(self):
        self.enterContext(patch.object(cleaner, "FRONT", self.root))
        cache = self.root / "vite-manual/deps"
        cache.mkdir(parents=True)
        (cache / "_metadata.json").touch()
        (cache / "bundle.js").touch()
        (self.modules / ".package-lock.json").unlink()
        vitest = self.modules / ".vitest-cache"
        vitest.mkdir()
        (vitest / "result").touch()
        (self.modules / "manual.js").touch()
        preserved = self.root / "ms-tour-review/v1/node_modules/.vite"
        preserved.mkdir(parents=True)
        (preserved / "keep").touch()
        self.clean()
        self.assertFalse(cache.exists())
        self.assertFalse(vitest.exists())
        self.assertTrue((self.modules / "manual.js").exists())
        self.assertTrue((preserved / "keep").exists())

    def test_deletes_only_reproducible_stage_archives(self):
        archive = self.root / "e23-front.tar"
        archive.write_bytes(b"52 comment=" + b"a" * 40 + b"\n")
        other = self.root / "respaldo.tar"
        other.write_bytes(archive.read_bytes())
        with patch.object(cleaner, "archive_hash", return_value=b"otro"):
            self.clean()
        self.assertTrue(archive.exists())
        with patch.object(cleaner, "archive_hash", return_value=hashlib.sha256(archive.read_bytes()).digest()):
            self.clean()
        self.assertFalse(archive.exists())
        self.assertTrue(other.exists())

    def test_only_removes_complete_design_duplicates_in_old_unversioned_stage_copies(self):
        self.enterContext(patch.object(cleaner, "FRONT", self.root))
        copy = self.root / "e25-prueba"
        design = copy / "docs/design"
        design.mkdir(parents=True)
        (copy / "package-lock.json").touch()
        (copy / "src").mkdir()
        (copy / "src/local.ts").write_text("edición pendiente")
        image = design / "foto.png"
        image.write_bytes(b"original")
        with patch.object(cleaner, "design_hashes", return_value={"foto.png": hashlib.sha256(b"original").digest()}):
            cleaner.clean(self.root, time.time() + 3 * 86400, True)
            self.assertTrue(image.exists())
            (copy / ".git").mkdir()
            self.clean()
            self.assertTrue(image.exists())
            (copy / ".git").rmdir()
            new = design / "nueva.png"
            new.write_bytes(b"cambio local")
            self.clean()
            self.assertTrue(image.exists())
            new.unlink()
            self.clean()
            self.assertFalse(design.exists())
            self.assertTrue((copy / "src/local.ts").exists())

    def test_skips_protected_areas_and_links(self):
        external = self.root.parent / "externo"
        external.mkdir()
        (external / "keep").touch()
        link = self.modules / "link"
        if os.name == "nt":
            import _winapi
            _winapi.CreateJunction(str(external), str(link))
        else:
            link.symlink_to(external, target_is_directory=True)
        self.clean()
        self.assertTrue((external / "keep").exists())
        self.assertTrue(self.modules.exists())
        if os.name == "nt":
            link.rmdir()
        else:
            link.unlink()
        self.copy.rename(self.root / "coordinacion")
        self.clean()
        self.assertTrue((self.root / "coordinacion/front/node_modules").exists())
        (self.root / "coordinacion").rename(self.root / "pa-252c")
        self.clean()
        self.assertTrue((self.root / "pa-252c/front/node_modules").exists())


if __name__ == "__main__":
    unittest.main()
