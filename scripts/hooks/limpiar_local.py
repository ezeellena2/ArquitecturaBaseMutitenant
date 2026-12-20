"""Mantenimiento de copias de prueba en Windows. Sin --aplicar solo informa."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import sqlite3
import stat
import subprocess
import tarfile
import time
from contextlib import closing
from functools import lru_cache

import psutil


ROOT = Path(__file__).resolve().parents[2] / ".local"
FRONT = ROOT.parent.with_name("ArquitecturaBaseMutitenantFront") / ".local"
PROTECTED = re.compile(r"^(\.|arneses|antigravity|coordinacion|entregas|evidencia|respaldo|"
                       r"hooks|puerta|conductor|mantenimiento|pa-|ms-tour-review|capturas|galeria)", re.I)
LOG = re.compile(r"[ebvf]\d+[-_].+\.log", re.I)
ARCHIVE = re.compile(r"e\d+[-_].+\.tar", re.I)
HIDDEN = getattr(subprocess, "CREATE_NO_WINDOW", 0)


def process_paths():
    paths = []
    for p in psutil.process_iter(["cwd", "cmdline"]):
        if p.pid != os.getpid():
            cwd = p.info["cwd"]
            args = p.info["cmdline"] or []
            # Vite puede recibir cacheDir desde la configuración y no nombrarlo en la consola.
            if cwd and Path(cwd).is_relative_to(FRONT.parent) and any(
                    re.search(r"vite|capturas-manual-funciones", arg, re.I) for arg in args):
                paths.append(str(FRONT / "vite-*").lower())
            for value in [cwd, *args]:
                if value and ".local" in value.lower():
                    paths.append(value.lower().replace("/", os.sep))
    return paths


def busy(root, path=None):
    # No abrir la base de turnos a través de un enlace.
    for directory in (root / "copias", root / "copias/.turnos.sqlite", root / "arneses", root / "arneses/coordinador"):
        if directory.exists() and linked(directory.lstat()):
            return True
    if any((root / "arneses/coordinador").glob("*activo.json")):
        return True
    if root == FRONT:
        # El carril actual y sus reservas viven en el back. La fila anterior del front solo se lee.
        db = root / "copias/.turnos.sqlite"
        if db.is_file():
            try:
                with closing(sqlite3.connect(db.as_uri() + "?mode=ro", uri=True)) as conn:
                    if conn.execute("SELECT 1 FROM turnos LIMIT 1").fetchone():
                        return True
            except sqlite3.Error:
                return True
        return busy(ROOT, ROOT / path.relative_to(root) if path else None)
    result = subprocess.run(["node", "scripts/arneses/carril.mjs", "estado-fila"],
                            cwd=root.parent, capture_output=True, timeout=20, creationflags=HIDDEN)
    if result.returncode:
        return True
    status = result.stdout.decode("utf-8").strip()
    if status == "Sin turnos.":
        return False
    if not status or any(not line.startswith("#") or " · " not in line for line in status.splitlines()):
        return True
    return path is not None and in_use(root, path, [status.lower().replace("/", os.sep)])


def linked(info):
    return stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT


def in_use(root, path, paths):
    if root == FRONT and path.name.startswith("vite-") and str(FRONT / "vite-*").lower() in paths:
        return True
    key = str(path.relative_to(root.parent)).lower()
    return any(key in value for value in paths)


def generated(folder):
    parent = folder.parent
    if parent.name == "node_modules" and folder.name in (".vite", ".vite-temp", ".vitest", ".vitest-cache"):
        return (parent.parent / "package.json").is_file()
    if folder.name == "deps" and parent.name.startswith("vite-") and parent.parent == FRONT:
        return (folder / "_metadata.json").is_file() and all(
            p.is_file() and (p.suffix in (".js", ".map") or p.name in ("_metadata.json", "package.json"))
            for p in folder.iterdir())
    if folder.name == "node_modules":
        if not (folder / ".package-lock.json").is_file() or not (parent / "package-lock.json").is_file():
            return False
        package = json.loads((parent / "package.json").read_text(encoding="utf-8-sig"))
        return package.get("name") == "arquitecturabase-multitenant-front"
    if folder.name == "net10.0" and parent.name in ("Debug", "Release") and parent.parent.name == "bin":
        parent = parent.parent.parent
    elif folder.name != "obj" or not (folder / "project.assets.json").is_file():
        return False
    return (parent.parent.name in ("src", "tests", "tools")
            and (parent.parent.parent / "ArquitecturaBaseMultitenant.slnx").is_file()
            and any(parent.glob("*.csproj")))


def archive_hash(repo, commit):
    if subprocess.run(["git", "merge-base", "--is-ancestor", commit, "HEAD"], cwd=repo,
                      capture_output=True, creationflags=HIDDEN).returncode:
        return None
    with subprocess.Popen(["git", "archive", commit], cwd=repo, stdout=subprocess.PIPE,
                          creationflags=HIDDEN) as process:
        result = hashlib.file_digest(process.stdout, "sha256").digest()
        return result if process.wait() == 0 else None


def reproducible(path):
    with path.open("rb") as source:
        match = re.search(rb"comment=([0-9a-f]{40})\n", source.read(1024))
        if not match:
            return False
        source.seek(0)
        digest = hashlib.file_digest(source, "sha256").digest()
    return digest == archive_hash(path.parent.parent, match[1].decode())


@lru_cache(maxsize=2)
def design_hashes(timestamp):
    # La fecha solo propone una versión. Se exige igualdad de todos los nombres y contenidos.
    result = subprocess.run(["git", "rev-list", "-1", f"--before=@{timestamp}", "HEAD"],
                            cwd=FRONT.parent, capture_output=True, creationflags=HIDDEN)
    ref = result.stdout.strip().decode()
    if result.returncode or not re.fullmatch("[0-9a-f]{40}", ref):
        return {}
    with subprocess.Popen(["git", "archive", ref, "docs/design"], cwd=FRONT.parent,
                          stdout=subprocess.PIPE, creationflags=HIDDEN) as process:
        hashes = {}
        with tarfile.open(fileobj=process.stdout, mode="r|", bufsize=1024 * 1024) as archive:
            for member in archive:
                if member.isfile():
                    name = member.name.removeprefix("docs/design/")
                    hashes[name] = hashlib.sha256(archive.extractfile(member).read()).digest()
        return hashes if process.wait() == 0 else {}


def same_design(design, files):
    expected = design_hashes(int(design.stat().st_mtime))
    if not expected or len(files) != len(expected):
        return False
    # Algunas extracciones anteriores de tar en Windows interpretaron los nombres UTF-8 como CP850.
    names = {p.relative_to(design).as_posix(): p for p, _ in files}
    if names.keys() != expected.keys():
        expected = {k.encode().decode("cp850"): v for k, v in expected.items()}
    if names.keys() != expected.keys():
        return False
    for name, path in names.items():
        with path.open("rb") as source:
            if hashlib.file_digest(source, "sha256").digest() != expected[name]:
                return False
    return True


def inventory(copy, cutoff, week):
    # Una escritura reciente en cualquier parte de la copia protege también al proyecto hermano.
    pending = [(copy, False)]
    files, dirs = [], []
    design = copy / "docs/design"
    check_design = (copy.is_relative_to(FRONT) and re.fullmatch(r"e\d+-.+", copy.name, re.I)
                    and not (copy / ".git").exists() and (copy / "src").is_dir()
                    and (copy / "package-lock.json").is_file() and design.is_dir())
    design_files, design_dirs = [], []
    latest = max(copy.stat().st_mtime, copy.stat().st_birthtime)
    while pending:
        folder, output = pending.pop()
        with os.scandir(folder) as entries:
            for entry in entries:
                info = entry.stat(follow_symlinks=False)
                if linked(info) or entry.name == ".conservar":
                    return [], []
                latest = max(latest, info.st_mtime, info.st_birthtime)
                if latest >= cutoff:
                    return [], []
                if check_design and Path(entry.path).is_relative_to(design):
                    if entry.is_dir(follow_symlinks=False):
                        design_dirs.append(Path(entry.path))
                        pending.append((Path(entry.path), False))
                    else:
                        design_files.append((Path(entry.path), info))
                    continue
                if entry.is_dir(follow_symlinks=False):
                    if entry.name == ".git":
                        if output:
                            return [], []
                        continue
                    sub = Path(entry.path)
                    child_output = output or generated(sub)
                    if child_output:
                        dirs.append(sub)
                    pending.append((sub, child_output))
                elif output:
                    if entry.name.lower().endswith((".patch", ".diff", ".sqlite", ".db", ".pfx", ".key", ".env")):
                        return [], []
                    files.append((Path(entry.path), info))
    if check_design and latest < week and same_design(design, design_files):
        files.extend(design_files)
        dirs.extend(design_dirs)
    return files, dirs


def remove(root, copy, files, dirs):
    # Nunca se borra un árbol por nombre. Los archivos agregados después del inventario quedan.
    check = time.monotonic() + 30
    for path, before in files:
        if time.monotonic() >= check:
            if busy(root, copy) or in_use(root, copy, process_paths()) or (copy / ".conservar").exists():
                raise OSError("La copia volvió a usarse")
            check = time.monotonic() + 30
        current = path.lstat()
        if (not path.is_relative_to(root) or path.resolve(strict=True) != path or linked(current)
                or (current.st_size, current.st_mtime_ns, current.st_birthtime_ns)
                != (before.st_size, before.st_mtime_ns, before.st_birthtime_ns)):
            raise OSError(f"Cambió {path}")
        path.unlink()
    for folder in reversed(dirs):
        if folder.is_relative_to(root) and folder.resolve(strict=True) == folder and not linked(folder.lstat()):
            folder.rmdir()


def groups(root):
    for path in root.iterdir():
        if PROTECTED.match(path.name) or linked(path.lstat()):
            continue
        if path.name == "copias" and path.is_dir():
            for child in path.iterdir():
                if not PROTECTED.match(child.name) and not linked(child.lstat()) and child.is_dir():
                    yield child
        elif path.is_dir() or (path.is_file() and (LOG.fullmatch(path.name) or ARCHIVE.fullmatch(path.name))):
            yield path


def clean(root, now, apply, hours=48):
    if linked(root.lstat()) or root.resolve(strict=True) != root or root.name != ".local":
        raise ValueError("Raíz insegura")
    if (root / ".conservar").exists() or busy(root):
        print("Se posterga la limpieza por reserva, protección o falta de estado de la fila.")
        return
    paths = process_paths()
    total = count = 0
    for path in groups(root):
        try:
            info = path.lstat()
            if linked(info) or in_use(root, path, paths):
                continue
            cutoff = now - (hours if path.is_dir() else 168) * 3600
            if max(info.st_mtime, info.st_birthtime) >= cutoff:
                continue
            archive = path.is_file() and ARCHIVE.fullmatch(path.name)
            if archive and not reproducible(path):
                continue
            files, dirs = inventory(path, cutoff, now - 168 * 3600) if path.is_dir() else ([(path, info)], [])
            if not files:
                continue
            if (dirs or archive) and (busy(root, path) or in_use(root, path, process_paths())):
                continue
            if apply:
                remove(root, path, files, dirs)
            size = sum(s.st_size for _, s in files)
            if dirs or archive:
                print(path.relative_to(root), len(files), size, flush=True)
            total += size
            count += len(files)
        except (OSError, ValueError, tarfile.TarError) as error:
            print(f"Se omite {path}: {error}")
    print("Eliminados" if apply else "Candidatos", count, "archivos,", total, "bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--aplicar", action="store_true")
    parser.add_argument("--repo", choices=("back", "front", "ambos"), default="ambos")
    parser.add_argument("--horas", type=int, choices=range(12, 169), default=48, metavar="12..168")
    args = parser.parse_args()
    for name, root in (("back", ROOT), ("front", FRONT)):
        if args.repo in (name, "ambos") and root.is_dir():
            if name == "front" and (root.parent.resolve(strict=True) != root.parent or
                                    not (root.parent / "package.json").is_file()):
                raise ValueError("Revisá la ruta del front")
            print(name, flush=True)
            clean(root, time.time(), args.aplicar, args.horas)
