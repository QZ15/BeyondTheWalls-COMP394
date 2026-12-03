"""Stage only the compiled release for static hosting; never stage the source project."""
from pathlib import Path, PurePosixPath
import gzip
import hashlib
import json
import shutil
import subprocess
import sys
import urllib.request
import zipfile

config = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
archive = Path(sys.argv[2])
destination = Path(sys.argv[3])
if not archive.exists():
    urllib.request.urlretrieve(config["download_url"], archive)
with archive.open("rb") as stream:
    assert hashlib.file_digest(stream, "sha256").hexdigest() == config["archive_sha256"], "Release checksum mismatch"
assert not destination.exists(), "Choose an empty destination"
destination.mkdir(parents=True)
with zipfile.ZipFile(archive) as package:
    assert package.testzip() is None
    for member in package.infolist():
        path = PurePosixPath(member.filename)
        assert not path.is_absolute() and ".." not in path.parts
        assert path.parts[0] in ("index.html", "Build", "TemplateData", "StreamingAssets", "Licenses"), member.filename
        assert not member.is_dir()
        package.extract(member, destination)

# GitHub Pages cannot be configured with Unity's gzip Content-Encoding headers.
# Decode the transport layer and change only the two URL-bearing documents.
decoded = []
for file in sorted(list(destination.rglob("*.gz"))+list(destination.rglob("*.br"))):
    target = file.with_suffix("")
    assert not target.exists()
    if file.suffix==".gz":
        with gzip.open(file, "rb") as source, target.open("wb") as output:
            shutil.copyfileobj(source, output, 4 * 1024 * 1024)
    else:
        code="const fs=require('fs'),z=require('zlib');require('stream/promises').pipeline(fs.createReadStream(process.argv[1]),z.createBrotliDecompress(),fs.createWriteStream(process.argv[2])).catch(e=>{console.error(e);process.exitCode=1})"
        subprocess.run(["node","-e",code,str(file),str(target)],check=True)
    with target.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    decoded.append({"source": file.relative_to(destination).as_posix(),
                    "hosted": target.relative_to(destination).as_posix(), "decoded_sha256": digest})
    file.unlink()
for relative in ("index.html", "StreamingAssets/Chapters/catalog.json"):
    file = destination / relative
    content = file.read_text(encoding="utf-8")
    for item in decoded:
        content = content.replace(PurePosixPath(item["source"]).name, PurePosixPath(item["hosted"]).name)
    file.write_text(content, encoding="utf-8")
(destination / ".nojekyll").touch()
files = [file for file in destination.rglob("*") if file.is_file()]
assert sum(file.stat().st_size for file in files) < 1_000_000_000, "GitHub Pages size limit"
report = {"source_archive_sha256": config["archive_sha256"], "transport_only": True,
          "decoded_files": decoded, "hosted_bytes": sum(file.stat().st_size for file in files)}
(destination / "release-identity.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
print(json.dumps({"source_sha256": config["archive_sha256"], "hosted_bytes": report["hosted_bytes"]}))
