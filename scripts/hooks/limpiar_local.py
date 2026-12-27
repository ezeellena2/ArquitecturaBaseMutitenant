"""Mantenimiento de copias de prueba en Windows. Sin --aplicar solo informa."""
import argparse
import codecs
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
                       r"hooks|puerta|conductor|mantenimiento|pa-|ms-tour-review|capturas|galeria|"
                       r"backup|entrega|verificacion|verificar|protegido)", re.I)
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


def git_value(repo, *args):
    result = subprocess.run(["git", *args], cwd=repo, capture_output=True, timeout=60, creationflags=HIDDEN)
    return result.stdout if result.returncode == 0 else b""


def has_tracked_files(root):
    result = subprocess.run(["git", "ls-files", "-z", "--with-tree=HEAD", "--", ".local"],
                            cwd=root.parent, capture_output=True, timeout=20, creationflags=HIDDEN)
    return result.returncode != 0 or bool(result.stdout)


def version_at(repo, timestamp):
    return git_value(repo, "rev-list", "-1", f"--before=@{int(timestamp)}", "HEAD").strip().decode()


@lru_cache(maxsize=3)
def snapshot_hashes(repo, ref, prefix=""):
    if not re.fullmatch("[0-9a-f]{40}", ref):
        return {}
    command = ["git", "archive", ref]
    if prefix:
        command.extend(["--", prefix])
    with subprocess.Popen(command, cwd=repo, stdout=subprocess.PIPE, creationflags=HIDDEN) as process:
        hashes = {}
        with tarfile.open(fileobj=process.stdout, mode="r|", bufsize=1024 * 1024) as archive:
            for member in archive:
                if member.isdir():
                    continue
                if not member.isfile():
                    return {}
                name = member.name.removeprefix(prefix)
                hashes[name] = hashlib.file_digest(archive.extractfile(member), "sha256").digest()
        return hashes if process.wait() == 0 else {}


def design_hashes(timestamp):
    return snapshot_hashes(FRONT.parent, version_at(FRONT.parent, timestamp), "docs/design/")


def copy_hashes(project, repo):
    # Una copia puede llamarse como el commit corto. La fecha solo propone otro corte posible.
    if re.fullmatch(r"[0-9a-f]{7,40}", project.name):
        ref = git_value(repo, "rev-parse", "--verify", project.name + "^{commit}").strip().decode()
        if not ref or subprocess.run(["git", "merge-base", "--is-ancestor", ref, "HEAD"], cwd=repo,
                                     capture_output=True, creationflags=HIDDEN).returncode:
            return {}
    elif (project / "docs").is_dir():
        ref = version_at(repo, (project / "docs").stat().st_mtime)
    else:
        return {}
    hashes = snapshot_hashes(repo, ref)
    if not hashes:
        return {}
    # Los tests regeneran estos dos contratos con los finales de línea del blob original.
    result = hashes.copy()
    for name in (
        "docs/contracts/assistant-actions.json",
        "docs/contracts/assistant-screens.json",
        "docs/contracts/assistant-capabilities.json",
        "docs/contracts/openapi.json",
    ):
        if name in result:
            blob = git_value(repo, "cat-file", "blob", f"{ref}:{name}")
            if blob:
                result[name] = (hashes[name], hashlib.sha256(blob).digest())
    return result


def digest(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").digest()


def matching_tree(folder, expected):
    """Compara todas las rutas antes de leer los contenidos. Nunca sigue enlaces."""
    if not expected or not plain_directory(folder):
        return None
    files, dirs, hashes = [], [folder], {}
    for directory in dirs:
        for path in directory.iterdir():
            info = path.lstat()
            if linked(info) or path.name.lower() in (".git", ".conservar"):
                return None
            if stat.S_ISDIR(info.st_mode):
                dirs.append(path)
            elif stat.S_ISREG(info.st_mode) and info.st_nlink == 1:
                files.append((path, info))
            else:
                return None
    names = {p.relative_to(folder).as_posix() for p, _ in files}
    if names != expected.keys():
        # Extracciones antiguas de tar en Windows interpretaron los nombres UTF-8 como CP850.
        expected = {k.encode().decode("cp850"): v for k, v in expected.items()}
    if names != expected.keys():
        return None
    parents = {parent for path, _ in files for parent in path.parents if parent.is_relative_to(folder)}
    if parents != set(dirs):  # También se conserva un directorio vacío agregado a mano.
        return None
    for path, _ in files:
        value = digest(path)
        wanted = expected[path.relative_to(folder).as_posix()]
        if value not in (wanted if isinstance(wanted, tuple) else (wanted,)):
            return None
        hashes[path] = value
    return files, dirs, hashes


def plain_directory(path):
    info = path.lstat()
    return stat.S_ISDIR(info.st_mode) and not linked(info) and path.resolve(strict=True) == path


TEST_FILE = re.compile(r"(?:^|[-_.])(?:tests?\d*|ci\d*|build|integraci[oó]n|integration|area|examples|"
                       r"review|it\d+|rojo|verde|red|green|run\d*|job|\d{10,})(?:[-_.]|$)", re.I)
TEST_OUTPUT = re.compile(r"Test run for .+\.dll|Ejecutando pruebas desde .+\.dll|Resumen de la serie de pruebas|"
                         r"Test summary:|Determinando los proyectos que se van a restaurar|"
                         r"Determining projects to restore|RUN\s+v\d+\.|TAP version \d+|"
                         r"ArquitecturaBaseMultitenant\.[\w.]*Tests\.dll|Microsoft\.Testing\.Platform|"
                         r"\[xUnit\.net |Test Files\s+\d+|total tests:\s*\d+|"
                         r"Compilación (correcta|con errores)|Build (succeeded|FAILED)|"
                         r"##\[group\]Run (?:dotnet|npm|node|npx) ", re.I)
PRIVATE_NAME = re.compile(r"(?:^|[-_.])(nota[s]?|backup|respaldo|entrega|evidencia|patch|diff|pendiente[s]?)(?:[-_.]|$)", re.I)
PATCH_LINE = re.compile(r"^(diff --git |@@ -\d+|--- a/|\+\+\+ b/|\*\*\* Begin Patch)", re.M)


def test_log(path):
    if (path.suffix.lower() not in (".txt", ".log") or PRIVATE_NAME.search(path.name)
            or not (TEST_FILE.search(path.name) or LOG.fullmatch(path.name))):
        return False
    with path.open("rb") as source:
        sample = source.read(65536)
        if not sample:
            return bool(LOG.fullmatch(path.name))
        encoding = "utf-16" if sample.startswith((b"\xff\xfe", b"\xfe\xff")) else "utf-8-sig"
        decode = codecs.getincrementaldecoder(encoding)(errors="replace").decode
        text = decode(sample)
        # El encabezado debe ser del ejecutor. Una nota que cite un resultado no alcanza.
        first = text.lstrip().split("\n", 1)[0]
        ci = re.search(r"\d{4}-\d\d-\d\dT[\d:.]+Z\s+", first)
        if not TEST_OUTPUT.match(first) and not (ci and TEST_OUTPUT.search(text)):
            return False
        while True:
            if PATCH_LINE.search(text):
                return False
            chunk = source.read(65536)
            if not chunk:
                return True
            text = text[-64:] + decode(chunk)


def inventory(copy, cutoff, week):
    # Solo los artefactos regenerables se consideran dentro de un checkout Git.
    pending = [(copy, False, True)]
    files, dirs, projects, logs = [], [], [], []
    latest = max(copy.stat().st_mtime, copy.stat().st_birthtime)
    while pending:
        folder, output, eligible = pending.pop()
        eligible = eligible and not (folder / ".git").exists()
        if eligible and (folder / "src").is_dir():
            if (folder / "ArquitecturaBaseMultitenant.slnx").is_file():
                projects.append((folder, ROOT.parent))
                eligible = False
            elif (folder / "package-lock.json").is_file():
                projects.append((folder, FRONT.parent))
                eligible = False
        with os.scandir(folder) as entries:
            for entry in entries:
                info = entry.stat(follow_symlinks=False)
                if linked(info) or entry.name.lower() == ".conservar":
                    return [], [], {}
                latest = max(latest, info.st_mtime, info.st_birthtime)
                if latest >= cutoff:
                    return [], [], {}
                if entry.is_dir(follow_symlinks=False):
                    if entry.name.lower() == ".git":
                        if output:
                            return [], [], {}
                        continue
                    sub = Path(entry.path)
                    child_output = output or generated(sub)
                    if child_output:
                        dirs.append(sub)
                    safe = (eligible and not child_output and not PROTECTED.match(entry.name)
                            and entry.name.lower() not in ("src", "docs", "scripts", "node_modules", "tests"))
                    pending.append((sub, child_output, safe))
                elif output:
                    if entry.name.lower().endswith((".patch", ".diff", ".sqlite", ".db", ".pfx", ".key", ".env")):
                        return [], [], {}
                    files.append((Path(entry.path), info))
                elif eligible and latest < week and test_log(Path(entry.path)):
                    # En Windows DirEntry.stat no informa la cantidad de enlaces.
                    path = Path(entry.path)
                    current = path.lstat()
                    if current.st_nlink == 1 and max(current.st_mtime, current.st_birthtime) < week:
                        logs.append((path, current))

    verified = {}
    if latest < week:
        files.extend(logs)
        for project, repo in projects:
            if not plain_directory(project):
                continue
            tree = None
            if not any(p.is_relative_to(project) for p in dirs):
                tree = matching_tree(project, copy_hashes(project, repo))
            design = project / "docs/design"
            if not tree and repo == FRONT.parent and design.is_dir():
                tree = matching_tree(design, design_hashes(int(design.stat().st_mtime)))
            if tree:
                members, folders, hashes = tree
                files.extend(members)
                dirs.extend(folders)
                verified[folders[0]] = hashes
    return files, dirs, verified


def available(root, copy):
    return (not busy(root, copy) and not in_use(root, copy, process_paths())
            and not (root / ".conservar").exists() and not (copy / ".conservar").exists()
            and not (copy.parent / ".conservar").exists())


def unchanged(root, path, before):
    current = path.lstat()
    return (path.is_relative_to(root) and path.resolve(strict=True) == path and not linked(current)
            and (not before.st_nlink or current.st_nlink == before.st_nlink)
            and (current.st_size, current.st_mtime_ns, current.st_birthtime_ns)
            == (before.st_size, before.st_mtime_ns, before.st_birthtime_ns))


def remove(root, copy, files, dirs, verified=None):
    # Revalidar primero el conjunto completo, incluso archivos nuevos y cambios de igual tamaño.
    hashes = {}
    for folder, expected in (verified or {}).items():
        for parent in (folder, *folder.parents):
            if parent == root:
                break
            if not plain_directory(parent) or (parent / ".git").exists() or (parent / ".conservar").exists():
                raise OSError(f"Se protege {parent}")
        relative = {p.relative_to(folder).as_posix(): h for p, h in expected.items()}
        if not matching_tree(folder, relative):
            raise OSError(f"Cambió {folder}")
        hashes.update(expected)
    if hashes and (not available(root, copy) or has_tracked_files(root)):
        raise OSError("La copia volvió a usarse")
    check = time.monotonic() + 10
    for path, before in files:
        if time.monotonic() >= check:
            if not available(root, copy):
                raise OSError("La copia volvió a usarse")
            check = time.monotonic() + 10
        if not unchanged(root, path, before) or (path in hashes and digest(path) != hashes[path]):
            raise OSError(f"Cambió {path}")
        path.unlink()
    for folder in reversed(dirs):
        if folder.is_relative_to(root) and plain_directory(folder):
            folder.rmdir()


def groups(root):
    for path in root.iterdir():
        if PROTECTED.match(path.name) or linked(path.lstat()):
            continue
        if path.name == "copias" and path.is_dir():
            if (path / ".conservar").exists() or (path / ".git").exists():
                continue
            for child in path.iterdir():
                if PROTECTED.match(child.name) or linked(child.lstat()):
                    continue
                if child.is_dir() or child.suffix.lower() in (".txt", ".log"):
                    yield child
        elif path.is_dir() or path.suffix.lower() in (".txt", ".log") or ARCHIVE.fullmatch(path.name):
            yield path


def clean(root, now, apply, hours=48):
    if linked(root.lstat()) or root.resolve(strict=True) != root or root.name != ".local":
        raise ValueError("Raíz insegura")
    if (root / ".conservar").exists() or busy(root) or has_tracked_files(root):
        print("Se posterga la limpieza por reserva, protección o falta de confirmación de Git o de la fila.")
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
            if path.is_dir():
                files, dirs, verified = inventory(path, cutoff, now - 168 * 3600)
            elif stat.S_ISREG(info.st_mode) and info.st_nlink == 1:
                if ARCHIVE.fullmatch(path.name):
                    if not reproducible(path):
                        continue
                elif not test_log(path):
                    continue
                files, dirs, verified = [(path, info)], [], {}
            else:
                continue
            if not files:
                continue
            if not available(root, path):
                continue
            if apply:
                remove(root, path, files, dirs, verified)
            size = sum(s.st_size for _, s in files)
            print(path.relative_to(root), len(files), size, flush=True)
            for folder in verified:
                print("  Duplicado de Git", folder.relative_to(root))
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
