"""Mantenimiento de copias de prueba en Windows. Sin --aplicar solo informa."""
import argparse
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import time

import psutil


ROOT = Path(__file__).resolve().parents[2] / ".local"
PROTECTED = re.compile(r"^(\.|arneses|antigravity|coordinacion|entregas|evidencia|respaldo|"
                       r"hooks|puerta|conductor|mantenimiento|pa-)", re.I)
LOG = re.compile(r"(?:e\d+|b\d+|v\d+)[-_].+\.log", re.I)


def process_paths():
    paths = []
    for p in psutil.process_iter(["cwd", "cmdline"]):
        if p.pid != os.getpid():
            for value in [p.info["cwd"], *(p.info["cmdline"] or [])]:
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
    result = subprocess.run(["node", "scripts/arneses/carril.mjs", "estado-fila"],
                            cwd=root.parent, capture_output=True, timeout=20,
                            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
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
    key = str(path.relative_to(root.parent)).lower()
    return any(key in value for value in paths)


def generated(folder):
    parent = folder.parent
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


def inventory(copy, cutoff):
    # Una escritura reciente en cualquier parte de la copia protege también al proyecto hermano.
    pending = [(copy, False)]
    files, dirs = [], []
    while pending:
        folder, output = pending.pop()
        with os.scandir(folder) as entries:
            for entry in entries:
                info = entry.stat(follow_symlinks=False)
                if linked(info) or entry.name == ".conservar":
                    return [], []
                if max(info.st_mtime, info.st_birthtime) >= cutoff:
                    return [], []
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
        elif path.is_dir() or (path.is_file() and LOG.fullmatch(path.name)):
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
            files, dirs = inventory(path, cutoff) if path.is_dir() else ([(path, info)], [])
            if not files:
                continue
            if dirs and (busy(root, path) or in_use(root, path, process_paths())):
                continue
            if apply:
                remove(root, path, files, dirs)
            size = sum(s.st_size for _, s in files)
            if dirs:
                print(path.relative_to(root), len(files), size, flush=True)
            total += size
            count += len(files)
        except (OSError, ValueError) as error:
            print(f"Se omite {path}: {error}")
    print("Eliminados" if apply else "Candidatos", count, "archivos,", total, "bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--aplicar", action="store_true")
    parser.add_argument("--horas", type=int, choices=range(12, 169), default=48, metavar="12..168")
    args = parser.parse_args()
    clean(ROOT, time.time(), args.aplicar, args.horas)
