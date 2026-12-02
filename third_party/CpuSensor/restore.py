"""Refresh the pinned CPU service dependencies. Ordinary Windows builds use the checked-in files."""

from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.request import urlopen
from zipfile import ZipFile, ZipInfo, ZIP_STORED
import shutil


HERE = Path(__file__).resolve().parent
LHM = "3d331e3370efb858411f19511373eff65a218701"
MODULES = "e12a858d952461ee2e919897cacbff7f905fe370"
DOTNET = "f62ca0009b038cab4725a720f386623a969d73ad"
DLLS = (
    "LibreHardwareMonitorLib.dll",
    "System.Memory.dll",
    "System.Buffers.dll",
    "System.Numerics.Vectors.dll",
    "System.Runtime.CompilerServices.Unsafe.dll",
)


def download(url, destination, digest):
    with urlopen(url, timeout=90) as response, destination.open("wb") as output:
        shutil.copyfileobj(response, output)
    if sha256(destination.read_bytes()).hexdigest() != digest:
        raise ValueError(f"Unexpected SHA-256 for {url}")


def library_sources(original, destination):
    # Keep the original source and project files needed to build the library.
    # Stored entries give reproducible output independent of the local zlib version.
    root = f"LibreHardwareMonitor-{LHM}/"
    with ZipFile(original) as upstream, ZipFile(destination, "w") as output:
        for name in sorted(upstream.namelist()):
            if not name.startswith(root) or name.endswith("/"):
                continue
            relative = name[len(root):]
            if relative.startswith("LibreHardwareMonitorLib/") or relative in (
                "LICENSE", "THIRD-PARTY-NOTICES.txt", "Directory.Build.props", "README.md"
            ):
                entry = ZipInfo(relative, date_time=(1980, 1, 1, 0, 0, 0))
                entry.create_system = 3
                entry.external_attr = 0o100644 << 16
                output.writestr(entry, upstream.read(name), compress_type=ZIP_STORED)


def main():
    with TemporaryDirectory(dir=HERE) as temporary:
        stage = Path(temporary)
        output = stage / "files"
        output.mkdir()
        release = stage / "lhm-release.zip"
        source = stage / "lhm-source.zip"
        download("https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/"
                 "download/v0.9.6/LibreHardwareMonitor.zip", release,
                 "086d9f1b5a99e643edc2cfaaac16051685b551e4c5ac0b32a57c58c0e529c001")
        download(f"https://codeload.github.com/LibreHardwareMonitor/LibreHardwareMonitor/zip/{LHM}",
                 source, "5a83ee3f504a85efb6afee4112447e60caca1b7ec2e2d71f4651570b8b9b4230")
        download(f"https://codeload.github.com/namazso/PawnIO.Modules/zip/{MODULES}",
                 output / "PawnIO.Modules-0.2.2-source.zip",
                 "bf64a7dd05f5d634fe2b38ade90e82d7e4fc4bb97958cdc2275806f215d31cf7")
        download(f"https://raw.githubusercontent.com/dotnet/maintenance-packages/{DOTNET}/LICENSE",
                 output / "DotNet-LICENSE.txt",
                 "cfc21f5e8bd655ae997eec916138b707b1d290b83272c02a95c9f821b8c87310")
        installer = stage / "PawnIO_setup.exe"
        download("https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe",
                 installer, "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032")
        with ZipFile(release) as upstream:
            for name in DLLS:
                (output / name).write_bytes(upstream.read(name))
        with ZipFile(source) as upstream:
            prefix = f"LibreHardwareMonitor-{LHM}/"
            (output / "LibreHardwareMonitor-LICENSE.txt").write_bytes(upstream.read(prefix + "LICENSE"))
            (output / "LibreHardwareMonitor-NOTICES.txt").write_bytes(upstream.read(prefix + "THIRD-PARTY-NOTICES.txt"))
        library_sources(source, output / "LibreHardwareMonitor-0.9.6-source.zip")
        for path in output.iterdir():
            shutil.copyfile(path, HERE / path.name)
        pawnio = HERE.parent / "PawnIO"
        pawnio.mkdir(exist_ok=True)
        shutil.copyfile(installer, pawnio / installer.name)


if __name__ == "__main__":
    main()
